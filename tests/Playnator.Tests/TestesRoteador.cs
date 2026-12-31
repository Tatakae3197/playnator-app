using System.Net;
using System.Net.Sockets;
using System.Text;
using Playnator.Core;
using Xunit;

public class RoteadorTestes
{
    [Fact]
    public async Task AbreEFechaAPorta()
    {
        using var web = new HttpListener();
        var porta = Livre();
        web.Prefixes.Add($"http://127.0.0.1:{porta}/");
        web.Start();
        var pedidos = new List<string>();
        _ = Task.Run(async () =>
        {
            while (web.IsListening)
            {
                var c = await web.GetContextAsync();
                var corpo = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
                lock (pedidos) pedidos.Add(c.Request.Headers["SOAPAction"] + corpo);
                var r = c.Request.HttpMethod == "GET"
                    ? "<root><service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><serviceId>x</serviceId><controlURL>/ctl</controlURL></service></root>"
                    : corpo.Contains("GetExternal") ? "<a><NewExternalIPAddress>200.1.2.3</NewExternalIPAddress></a>" : "<ok/>";
                await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(r));
                c.Response.Close();
            }
        });
        using var ssdp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        _ = Task.Run(async () =>
        {
            var p = await ssdp.ReceiveAsync();
            await ssdp.SendAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nLOCATION: http://127.0.0.1:{porta}/d.xml\r\n\r\n"), p.RemoteEndPoint);
        });
        using var http = new HttpClient();
        var r = await Roteador.Procurar(http, (IPEndPoint)ssdp.Client.LocalEndPoint!);
        Assert.NotNull(r);
        Assert.Equal("200.1.2.3", (await r.Abrir(50000))!.ToString());
        await r.Fechar(50000);
        lock (pedidos)
        {
            Assert.Contains(pedidos, p => p.Contains("#AddPortMapping") && p.Contains("<NewInternalPort>50000<") && p.Contains("<NewInternalClient>127.0.0.1<"));
            Assert.Contains(pedidos, p => p.Contains("#DeletePortMapping"));
        }
    }

    static int Livre() { using var t = new TcpListener(IPAddress.Loopback, 0); t.Start(); return ((IPEndPoint)t.LocalEndpoint).Port; }

    [Theory]
    [InlineData("200.1.2.3", true)]
    [InlineData("100.70.0.1", false)]
    [InlineData("192.168.0.2", false)]
    [InlineData("172.20.1.1", false)]
    public void ReconheceEnderecoDeInternet(string ip, bool sim) => Assert.Equal(sim, Roteador.NaInternet(IPAddress.Parse(ip)));

    [Fact]
    public void AcrescentaOCandidato()
    {
        const string sdp = "a=candidate:1 1 UDP 2122317823 192.168.0.5 61000 typ host\r\na=candidate:2 1 UDP 1686109951 200.1.2.3 7000 typ srflx raddr 0.0.0.0 rport 0\r\na=end-of-candidates\r\n";
        Assert.Equal(61000, Roteador.Porta(sdp, IPAddress.Parse("192.168.0.5")));
        Assert.Contains("200.1.2.3 61000 typ srflx", Roteador.Acrescentar(sdp, IPAddress.Parse("200.1.2.3"), 61000));
    }
}
