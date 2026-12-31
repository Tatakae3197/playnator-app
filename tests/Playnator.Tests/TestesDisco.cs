using System.Diagnostics;
using Playnator.Core;
using Xunit;

public class DiscoTestes
{
    [Theory]
    // MB/s do disco, Mbps do filme, pessoas, limite em MB/s
    [InlineData(3000, 70, 12, 0)]
    [InlineData(120, 70, 7, 82.875)] // HD comum
    [InlineData(25, 70, 1, 10.5)] // pendrive comum
    [InlineData(25, 8, 12, 18.5)] // o mesmo pendrive com um filme leve
    [InlineData(0, 70, 12, 0)] // não deu para medir
    public void QuantosCabem(double disco, double filme, int pessoas, double mb)
    {
        Assert.Equal(pessoas, Disco.Pessoas(disco, filme));
        Assert.Equal(mb, Disco.ParaOsOutros(disco, filme) / 1e6, 0.001);
    }

    [Fact]
    public void AvisaDiscoLento()
    {
        Assert.True(Disco.Lento(10, 70));
        Assert.False(Disco.Lento(25, 70));
        Assert.True(Disco.Justo(25, 70));
        Assert.False(Disco.Justo(120, 70));
    }

    static (string Caminho, byte[] Dados) Arquivo(int mb)
    {
        var (c, d) = (Path.GetTempFileName(), new byte[mb << 20]);
        new Random(3).NextBytes(d);
        File.WriteAllBytes(c, d);
        return (c, d);
    }

    [Fact]
    public void MedeODisco()
    {
        var (c, _) = Arquivo(80);
        try { Assert.True(Disco.Velocidade(c) > 5); } finally { Temporario.Apagar(c); }
    }

    static Sessao S => new(Sessao.Atual, "a", "Ana", 1, "t", 1, 100, 1080, 0, false, 0);

    [Fact]
    public async Task SoEntraQuemCabe()
    {
        var (c, _) = Arquivo(2);
        using var s = new ServidorJunto { Lugares = 2, PorqueCheio = "Disco no limite" };
        s.Trocar(S, c);
        using var http = new HttpClient();
        ClienteJunto De(string quem) => new(http, $"http://127.0.0.1:{s.Porta}", s.Senha) { Quem = quem };
        Assert.True((await De("Bia & Zé").Bater(default))!.Ok);
        Assert.True((await De("Caio").Bater(default))!.Ok);
        Assert.Equal("Disco no limite", (await De("Davi").Bater(default))!.Motivo);
        async Task<int> Pede(string quem) { using var r = await http.GetAsync(De(quem).Endereco(S, Qualidades.Original, 0), HttpCompletionOption.ResponseHeadersRead); return (int)r.StatusCode; }
        Assert.Equal(200, await Pede("Bia & Zé"));
        Assert.Equal(503, await Pede("Davi"));
        // Versão antiga, que não diz o nome.
        Assert.Equal(200, await Pede(""));
        // O limite cai com gente dentro: ninguém é tirado.
        s.Lugares = 1;
        Assert.Equal(200, await Pede("Caio"));
        // Alguém sai e o lugar fica livre.
        s.Lugares = 2;
        await De("Caio").Pedir(new("Caio", "saiu", 0), default);
        Assert.True((await De("Davi").Bater(default))!.Ok);
        Temporario.Apagar(c);
    }

    [Fact]
    public async Task ConvidadoNaoTomaODisco()
    {
        var (c, dados) = Arquivo(12);
        using var s = new ServidorJunto { LeituraMaxima = 8e6 };
        s.Trocar(S, c);
        using var http = new HttpClient();
        var url = new ClienteJunto(http, $"http://127.0.0.1:{s.Porta}", s.Senha).Endereco(S, Qualidades.Original, 0);
        var t = Stopwatch.StartNew();
        var dois = await Task.WhenAll(http.GetByteArrayAsync(url), http.GetByteArrayAsync(url));
        // 25 MB no total, a 8 MB por segundo, com meio segundo de folga no começo.
        Assert.InRange(t.Elapsed.TotalSeconds, 2.2, 4.5);
        Assert.True(dois.All(x => x.AsSpan().SequenceEqual(dados)));
        Temporario.Apagar(c);
    }
}
