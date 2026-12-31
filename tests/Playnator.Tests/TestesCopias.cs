using Playnator.Core;
using Xunit;

public class CopiasTestes
{
    static string Arquivo(int blocos, Func<int, bool> cheio)
    {
        var c = Path.GetTempFileName();
        using var f = File.OpenWrite(c);
        var b = new byte[16384];
        var r = new Random(7);
        for (var i = 0; i < blocos; i++) { if (cheio(i)) r.NextBytes(b); else Array.Clear(b); f.Write(b); }
        return c;
    }

    [Fact]
    public void MedeOQueFalta()
    {
        double De(Func<int, bool> cheio) { var c = Arquivo(2000, cheio); try { return Integridade.Vazio(c); } finally { Temporario.Apagar(c); } }
        Assert.Equal(0.0, De(_ => true));
        Assert.InRange(De(i => i < 20), 0.95, 1);
        Assert.InRange(De(i => i < 1500), 0.2, 0.3);
        // O fim de um arquivo pode ter um enchimento pequeno, e isso não é defeito.
        Assert.False(Integridade.Incompleto(De(i => i < 1998)));
        Assert.True(Integridade.Perdido(0.988));
        Assert.Equal("quase tudo", Integridade.Falta(0.988));
        Assert.Equal("cerca de 25%", Integridade.Falta(0.252));
    }

    static Ficha F(string caminho, int? id, long tamanho = 70, double vazio = 0) => new() { Caminho = caminho, Nome = "Duna", Ano = 2021, TmdbId = id, Tamanho = tamanho, Vazio = vazio, Duracao = 9000 };

    [Fact]
    public void UmCartazPorFilme()
    {
        // O caso de verdade: a cópia vazia no C e as do F, ligado e desligado.
        var (c, f, outro) = (F("C/duna2.mkv", 2, 72, 0.988), F("F/duna2.mkv", 2, 73), F("C/duna.mkv", 1));
        var ligado = Estante.Copias([c, f, outro], _ => true);
        Assert.Equal(2, ligado.Count);
        Assert.Same(f, ligado[0][0]);
        Assert.Same(c, Estante.Copias([c, f, outro], x => x.Caminho[0] == 'C')[0][0]);
        // Sem o site, vale nome e ano. Episódios nunca se juntam.
        Assert.Single(Estante.Copias([F("a", null), F("b", null)], _ => true));
        var (e1, e2) = (F("a", null), F("b", null));
        (e1.Serie, e2.Serie) = (true, true);
        Assert.Equal(2, Estante.Copias([e1, e2], _ => true).Count);
        // Dois filmes diferentes com o mesmo nome e sem ano no arquivo.
        var (h1, h2, h3) = (F("a", null, 70), F("b", null, 50), F("c", null, 50));
        h1.Ano = h2.Ano = h3.Ano = null;
        Assert.Equal(2, Estante.Copias([h1, h2, h3], _ => true).Count);
    }

    [Fact]
    public void SoFilmesNaEstante()
    {
        var d = Directory.CreateTempSubdirectory().FullName;
        void Cria(string n, long t) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(d, n))!); using var f = File.Create(Path.Combine(d, n)); f.SetLength(t); }
        Cria("Filme.2020.mkv", 5000); Cria("src/index.ts", 4000); Cria("Filme/sample.mkv", 5000); Cria("Filme/filme-sample.mkv", 5000); Cria("Gravado.ts", 30_000_000); Cria("The Sampler.mkv", 5000);
        Directory.CreateSymbolicLink(Path.Combine(d, "Filme", "volta"), d);
        var achados = Catalogo.Procurar(d).Select(f => f.Name).Distinct().Order(StringComparer.Ordinal).ToList();
        Directory.Delete(Path.Combine(d, "Filme", "volta"));
        Directory.Delete(d, true);
        Assert.Equal(new[] { "Filme.2020.mkv", "Gravado.ts", "The Sampler.mkv" }, achados);
    }

    sealed class Aberto(bool publico) : HttpMessageHandler
    {
        public int Pedidos;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Pedidos++;
            var ok = publico && r.Headers.Authorization is null;
            return Task.FromResult(new HttpResponseMessage(ok ? System.Net.HttpStatusCode.OK : r.Headers.Authorization is null ? System.Net.HttpStatusCode.NotFound : System.Net.HttpStatusCode.Unauthorized) { Content = new StringContent("""{"tag_name":"v1.0.0","assets":[]}""") });
        }
    }

    [Fact]
    public async Task AtualizaSemChave()
    {
        foreach (var chave in new[] { null, "vencida" })
        {
            Assert.Null(await new Atualizador(new HttpClient(new Aberto(true)), chave).Verificar(new Version(1, 0, 0), default));
            var x = await Assert.ThrowsAsync<AvisoException>(() => new Atualizador(new HttpClient(new Aberto(false)), chave).Verificar(new Version(1, 0, 0), default));
            Assert.Contains(chave is null ? "nenhuma versão" : "venceu", x.Message);
        }
    }

    [Fact]
    public async Task LinkVazadoNaoAfogaOComputador()
    {
        using var s = new ServidorJunto { Transmitir = _ => (new System.IO.Pipelines.Pipe().Reader.AsStream(), new MemoryStream()) };
        s.Trocar(new Sessao(Sessao.AoVivo, "a", "b", 1, "t", 0, 0, 0, 0, false, 0, Vivo: new Transmissao(60, 1920, 1080, false, 20)), null);
        using var http = new HttpClient();
        var url = $"http://127.0.0.1:{s.Porta}/{s.Senha}/vivo/1";
        var abertas = new List<HttpResponseMessage>();
        for (var i = 0; i < ServidorJunto.MaximoDeEnvios; i++) { abertas.Add(await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead)); Assert.True(abertas[^1].IsSuccessStatusCode); }
        using var demais = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(503, (int)demais.StatusCode);
        foreach (var a in abertas) a.Dispose();
    }

    [Fact]
    public void OPontoAcompanhaACopia()
    {
        var (nova, antiga) = (F("C/duna.mkv", 1), F("F/duna.mkv", 1));
        (antiga.Posicao, antiga.VistoEm) = (4000, new DateTime(2026, 12, 26));
        Assert.Same(nova, Estante.Copias([antiga, nova], x => x.Caminho[0] == 'C')[0][0]);
        Assert.Equal(4000.0, nova.Posicao);
        // Uma versão mais longa tem outro tempo.
        var longa = F("C/estendida.mkv", 1, 90);
        longa.Duracao = 11000;
        Estante.Copias([longa, antiga], x => x.Caminho[0] == 'C');
        Assert.Equal(0.0, longa.Posicao);
    }
}
