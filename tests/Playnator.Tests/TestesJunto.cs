using System.Net;
using Playnator.Core;
using Xunit;

public class JuntoTestes
{
    [Theory]
    [InlineData(200, 80, 0, 0)]      // sobra: original
    [InlineData(20, 10, 0, 0)]       // anime de 10 Mbps em internet modesta: original
    [InlineData(60, 80, 45, 0)]      // aperta um pouco, continua 4K
    [InlineData(20, 80, 15, 1440)]
    [InlineData(8, 80, 6, 1080)]
    [InlineData(4, 80, 3, 720)]
    public void EscolheACompressao(double velocidade, double filme, double taxa, int altura) =>
        Assert.Equal(new Qualidades(taxa, altura), Conexao.Escolher(velocidade, filme, 2160));

    [Fact]
    public void ConviteVaiEVolta()
    {
        var b = "endpoint" + new string('a', 60);
        var senha = new string('0', 32);
        Assert.Equal((b, senha), Convite.Ler("Entra aqui: " + Convite.Criar(b, senha) + " bora"));
        Assert.Null(Convite.Ler("https://site.com/x"));
        Assert.Null(Convite.Ler("playnator://" + b + "/\" --mal"));
        Assert.Null(Convite.Ler(null));
    }

    [Fact]
    public async Task EntregaOArquivoIdentico()
    {
        var caminho = Path.GetTempFileName();
        var dados = new byte[3_000_123];
        new Random(1).NextBytes(dados);
        File.WriteAllBytes(caminho, dados);
        using var s = new ServidorJunto { Tempo = () => 12.5 };
        s.Trocar(new(1, "id", "Eu", 7, "Filme", dados.Length, 100, 2160, 1, false, 0), caminho);
        using var http = new HttpClient();
        var c = new ClienteJunto(http, "http://127.0.0.1:" + s.Porta, s.Senha);
        var sessao = (await c.Sessao(default))!;
        Assert.Equal("Filme", sessao.Titulo);
        Assert.Equal(dados, await http.GetByteArrayAsync(c.Endereco(sessao, Qualidades.Original, 0)));

        using var p = new HttpRequestMessage(HttpMethod.Get, c.Endereco(sessao, Qualidades.Original, 0));
        p.Headers.Range = new(1_000_000, 1_000_099);
        using var r = await http.SendAsync(p);
        Assert.Equal(HttpStatusCode.PartialContent, r.StatusCode);
        Assert.Equal(dados[1_000_000..1_000_100], await r.Content.ReadAsByteArrayAsync());

        // Senha errada ou filme antigo não entregam nada.
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"http://127.0.0.1:{s.Porta}/{new string('0', 32)}/filme/7")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"http://127.0.0.1:{s.Porta}/{s.Senha}/filme/6")).StatusCode);

        Pedido? recebido = null;
        s.Recebeu += x => recebido = x;
        await c.Pedir(new("Amigo", "pausar", 3), default);
        Assert.Equal("pausar", recebido!.Acao);

        var a = await c.Andamento(-1, 0, "Ana Maria", default);
        Assert.Equal(12.5, a.Tempo);
        var espera = c.Andamento(a.Seq, 0.1, "Ana Maria", default);
        s.Avisar(false, null);
        Assert.Equal(12.6, (await espera).Tempo, 3);
        Assert.True(s.Vistos.ContainsKey("Ana Maria"));
        Assert.True(await c.Medir(null, default, 1) > 10);

        // Encerrar de propósito chega como aviso, para o outro lado não ficar tentando voltar.
        var fim = c.Andamento((await c.Andamento(-1, 0, "Ana Maria", default)).Seq, 0, "Ana Maria", default);
        s.Despedir();
        Assert.True((await fim).Fim);
    }
}
