using System.Net;
using System.Text;
using System.Text.Json;
using Playnator.Core;
using Xunit;

public class LegendaTestes
{
    [Fact]
    public void LeEEscreve()
    {
        var f = Legenda.Ler("1\r\n00:00:01,500 --> 00:00:03,000\r\nOi\r\ntudo?\r\n\r\n2\r\n00:01:00,000 --> 00:01:02,250\r\n1984\r\n\r\n3\r\n01:00:00,000 --> 01:00:01,000\r\nFim\r\n");
        Assert.Equal(3, f.Count);
        Assert.Equal("Oi\ntudo?", f[0].Texto);
        Assert.Equal("1984", f[1].Texto); // fala que é só um número
        Assert.Equal(f, Legenda.Ler(Legenda.Escrever(f)));
    }

    [Fact]
    public void AcentosAntigos() => Assert.Equal("coração", Legenda.Decodificar(Encoding.Latin1.GetBytes("coração")));

    [Fact]
    public void Limpa()
    {
        Assert.Equal("Oi", Legenda.Limpar("<i>{\\an8}Oi</i>"));
        Assert.Null(Legenda.Limpar("Support us at www.OpenSubtitles.org"));
    }

    [Fact]
    public void Quebra()
    {
        Assert.Equal("Curta.", Legenda.Quebrar("Curta."));
        var linhas = Legenda.Quebrar("Eu falei com ela ontem, mas ninguém quis me ouvir direito.").Split('\n');
        Assert.Equal(2, linhas.Length);
        Assert.All(linhas, l => Assert.True(l.Length <= 42));
        Assert.Equal("- Oi.\n- Tudo?", Legenda.Quebrar("- Oi.\n- Tudo?"));
    }

    [Theory]
    [InlineData("/f/Blade.Runner.2049.2017.2160p.UHD.BluRay.REMUX.HDR.mkv", "Blade Runner 2049", 2017)]
    [InlineData("/f/Dune Part Two (2024).mkv", "Dune Part Two", 2024)]
    [InlineData("/f/2001 A Space Odyssey (1968)/title_t00.mkv", "2001 A Space Odyssey", 1968)]
    [InlineData("/f/Alien Remux 4K.mkv", "Alien", null)]
    [InlineData("/f/1917.2019.mkv", "1917", 2019)]
    public void NomeDoFilme(string caminho, string nome, int? ano) => Assert.Equal((nome, ano), Filme.NomeEAno(caminho));

    [Fact]
    public void HashConhecido()
    {
        var c = Path.GetTempFileName();
        File.WriteAllBytes(c, new byte[200000]);
        Assert.Equal(200000.ToString("x16"), Filme.Hash(c)); // arquivo de zeros: sobra só o tamanho
        File.Delete(c);
    }
}

public class OpenSubtitlesTestes
{
    sealed class Falso(Func<HttpRequestMessage, string, (HttpStatusCode, string)> f) : HttpMessageHandler
    {
        public List<string> Pedidos = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Pedidos.Add(r.Method + " " + r.RequestUri);
            var (c, t) = f(r, r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct));
            return new(c) { Content = new StringContent(t, Encoding.UTF8, "application/json") };
        }
    }

    static string Item(int id, string lanc, bool hash = false, bool forcada = false, bool ia = false, int ano = 2024, int baixadas = 100) =>
        $$$"""{"attributes":{"language":"pt-BR","download_count":{{{baixadas}}},"foreign_parts_only":{{{(forcada ? "true" : "false")}}},"ai_translated":{{{(ia ? "true" : "false")}}},"moviehash_match":{{{(hash ? "true" : "false")}}},"release":"{{{lanc}}}","fps":23.976,"feature_details":{"title":"Night Deal","year":{{{ano}}}},"files":[{"file_id":{{{id}}}}]}}""";

    [Fact]
    public async Task EntraBuscaEBaixa()
    {
        var h = new Falso((r, corpo) => r.RequestUri!.AbsolutePath switch
        {
            "/api/v1/login" => (HttpStatusCode.OK, """{"token":"T","base_url":"vip-api.opensubtitles.com","user":{"allowed_downloads":20}}"""),
            "/api/v1/subtitles" => (HttpStatusCode.OK, "{\"data\":[" + string.Join(",", Item(1, "WEB-DL"), Item(2, "BluRay REMUX"), Item(3, "BluRay", forcada: true), Item(4, "BluRay", ia: true), Item(5, "BluRay", ano: 1990)) + "]}"),
            "/api/v1/download" => (HttpStatusCode.OK, """{"link":"https://dl.opensubtitles.com/a.srt","remaining":19}"""),
            _ => (HttpStatusCode.OK, "1\n00:00:01,000 --> 00:00:02,000\nOlá\n"),
        });
        var o = new OpenSubtitles(new HttpClient(h), new("chave", "eu", "senha"), "0.4.0");
        Assert.Equal(20, await o.Entrar(default));
        var c = await o.Buscar("00ff", "Night Deal", 2024, 23.976, "pt-br,pt-pt", default);
        Assert.Equal([2L, 1L], c.Select(x => x.Arquivo));
        Assert.Contains("GET https://vip-api.opensubtitles.com/api/v1/subtitles?languages=pt-br%2Cpt-pt&query=night+deal&type=movie&year=2024", h.Pedidos);
        Assert.Equal("Olá", (await o.Baixar(c[0], default))[0].Texto);
        Assert.Equal(19, o.Restantes);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "senha")]
    [InlineData(HttpStatusCode.Forbidden, "chave")]
    [InlineData(HttpStatusCode.NotAcceptable, "limite")]
    public async Task ErrosClaros(HttpStatusCode c, string palavra)
    {
        var o = new OpenSubtitles(new HttpClient(new Falso((_, _) => (c, "{}"))), new("a", "b", "c"), "0");
        Assert.Contains(palavra, (await Assert.ThrowsAsync<AvisoException>(() => o.Entrar(default))).Message);
    }

    [Fact]
    public void HashVemPrimeiro()
    {
        var j = JsonDocument.Parse("{\"data\":[" + Item(1, "BluRay REMUX", baixadas: 90000) + "," + Item(2, "WEB", hash: true) + "]}").RootElement;
        Assert.Equal(2, OpenSubtitles.Interpretar(j, "Night Deal", 2024, 23.976).MaxBy(c => c.Nota)!.Arquivo);
    }

    [Fact]
    public async Task TraduzEmBlocosEIsolaFalha()
    {
        var h = new Falso((_, corpo) =>
        {
            var usuario = JsonDocument.Parse(corpo).RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
            var falas = JsonDocument.Parse(usuario).RootElement.GetProperty("falas").Deserialize<Dictionary<string, string>>()!;
            var texto = falas.ContainsKey("5") ? "não é json" : JsonSerializer.Serialize(falas.ToDictionary(p => p.Key, p => "PT " + p.Value));
            return (HttpStatusCode.OK, JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = texto } } } }));
        });
        var t = new Tradutor(new HttpClient(h), "http://x", "Filme", "inglês");
        t.Juntar(Enumerable.Range(0, 40).Select(i => new Fala(i * 10, i * 10 + 2, "f" + i)));
        Assert.Equal(21, t.Proximas(205)[0]); // começa por onde o filme está
        Assert.Equal(0, t.Proximas(0)[0]);
        while (t.Proximas(205) is { Count: > 0 } q) await t.Traduzir(q, default);
        var r = t.Resultado();
        Assert.Equal(40, r.Count);
        Assert.Equal("f5", r[5].Texto); // só a fala com problema fica no original
        Assert.Equal("PT f6", r[6].Texto);
    }

    [Fact]
    public void NomesDoFilme() => Assert.Equal(["Marcus"], Tradutor.Nomes(["I saw Marcus today.", "Tell Marcus and Ann.", "You know."]));
}
