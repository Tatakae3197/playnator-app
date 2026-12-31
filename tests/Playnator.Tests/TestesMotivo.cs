using System.Net;
using Playnator.Core;
using Xunit;

public class MotivoTestes
{
    [Theory]
    [InlineData("placa", false, true, 1, 40, 5, Gargalo.PlacaDeLa)]
    [InlineData("disco", null, false, 1, 40, 0, Gargalo.DiscoDeLa)]
    [InlineData(null, false, true, 90, 40, 0, Gargalo.EsteComputador)]
    [InlineData(null, false, false, 90, 40, 0, Gargalo.Nada)]
    [InlineData(null, false, false, 8, 40, 0, Gargalo.Caminho)]
    [InlineData(null, true, false, 8, 40, 0, Gargalo.Internet)]
    [InlineData(null, true, false, 10, 40, 12, Gargalo.InternetDaqui)]
    [InlineData(null, true, false, 10, 40, 300, Gargalo.InternetDeLa)]
    [InlineData(null, null, false, 0, 0, 0, Gargalo.Internet)]
    public void AchaOCulpado(string? aperto, bool? direto, bool lento, double entre, double precisa, double minha, Gargalo g)
    {
        var s = new Sinais(aperto, direto, lento, entre, precisa, minha);
        Assert.Equal(g, Motivo.Achar(s));
        Assert.NotEqual("", Motivo.Curto(g, "Ana"));
        Assert.NotEqual("", Motivo.Longo(g, "Ana", s));
        Assert.DoesNotContain("(", Motivo.Longo(g, "Ana", s));
    }

    [Theory]
    [InlineData("2026-12-31T14:38:15.221656Z DEBUG iroh::_events::path::selected: remote=db44 network_path=Ip(192.0.2.2->192.0.2.2:36466) prev_network_path=None", true)]
    [InlineData("DEBUG iroh::_events::path::selected: remote=db44 network_path=Relay(https://use1-1.relay.iroh.network./, db44) prev_network_path=Ip(1.2.3.4)", false)]
    [InlineData("\u001b[2miroh::_events::path::selected\u001b[0m: \u001b[3mremote\u001b[0m\u001b[2m=\u001b[0mdb \u001b[3mnetwork_path\u001b[0m\u001b[2m=\u001b[0mIp(1.2.3.4)", true)]
    [InlineData("DEBUG iroh::_events::path::open: network_path=Relay(x)", null)]
    [InlineData("", null)]
    public void LeOCaminhoDoTunel(string linha, bool? direto) => Assert.Equal(direto, Motivo.Direto(linha));

    [Theory]
    [InlineData(0, 40, "Não consegui")]
    [InlineData(10, 40, "comprimido")]
    [InlineData(60, 40, "uma pessoa")]
    [InlineData(200, 40, "4 pessoas")]
    [InlineData(200, 0, "200 Mbps")]
    public void ContaDoEnvio(double minha, double precisa, string tem) => Assert.Contains(tem, Motivo.Envio(minha, precisa));

    [Fact]
    public async Task MedeAInternet()
    {
        using var http = new HttpClient();
        using var s = new ServidorJunto();
        var v = await Internet.Baixar(http, default, 1.2, $"http://127.0.0.1:{s.Porta}/{s.Senha}/teste?s=2");
        Assert.True(v > 100, v.ToString());

        using var l = new HttpListener();
        var porta = 20000 + Random.Shared.Next(20000);
        l.Prefixes.Add($"http://127.0.0.1:{porta}/");
        l.Start();
        _ = Task.Run(async () => { while (l.IsListening) { var c = await l.GetContextAsync(); _ = Task.Run(async () => { try { await c.Request.InputStream.CopyToAsync(Stream.Null); c.Response.Close(); } catch (HttpListenerException) { } }); } });
        var e = await Internet.Enviar(http, default, 1.2, $"http://127.0.0.1:{porta}/");
        Assert.True(e > 100, e.ToString());
        l.Stop();
        Assert.Equal(0, await Internet.Baixar(http, default, 0.5, "http://127.0.0.1:1/"));
    }
}
