using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Playnator.Core;

/// <summary>
/// Pede ao roteador (UPnP) uma porta só para esta sessão, como os jogos fazem. Ajuda quando a rede do outro lado
/// é fechada. Se o roteador não aceitar, a ligação segue pelo caminho normal.
/// </summary>
public sealed partial class Roteador(HttpClient http, Uri controle, string servico, IPAddress local)
{
    [GeneratedRegex(@"(?im)^location:\s*(\S+)")] private static partial Regex Local();
    [GeneratedRegex(@"<serviceType>\s*(urn:schemas-upnp-org:service:WAN(?:IP|PPP)Connection:\d)\s*</serviceType>.*?<controlURL>\s*(.*?)\s*</controlURL>", RegexOptions.Singleline)] private static partial Regex Servico();
    [GeneratedRegex(@"<NewExternalIPAddress>\s*([\d.]+)\s*<")] private static partial Regex Externo();

    public IPAddress EnderecoLocal => local;

    public static async Task<Roteador?> Procurar(HttpClient http, IPEndPoint? onde = null)
    {
        try
        {
            using var u = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
            var pedido = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n");
            onde ??= new(IPAddress.Parse("239.255.255.250"), 1900);
            await u.SendAsync(pedido, onde);
            await u.SendAsync(pedido, onde);
            using var limite = new CancellationTokenSource(3000);
            while (true)
            {
                var r = await u.ReceiveAsync(limite.Token);
                if (!Uri.TryCreate(Local().Match(Encoding.ASCII.GetString(r.Buffer)).Groups[1].Value, UriKind.Absolute, out var onde2)) continue;
                // Só vale resposta que aponta para o próprio aparelho que respondeu.
                if (onde2.Scheme != "http" || onde2.Host != r.RemoteEndPoint.Address.ToString()) continue;
                var s = Servico().Match(await http.GetStringAsync(onde2, limite.Token));
                if (!s.Success || !Uri.TryCreate(onde2, s.Groups[2].Value, out var c) || c.Host != onde2.Host) continue;
                using var t = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                t.Connect(r.RemoteEndPoint.Address, 9);
                return new(http, c, s.Groups[1].Value, ((IPEndPoint)t.LocalEndPoint!).Address);
            }
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or HttpRequestException) { return null; }
    }

    async Task<string?> Pedir(string acao, string corpo)
    {
        try
        {
            using var limite = new CancellationTokenSource(2500);
            using var r = new HttpRequestMessage(HttpMethod.Post, controle);
            r.Headers.Add("SOAPAction", $"\"{servico}#{acao}\"");
            r.Content = new ByteArrayContent(Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{acao} xmlns:u=\"{servico}\">{corpo}</u:{acao}></s:Body></s:Envelope>"));
            r.Content.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
            using var x = await http.SendAsync(r, limite.Token);
            return x.IsSuccessStatusCode ? await x.Content.ReadAsStringAsync(limite.Token) : null;
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException) { return null; }
    }

    /// <summary>Abre a porta por algumas horas e devolve o endereço de fora. Null se o roteador recusou ou não tem endereço próprio na internet.</summary>
    public async Task<IPAddress?> Abrir(int porta)
    {
        if (await Pedir("GetExternalIPAddress", "") is not { } r || !IPAddress.TryParse(Externo().Match(r).Groups[1].Value, out var fora) || !NaInternet(fora)) return null;
        return await Pedir("AddPortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{porta}</NewExternalPort><NewProtocol>UDP</NewProtocol><NewInternalPort>{porta}</NewInternalPort><NewInternalClient>{local}</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>Playnator</NewPortMappingDescription><NewLeaseDuration>21600</NewLeaseDuration>") is null ? null : fora;
    }

    public Task Fechar(int porta) => Pedir("DeletePortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{porta}</NewExternalPort><NewProtocol>UDP</NewProtocol>");

    /// <summary>Endereços internos, inclusive os que a operadora divide entre clientes (100.64 a 100.127), não servem.</summary>
    public static bool NaInternet(IPAddress ip) => ip.GetAddressBytes() is [var a, var b, _, _]
        && !(a is 0 or 10 or 127 or >= 224 || a == 192 && b == 168 || a == 172 && b is >= 16 and < 32 || a == 169 && b == 254 || a == 100 && b is >= 64 and < 128);

    /// <summary>Acrescenta o endereço aberto à resposta que vai para o navegador.</summary>
    public static string Acrescentar(string sdp, IPAddress fora, int porta) =>
        sdp.Replace("a=end-of-candidates", $"a=candidate:77 1 UDP 1694498815 {fora} {porta} typ srflx raddr 0.0.0.0 rport 0\r\na=end-of-candidates");

    public static int? Porta(string sdp, IPAddress local) => sdp.Split('\n').Select(l => l.Trim().Split(' '))
        .Where(p => p.Length > 7 && p[0].StartsWith("a=candidate:") && p[4] == local.ToString() && p[7] == "host" && p[2].Equals("udp", StringComparison.OrdinalIgnoreCase))
        .Select(p => (int?)int.Parse(p[5])).FirstOrDefault();
}
