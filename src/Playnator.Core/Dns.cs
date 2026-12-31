using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Playnator.Core;

/// <summary>
/// Pergunta de DNS feita direto ao servidor que manda no domínio. Os DNS comuns guardam por muitos minutos
/// a resposta "não existe": perguntar a eles um segundo antes da hora estragaria o endereço para nós.
/// </summary>
public static class Dns
{
    public static byte[] Pergunta(string nome, ushort id)
    {
        var b = new List<byte> { (byte)(id >> 8), (byte)id, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var p in nome.Split('.')) { b.Add((byte)p.Length); b.AddRange(Encoding.ASCII.GetBytes(p)); }
        b.AddRange([0, 0, 1, 0, 1]);
        return [.. b];
    }

    /// <summary>Resposta certa, sem erro e com pelo menos um endereço.</summary>
    public static bool Existe(byte[] r, ushort id) => r.Length > 12 && r[0] == id >> 8 && r[1] == (byte)id && (r[2] & 0x80) != 0 && (r[3] & 15) == 0 && (r[6] << 8 | r[7]) > 0;

    /// <summary>Null quando ninguém respondeu, por exemplo se a rede bloqueia esse tipo de pergunta.</summary>
    public static async Task<bool?> Existe(string nome, IPEndPoint servidor, int ms = 2000)
    {
        try
        {
            using var u = new UdpClient(servidor.AddressFamily);
            u.Connect(servidor);
            var id = (ushort)Random.Shared.Next(65536);
            await u.SendAsync(Pergunta(nome, id));
            using var limite = new CancellationTokenSource(ms);
            return Existe((await u.ReceiveAsync(limite.Token)).Buffer, id);
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException) { return null; }
    }
}
