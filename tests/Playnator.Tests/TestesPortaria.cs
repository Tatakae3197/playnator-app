using System.Net;
using System.Text;
using Playnator.Core;
using Xunit;

public class PortariaTestes
{
    static Sessao S => new(Sessao.Atual, "a", "Ana", 1, "t", 5, 100, 1080, 0, false, 0);
    static readonly HttpClient Http = new();

    static async Task<HttpStatusCode> Estado(string url) { using var r = await Http.GetAsync(url); return r.StatusCode; }

    /// <summary>Só com o link não se vê nada: nem o filme, nem o nome dele, nem o endereço de quem convidou.</summary>
    [Fact]
    public async Task LinkSozinhoNaoAbreNada()
    {
        var f = Path.GetTempFileName();
        File.WriteAllText(f, "FILME");
        var porta = new Portaria();
        var sinais = 0;
        var antiga = 0;
        using var s = new ServidorJunto { Portaria = porta, Pagina = Encoding.UTF8.GetBytes("PAGINA"), Sinalizar = _ => { sinais++; return Task.FromResult("sdp"); } };
        s.VersaoAntiga += () => antiga++;
        s.Trocar(S, f);
        var raiz = $"http://127.0.0.1:{s.Porta}/{s.Senha}/";
        Assert.Equal("PAGINA", await Http.GetStringAsync(raiz));
        foreach (var p in new[] { "", "passe=", "passe=" + Portaria.NovoPasse(), "passe=x&quem=Ana" })
        {
            foreach (var rota in new[] { "filme/1", "web/1", "menor/1", "vivo/1", "andamento", "legenda", "teste" }) Assert.Equal(HttpStatusCode.Forbidden, await Estado(raiz + rota + "?" + p));
            using var r = await Http.PostAsync(raiz + "sinal?" + p, new StringContent("{\"sdp\":\"x\"}"));
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        Assert.Equal(0, sinais);
        // A versão 1.0 recebe só um aviso de versão diferente, sem título nem nome.
        var velha = await new ClienteJunto(Http, $"http://127.0.0.1:{s.Porta}", s.Senha).Sessao(default);
        Assert.Equal((Sessao.PedeLicenca, "", ""), (velha!.Protocolo, velha.Nome, velha.Titulo));
        Assert.Equal(1, antiga);

        var c = new ClienteJunto(Http, $"http://127.0.0.1:{s.Porta}", s.Senha) { Quem = "Bia", Passe = Portaria.NovoPasse() };
        Assert.True((await c.Bater(default))!.Espera);
        await Assert.ThrowsAsync<HttpRequestException>(() => c.Sessao(default));
        Assert.Equal("Bia", Assert.Single(porta.Esperando).Nome);
        porta.Responder(c.Passe, true);
        Assert.Equal(new Vaga(true, "", false, "Bia"), await c.Bater(default));
        Assert.Empty(porta.Esperando);
        Assert.Equal("Ana", (await c.Sessao(default))!.Nome);
        Assert.Equal("FILME", await Http.GetStringAsync(c.Endereco(S, Qualidades.Original, 0)));
        Temporario.Apagar(f);
    }

    /// <summary>Quem foi aprovado como Bia não consegue pausar nem falar como se fosse outra pessoa.</summary>
    [Fact]
    public async Task ValeONomeAprovado()
    {
        var porta = new Portaria();
        using var s = new ServidorJunto { Portaria = porta, Aperto = q => q == "Bia" ? "disco" : null };
        s.Trocar(S, null);
        var recebidos = new List<Pedido>();
        s.Recebeu += recebidos.Add;
        var c = new ClienteJunto(Http, $"http://127.0.0.1:{s.Porta}", s.Senha) { Quem = "Bia", Passe = Portaria.NovoPasse() };
        await c.Bater(default);
        porta.Responder(c.Passe, true);
        await c.Pedir(new("Ana", "pausar", 1), default);
        Assert.Equal("Bia", Assert.Single(recebidos).Quem);
        Assert.Equal("disco", (await c.Andamento(-1, 0, "Ana", default)).Aperto);
        Assert.Equal(["Bia"], s.Vistos.Keys);
    }

    [Fact]
    public void RecusaEFecha()
    {
        var p = new Portaria();
        string A() => Portaria.NovoPasse();
        var um = A();
        Assert.True(p.Bater(um, "Zé").Espera);
        p.Responder(um, false);
        Assert.Contains("não deixou", p.Bater(um, "Zé").Motivo);
        // Se foi engano, pedir de novo volta a perguntar.
        Assert.True(p.Bater(um, "Zé").Espera);
        p.Responder(um, false);
        p.Bater(um, "Zé");
        var amiga = A();
        p.Bater(amiga, "Bia");
        p.Responder(amiga, true);
        var tres = A();
        p.Bater(tres, "X");
        p.Responder(tres, false);
        Assert.True(p.Fechada);
        Assert.Contains("não aceita mais", p.Bater(A(), "Novo").Motivo);
        Assert.True(p.Bater(amiga, "Bia").Ok);
        // Responder duas vezes não desfaz a primeira.
        p.Responder(amiga, false);
        Assert.Equal("Bia", p.Nome(amiga));
    }

    [Fact]
    public async Task FilaCurtaENomesUnicos()
    {
        var p = new Portaria { Paciencia = 0.3 };
        var passes = Enumerable.Range(0, Portaria.MaximoEsperando).Select(_ => Portaria.NovoPasse()).ToList();
        foreach (var x in passes) Assert.True(p.Bater(x, "Ana").Espera);
        Assert.Equal(["Ana", "Ana 2", "Ana 3", "Ana 4", "Ana 5"], p.Esperando.Select(v => v.Nome));
        Assert.False(p.Bater(Portaria.NovoPasse(), "Ana").Espera);
        await Task.Delay(500);
        // Quem desistiu de esperar some da fila e devolve o nome.
        Assert.Empty(p.Esperando);
        Assert.Equal("Ana", p.Bater(Portaria.NovoPasse(), "Ana").Nome);
        Assert.False(p.Bater("curto", "Ana").Espera);
        Assert.False(p.Bater(null, "Ana").Espera);
    }
}

