using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Playnator.Core;

namespace Playnator;

/// <summary>Processos auxiliares. Todos morrem junto com o app, mesmo se ele travar.</summary>
static class Processos
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint a, string? n);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint j, int c, ref Limites i, int t);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint j, nint p);
    [StructLayout(LayoutKind.Sequential)]
    struct Limites
    {
        public long A, B; public int Flags; public nuint C, D; public int E; public nuint F; public int G, H;
        public ulong I1, I2, I3, I4, I5, I6; public nuint J, K, L, M;
    }
    static readonly nint Grupo = Criar();
    static nint Criar()
    {
        var j = CreateJobObjectW(0, null);
        var l = new Limites { Flags = 0x2000 }; // encerra os filhos quando o grupo fecha
        SetInformationJobObject(j, 9, ref l, Marshal.SizeOf<Limites>());
        return j;
    }

    public static string Pasta => Path.Combine(AppContext.BaseDirectory, "ferramentas");

    public static Process Abrir(string exe, IEnumerable<string> args, bool lerSaida = true, bool urgente = false, string? registro = null)
    {
        var i = new ProcessStartInfo(Path.Combine(Pasta, exe))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = lerSaida, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(Path.Combine(Pasta, exe))!,
        };
        foreach (var a in args) i.ArgumentList.Add(a);
        // O que os programas em Rust contam sobre o próprio trabalho.
        if (registro is not null) (i.Environment["RUST_LOG"], i.Environment["NO_COLOR"]) = (registro, "1");
        var p = Process.Start(i)!;
        AssignProcessToJobObject(Grupo, p.Handle);
        // O filme sempre tem prioridade.
        if (!urgente) try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { }
        return p;
    }

    public static void Matar(Process p)
    {
        try { if (!p.HasExited) p.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Roda o ffmpeg e entrega a saída como fluxo. Quem chama lê até o fim.</summary>
    public static async IAsyncEnumerable<ReadOnlyMemory<byte>> Ffmpeg(IEnumerable<string> args, int bloco, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        using var p = Abrir("ffmpeg.exe", ["-nostdin", "-v", "error", .. args]);
        using var parar = ct.Register(() => Matar(p));
        var erros = p.StandardError.ReadToEndAsync(CancellationToken.None);
        var b = new byte[bloco];
        int n;
        while ((n = await p.StandardOutput.BaseStream.ReadAtLeastAsync(b, bloco, false, ct)) > 0) yield return b.AsMemory(0, n);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) Log.Escrever("ffmpeg: " + Log.Curto(await erros));
    }
}

/// <summary>Conta da OpenSubtitles, criptografada pelo Windows para este usuário.</summary>
static class Cofre
{
    static readonly string Caminho = Pastas.Arquivo("opensubtitles.dat");

    public static Conta? Ler()
    {
        try { return JsonSerializer.Deserialize<Conta>(ProtectedData.Unprotect(File.ReadAllBytes(Caminho), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is IOException or CryptographicException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Outras chaves, uma por arquivo.</summary>
    public static string? LerTexto(string nome)
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Pastas.Arquivo(nome + ".dat")), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { return null; }
    }

    public static void SalvarTexto(string nome, string texto)
    {
        if (texto == "") { File.Delete(Pastas.Arquivo(nome + ".dat")); return; }
        File.WriteAllBytes(Pastas.Arquivo(nome + ".dat"), ProtectedData.Protect(Encoding.UTF8.GetBytes(texto), null, DataProtectionScope.CurrentUser));
    }

    public static void Salvar(Conta c) =>
        File.WriteAllBytes(Caminho, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(c), null, DataProtectionScope.CurrentUser));
}

sealed record Modelo(string Nome, string Arquivo, string Endereco, long Tamanho, string Sha256)
{
    public static readonly Modelo Traducao = new("tradução", "Index-Translate-9B.Q4_K_M.gguf",
        "https://huggingface.co/IndexTeam/Index-Translate-9B-GGUF/resolve/main/Index-Translate-9B.Q4_K_M.gguf",
        5780090304, "9cc6758b0007f4cbf42ea3400768cbff91ae74ef8d640e467158348426d33713");

    public string Caminho => Path.Combine(Directory.CreateDirectory(Pastas.Arquivo("modelos")).FullName, Arquivo);
    public bool Pronto => File.Exists(Caminho);
    static readonly SemaphoreSlim Um = new(1);

    /// <summary>Baixa uma vez só, continua de onde parou e confere o arquivo no fim.</summary>
    public async Task Baixar(HttpClient http, IProgress<double>? progresso, CancellationToken ct)
    {
        await Um.WaitAsync(ct);
        try
        {
            if (Pronto) return;
            var parcial = Caminho + ".parcial";
            var disco = new DriveInfo(Path.GetPathRoot(Caminho)!);
            var ja = File.Exists(parcial) ? new FileInfo(parcial).Length : 0;
            if (ja > Tamanho) { File.Delete(parcial); ja = 0; }
            if (disco.AvailableFreeSpace < Tamanho - ja + 500_000_000)
                throw new AvisoException($"Falta espaço no disco para a IA de {Nome}. Ela ocupa {Tamanho / 1e9:0.0} GB.");
            for (var tentativa = 0; ja < Tamanho; tentativa++)
            {
                try
                {
                    using var p = new HttpRequestMessage(HttpMethod.Get, Endereco);
                    if (ja > 0) p.Headers.Range = new RangeHeaderValue(ja, null);
                    using var r = await http.SendAsync(p, HttpCompletionOption.ResponseHeadersRead, ct);
                    r.EnsureSuccessStatusCode();
                    if (ja > 0 && r.StatusCode != System.Net.HttpStatusCode.PartialContent) ja = 0;
                    await using var de = await r.Content.ReadAsStreamAsync(ct);
                    await using var para = new FileStream(parcial, ja > 0 ? FileMode.Append : FileMode.Create);
                    var b = new byte[1 << 20];
                    int n;
                    while (ja <= Tamanho && (n = await de.ReadAsync(b, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60), ct)) > 0)
                    {
                        await para.WriteAsync(b.AsMemory(0, n), ct);
                        ja += n;
                        progresso?.Report((double)ja / Tamanho);
                        tentativa = 0;
                    }
                }
                catch (Exception e) when (e is HttpRequestException or IOException or TimeoutException)
                {
                    Log.Escrever("download: " + e.Message);
                    if (tentativa >= 5) throw new AvisoException($"O download da IA de {Nome} parou. Ele continua de onde estava na próxima vez.");
                    await Task.Delay(TimeSpan.FromSeconds(3 * (tentativa + 1)), ct);
                    ja = File.Exists(parcial) ? new FileInfo(parcial).Length : 0;
                }
            }
            string soma;
            await using (var f = File.OpenRead(parcial)) soma = Convert.ToHexStringLower(await SHA256.HashDataAsync(f, ct));
            if (soma != Sha256) { File.Delete(parcial); throw new AvisoException($"O arquivo da IA de {Nome} chegou com defeito. Tente de novo."); }
            File.Move(parcial, Caminho, true);
        }
        finally { Um.Release(); }
    }
}

/// <summary>llama.cpp local. Encerrar o processo devolve a memória da placa.</summary>
sealed class ServidorDeTraducao : IDisposable
{
    readonly Process _p;
    readonly StringBuilder _log = new();
    public string Endereco { get; }
    public HttpClient Http { get; } = new() { Timeout = TimeSpan.FromMinutes(10) };

    public ServidorDeTraducao(string modelo)
    {
        using (var t = new TcpListener(System.Net.IPAddress.Loopback, 0))
        {
            t.Start();
            Endereco = $"http://127.0.0.1:{((System.Net.IPEndPoint)t.LocalEndpoint).Port}";
        }
        var chave = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        Http.DefaultRequestHeaders.Authorization = new("Bearer", chave);
        _p = Processos.Abrir(Path.Combine("llama", "llama-server.exe"),
            ["-m", modelo, "--host", "127.0.0.1", "--port", new Uri(Endereco).Port.ToString(), "--api-key", chave, "-c", "8192", "-np", "1", "-ngl", "99", "--jinja", "--no-webui"]);
        void Juntar(string? l) { if (l is not null) lock (_log) if (_log.Length < 60000) _log.AppendLine(l); }
        _p.ErrorDataReceived += (_, e) => Juntar(e.Data);
        _p.OutputDataReceived += (_, e) => Juntar(e.Data);
        _p.BeginErrorReadLine();
        _p.BeginOutputReadLine();
    }

    public async Task Esperar(CancellationToken ct)
    {
        for (var i = 0; i < 600; i++)
        {
            if (_p.HasExited) break;
            try { if ((await Http.GetAsync(Endereco + "/health", ct)).IsSuccessStatusCode) return; } catch (HttpRequestException) { }
            await Task.Delay(500, ct);
        }
        lock (_log) Log.Escrever("llama: " + _log);
        throw new AvisoException("A IA de tradução não iniciou. Confira se o driver da placa de vídeo está atualizado.");
    }

    public void Dispose() { Processos.Matar(_p); _p.Dispose(); Http.Dispose(); }
}

static class Leitores
{
    /// <summary>Em som 5.1 ou 7.1 o diálogo fica no canal do centro, quase sem trilha.</summary>
    public static string Filtro(bool centro) => centro ? "pan=mono|c0=FC" : "aresample=ochl=mono";
}
