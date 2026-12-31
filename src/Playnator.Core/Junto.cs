using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Playnator.Core;

// ---------- Regras de qualidade ----------

public sealed record Qualidades(double Taxa, int Altura)
{
    public static readonly Qualidades Original = new(0, 0);
    public bool EhOriginal => Taxa <= 0;
    public string Nome => EhOriginal ? "Original, sem compressão" : $"{Taxa:0.#} Mbps" + (Altura > 0 ? $", {Altura}p" : "");
}

/// <summary>Decide quanto comprimir, sabendo a taxa do filme e a velocidade medida entre os dois computadores.</summary>
public static class Conexao
{
    /// <summary>Cenas de ação passam da média do filme; a folga evita que ele pare para carregar.</summary>
    public const double Folga = 1.2;

    public static double Media(long bytes, double segundos) => segundos > 0 ? bytes * 8 / segundos / 1e6 : 0;

    public static Qualidades Escolher(double velocidade, double mediaDoFilme, int alturaDoFilme)
    {
        if (velocidade <= 0 || mediaDoFilme <= 0 || velocidade >= mediaDoFilme * Folga) return Qualidades.Original;
        // Comprimido, a taxa é constante e a folga pode ser menor.
        return ComTaxa(Math.Max(1.5, Math.Min(velocidade * 0.75, mediaDoFilme * 0.95)), alturaDoFilme);
    }

    /// <summary>Com taxa baixa, menos pontos bem feitos ficam melhores que muitos borrados.</summary>
    public static Qualidades ComTaxa(double mbps, int alturaDoFilme)
    {
        var teto = mbps >= 16 ? 2160 : mbps >= 9 ? 1440 : mbps >= 4 ? 1080 : 720;
        var taxa = mbps >= 10 ? Math.Floor(mbps) : Math.Round(mbps, 1);
        return new(taxa, alturaDoFilme > teto ? teto : 0);
    }
}

// ---------- Mensagens ----------

public sealed record Trilha(int Indice, bool Audio, string Nome);

/// <summary>O que o ffmpeg deve preparar. Taxa 0 com vídeo "copy" não recomprime nada.</summary>
public sealed record Preparo(string Arquivo, Sessao Sessao, Qualidades Qualidade, double Inicio, int Audio, string Video, string? SomDoNavegador);

/// <summary>O que está passando no computador de quem convidou.</summary>
public sealed record Sessao(int Protocolo, string Anfitriao, string Nome, int Filme, string Titulo, long Tamanho, double Duracao, int Altura, int Audio, bool TemLegenda, int Legenda, string Codec = "", bool Hdr = false, List<Trilha>? Faixas = null, double Comeco = 0, Transmissao? Vivo = null)
{
    /// <summary>2 é a transmissão ao vivo. Filmes seguem em 1, para continuar valendo com versões anteriores.</summary>
    public const int Atual = 1, AoVivo = 2, PedeLicenca = 3;
    public double Media => Conexao.Media(Tamanho, Duracao);
}

/// <summary>Fim avisa que quem convidou encerrou de propósito; sem ele, a queda é da conexão e vale tentar de novo. Aperto diz o que está no limite no computador dele.</summary>
public sealed record Andamento(int Seq, int Filme, bool Pausado, double Tempo, int Legenda, string? Esperando, bool Fim = false, string? Aperto = null);

/// <summary>Pedido de quem assiste: pausar, tocar, pular ou avisar que está carregando.</summary>
public sealed record Pedido(string Quem, string Acao, double Tempo);

/// <summary>Nomes e títulos que vêm do outro computador.</summary>
public static class Nomes
{
    /// <summary>
    /// Corta o exagero e tira o que não se vê: quebras de linha e os sinais que invertem a escrita, usados para um nome
    /// parecer outro.
    /// </summary>
    public static string Limpo(string? t, int maximo)
    {
        var s = new StringBuilder();
        foreach (var c in t ?? "")
        {
            if (s.Length >= maximo) break;
            if (!char.IsControl(c) && char.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)) s.Append(c);
        }
        return s.ToString().Trim();
    }
}

/// <summary>Resposta a quem quer entrar. Espera é quando quem convidou ainda não respondeu; Nome é como a pessoa ficou conhecida na sessão.</summary>
public sealed record Vaga(bool Ok, string Motivo, bool Espera = false, string Nome = "");

/// <summary>O convite: endereço criptografado do computador e uma senha que só existe nesta sessão.</summary>
public static class Oferta
{
    /// <summary>
    /// O navegador esconde o endereço do aparelho atrás de um nome que só vale na rede dele. No 4G e no 5G com IPv6, o endereço
    /// por onde o pedido chegou é o do próprio aparelho: com ele, os dois lados se acham direto.
    /// </summary>
    public static string ComEndereco(string sdp, string? ip)
    {
        if (!IPAddress.TryParse(ip, out var a) || a.AddressFamily != AddressFamily.InterNetworkV6 || a.IsIPv4MappedToIPv6 || IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6UniqueLocal) return sdp;
        var linhas = sdp.Replace("\r\n", "\n").Split('\n').ToList();
        var novas = new List<string>();
        foreach (var l in linhas)
            if (l.StartsWith("a=candidate:") && l.Split(' ') is { Length: >= 8 } p && p[2].Equals("udp", StringComparison.OrdinalIgnoreCase) && p[4].EndsWith(".local") && p[7] == "host" && novas.Count < 4)
                novas.Add($"a=candidate:77{novas.Count} {p[1]} udp {p[3]} {a} {p[5]} typ host");
        if (novas.Count == 0) return sdp;
        linhas.InsertRange(linhas.FindLastIndex(l => l.StartsWith("a=candidate:")) + 1, novas);
        return string.Join("\r\n", linhas);
    }
}

public static class Convite
{
    const string Inicio = "playnator://";
    public static string Criar(string bilhete, string senha) => Inicio + bilhete + "/" + senha;

    public static (string Bilhete, string Senha)? Ler(string? texto)
    {
        var t = (texto ?? "").Trim();
        var i = t.IndexOf(Inicio, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        var p = t[(i + Inicio.Length)..].Split((char[]?)null, 2)[0].Trim('/').Split('/');
        return p.Length == 2 && p[0].Length is > 40 and < 600 && p[1].Length == 32 && p.All(x => x.All(char.IsAsciiLetterOrDigit)) ? (p[0], p[1]) : null;
    }
}

// ---------- Servidor de quem convida ----------

/// <summary>
/// Servidor HTTP mínimo, que só escuta neste computador. O túnel criptografado liga o outro lado a ele.
/// Só entrega o filme aberto, e só para quem tem a senha do convite.
/// </summary>
public sealed class ServidorJunto : IDisposable
{
    readonly TcpListener _porta = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource _parar = new();
    readonly Lock _trava = new();
    TaskCompletionSource _mudou = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Sessao? _sessao;
    string? _arquivo;
    byte[] _legenda = [];
    Andamento _andamento = new(0, 0, true, 0, 0, null);
    long _enviados;
    bool _fim;
    /// <summary>Cada envio ao vivo ou comprimido liga um codificador. Um link que vazou não pode derrubar o computador.</summary>
    public const int MaximoDeEnvios = 12;
    readonly SemaphoreSlim _envios = new(MaximoDeEnvios);

    /// <summary>Quantas pessoas cabem agora. Quem convida ajusta conforme o disco do filme ou a placa de vídeo.</summary>
    public int Lugares { get; set; } = MaximoDeEnvios;
    /// <summary>O que dizer a quem não coube.</summary>
    public string PorqueCheio { get; set; } = "";
    /// <summary>Bytes por segundo que os convidados, juntos, podem ler do disco. Zero é sem limite.</summary>
    public double LeituraMaxima { get; set; }
    readonly HashSet<string> _sentados = [];
    double _proximaLeitura;

    /// <summary>Quem já está dentro nunca é tirado, mesmo que o limite diminua. O lugar de quem sumiu fica livre em um minuto.</summary>
    public bool Sentar(string quem)
    {
        lock (_sentados)
        {
            _sentados.RemoveWhere(q => q != quem && (!Vistos.TryGetValue(q, out var v) || (DateTime.UtcNow - v).TotalSeconds > 60));
            if (_sentados.Contains(quem)) return true;
            if (_sentados.Count >= Math.Max(1, Lugares)) return false;
            return _sentados.Add(quem);
        }
    }

    /// <summary>Espaça as leituras do filme. Sem isso, quem tem internet rápida enche a memória dele de uma vez e trava o disco dos outros.</summary>
    async Task Dosar(int n)
    {
        if (LeituraMaxima <= 0) return;
        double espera;
        lock (_sentados)
        {
            var agora = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            _proximaLeitura = Math.Max(_proximaLeitura, agora - 0.5) + n / LeituraMaxima;
            espera = _proximaLeitura - agora;
        }
        if (espera > 0.01) await Task.Delay(TimeSpan.FromSeconds(Math.Min(espera, 5)), _parar.Token);
    }

    /// <summary>Com ela, ter o link não basta: quem convidou aprova cada pessoa.</summary>
    public Portaria? Portaria { get; init; }
    /// <summary>Alguém tentou entrar com um Playnator de antes da portaria, que não sabe pedir licença.</summary>
    public event Action? VersaoAntiga;
    /// <summary>O que está no limite neste computador para esta pessoa: "placa", "disco" ou null.</summary>
    public Func<string, string?> Aperto { get; set; } = _ => null;

    public string Senha { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    public int Porta { get; }
    public long Enviados => Interlocked.Read(ref _enviados);
    /// <summary>Tempo do filme no instante da pergunta.</summary>
    public Func<double> Tempo { get; set; } = () => 0;
    public event Action<Pedido>? Recebeu;
    /// <summary>Última vez que cada pessoa perguntou o andamento. Serve para notar quem caiu sem se despedir.</summary>
    public ConcurrentDictionary<string, DateTime> Vistos { get; } = new();
    /// <summary>Abre a versão comprimida a partir de um ponto. Descartar o fluxo encerra a conversão.</summary>
    public Func<Preparo, (Stream Fluxo, IDisposable Fim)>? Preparar { get; set; }
    /// <summary>Começa a captura da tela para uma pessoa.</summary>
    public Func<PedidoVivo, (Stream Fluxo, IDisposable Fim)>? Transmitir { get; set; }
    /// <summary>Página que o navegador abre.</summary>
    public byte[] Pagina { get; set; } = [];
    /// <summary>O caminho reserva da página: o mesmo túnel do app, para rodar dentro do navegador. Já vem compactado em gzip.</summary>
    public Dictionary<string, byte[]> Pecas { get; } = [];
    /// <summary>Recebe a oferta do navegador e devolve a resposta da conexão direta.</summary>
    public Func<string, Task<string>>? Sinalizar { get; set; }
    /// <summary>Convite para abrir no aplicativo.</summary>
    public string ConviteDoApp { get; set; } = "";

    public ServidorJunto()
    {
        _porta.Start();
        Porta = ((IPEndPoint)_porta.LocalEndpoint).Port;
        _ = Aceitar();
    }

    public void Trocar(Sessao? s, string? arquivo) { lock (_trava) (_sessao, _arquivo) = (s, arquivo); Avisar(_andamento.Pausado, _andamento.Esperando); }

    public void TrocarLegenda(byte[] srt)
    {
        lock (_trava)
        {
            _legenda = srt;
            if (_sessao is not null) _sessao = _sessao with { TemLegenda = srt.Length > 0, Legenda = _sessao.Legenda + 1 };
        }
        Avisar(_andamento.Pausado, _andamento.Esperando);
    }

    public void Avisar(bool pausado, string? esperando)
    {
        TaskCompletionSource velha;
        lock (_trava)
        {
            _andamento = new(_andamento.Seq + 1, _sessao?.Filme ?? 0, pausado, 0, _sessao?.Legenda ?? 0, esperando, _fim);
            velha = _mudou;
            _mudou = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        velha.TrySetResult();
    }

    /// <summary>Avisa a todos que a sessão acabou por escolha, e não por queda.</summary>
    public void Despedir() { _fim = true; Avisar(true, null); }

    async Task Aceitar()
    {
        try { while (!_parar.IsCancellationRequested) _ = Atender(await _porta.AcceptTcpClientAsync(_parar.Token)); }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    int _ligacoes;
    /// <summary>Muito acima do uso normal, que é de umas cinco por pessoa.</summary>
    const int MaximoDeLigacoes = 200;

    async Task Atender(TcpClient c)
    {
        using var _ = c;
        if (Interlocked.Increment(ref _ligacoes) > MaximoDeLigacoes) { Interlocked.Decrement(ref _ligacoes); return; }
        try { await Conversar(c); }
        finally { Interlocked.Decrement(ref _ligacoes); }
    }

    async Task Conversar(TcpClient c)
    {
        c.NoDelay = true;
        c.SendBufferSize = 1 << 20;
        try
        {
            await using var s = c.GetStream();
            // Quem liga e não fala nada não fica ocupando lugar.
            async Task<string?> Proximo() { using var t = CancellationTokenSource.CreateLinkedTokenSource(_parar.Token); t.CancelAfter(TimeSpan.FromSeconds(Silencio)); return await LerCabecalho(s, t.Token); }
            while (!_parar.IsCancellationRequested && await Proximo() is { } cab)
                if (!await Responder(s, cab)) return;
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException or FormatException or JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or OverflowException) { }
    }

    /// <summary>Segundos de silêncio antes de desligar uma conexão parada. Quem assiste pergunta a cada dois.</summary>
    public double Silencio { get; init; } = 90;

    static async Task<string?> LerCabecalho(NetworkStream s, CancellationToken ct)
    {
        var b = new byte[8192];
        var n = 0;
        while (n < b.Length)
        {
            if (await s.ReadAsync(b.AsMemory(n, 1), ct) == 0) return null;
            n++;
            if (n >= 4 && b[n - 1] == 10 && b[n - 2] == 13 && b[n - 3] == 10) return Encoding.ASCII.GetString(b, 0, n);
        }
        return null;
    }

    static string? Campo(string cab, string nome) =>
        cab.Split("\r\n").FirstOrDefault(l => l.StartsWith(nome + ":", StringComparison.OrdinalIgnoreCase))?[(nome.Length + 1)..].Trim();

    async Task<bool> Responder(NetworkStream s, string cab)
    {
        var linha = cab.Split("\r\n")[0].Split(' ');
        if (linha.Length < 2) return false;
        var (metodo, url) = (linha[0], linha[1]);
        var corpo = Array.Empty<byte>();
        if (int.TryParse(Campo(cab, "Content-Length"), out var n) && n is > 0 and < 65536) { corpo = new byte[n]; await s.ReadExactlyAsync(corpo); }

        var partes = url.Split('?')[0].Trim('/').Split('/');
        if (partes.Length < 1 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(partes[0]), Encoding.ASCII.GetBytes(Senha))) { await Texto(s, "404 Not Found", "", true); return false; }
        var q = (url.Contains('?') ? url[(url.IndexOf('?') + 1)..] : "").Split('&').Select(x => x.Split('=')).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1]);
        double N(string k) => q.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : 0;
        Sessao? sessao; string? arquivo;
        lock (_trava) (sessao, arquivo) = (_sessao, _arquivo);

        var rota = partes.Length < 2 ? "" : partes[1];
        // Pelo endereço público passam só a página, o pedido para entrar e o aperto de mão. O filme vai sempre pela conexão direta.
        if ((Campo(cab, "Cdn-Loop") ?? Campo(cab, "Cf-Ray")) is not null && rota is not ("" or "vaga" or "sinal" or "convite" or "ponte.js" or "ponte.wasm")) { await Texto(s, "403 Forbidden", "", true); return false; }
        var quem = Nomes.Limpo(Uri.UnescapeDataString(q.GetValueOrDefault("quem", "")), 60);
        if (Portaria is { } porta && rota is not ("" or "convite"))
        {
            var passe = q.GetValueOrDefault("passe");
            if (rota == "vaga")
            {
                var r = porta.Bater(passe, quem);
                if (!r.Ok) { await Json(s, r); return true; }
                quem = r.Nome;
            }
            // Daqui em diante vale o nome aprovado, e não o que vier escrito no pedido.
            else if (porta.Nome(passe) is { } nome) quem = nome;
            // Um número de protocolo que a versão 1.0 não conhece: ela mesma avisa que precisa atualizar.
            else if (rota == "sessao" && passe is null) { VersaoAntiga?.Invoke(); await Json(s, new Sessao(Sessao.PedeLicenca, "", "", 0, "", 0, 0, 0, 0, false, 0)); return true; }
            else { await Texto(s, "403 Forbidden", "", true); return false; }
        }
        if (quem != "" && rota is "andamento" or "sessao" or "vaga" && (Vistos.Count < 100 || Vistos.ContainsKey(quem))) Vistos[quem] = DateTime.UtcNow;
        if (quem != "" && rota is "filme" or "menor" or "web" or "vivo" && !Sentar(quem)) { await Texto(s, "503 Service Unavailable", "", true); return false; }
        switch (rota)
        {
            case "vaga":
                var cabe = Sentar(quem);
                await Json(s, new Vaga(cabe, cabe ? "" : PorqueCheio == "" ? "A sessão está cheia." : PorqueCheio, false, quem));
                return true;
            case "":
                await Cabecalho(s, "200 OK", Pagina.Length, "text/html; charset=utf-8", Protecoes);
                await s.WriteAsync(Pagina);
                return true;
            case "ponte.js" or "ponte.wasm" when Pecas.TryGetValue(rota, out var peca):
                await Cabecalho(s, "200 OK", peca.Length, rota == "ponte.js" ? "text/javascript" : "application/wasm", "Content-Encoding: gzip\r\nCache-Control: private, max-age=86400\r\nX-Content-Type-Options: nosniff\r\n");
                await s.WriteAsync(peca);
                return true;
            case "convite":
                await Texto(s, "200 OK", ConviteDoApp);
                return true;
            case "sinal" when metodo == "POST" && Sinalizar is not null:
                var oferta = JsonSerializer.Deserialize<JsonElement>(corpo).GetProperty("sdp").GetString() ?? "";
                string resposta;
                try { resposta = await Sinalizar(Oferta.ComEndereco(oferta, Campo(cab, "Cf-Connecting-Ip"))); }
                catch (InvalidOperationException) { await Texto(s, "400 Bad Request", "", true); return false; }
                await Json(s, new { sdp = resposta });
                return true;
            case "sessao":
                await Json(s, sessao);
                return true;
            case "andamento":
                Task espera; Andamento a;
                lock (_trava) (espera, a) = (_mudou.Task, _andamento);
                // Responde na hora se algo mudou; senão espera um pouco, para acertar o relógio de tempos em tempos.
                if (a.Seq == (int)N("desde")) { await Task.WhenAny(espera, Task.Delay(2000)); lock (_trava) a = _andamento; }
                await Json(s, a with { Tempo = Tempo(), Aperto = Aperto(quem) });
                return true;
            case "pedido" when metodo == "POST":
                if (JsonSerializer.Deserialize<Pedido>(corpo, JsonSerializerOptions.Web) is { Quem.Length: > 0 and < 60, Acao.Length: < 20 } p && double.IsFinite(p.Tempo) && (Portaria is null ? Nomes.Limpo(p.Quem, 60) : quem) is { Length: > 0 } limpo)
                {
                    if (p.Acao == "saiu") lock (_sentados) _sentados.Remove(limpo);
                    Recebeu?.Invoke(p with { Quem = limpo });
                }
                await Json(s, true);
                return true;
            case "legenda":
                byte[] l; lock (_trava) l = _legenda;
                await Cabecalho(s, "200 OK", l.Length, "text/plain; charset=utf-8");
                await s.WriteAsync(l);
                return true;
            case "teste":
                await Teste(s, Math.Clamp(N("s"), 1, 20));
                return false;
            case "filme" when arquivo is not null && sessao is not null && partes.Length > 2 && partes[2] == sessao.Filme.ToString():
                return await Filme(s, arquivo, metodo, Campo(cab, "Range"));
            case "vivo" when sessao?.Vivo is not null && Transmitir is not null && partes.Length > 2 && partes[2] == sessao.Filme.ToString():
                await Limitado(s, () => Mandar(s, Transmitir(PedidoVivo.Criar(N("mbps"), N("altura"), Uri.UnescapeDataString(q.GetValueOrDefault("codecs", "")), N("hdr") == 1, q.GetValueOrDefault("som")) with { Quem = quem }), "video/mp4"));
                return false;
            case "menor" or "web" when arquivo is not null && sessao is not null && Preparar is not null && partes.Length > 2 && partes[2] == sessao.Filme.ToString():
                var video = q.GetValueOrDefault("video") is "copy" or "avc" ? q["video"] : "hevc";
                var som = rota == "web" ? q.GetValueOrDefault("som") is "flac" or "opus" ? q["som"] : "aac" : null;
                await Limitado(s, () => Menor(s, new(arquivo, sessao, new(Math.Clamp(N("mbps"), video == "copy" ? 0 : 0.5, 400), (int)Math.Clamp(N("altura"), 0, 4320)), Math.Max(0, N("inicio")), (int)Math.Clamp(N("audio"), 0, 200), video, som)));
                return false;
        }
        await Texto(s, "404 Not Found", "");
        return true;
    }

    async Task Limitado(NetworkStream s, Func<Task> envio)
    {
        if (!_envios.Wait(0)) { await Texto(s, "503 Service Unavailable", "", true); return; }
        try { await envio(); }
        finally { _envios.Release(); }
    }

    /// <summary>
    /// A página só conversa com o próprio endereço e com os servidores do túnel, e não conta a ninguém de onde veio: o endereço
    /// dela é a senha da sessão.
    /// </summary>
    const string Protecoes = "Cache-Control: no-store\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Robots-Tag: noindex\r\n"
        + "Content-Security-Policy: default-src 'none'; script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'; style-src 'unsafe-inline'; img-src data:; font-src data:; media-src blob:; connect-src 'self' https://*.iroh.link wss://*.iroh.link; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n";

    static Task Cabecalho(NetworkStream s, string estado, long? tamanho, string tipo, string extra = "") =>
        s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {estado}\r\nContent-Type: {tipo}\r\n{(tamanho is null ? "Connection: close" : "Content-Length: " + tamanho)}\r\n{extra}\r\n")).AsTask();
    static async Task Texto(NetworkStream s, string estado, string t, bool fecha = false) { await Cabecalho(s, estado, t.Length, "text/plain", fecha ? "Connection: close\r\n" : ""); await s.WriteAsync(Encoding.ASCII.GetBytes(t)); }
    static async Task Json<T>(NetworkStream s, T v) { var b = JsonSerializer.SerializeToUtf8Bytes(v, JsonSerializerOptions.Web); await Cabecalho(s, "200 OK", b.Length, "application/json"); await s.WriteAsync(b); }

    /// <summary>Dados aleatórios, que ninguém no caminho consegue encolher.</summary>
    async Task Teste(NetworkStream s, double segundos)
    {
        var b = RandomNumberGenerator.GetBytes(1 << 18);
        await Cabecalho(s, "200 OK", null, "application/octet-stream");
        for (var r = Stopwatch.StartNew(); r.Elapsed.TotalSeconds < segundos;) await Enviar(s, b);
    }

    async Task Enviar(NetworkStream s, ReadOnlyMemory<byte> b) { await s.WriteAsync(b, _parar.Token); Interlocked.Add(ref _enviados, b.Length); }

    async Task<bool> Filme(NetworkStream s, string arquivo, string metodo, string? faixa)
    {
        await using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long ini = 0, fim = f.Length - 1;
        if (faixa is not null && faixa.StartsWith("bytes="))
        {
            var p = faixa[6..].Split(',')[0].Split('-');
            if (p[0] == "") ini = Math.Max(0, f.Length - long.Parse(p[1]));
            else { ini = long.Parse(p[0]); if (p[1] != "") fim = Math.Min(fim, long.Parse(p[1])); }
            if (ini > fim) { await Cabecalho(s, "416 Range Not Satisfiable", 0, "text/plain", $"Content-Range: bytes */{f.Length}\r\n"); return true; }
        }
        var total = fim - ini + 1;
        await Cabecalho(s, faixa is null ? "200 OK" : "206 Partial Content", total, "application/octet-stream",
            "Accept-Ranges: bytes\r\n" + (faixa is null ? "" : $"Content-Range: bytes {ini}-{fim}/{f.Length}\r\n"));
        if (metodo == "HEAD") return true;
        f.Position = ini;
        var b = new byte[1 << 19];
        while (total > 0)
        {
            await Dosar((int)Math.Min(b.Length, total));
            var n = await f.ReadAsync(b.AsMemory(0, (int)Math.Min(b.Length, total)), _parar.Token);
            if (n == 0) return false;
            await Enviar(s, b.AsMemory(0, n));
            total -= n;
        }
        return true;
    }

    Task Menor(NetworkStream s, Preparo p) => Mandar(s, Preparar!(p), p.SomDoNavegador is null ? "video/x-matroska" : "video/mp4");

    async Task Mandar(NetworkStream s, (Stream, IDisposable) origem, string tipo)
    {
        var (fluxo, fim) = origem;
        using (fim)
        {
            await Cabecalho(s, "200 OK", null, tipo);
            var b = new byte[1 << 17];
            int n;
            while ((n = await fluxo.ReadAsync(b, _parar.Token)) > 0) await Enviar(s, b.AsMemory(0, n));
        }
    }

    public void Dispose() { _parar.Cancel(); _porta.Stop(); }
}

// ---------- Cliente de quem assiste ----------

/// <param name="paciente">Para o que leva muitos segundos, como o teste de velocidade. Sem ele, vale o mesmo.</param>
public sealed class ClienteJunto(HttpClient http, string endereco, string senha, HttpClient? paciente = null)
{
    readonly HttpClient _longo = paciente ?? http;
    /// <summary>Número secreto desta pessoa. Depois de aprovado, é ele que abre a sessão, e vai em todo pedido.</summary>
    public string Passe { get; set; } = "";
    string Url(string x) => $"{endereco}/{senha}/{x}{(Passe == "" ? "" : (x.Contains('?') ? "&" : "?") + "passe=" + Passe)}";
    static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public async Task<Sessao?> Sessao(CancellationToken ct) => await http.GetFromJsonAsync<Sessao?>(Url("sessao"), JsonSerializerOptions.Web, ct) is not { } s ? null
        : s with { Nome = Nomes.Limpo(s.Nome, 40), Titulo = Nomes.Limpo(s.Titulo, 200), Faixas = s.Faixas?.Take(64).Select(f => f with { Nome = Nomes.Limpo(f.Nome, 80) }).ToList() };
    /// <summary>Nome de quem assiste. Vai nos pedidos do filme, para quem convida saber quantas pessoas são.</summary>
    public string Quem { get; set; } = "";
    string E(string antes) => Quem == "" ? "" : antes + "quem=" + Uri.EscapeDataString(Quem);

    /// <summary>Pede para entrar. Null é quem convidou com a versão 1.0, que não conhece a pergunta e deixa todos entrarem.</summary>
    public async Task<Vaga?> Bater(CancellationToken ct)
    {
        try { return await http.GetFromJsonAsync<Vaga>(Url("vaga" + E("?")), JsonSerializerOptions.Web, ct) is { } v ? v with { Motivo = Nomes.Limpo(v.Motivo, 160), Nome = Nomes.Limpo(v.Nome, 60) } : null; }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public Task<byte[]> Legenda(CancellationToken ct) => _longo.GetByteArrayAsync(Url("legenda"), ct);

    /// <summary>Andamento já corrigido pelo tempo que a resposta levou para chegar.</summary>
    public async Task<Andamento> Andamento(int desde, double ida, string quem, CancellationToken ct)
    {
        var a = (await http.GetFromJsonAsync<Andamento>(Url($"andamento?desde={desde}&quem={Uri.EscapeDataString(quem)}"), JsonSerializerOptions.Web, ct))!;
        return a.Pausado ? a : a with { Tempo = a.Tempo + ida };
    }

    public async Task Pedir(Pedido p, CancellationToken ct) 
    {
        // Com tamanho declarado: o servidor não lê corpo em pedaços.
        using var corpo = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(p, JsonSerializerOptions.Web));
        using var r = await http.PostAsync(Url("pedido"), corpo, ct);
        r.EnsureSuccessStatusCode();
    }

    /// <summary>Metade do tempo de ida e volta, em segundos. A primeira pergunta abre a conexão e não conta.</summary>
    public async Task<double> Ida(CancellationToken ct)
    {
        var menor = double.MaxValue;
        for (var i = 0; i < 5; i++)
        {
            var r = Stopwatch.StartNew();
            await http.GetByteArrayAsync(Url("sessao"), ct);
            if (i > 0) menor = Math.Min(menor, r.Elapsed.TotalSeconds);
        }
        return menor / 2;
    }

    /// <summary>Velocidade real entre os dois computadores, em Mbps. Ignora o começo, quando a conexão ainda acelera.</summary>
    public async Task<double> Medir(Action<double>? parcial, CancellationToken ct, double segundos = 9)
    {
        using var r = await _longo.GetAsync(Url("teste?s=" + N(segundos)), HttpCompletionOption.ResponseHeadersRead, ct);
        r.EnsureSuccessStatusCode();
        await using var s = await r.Content.ReadAsStreamAsync(ct);
        var b = new byte[1 << 18];
        var t = Stopwatch.StartNew();
        long bytes = 0, base_ = 0;
        double desde = 0, avisado = 0;
        int n;
        while ((n = await s.ReadAsync(b, ct)) > 0)
        {
            bytes += n;
            var agora = t.Elapsed.TotalSeconds;
            if (desde == 0 && agora > segundos * 0.5) (desde, base_) = (agora, bytes);
            if (agora - avisado > 0.4) { avisado = agora; parcial?.Invoke((bytes - base_) * 8 / Math.Max(0.1, agora - desde) / 1e6); }
        }
        return (bytes - base_) * 8 / Math.Max(0.1, t.Elapsed.TotalSeconds - desde) / 1e6;
    }

    /// <param name="vez">Muda a cada abertura, para quem assiste saber de qual delas são os números do motor.</param>
    public string Vivo(Sessao s, Qualidades q, string codecs, bool hdr, int vez) =>
        Url($"vivo/{s.Filme}?mbps={N(q.Taxa)}&altura={q.Altura}&codecs={codecs}&hdr={(hdr ? 1 : 0)}&som=flac&vez={vez}{E("&")}");

    public string Endereco(Sessao s, Qualidades q, double inicio, int audio = 0) => q.EhOriginal ? Url("filme/" + s.Filme + E("?"))
        : Url($"menor/{s.Filme}?mbps={N(q.Taxa)}&altura={q.Altura}&inicio={N(inicio)}&audio={audio}{E("&")}");
}
