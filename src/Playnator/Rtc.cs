using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Playnator.Core;

namespace Playnator;

/// <summary>
/// Ponte entre um navegador e o servidor local, por conexão direta (WebRTC). O navegador faz pedidos como se
/// fosse HTTP; as respostas voltam em pedaços, com crédito, para o PC não mandar mais do que o outro lado guarda.
/// </summary>
sealed class Rtc : IDisposable
{
    const string Dll = "datachannel";
    [StructLayout(LayoutKind.Sequential)]
    struct Config
    {
        public nint Servidores; public int Quantos; public nint Proxy, Local; public int Certificado; public nint C1, C2, C3; public int Politica;
        public byte Tcp, Mux, Sem, Midia; public ushort De, Ate; public int Mtu, Maior; public byte SemConferir;
    }
    [StructLayout(LayoutKind.Sequential)] struct Sctp { public int Recebe, Envia, Fila, Janela, Rajada, Controle, Atraso, Min, Max, Ini, Tentativas, Pulso; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Estado(int id, int estado, nint p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Canal(int pc, int dc, nint p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Simples(int id, nint p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] unsafe delegate void Mensagem(int id, byte* dados, int tamanho, nint p);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcCreatePeerConnection(ref Config c);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcDeletePeerConnection(int pc);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetStateChangeCallback(int pc, Estado cb);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetGatheringStateChangeCallback(int pc, Estado cb);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetDataChannelCallback(int pc, Canal cb);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetRemoteDescription(int pc, [MarshalAs(UnmanagedType.LPUTF8Str)] string sdp, [MarshalAs(UnmanagedType.LPUTF8Str)] string tipo);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern unsafe int rtcGetLocalDescription(int pc, byte* b, int n);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern unsafe int rtcGetDataChannelLabel(int dc, byte* b, int n);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetMessageCallback(int id, Mensagem cb);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetBufferedAmountLowCallback(int id, Simples cb);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetBufferedAmountLowThreshold(int id, int n);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcGetBufferedAmount(int id);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern unsafe int rtcSendMessage(int id, byte* d, int n);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetPace(int pc, double bytesPorSegundo);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int rtcSetSctpSettings(ref Sctp s);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Recado(int nivel, nint texto);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void rtcInitLogger(int nivel, Recado cb);
    [DllImport("kernel32")] static extern nint CreateWaitableTimerExW(nint a, nint nome, int tipo, int acesso);
    [DllImport("kernel32")] static extern bool SetWaitableTimer(nint t, ref long quando, int periodo, nint f, nint p, bool acordar);
    [DllImport("kernel32")] static extern int WaitForSingleObject(nint h, int ms);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
    // O relógio comum do Windows acorda de 15 em 15 ms, tarde demais para manter o passo.
    readonly nint _despertador = OperatingSystem.IsWindows() ? CreateWaitableTimerExW(0, 0, 2, 0x1F0003) : 0;

    void Dormir(double ms)
    {
        var q = -(long)(Math.Clamp(ms, 0.2, 100) * 10000);
        if (_despertador != 0 && SetWaitableTimer(_despertador, ref q, 0, 0, 0, false)) WaitForSingleObject(_despertador, 200);
        else Thread.Sleep(Math.Max(1, (int)ms));
    }

    static readonly Recado Registrar = (_, t) => Log.Escrever("webrtc: " + Marshal.PtrToStringUTF8(t));

    static bool _ajustado;
    readonly int _pc;
    int _dc = -1, _recados = -1;
    readonly Ritmo _ritmo = new();
    double _passo;
    long _anotado = Environment.TickCount64;
    readonly HttpClient _http;
    readonly string _base;
    readonly CancellationTokenSource _parar = new();
    readonly TaskCompletionSource _reunidos = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly SemaphoreSlim _livre = new(0, 1);
    readonly SemaphoreSlim _envio = new(1);
    readonly ConcurrentDictionary<int, Fluxo> _fluxos = new();
    // Os delegados precisam continuar vivos enquanto o C++ puder chamá-los.
    readonly Estado _estado, _reuniao; readonly Canal _canal; readonly Mensagem _mensagem; readonly Simples _baixo;
    const int Cheio = 4 << 20, Pedaco = 16 * 1024;

    sealed class Fluxo { public long Credito; public readonly SemaphoreSlim Aviso = new(0); public readonly CancellationTokenSource Parar = new(); }

    public event Action<bool>? Mudou;

    public unsafe Rtc(HttpClient http, string enderecoLocal)
    {
        (_http, _base) = (http, enderecoLocal);
        if (!_ajustado)
        {
            _ajustado = true;
            rtcInitLogger(3, Registrar); // avisos e erros
            // Quem dosa o envio é o Ritmo. A biblioteca vem com o freio próprio desligado (instalador/webrtc.ps1).
            var s = new Sctp { Recebe = 8 << 20, Envia = 16 << 20, Fila = 64 * 1024, Janela = 64, Rajada = -1, Min = 100, Ini = 400, Max = 1500, Tentativas = 30 };
            rtcSetSctpSettings(ref s);
        }
        string[] stun = ["stun:stun.l.google.com:19302", "stun:stun.cloudflare.com:3478"];
        var ponteiros = stlista(stun);
        var c = new Config { Servidores = ponteiros, Quantos = stun.Length };
        _pc = rtcCreatePeerConnection(ref c);
        Marshal.FreeHGlobal(ponteiros);
        if (_pc < 0) throw new InvalidOperationException("A conexão com o navegador não iniciou.");
        // Estados: 2 conectado, 3 desconectado, 4 falhou, 5 fechado.
        _estado = (_, e, _) => { Log.Escrever($"navegador: estado {e}"); if (e == 2) Mudou?.Invoke(true); else if (e is 4 or 5) { _parar.Cancel(); Mudou?.Invoke(false); } };
        _reuniao = (_, e, _) => { if (e == 2) _reunidos.TrySetResult(); };
        _mensagem = Receber;
        _baixo = (_, _) => { try { _livre.Release(); } catch (SemaphoreFullException) { } };
        _canal = (_, dc, _) =>
        {
            // O segundo canal leva só recados, para eles não esperarem na fila do filme.
            if (Nome(dc) == "recados") _recados = dc;
            else _dc = dc;
            rtcSetBufferedAmountLowThreshold(dc, Cheio / 2);
            rtcSetBufferedAmountLowCallback(dc, _baixo);
            rtcSetMessageCallback(dc, _mensagem);
        };
        rtcSetStateChangeCallback(_pc, _estado);
        rtcSetGatheringStateChangeCallback(_pc, _reuniao);
        rtcSetDataChannelCallback(_pc, _canal);
    }

    static unsafe string Nome(int dc) { var b = stackalloc byte[64]; return rtcGetDataChannelLabel(dc, b, 64) > 0 ? Marshal.PtrToStringUTF8((nint)b) ?? "" : ""; }

    static nint stlista(string[] s)
    {
        var p = Marshal.AllocHGlobal(nint.Size * s.Length);
        for (var i = 0; i < s.Length; i++) Marshal.WriteIntPtr(p, i * nint.Size, Marshal.StringToCoTaskMemUTF8(s[i]));
        return p;
    }

    /// <summary>Recebe a oferta do navegador e devolve a resposta, já com todos os endereços.</summary>
    public async Task<string> Responder(string oferta)
    {
        if (rtcSetRemoteDescription(_pc, oferta, "offer") < 0) throw new InvalidOperationException("Oferta inválida.");
        await Task.WhenAny(_reunidos.Task, Task.Delay(4000));
        return Local();
    }

    unsafe string Local()
    {
        var b = new byte[32768];
        fixed (byte* p = b) { var n = rtcGetLocalDescription(_pc, p, b.Length); return n > 0 ? Encoding.UTF8.GetString(b, 0, n).TrimEnd('\0') : throw new InvalidOperationException("Sem resposta para o navegador."); }
    }

    sealed record Pedido(int Id, string? Caminho, string? Corpo, long Credito, bool Parar, long Visto, double Quando, double Ha);

    unsafe void Receber(int id, byte* dados, int tamanho, nint p)
    {
        // Texto chega com tamanho negativo, contando o zero final.
        if (tamanho >= 0) return;
        if (Environment.TickCount64 - _anotado > 5000) { _anotado = Environment.TickCount64; if (_ritmo.Notas() is { Length: > 0 } x) Log.Escrever("ritmo: " + x); }
        try
        {
            var m = JsonSerializer.Deserialize<Pedido>(new ReadOnlySpan<byte>(dados, -tamanho - 1), JsonSerializerOptions.Web);
            if (m is null) return;
            if (m.Visto > 0) { _ritmo.Chegou(m.Visto, m.Quando / 1000, m.Ha / 1000); return; }
            if (_fluxos.TryGetValue(m.Id, out var f))
            {
                if (m.Parar) f.Parar.Cancel();
                else { Interlocked.Add(ref f.Credito, m.Credito); f.Aviso.Release(); }
            }
            else if (m.Caminho is { Length: < 2000 } && !m.Caminho.Contains("..") && _fluxos.Count < 64) _ = Task.Run(() => Atender(m));
        }
        catch (JsonException) { }
    }

    /// <summary>Quadros: número do pedido, tipo (0 dados, 1 fim, 2 erro) e conteúdo.</summary>
    async Task Atender(Pedido m)
    {
        var f = _fluxos[m.Id] = new Fluxo { Credito = m.Credito };
        using var ct = CancellationTokenSource.CreateLinkedTokenSource(_parar.Token, f.Parar.Token);
        var b = new byte[Pedaco + 5];
        BitConverter.TryWriteBytes(b, m.Id);
        var pesado = m.Caminho!.StartsWith("web/") || m.Caminho.StartsWith("vivo/") || m.Caminho.StartsWith("teste");
        try
        {
            using var r = new HttpRequestMessage(m.Corpo is null ? HttpMethod.Get : HttpMethod.Post, _base + m.Caminho);
            if (m.Corpo is not null) r.Content = new StringContent(m.Corpo, Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(r, HttpCompletionOption.ResponseHeadersRead, ct.Token);
            resp.EnsureSuccessStatusCode();
            await using var s = await resp.Content.ReadAsStreamAsync(ct.Token);
            int n;
            while ((n = await s.ReadAsync(b.AsMemory(5, pesado ? _ritmo.Pedaco : Pedaco), ct.Token)) > 0)
            {
                while (Interlocked.Read(ref f.Credito) < n) await f.Aviso.WaitAsync(ct.Token);
                Interlocked.Add(ref f.Credito, -n);
                await Mandar(b, n + 5, pesado, ct.Token);
            }
            b[4] = 1;
            await Mandar(b, 5, pesado, ct.Token);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            b[4] = 2;
            if (!_parar.IsCancellationRequested) try { await Mandar(b, 5, pesado, _parar.Token); } catch (OperationCanceledException) { }
        }
        finally { _fluxos.TryRemove(m.Id, out _); }
    }

    async Task Mandar(byte[] b, int n, bool pesado, CancellationToken ct)
    {
        if (!pesado) { Mandar(_recados, b, n); return; }
        await _envio.WaitAsync(ct);
        try
        {
            while (_ritmo.Espera(n) is > 0 and var ms) { ct.ThrowIfCancellationRequested(); Dormir(ms); }
            while (rtcGetBufferedAmount(_dc) > Cheio) await _livre.WaitAsync(100, ct);
            _ritmo.Saiu(n);
            // Os pacotes também saem espaçados, inclusive os reenviados.
            if (_ritmo.Passo is var p && Math.Abs(p - _passo) > p * 0.02) rtcSetPace(_pc, (_passo = p) * 1.3);
            Mandar(_dc, b, n);
        }
        finally { _envio.Release(); }
    }

    unsafe void Mandar(int dc, byte[] b, int n) { fixed (byte* p = b) if (rtcSendMessage(dc, p, n) < 0) _parar.Cancel(); }

    bool _encerrado;
    public void Dispose()
    {
        if (_encerrado) return;
        _encerrado = true;
        _parar.Cancel();
        Log.Escrever("ritmo: " + _ritmo);
        // Fora da thread de retorno do C++, que não pode apagar a si mesma.
        _ = Task.Run(async () => { rtcDeletePeerConnection(_pc); await Task.Delay(1000); if (_despertador != 0) CloseHandle(_despertador); });
        GC.KeepAlive(this);
    }
}
