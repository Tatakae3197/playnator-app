using System.Net;
using System.Net.Sockets;
using Playnator.Core;
using Xunit;
using Dns = Playnator.Core.Dns;

public class DnsTestes
{
    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(3, 0, false)]
    public async Task EntendeAResposta(byte erro, byte respostas, bool existe)
    {
        using var s = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        _ = Task.Run(async () =>
        {
            var p = await s.ReceiveAsync();
            var r = p.Buffer.ToArray();
            (r[2], r[3], r[7]) = (0x84, erro, respostas);
            await s.SendAsync(r, p.RemoteEndPoint);
        });
        Assert.Equal(existe, await Dns.Existe("um-dois.trycloudflare.com", (IPEndPoint)s.Client.LocalEndPoint!, 20000));
    }

    [Fact]
    public void MontaAPergunta() => Assert.Equal("1234000000010000000000000161036263640000010001", Convert.ToHexString(Dns.Pergunta("a.bcd", 0x1234)));
}
