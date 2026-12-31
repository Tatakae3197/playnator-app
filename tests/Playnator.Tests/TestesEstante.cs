using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Playnator.Core;
using Xunit;

public class EstanteTestes
{
    [Theory]
    [InlineData("/f/Show.Name.S01E02.1080p.mkv", "Show Name, T1 E2")]
    [InlineData("/f/Meu Filme (2020)/BDMV/STREAM/00001.m2ts", "Meu Filme")]
    [InlineData("/f/Alien.1979.mkv", "Alien")]
    public void Nomes(string c, string nome) => Assert.Equal(nome, Catalogo.Nome(c.Replace('/', Path.DirectorySeparatorChar)).Nome);

    [Fact]
    public void Sonda()
    {
        var s = Catalogo.Sondar("""
              Duration: 02:15:30.10, start: 0.0
              Stream #0:0(eng): Video: hevc (Main 10), yuv420p10le(tv, bt2020nc/bt2020/smpte2084), 3840x2160 [SAR 1:1]
                Side data:
                  DOVI configuration record: version: 1.0
              Stream #0:1(eng): Audio: truehd (Dolby TrueHD + Dolby Atmos), 48000 Hz, 7.1, s32 (24 bit) (default)
                Metadata:
                  title           : Surround 7.1
              Stream #0:2(eng): Audio: ac3, 48000 Hz, 5.1(side), fltp, 640 kb/s
                Metadata:
                  title           : Commentary
              Stream #0:3(por): Audio: ac3, 48000 Hz, 5.1(side), fltp, 640 kb/s
              Stream #0:4(eng): Subtitle: hdmv_pgs_subtitle (pgssub), 1920x1080
              Stream #0:5(por): Subtitle: hdmv_pgs_subtitle (pgssub), 1920x1080 (forced)
            """);
        Assert.Equal((8130, true, "3840 x 2160, HEVC, Dolby Vision"), (s.Duracao, s.Hdr, s.Imagem));
        Assert.Equal(["4K", "Dolby Vision", "Atmos"], s.Rotulos);
        Assert.Equal(["Inglês, TrueHD Atmos 7.1", "Português, Dolby Digital 5.1"], s.Audios);
        Assert.Equal(["Português, só letreiros", "Inglês"], s.Legendas);
        Assert.Equal("2 h 15 min", Catalogo.Duracao(s.Duracao));
    }

    [Fact]
    public void EscolheOFilmeDoAno()
    {
        var j = JsonDocument.Parse("""{"results":[{"title":"Duna","original_title":"Dune","release_date":"1984-12-14"},{"title":"Duna","original_title":"Dune","release_date":"2021-09-15","overview":"Areia","poster_path":"/a.jpg"}]}""").RootElement;
        Assert.Equal("/a.jpg", Tmdb.Escolher(j, "Dune", 2021)!.Capa);
        Assert.Null(Tmdb.Escolher(j, "Outro Nome", 1950));
    }

    sealed class Github(Dictionary<string, byte[]> arquivos) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(r.Headers.Authorization?.Parameter != "leitura" ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : arquivos.TryGetValue(r.RequestUri!.AbsolutePath, out var b) ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(b) } : new(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task AtualizacaoAssinada()
    {
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(k.ExportSubjectPublicKeyInfo());
        var exe = Encoding.UTF8.GetBytes("instalador");
        var m = JsonSerializer.SerializeToUtf8Bytes(new { versao = "0.6.0", arquivo = "p.exe", tamanho = exe.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(exe)) });
        var arquivos = new Dictionary<string, byte[]>
        {
            ["/repos/Tatakae3197/playnator-app/releases/latest"] = Encoding.UTF8.GetBytes("""{"tag_name":"v0.6.0","assets":[{"name":"latest.json","url":"https://api.github.com/m"},{"name":"latest.json.sig","url":"https://api.github.com/s"},{"name":"p.exe","url":"https://api.github.com/e"}]}"""),
            ["/m"] = m, ["/s"] = Encoding.ASCII.GetBytes(Convert.ToBase64String(k.SignData(m, HashAlgorithmName.SHA256))), ["/e"] = exe,
        };
        Atualizador A(string chave = "leitura") => new(new HttpClient(new Github(arquivos)), chave, pub);
        Assert.Null(await A().Verificar(new Version(0, 6, 0, 0), default));
        var n = (await A().Verificar(new Version(0, 5, 0, 0), default))!;
        var destino = Path.GetTempFileName();
        await A().Baixar(n, destino, _ => { }, default);
        Assert.Equal(exe, File.ReadAllBytes(destino));

        arquivos["/e"] = Encoding.UTF8.GetBytes("trocadoooo"); // mesmo tamanho, outro conteúdo
        await Assert.ThrowsAsync<AvisoException>(() => A().Baixar(n, destino, _ => { }, default));
        Assert.False(File.Exists(destino));
        arquivos["/m"] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(m).Replace("p.exe", "x.exe"));
        await Assert.ThrowsAsync<AvisoException>(() => A().Verificar(new Version(0, 5, 0, 0), default));
        Assert.Contains("venceu", (await Assert.ThrowsAsync<AvisoException>(() => A("outra").Verificar(new Version(0, 5), default))).Message);
    }
}
