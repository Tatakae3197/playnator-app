using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Playnator.Core;

namespace Playnator;

/// <summary>Conversão para quem assiste: reembala o original ou comprime na placa de vídeo.</summary>
static class Conversor
{
    static readonly ConcurrentDictionary<string, Task<string>> Escolhidos = new();
    static string N(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Primeiro codificador que funciona neste computador. A lista vai do melhor para o de reserva.</summary>
    static Task<string> Codificador(string formato) => Escolhidos.GetOrAdd(formato, async f =>
    {
        string[] lista = f == "hevc" ? ["hevc_amf", "hevc_nvenc", "hevc_qsv", "libx265"] : ["h264_amf", "h264_nvenc", "h264_qsv", "libx264"];
        foreach (var c in lista)
        {
            using var p = Processos.Abrir("ffmpeg.exe", ["-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=s=640x360:r=24:d=0.3", "-pix_fmt", f == "hevc" ? "p010le" : "nv12", "-c:v", c, "-f", "null", "-"]);
            var erro = p.StandardError.ReadToEndAsync();
            await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            if (p.ExitCode == 0) { Log.Escrever($"codificador {f}: {c}"); return c; }
        }
        return lista[^1];
    });

    public static async Task Preaquecer() { await Codificador("hevc"); await Codificador("avc"); }

    sealed class Fim(Process p) : IDisposable { public void Dispose() { Processos.Matar(p); p.Dispose(); } }

    public static (Stream, IDisposable) Abrir(Preparo x)
    {
        var args = new List<string> { "-nostdin", "-v", "error" };
        if (x.Video != "copy") args.AddRange(["-hwaccel", "auto"]);
        // Os tempos originais são mantidos, para os dois lados falarem do mesmo ponto do filme.
        args.AddRange(["-copyts", "-ss", N(x.Inicio), "-i", x.Arquivo, "-map", "0:v:0"]);
        if (x.Audio > 0) args.AddRange(["-map", $"0:{x.Audio}"]);
        if (x.Video == "copy")
        {
            args.AddRange(["-c:v", "copy"]);
            if (x.Sessao.Codec == "hevc") args.AddRange(["-tag:v", "hvc1", "-bsf:v", "filter_units=remove_types=62-63"]); // tira só o anexo Dolby Vision; fica o HDR10 do disco
        }
        else
        {
            var c = Codificador(x.Video).GetAwaiter().GetResult();
            var filtros = new List<string>();
            var altura = x.Qualidade.Altura;
            // Sem HEVC no navegador só resta H.264, que é SDR. 1080p deixa a conversão de cor acompanhar o filme.
            if (x.Video == "avc" && (altura == 0 ? x.Sessao.Altura : altura) > 1080) altura = 1080;
            // Sem codificador na placa de vídeo, o processador não acompanha 4K.
            if (c.StartsWith("lib") && (altura == 0 ? x.Sessao.Altura : altura) > 1080) altura = 1080;
            if (altura > 0) filtros.Add($"scale=-2:{altura}:flags=lanczos");
            if (x.Video == "avc" && x.Sessao.Hdr) filtros.Add("zscale=t=linear:npl=203,format=gbrpf32le,zscale=p=bt709,tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv");
            filtros.Add(x.Video == "avc" ? "format=nv12" : "format=p010le");
            var k = (int)(x.Qualidade.Taxa * 1000);
            args.AddRange(["-vf", string.Join(",", filtros), "-c:v", c, "-b:v", k + "k", "-maxrate", (int)(k * 1.25) + "k", "-bufsize", k * 2 + "k", "-g", "48"]);
            args.AddRange(c.EndsWith("_amf") ? ["-usage", "transcoding", "-quality", "quality", "-rc", "vbr_peak"] : c.StartsWith("lib") ? ["-preset", "ultrafast"] : c.EndsWith("_nvenc") ? ["-preset", "p5", "-rc", "vbr"] : ["-preset", "slower"]);
            if (c == "libx265") args.AddRange(["-x265-params", "log-level=error"]);
            if (x.Video == "hevc") args.AddRange(["-tag:v", "hvc1"]);
        }
        // Arquivos m2ts não começam do zero; o Playnator conta a partir do começo.
        string[] ajuste = x.Sessao.Comeco == 0 ? [] : ["-output_ts_offset", N(-x.Sessao.Comeco)];
        // negative_cts_offsets: sem isso a imagem fica alguns quadros atrás do som nos navegadores que ignoram a lista de edição.
        if (x.SomDoNavegador is { } som)
            args.AddRange(["-ac", "2", "-c:a", som == "opus" ? "libopus" : som, .. som switch { "opus" => new[] { "-b:a", "510k", "-ar", "48000" }, "aac" => ["-b:a", "320k"], _ => [] },
                "-movflags", "frag_keyframe+delay_moov+default_base_moof+frag_discont+negative_cts_offsets", .. ajuste, "-avoid_negative_ts", "disabled", "-f", "mp4", "pipe:1"]);
        else
            // Com banda de sobra o som continua sem perda; apertado, vai um Dolby Digital Plus alto.
            args.AddRange([.. x.Qualidade.Taxa >= 30 ? new[] { "-c:a", "flac" } : ["-c:a", "eac3", "-ac", "6", "-b:a", "640k"], .. ajuste, "-avoid_negative_ts", "disabled", "-f", "matroska", "-live", "1", "pipe:1"]);
        var p = Processos.Abrir("ffmpeg.exe", args);
        p.ErrorDataReceived += (_, e) => { if (e.Data is not null) Log.Escrever("envio: " + e.Data); };
        p.BeginErrorReadLine();
        return (p.StandardOutput.BaseStream, new Fim(p));
    }
}

/// <summary>Um programa auxiliar que imprime um endereço ao ficar pronto.</summary>
static class Tunel
{
    public static async Task<(Process P, string Achado)?> Abrir(string exe, string[] args, Regex procura, int segundos, Action<string>? cada = null)
    {
        var p = Processos.Abrir(exe, args);
        var t = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Linha(string? l) { if (l is not null) cada?.Invoke(l); if (l is not null && (l.Contains(" ERR ") || l.Contains("error", StringComparison.OrdinalIgnoreCase))) Log.Escrever(exe + ": " + l); if (l is not null && procura.Match(l) is { Success: true } m) t.TrySetResult(m.Value); }
        p.OutputDataReceived += (_, e) => Linha(e.Data);
        p.ErrorDataReceived += (_, e) => Linha(e.Data);
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => t.TrySetResult(null);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await Task.WhenAny(t.Task, Task.Delay(TimeSpan.FromSeconds(segundos)));
        if (t.Task.IsCompleted && t.Task.Result is { } a) return (p, a);
        Processos.Matar(p);
        return null;
    }
}

/// <summary>Lado de quem convida.</summary>
public sealed partial class JuntoAnfitriao : IDisposable
{
    [GeneratedRegex("(endpoint|node)[a-z0-9]{40,}")] private static partial Regex Bilhete();
    [GeneratedRegex(@"https://(?!api\.)[a-z0-9-]+\.trycloudflare\.com")] private static partial Regex Publico();

    public ServidorJunto Servidor { get; } = new() { Portaria = new() };
    public Portaria Portaria => Servidor.Portaria!;
    readonly List<Process> _processos = [];
    readonly List<Rtc> _navegadores = [];
    readonly HttpClient _local = new() { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1 << 20 };
    readonly ConcurrentDictionary<string, DateTime> _pessoas = new();
    readonly ConcurrentBag<(Roteador R, int Porta)> _portas = [];
    bool _fim;

    /// <summary>Abre no navegador e também no Playnator. Null se o endereço público não saiu.</summary>
    public string? Link { get; private set; }
    public string? LinkDoApp { get; private set; }
    public IEnumerable<string> Pessoas => _pessoas.Keys.Order();
    public event Action? Mudou;
    /// <summary>Alguém parou de responder sem se despedir.</summary>
    public event Action<string>? Sumiu;
    System.Threading.Timer? _ronda;

    /// <summary>Quem assiste pergunta o andamento a cada dois segundos. Silêncio longo é queda; se voltar, reaparece na lista.</summary>
    void Rondar()
    {
        foreach (var (quem, visto) in Servidor.Vistos)
        {
            var calado = (DateTime.UtcNow - visto).TotalSeconds;
            if (calado > 25 && Servidor.Vistos.TryRemove(quem, out _) && _pessoas.TryRemove(quem, out _)) { _caidos[quem] = visto; Sumiu?.Invoke(quem); Mudou?.Invoke(); }
            else if (calado < 8 && _caidos.TryRemove(quem, out _) && _pessoas.TryAdd(quem, DateTime.Now)) Mudou?.Invoke();
        }
    }
    readonly ConcurrentDictionary<string, DateTime> _caidos = new();
    public void Saiu(string quem) { Servidor.Vistos.TryRemove(quem, out _); _caidos.TryRemove(quem, out _); if (_pessoas.TryRemove(quem, out _)) Mudou?.Invoke(); }

    static async Task<byte[]?> Peca(string nome)
    {
        using var r = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(nome);
        if (r is null) return null;
        using var m = new MemoryStream();
        await r.CopyToAsync(m);
        return m.ToArray();
    }

    public async Task Iniciar()
    {
        Servidor.Pagina = await Peca("junto.html") ?? [];
        foreach (var n in new[] { "ponte.js", "ponte.wasm" }) if (await Peca(n) is { } b) Servidor.Pecas[n] = b;
        Servidor.Preparar = Conversor.Abrir;
        var roteador = Roteador.Procurar(_local);
        _ = roteador.ContinueWith(t => Log.Escrever(t.Result is null ? "roteador: sem UPnP" : "roteador: aceita abrir porta"), TaskContinuationOptions.OnlyOnRanToCompletion);
        Servidor.Sinalizar = async oferta =>
        {
            lock (_navegadores) if (_navegadores.Count >= ServidorJunto.MaximoDeEnvios) throw new InvalidOperationException("Navegadores demais.");
            var rtc = new Rtc(_local, $"http://127.0.0.1:{Servidor.Porta}/{Servidor.Senha}/");
            lock (_navegadores) _navegadores.Add(rtc);
            var porta = 0;
            rtc.Mudou += ligado => { if (!ligado) { if (porta > 0) _ = roteador.Result!.Fechar(porta); lock (_navegadores) _navegadores.Remove(rtc); rtc.Dispose(); } Mudou?.Invoke(); };
            var resposta = await rtc.Responder(oferta);
            if (await roteador is { } r && Roteador.Porta(resposta, r.EnderecoLocal) is { } p && await r.Abrir(p) is { } fora)
            {
                _portas.Add((r, porta = p));
                resposta = Roteador.Acrescentar(resposta, fora, p);
            }
            Log.Escrever("navegador: caminhos " + string.Join(", ", resposta.Split('\n').Where(l => l.StartsWith("a=candidate")).Select(l => l.Split(' ')[7])));
            return resposta;
        };
        Servidor.Recebeu += p => { if (p.Acao != "saiu" && _pessoas.TryAdd(p.Quem, DateTime.Now)) Mudou?.Invoke(); };
        _ronda = new(_ => Rondar(), null, 5000, 5000);
        _ = Task.Run(Conversor.Preaquecer);
        var direto = Tunel.Abrir("dumbpipe.exe", ["listen-tcp", "--host", $"127.0.0.1:{Servidor.Porta}"], Bilhete(), 25);
        var publico = AbrirPublico();
        if (await direto is { } d) { Guardar(d.P); LinkDoApp = Servidor.ConviteDoApp = Convite.Criar(d.Achado, Servidor.Senha); }
        // Com o link do app na mão, não prende a pessoa: às vezes a Cloudflare leva minutos para publicar o endereço.
        if (LinkDoApp is not null) await Task.WhenAny(publico, Task.Delay(40_000));
        if (LinkDoApp is null || publico.IsCompleted) Link = await publico;
        else { Atrasado = true; _ = Esperar(publico); }
        Pronto = true;
        if (LinkDoApp is null && Link is null && !_fim) throw new AvisoException("Não consegui abrir a sessão. Confira a internet e tente de novo.");
        Mudou?.Invoke();
    }

    async Task Esperar(Task<string?> publico)
    {
        try { Link = await publico; }
        finally { Atrasado = false; }
        if (!_fim) Mudou?.Invoke();
    }

    /// <summary>
    /// Endereço para o navegador. O serviço é grátis e às vezes falha, por isso tenta de novo. A conferência pergunta
    /// a quem manda no domínio, porque os outros DNS guardam por minutos a resposta de que ele não existe.
    /// </summary>
    async Task<string?> AbrirPublico()
    {
        var servidores = ServidoresDeNome();
        for (var vez = 1; vez <= 3 && !_fim; vez++)
        {
            var ligado = false;
            if (await Tunel.Abrir("cloudflared.exe", ["tunnel", "--no-autoupdate", "--url", $"http://127.0.0.1:{Servidor.Porta}"], Publico(), 25,
                l => { if (l.Contains("Registered tunnel connection")) ligado = true; }) is not { } c)
            {
                Log.Escrever($"endereço público: tentativa {vez} sem resposta");
                await Task.Delay(2000 * vez);
                continue;
            }
            Guardar(c.P);
            var link = $"{c.Achado}/{Servidor.Senha}/";
            var nome = new Uri(c.Achado).Host;
            var respondeu = false;
            for (var desde = Stopwatch.StartNew(); desde.Elapsed.TotalSeconds < (ligado ? 600 : 45) && !_fim && !c.P.HasExited;)
            {
                await Task.Delay(1000);
                foreach (var ns in await servidores)
                {
                    if (await Dns.Existe(nome, ns) is not { } existe) continue;
                    respondeu = true;
                    if (!existe || !ligado) break;
                    Log.Escrever($"endereço público: pronto em {desde.Elapsed.TotalSeconds:0} s");
                    return link;
                }
                // Rede que não deixa conferir: com o túnel ligado há algum tempo, o endereço já costuma valer.
                if (!respondeu && ligado && desde.Elapsed.TotalSeconds > 15) { Log.Escrever("endereço público: não deu para conferir"); return link; }
            }
            Log.Escrever($"endereço público: tentativa {vez} não apareceu na internet, túnel {(ligado ? "ligado" : "desligado")}");
            Processos.Matar(c.P);
        }
        return null;
    }

    static async Task<System.Net.IPEndPoint[]> ServidoresDeNome()
    {
        var achados = new List<System.Net.IPEndPoint>();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            using var r = new HttpRequestMessage(HttpMethod.Get, "https://cloudflare-dns.com/dns-query?name=trycloudflare.com&type=NS");
            r.Headers.Add("Accept", "application/dns-json");
            using var x = await http.SendAsync(r);
            using var d = JsonDocument.Parse(await x.Content.ReadAsStringAsync());
            foreach (var a in d.RootElement.GetProperty("Answer").EnumerateArray())
                if (a.GetProperty("data").GetString()?.TrimEnd('.') is { } ns)
                    achados.AddRange((await System.Net.Dns.GetHostAddressesAsync(ns, System.Net.Sockets.AddressFamily.InterNetwork)).Take(1).Select(ip => new System.Net.IPEndPoint(ip, 53)));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or System.Net.Sockets.SocketException) { Log.Escrever("endereço público: " + e.Message); }
        return [.. achados.Take(2)];
    }

    /// <summary>Terminou de tentar os dois caminhos.</summary>
    public bool Pronto { get; private set; }
    /// <summary>O túnel está ligado, mas o endereço para navegador ainda não existe na internet.</summary>
    public bool Atrasado { get; private set; }

    void Guardar(Process p) { if (_fim) Processos.Matar(p); else _processos.Add(p); }

    public void Dispose()
    {
        _fim = true;
        _ronda?.Dispose();
        // Dá tempo de o aviso de encerramento chegar antes de derrubar os túneis.
        if (!_pessoas.IsEmpty) { Servidor.Despedir(); Thread.Sleep(350); }
        // Fecha no roteador o que esta sessão abriu; se o app cair antes, a porta expira sozinha.
        if (!_portas.IsEmpty) Task.WhenAll(_portas.Select(x => Task.Run(() => x.R.Fechar(x.Porta)))).Wait(1500);
        lock (_navegadores) foreach (var r in _navegadores) r.Dispose();
        foreach (var p in _processos) Processos.Matar(p);
        Servidor.Dispose();
        _local.Dispose();
    }
}

public sealed record Medida(double Velocidade, double Ida, string Dia)
{
    /// <summary>A internet muda de um dia para o outro, dos dois lados.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Velha => Dia != DateTime.Now.ToString("dd/MM/yyyy");
}

/// <summary>Lado de quem assiste pelo Playnator.</summary>
public sealed class JuntoConvidado : IDisposable
{
    readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(8) }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 1 << 20 };
    // O teste de conexão e a legenda demoram mais que uma pergunta simples.
    readonly HttpClient _longo = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 20 << 20 };
    Process? _tunel;
    (string Bilhete, string Senha) _convite;
    public ClienteJunto Cliente { get; private set; } = null!;
    public Sessao? Sessao { get; set; }
    public Medida? Medida { get; private set; }
    public string Nome { get; set; } = "Convidado";
    /// <summary>Null segue a sugestão da medição.</summary>
    public double? TaxaEscolhida { get; set; }
    public CancellationTokenSource Parar { get; } = new();
    /// <summary>Os dois computadores se ligaram sem servidor no meio? Null enquanto o túnel não disse.</summary>
    public bool? Direto { get; private set; }

    // Quem já foi aprovado e volta pelo mesmo link não precisa pedir de novo.
    static readonly ConcurrentDictionary<string, string> Passes = new();

    static readonly string Caminho = Pastas.Arquivo("conexoes.json");
    static Dictionary<string, Medida> Salvas() => Guarda.Ler<Dictionary<string, Medida>>(Caminho) ?? [];

    public Qualidades Qualidade => Sessao is not { } s ? Qualidades.Original : s.Vivo is { } v ? TaxaEscolhida is > 0 and var x ? Conexao.ComTaxa(Math.Min(x, v.Teto), v.Altura) : Sugerida : TaxaEscolhida is { } t ? t <= 0 ? Qualidades.Original : Conexao.ComTaxa(t, s.Altura) : Sugerida;
    public Qualidades Sugerida => Sessao is not { } s ? Qualidades.Original : s.Vivo is { } v ? v.Escolher(Medida?.Velocidade ?? 0) : Conexao.Escolher(Medida?.Velocidade ?? 0, s.Media, s.Altura);

    /// <param name="esperando">Chamado quando falta só quem convidou deixar entrar.</param>
    public async Task Ligar(string link, Action? esperando = null)
    {
        link = link.Trim();
        // O mesmo link do navegador serve aqui: ele devolve o convite do aplicativo.
        if (Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host.EndsWith(".trycloudflare.com"))
        {
            try { link = await _http.GetStringAsync(new Uri(u, u.AbsolutePath.TrimEnd('/') + "/convite"), Parar.Token); }
            catch (HttpRequestException) { throw new AvisoException("Esse convite não vale mais. Peça outro link."); }
        }
        if (Convite.Ler(link) is not { } c) throw new AvisoException("Esse link não é um convite do Playnator.");
        _convite = c;
        AbrirTunel();
        await PedirLicenca(esperando);
        for (var i = 0; ; i++)
        {
            await Task.Delay(500, Parar.Token);
            try { using var um = CancellationTokenSource.CreateLinkedTokenSource(Parar.Token); um.CancelAfter(8000); Sessao = await Cliente.Sessao(um.Token); break; }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException && !Parar.IsCancellationRequested)
            {
                if (i >= 6) throw new AvisoException("Não consegui ligar os dois computadores. Confira se quem convidou ainda está com a sessão aberta.");
            }
        }
        while (Sessao is null) { await Task.Delay(1500, Parar.Token); Sessao = await Cliente.Sessao(Parar.Token); }
        if (Sessao.Protocolo is not (Core.Sessao.Atual or Core.Sessao.AoVivo)) throw new AvisoException("As versões do Playnator são diferentes. Atualizem os dois.");
        Medida = Salvas().GetValueOrDefault(Sessao.Anfitriao);
    }

    /// <summary>Bate na porta e espera quem convidou deixar entrar.</summary>
    async Task PedirLicenca(Action? esperando)
    {
        var (falhas, respondeu, desde) = (0, false, DateTime.UtcNow);
        while (true)
        {
            await Task.Delay(respondeu ? 1000 : 500, Parar.Token);
            Vaga? v;
            try { using var um = CancellationTokenSource.CreateLinkedTokenSource(Parar.Token); um.CancelAfter(8000); v = await Cliente.Bater(um.Token); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException && !Parar.IsCancellationRequested)
            {
                if (++falhas > 6) throw new AvisoException("Não consegui ligar os dois computadores. Confira se quem convidou ainda está com a sessão aberta.");
                continue;
            }
            // Null é a versão 1.0, que deixa todos entrarem.
            if (v is null) return;
            if (v.Ok) { if (v.Nome != "") Nome = Cliente.Quem = v.Nome; return; }
            if (!v.Espera) throw new AvisoException(v.Motivo == "" ? "Quem convidou não deixou entrar." : v.Motivo);
            if (!respondeu) { respondeu = true; esperando?.Invoke(); }
            falhas = 0;
            if ((DateTime.UtcNow - desde).TotalMinutes > 10) throw new AvisoException("Quem convidou não respondeu. Avise e tente de novo.");
        }
    }

    void AbrirTunel()
    {
        if (_tunel is not null) Processos.Matar(_tunel);
        int porta;
        using (var t = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0)) { t.Start(); porta = ((System.Net.IPEndPoint)t.LocalEndpoint).Port; }
        _tunel = Processos.Abrir("dumbpipe.exe", ["connect-tcp", "--addr", $"127.0.0.1:{porta}", _convite.Bilhete], registro: "error,iroh::_events::path::selected=debug");
        // Sem caminho direto, os dados passam por um servidor público, que tem limite de velocidade e avisa ao aplicá-lo.
        var avisos = 0;
        void Linha(string? l)
        {
            if (l is null) return;
            if (Motivo.Direto(l) is { } direto) { if (Direto != direto) Log.Escrever("túnel: " + (direto ? "ligação direta" : "passando por um servidor")); Direto = direto; return; }
            if ((l.Contains("limit", StringComparison.OrdinalIgnoreCase) || l.Contains("relay", StringComparison.OrdinalIgnoreCase)) && Interlocked.Increment(ref avisos) <= 5) Log.Escrever("túnel: " + Log.Curto(l));
        }
        _tunel.OutputDataReceived += (_, e) => Linha(e.Data);
        _tunel.ErrorDataReceived += (_, e) => Linha(e.Data);
        _tunel.BeginOutputReadLine();
        _tunel.BeginErrorReadLine();
        Cliente = new(_http, $"http://127.0.0.1:{porta}", _convite.Senha, _longo) { Quem = Nome, Passe = Passes.GetOrAdd(_convite.Senha, _ => Portaria.NovoPasse()) };
    }

    /// <summary>Sobe a cada túnel novo. Os endereços antigos deixam de valer.</summary>
    public int Geracao { get; private set; }

    /// <summary>
    /// Procura o outro lado de novo. Numa queda curta o mesmo túnel volta sozinho e o que já está guardado continua valendo;
    /// se ele morreu ou não responde há tempo demais, abre outro com o mesmo convite.
    /// </summary>
    public async Task<bool> Religar(bool outro)
    {
        outro |= _tunel is null || _tunel.HasExited;
        if (outro) AbrirTunel();
        for (var i = 0; i < (outro ? 5 : 1) && !Parar.IsCancellationRequested; i++)
        {
            await Task.Delay(700);
            try { using var um = CancellationTokenSource.CreateLinkedTokenSource(Parar.Token); um.CancelAfter(5000); await Cliente.Sessao(um.Token); if (outro) Geracao++; return true; }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { }
        }
        return false;
    }

    /// <summary>Usado pelo autoteste: derruba a ligação como uma queda de internet.</summary>
    internal void Derrubar() { if (_tunel is not null) Processos.Matar(_tunel); }

    public async Task Medir(Action<double>? parcial)
    {
        var ida = await Cliente.Ida(Parar.Token);
        var v = await Cliente.Medir(parcial, Parar.Token);
        Medida = new(v, ida, DateTime.Now.ToString("dd/MM/yyyy"));
        var todas = Salvas();
        todas[Sessao!.Anfitriao] = Medida;
        Guarda.Salvar(Caminho, todas);
        Log.Escrever($"conexão medida: {v:0.#} Mbps, ida {ida * 1000:0} ms, filme {Sessao.Media:0.#} Mbps, qualidade {Sugerida.Nome}");
    }

    public void Dispose() { Parar.Cancel(); if (_tunel is not null) Processos.Matar(_tunel); }
}
