using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Playnator.Core;

/// <summary>Encontra os filmes nas pastas escolhidas.</summary>
public static partial class Catalogo
{
    public static readonly string[] Extensoes = [".mkv", ".mp4", ".m2ts", ".ts", ".m4v", ".mov", ".avi", ".webm"];
    static readonly EnumerationOptions Opcoes = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };

    public static List<FileInfo> Procurar(string pasta, CancellationToken ct = default)
    {
        var r = new List<FileInfo>();
        var fila = new Stack<(DirectoryInfo Pasta, int Nivel)>([(new DirectoryInfo(pasta), 0)]);
        while (fila.TryPop(out var x))
        {
            ct.ThrowIfCancellationRequested();
            var (d, nivel) = x;
            // Disco copiado inteiro: vale só o maior arquivo, que é o filme.
            var discos = new DirectoryInfo(Path.Combine(d.FullName, "BDMV", "STREAM"));
            if (discos.Exists)
            {
                if (discos.EnumerateFiles("*.m2ts", Opcoes).MaxBy(f => f.Length) is { } maior) r.Add(maior);
                continue;
            }
            r.AddRange(d.EnumerateFiles("*", Opcoes).Where(EhFilme));
            // Um atalho de pasta que aponta para cima daria voltas sem fim.
            if (nivel < 12) foreach (var s in d.EnumerateDirectories("*", Opcoes)) fila.Push((s, nivel + 1));
        }
        return r;
    }

    [GeneratedRegex(@"(?i)(^|[ ._-])sample([ ._-]|$)")] private static partial Regex Amostra();

    /// <summary>Deixa de fora as amostras que vêm junto com o filme e os .ts que são código de programa, e não vídeo.</summary>
    public static bool EhFilme(FileInfo f)
    {
        var x = f.Extension.ToLowerInvariant();
        if (!Extensoes.Contains(x)) return false;
        if (x == ".ts" && f.Length < 20_000_000) return false;
        return f.Length > 400_000_000 || !Amostra().IsMatch(Path.GetFileNameWithoutExtension(f.Name));
    }

    [GeneratedRegex(@"(?i)[ ._-]*\bS(\d{1,2})[ ._]?E(\d{1,3})\b")] private static partial Regex Episodio();

    /// <summary>Nome para mostrar na estante.</summary>
    public static (string Nome, int? Ano, bool Serie) Nome(string caminho)
    {
        var arquivo = Path.GetFileNameWithoutExtension(caminho);
        if (Episodio().Match(arquivo) is { Success: true, Index: > 0 } m)
            return ($"{Filme.NomeEAno(arquivo[..m.Index] + ".mkv").Nome}, T{int.Parse(m.Groups[1].Value)} E{int.Parse(m.Groups[2].Value)}", null, true);
        // Em disco copiado, o nome está na pasta de cima de BDMV.
        var bdmv = caminho.Replace('/', '\\').IndexOf(@"\BDMV\", StringComparison.OrdinalIgnoreCase);
        var (nome, ano) = Filme.NomeEAno(bdmv > 0 ? caminho[..bdmv] + ".mkv" : caminho);
        return (nome == "" ? arquivo : nome, ano, false);
    }

    [GeneratedRegex(@"Duration: (\d+):(\d+):(\d+)")] private static partial Regex Tempo();
    [GeneratedRegex(@"Video: (\w+).*? (\d{3,5})x(\d{3,5})")] private static partial Regex Tamanho();
    [GeneratedRegex(@"(?m)^\s*Stream #0:(\d+)(?:\[\w+\])?(?:\(([\w-]+)\))?: (Audio|Subtitle): (\w+)(?: \(([^)]*)\))?(.*)\n?(?:\s*Metadata:\s*\n)?(?:\s*title\s*: (.*))?")] private static partial Regex Trilhas();
    [GeneratedRegex(@", (mono|stereo|\d\.\d)")] private static partial Regex Canais();

    /// <summary>Lê o que o ffmpeg escreve sobre o arquivo: duração, imagem, som e legendas, com nomes para mostrar.</summary>
    public static Sonda Sondar(string saida)
    {
        saida = saida.Replace("\r", "");
        var t = Tempo().Match(saida);
        var dur = t.Success ? int.Parse(t.Groups[1].Value) * 3600 + int.Parse(t.Groups[2].Value) * 60 + int.Parse(t.Groups[3].Value) : 0;
        var rotulos = new List<string>();
        var imagem = "";
        var hdr = saida.Contains("smpte2084") || saida.Contains("arib-std-b67");
        var dv = saida.Contains("DOVI configuration");
        if (Tamanho().Match(saida) is { Success: true } v)
        {
            int l = int.Parse(v.Groups[2].Value), a = int.Parse(v.Groups[3].Value);
            rotulos.Add(l > 2600 || a > 1500 ? "4K" : l > 1300 || a > 750 ? "1080p" : l > 1000 ? "720p" : "SD");
            var formato = v.Groups[1].Value switch { "hevc" => "HEVC", "h264" => "H.264", "av1" => "AV1", "vc1" => "VC-1", "mpeg2video" => "MPEG-2", var x => x.ToUpperInvariant() };
            imagem = $"{l} x {a}, {formato}" + (dv ? ", Dolby Vision" : saida.Contains("arib-std-b67") ? ", HLG" : hdr ? ", HDR10" : "");
        }
        if (dv) rotulos.Add("Dolby Vision"); else if (hdr) rotulos.Add("HDR");
        if (saida.Contains("Atmos")) rotulos.Add("Atmos");
        else if (saida.Contains("DTS:X")) rotulos.Add("DTS:X");

        List<string> audios = [], legendas = [], letreiros = [];
        foreach (Match m in Trilhas().Matches(saida))
        {
            var resto = m.Groups[6].Value;
            var canais = Canais().Match(resto).Groups[1].Value;
            var f = new Faixa
            {
                Tipo = m.Groups[3].Value == "Audio" ? "audio" : "sub", Idioma = m.Groups[2].Value, Codec = m.Groups[4].Value, Perfil = m.Groups[5].Value,
                Titulo = m.Groups[7].Value.Trim(), Layout = canais, Canais = canais switch { "mono" => 1, "stereo" => 2, _ => 0 }, Forcada = resto.Contains("(forced)"), ParaSurdos = resto.Contains("(hearing impaired)"),
            };
            if (Faixas.Comentario(f)) continue;
            var (onde, nome) = f.Tipo == "audio" ? (audios, Faixas.Nome(f)) : (Faixas.SoLetreiros(f) ? letreiros : legendas, Faixas.NomeIdioma(f));
            if (!onde.Contains(nome)) onde.Add(nome);
        }
        legendas.AddRange(letreiros.Where(x => !legendas.Any(l => l.StartsWith(x))).Select(x => x + ", só letreiros").ToList());
        // Português primeiro, que é o que a pessoa procura.
        return new(dur, rotulos, hdr, imagem, audios, [.. legendas.OrderBy(x => x.StartsWith("Português") ? 0 : x == "Inglês" ? 1 : 2)]);
    }

    public static string Duracao(double s) => s < 60 ? "" : s < 3600 ? $"{(int)(s / 60)} min" : $"{(int)(s / 3600)} h {(int)(s / 60) % 60:00} min";
}

public sealed record Sonda(double Duracao, List<string> Rotulos, bool Hdr, string Imagem, List<string> Audios, List<string> Legendas);

/// <summary>Um resultado da busca.</summary>
public sealed record DadosDoFilme(int Id, string Titulo, string TituloOriginal, int? Ano, string Sinopse, string? Capa, string? Fundo, double Nota);

/// <summary>A ficha completa. Capa, Fundo, Logo e as fotos são endereços do TMDB.</summary>
public sealed record Detalhes(DadosDoFilme Filme, List<string> Generos, string Direcao, List<Ator> Elenco, string Classificacao, string? Trailer, int? ColecaoId, string ColecaoNome, string? Logo);

/// <summary>Capas e sinopses do TMDB, em português.</summary>
public sealed class Tmdb(HttpClient http, string chave)
{
    async Task<JsonElement> Pedir(string caminho, CancellationToken ct, int vez = 0)
    {
        // O TMDB dá dois tipos de chave; as duas servem.
        var longa = chave.StartsWith("ey");
        using var p = new HttpRequestMessage(HttpMethod.Get, "https://api.themoviedb.org/3/" + caminho + (longa ? "" : "&api_key=" + Uri.EscapeDataString(chave)));
        if (longa) p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave);
        using var r = await http.SendAsync(p, ct);
        if (r.StatusCode == (HttpStatusCode)429 && vez < 4)
        {
            // O site pede calma quando a estante é grande.
            await Task.Delay(TimeSpan.FromSeconds(2 + vez * 3), ct);
            return await Pedir(caminho, ct, vez + 1);
        }
        if (r.StatusCode == HttpStatusCode.Unauthorized) throw new AvisoException("O TMDB não aceitou a chave.");
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    public Task Testar(CancellationToken ct) => Pedir("configuration?x=1", ct);

    static string Pergunta(string nome) => "search/movie?language=pt-BR&query=" + Uri.EscapeDataString(nome);

    public async Task<DadosDoFilme?> Buscar(string nome, int? ano, CancellationToken ct)
    {
        var q = Pergunta(nome);
        var j = await Pedir(q + (ano is null ? "" : "&year=" + ano.Value.ToString(CultureInfo.InvariantCulture)), ct);
        if (j.GetProperty("results").GetArrayLength() == 0 && ano is not null) j = await Pedir(q, ct);
        return Escolher(j, nome, ano);
    }

    /// <summary>Tudo o que o TMDB achou, para a pessoa escolher.</summary>
    public async Task<List<DadosDoFilme>> Procurar(string nome, CancellationToken ct) => [.. (await Pedir(Pergunta(nome), ct)).GetProperty("results").EnumerateArray().Select(Ler)];

    public async Task<Detalhes> Detalhar(int id, CancellationToken ct) =>
        LerDetalhes(await Pedir($"movie/{id}?language=pt-BR&append_to_response=credits,videos,release_dates,images&include_video_language=pt,en&include_image_language=pt,en", ct));

    static string S(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    static string? Ou(string s) => s == "" ? null : s;
    static double N(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    static int? A(JsonElement e) => S(e, "release_date") is { Length: >= 4 } d && int.TryParse(d[..4], out var a) ? a : null;
    static IEnumerable<JsonElement> L(JsonElement e, params string[] caminho)
    {
        foreach (var n in caminho) if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(n, out e)) return [];
        return e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : [];
    }

    static DadosDoFilme Ler(JsonElement m) => new((int)N(m, "id"), S(m, "title"), S(m, "original_title"), A(m), S(m, "overview"), Ou(S(m, "poster_path")), Ou(S(m, "backdrop_path")), N(m, "vote_average"));

    public static DadosDoFilme? Escolher(JsonElement j, string nome, int? ano)
    {
        static string Simples(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        var alvo = Simples(nome);
        var lista = j.GetProperty("results").EnumerateArray().Take(10).Select((e, i) => (e, nota:
            (Simples(S(e, "title")) == alvo || Simples(S(e, "original_title")) == alvo ? 100 : 0)
            + (ano is not null && A(e) is { } a ? Math.Abs(a - ano.Value) switch { 0 => 60, 1 => 30, _ => -80 } : 0)
            - i * 3)).Where(x => x.nota > -20).ToList();
        return lista.Count == 0 ? null : Ler(lista.MaxBy(x => x.nota).e);
    }

    public static Detalhes LerDetalhes(JsonElement m)
    {
        var br = L(m, "release_dates", "results").FirstOrDefault(r => S(r, "iso_3166_1") == "BR");
        var classe = L(br, "release_dates").Select(r => S(r, "certification").Trim()).FirstOrDefault(c => c != "") ?? "";
        // Trailer dublado ou legendado antes do original, e o oficial antes dos outros.
        var trailer = L(m, "videos", "results").Where(v => S(v, "site") == "YouTube" && S(v, "type") is "Trailer" or "Teaser" && S(v, "key").All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            .OrderBy(v => S(v, "type") == "Trailer" ? 0 : 1).ThenBy(v => S(v, "iso_639_1") == "pt" ? 0 : 1).ThenBy(v => v.TryGetProperty("official", out var o) && o.ValueKind == JsonValueKind.True ? 0 : 1).Select(v => S(v, "key")).FirstOrDefault();
        var logo = L(m, "images", "logos").Where(l => S(l, "file_path").EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => S(l, "iso_639_1") == "pt" ? 0 : 1).ThenByDescending(l => N(l, "vote_average")).Select(l => S(l, "file_path")).FirstOrDefault();
        var colecao = m.TryGetProperty("belongs_to_collection", out var c0) && c0.ValueKind == JsonValueKind.Object ? c0 : default;
        return new(Ler(m), [.. L(m, "genres").Select(g => S(g, "name")).Where(x => x != "")],
            string.Join(", ", L(m, "credits", "crew").Where(p => S(p, "job") == "Director").Select(p => S(p, "name")).Distinct().Take(3)),
            [.. L(m, "credits", "cast").Take(10).Select(p => new Ator(S(p, "name"), S(p, "character"), Ou(S(p, "profile_path"))))],
            classe is "L" or "l" ? "Livre" : classe.All(char.IsDigit) && classe != "" ? classe + " anos" : classe, trailer,
            colecao.ValueKind == JsonValueKind.Object ? (int)N(colecao, "id") : null, colecao.ValueKind == JsonValueKind.Object ? Estante.NomeDaColecao(S(colecao, "name")) : "", logo);
    }

    public Task<byte[]> Imagem(string caminho, string tamanho, CancellationToken ct) => http.GetByteArrayAsync($"https://image.tmdb.org/t/p/{tamanho}{caminho}", ct);
}
