using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Playnator.Core;

public sealed record Conta(string Chave, string Usuario, string Senha);

public sealed record Candidata(long Arquivo, string Idioma, string Lancamento, bool HashIgual, bool ParaSurdos, bool Confiavel, int Downloads, double Fps, double Nota);

/// <summary>Cliente da API REST da OpenSubtitles.com.</summary>
public sealed class OpenSubtitles(HttpClient http, Conta conta, string versao)
{
    string _base = "https://api.opensubtitles.com/api/v1";
    string? _token;

    public int? Restantes { get; private set; }

    HttpRequestMessage Pedido(HttpMethod m, string caminho)
    {
        var r = new HttpRequestMessage(m, _base + caminho);
        r.Headers.TryAddWithoutValidation("Api-Key", conta.Chave);
        r.Headers.TryAddWithoutValidation("User-Agent", "Playnator v" + versao);
        r.Headers.TryAddWithoutValidation("Accept", "application/json");
        if (_token is not null) r.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _token);
        return r;
    }

    async Task<JsonElement> Enviar(Func<HttpRequestMessage> criar, CancellationToken ct)
    {
        for (var tentativa = 0; ; tentativa++)
        {
            using var r = await http.SendAsync(criar(), ct);
            if (r.IsSuccessStatusCode) return await r.Content.ReadFromJsonAsync<JsonElement>(ct);
            // 429 e 5xx são passageiros; o site pede para esperar um pouco.
            if (tentativa < 3 && ((int)r.StatusCode == 429 || (int)r.StatusCode >= 500))
            {
                await Task.Delay(TimeSpan.FromSeconds(1 + tentativa * 2), ct);
                continue;
            }
            throw new AvisoException(r.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "A OpenSubtitles não aceitou o usuário ou a senha.",
                HttpStatusCode.Forbidden => "A OpenSubtitles não aceitou a chave da API.",
                HttpStatusCode.NotAcceptable => "O limite diário de legendas da OpenSubtitles acabou. Ele volta amanhã.",
                _ => $"A OpenSubtitles respondeu com erro {(int)r.StatusCode}.",
            });
        }
    }

    /// <summary>Entra na conta e devolve o limite diário de legendas.</summary>
    public async Task<int> Entrar(CancellationToken ct)
    {
        var j = await Enviar(() =>
        {
            var p = Pedido(HttpMethod.Post, "/login");
            p.Content = JsonContent.Create(new { username = conta.Usuario, password = conta.Senha });
            return p;
        }, ct);
        _token = j.GetProperty("token").GetString();
        // Contas VIP recebem outro endereço. Só aceita os da própria OpenSubtitles.
        if (j.TryGetProperty("base_url", out var b) && b.GetString() is { Length: > 0 } h)
        {
            h = h.Replace("https://", "").TrimEnd('/');
            if (h.EndsWith(".opensubtitles.com") && !h.Contains('/')) _base = $"https://{h}/api/v1";
        }
        return j.TryGetProperty("user", out var u) && u.TryGetProperty("allowed_downloads", out var d) && d.TryGetInt32(out var n) ? n : 0;
    }

    public async Task<List<Candidata>> Buscar(string? hash, string nome, int? ano, double fps, string idiomas, CancellationToken ct)
    {
        var todas = new List<Candidata>();
        if (hash is not null) todas.AddRange((await Consultar(new() { ["languages"] = idiomas, ["moviehash"] = hash }, nome, ano, fps, ct)).Where(c => c.HashIgual));
        if (nome.Length > 1)
        {
            var q = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["languages"] = idiomas, ["query"] = nome.ToLowerInvariant(), ["type"] = "movie" };
            if (ano is not null) q["year"] = ano.Value.ToString(CultureInfo.InvariantCulture);
            todas.AddRange(await Consultar(q, nome, ano, fps, ct));
        }
        return [.. todas.GroupBy(c => c.Arquivo).Select(g => g.MaxBy(c => c.Nota)!).OrderByDescending(c => c.Nota)];
    }

    async Task<List<Candidata>> Consultar(SortedDictionary<string, string> q, string nome, int? ano, double fps, CancellationToken ct)
    {
        // A API redireciona quando os parâmetros não estão em ordem alfabética e em minúsculas.
        var url = "/subtitles?" + string.Join("&", q.Select(p => p.Key + "=" + Uri.EscapeDataString(p.Value).Replace("%20", "+")));
        return Interpretar(await Enviar(() => Pedido(HttpMethod.Get, url), ct), nome, ano, fps);
    }

    public static List<Candidata> Interpretar(JsonElement resposta, string nome, int? ano, double fps)
    {
        var lista = new List<Candidata>();
        foreach (var item in resposta.GetProperty("data").EnumerateArray())
        {
            var a = item.GetProperty("attributes");
            bool B(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
            double N(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
            string T(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            // Só legenda completa e feita por gente. Para tradução automática, a IA local basta.
            if (B("foreign_parts_only") || B("machine_translated") || B("ai_translated")) continue;
            // Legenda dividida em dois CDs não serve para um arquivo só.
            if (!a.TryGetProperty("files", out var arquivos) || arquivos.GetArrayLength() != 1) continue;
            if (!arquivos[0].TryGetProperty("file_id", out var id) || !id.TryGetInt64(out var arquivo)) continue;

            var hash = B("moviehash_match");
            var nota = hash ? 1000.0 : 0;
            if (a.TryGetProperty("feature_details", out var d) && d.ValueKind == JsonValueKind.Object)
            {
                var anoDela = d.TryGetProperty("year", out var y) && y.TryGetInt32(out var yy) ? yy : (int?)null;
                if (!hash && ano is not null && anoDela is not null && Math.Abs(ano.Value - anoDela.Value) > 1) continue;
                var titulo = d.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
                if (Simples(titulo) == Simples(nome)) nota += 40;
            }
            var lanc = T("release");
            if (Tem(lanc, "remux", "bluray", "blu-ray", "bdrip", "brrip", "uhd", "2160p")) nota += 25;
            if (Tem(lanc, "cam", "hdts", "telesync")) nota -= 60;
            if (B("from_trusted")) nota += 10;
            if (B("hearing_impaired")) nota -= 15;
            var dela = N("fps");
            if (dela > 1 && fps > 1 && Math.Abs(dela - fps) > 0.1) nota -= 15;
            nota += Math.Log10(1 + N("download_count")) * 8 + (N("votes") > 2 ? N("ratings") : 0);
            lista.Add(new(arquivo, T("language").ToLowerInvariant(), lanc, hash, B("hearing_impaired"), B("from_trusted"), (int)N("download_count"), dela, nota));
        }
        return lista;
    }

    static bool Tem(string t, params string[] p) => p.Any(x => System.Text.RegularExpressions.Regex.IsMatch(t, $@"(?i)(?<![a-z]){x}(?![a-z])"));
    static string Simples(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    public async Task<List<Fala>> Baixar(Candidata c, CancellationToken ct)
    {
        if (_token is null) await Entrar(ct);
        var j = await Enviar(() =>
        {
            var p = Pedido(HttpMethod.Post, "/download");
            p.Content = JsonContent.Create(new { file_id = c.Arquivo, sub_format = "srt" });
            return p;
        }, ct);
        if (j.TryGetProperty("remaining", out var r) && r.TryGetInt32(out var n)) Restantes = n;
        var link = new Uri(j.GetProperty("link").GetString()!);
        if (link.Scheme != "https") throw new AvisoException("A OpenSubtitles devolveu um endereço inválido.");
        // Sem a chave: este endereço é só do arquivo.
        var falas = Legenda.LimparTudo(Legenda.Ler(Legenda.Decodificar(await http.GetByteArrayAsync(link, ct))));
        return falas.Count > 0 ? falas : throw new AvisoException("A legenda baixada veio vazia.");
    }
}
