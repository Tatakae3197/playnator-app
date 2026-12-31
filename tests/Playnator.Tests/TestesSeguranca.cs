using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Playnator.Core;
using Xunit;

public class SegurancaTestes
{
    static Sessao S => new(Sessao.Atual, "a", "Ana", 1, "t", 1, 100, 1080, 0, false, 0);

    static async Task<string> Cru(int porta, byte[] dados, int ms = 400)
    {
        using var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, porta);
        var s = c.GetStream();
        var b = new byte[4096];
        using var t = new CancellationTokenSource(ms);
        try { await s.WriteAsync(dados, t.Token); var n = await s.ReadAsync(b, t.Token); return Encoding.Latin1.GetString(b, 0, n); }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException) { return ""; }
    }

    /// <summary>Milhares de pedidos tortos: o servidor não pode cair, responder sem senha nem entregar outro arquivo.</summary>
    [Fact]
    public async Task PedidosTortosNaoDerrubam()
    {
        var c = Path.GetTempFileName();
        File.WriteAllText(c, "FILME");
        using var s = new ServidorJunto { Pagina = Encoding.UTF8.GetBytes("PAGINA"), Sinalizar = _ => throw new InvalidOperationException() };
        s.Trocar(S, c);
        var r = new Random(11);
        string[] rotas = ["", "sessao", "andamento?desde=99999999999999999999", "andamento?desde=-1&desde=-1", "filme/1", "filme/2", "filme/../../etc/passwd", "filme/1/..%2f..", "web/1?mbps=NaN&altura=-1e400&inicio=x", "menor/1", "vivo/1?codecs=%", "vaga?quem=%E2%80%AE", "vaga", "teste?s=1e9", "pedido", "sinal", "convite", "legenda", "%00", "%"];
        string[] campos = ["Range: bytes=-", "Range: bytes=9999999999999999999999-", "Range: bytes=5-2", "Range: bytes=a-b", "Content-Length: -5", "Content-Length: 99999999999", "Content-Length: 3", "Cdn-Loop: x", ": :", "\0\0"];
        await Parallel.ForEachAsync(Enumerable.Range(0, 1500), new ParallelOptions { MaxDegreeOfParallelism = 24 }, async (i, _) =>
        {
            string pedido;
            lock (r) pedido = $"{(r.Next(4) == 0 ? "POST" : r.Next(6) == 0 ? "HEAD" : "GET")} /{(r.Next(3) == 0 ? "senhaerrada" : s.Senha)}/{rotas[r.Next(rotas.Length)]} HTTP/1.1\r\n{campos[r.Next(campos.Length)]}\r\n{campos[r.Next(campos.Length)]}\r\n\r\n{(r.Next(2) == 0 ? "{\"quem\":null,\"acao\":[1]}" : "\u00ff\u00fe")}";
            var resposta = await Cru(s.Porta, Encoding.Latin1.GetBytes(pedido), 60);
            if (pedido.Contains("senhaerrada")) Assert.True(resposta == "" || resposta.StartsWith("HTTP/1.1 404"), resposta);
        });
        for (var i = 0; i < 200; i++) { var lixo = new byte[r.Next(1, 9000)]; r.NextBytes(lixo); await Cru(s.Porta, lixo, 5); }
        using var http = new HttpClient();
        Assert.Equal("FILME", await http.GetStringAsync($"http://127.0.0.1:{s.Porta}/{s.Senha}/filme/1"));
        Temporario.Apagar(c);
    }

    [Fact]
    public async Task ConexaoMudaEDesligada()
    {
        using var s = new ServidorJunto { Silencio = 0.4 };
        using var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, s.Porta);
        var t = Stopwatch.StartNew();
        Assert.Equal(0, await c.GetStream().ReadAsync(new byte[1]));
        Assert.InRange(t.Elapsed.TotalSeconds, 0.2, 3.0);
    }

    [Fact]
    public async Task PaginaNaoContaOEndereco()
    {
        using var s = new ServidorJunto { Pagina = [65] };
        using var http = new HttpClient();
        using var r = await http.GetAsync($"http://127.0.0.1:{s.Porta}/{s.Senha}/");
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Theory]
    [InlineData("Ana Clara 🎬", "Ana Clara 🎬")]
    [InlineData("  Ana\r\nJoão\t ", "AnaJoão")]
    [InlineData("exe.\u202Efdp", "exe.fdp")]
    [InlineData("\u200B\u200B", "")]
    [InlineData(null, "")]
    public void NomesLimpos(string? entra, string sai) => Assert.Equal(sai, Nomes.Limpo(entra, 40));

    [Fact]
    public void ListaDisfarcadaDeFilme()
    {
        var c = Path.GetTempFileName();
        void Com(params byte[] b) => File.WriteAllBytes(c, b);
        Com([.. "#EXTM3U\n\\\\servidor\\pasta\\x\n"u8]); Assert.True(Integridade.NaoEVideo(c));
        Com([.. "# mpv EDL v0\nhttp://x/y\n"u8]); Assert.True(Integridade.NaoEVideo(c));
        Com(); Assert.True(Integridade.NaoEVideo(c));
        Com(0x1A, 0x45, 0xDF, 0xA3, 0x40, 0x41); Assert.False(Integridade.NaoEVideo(c)); // mkv
        Com([0, 0, 0, 0x20, .. "ftypisom"u8]); Assert.False(Integridade.NaoEVideo(c)); // mp4
        Com([.. "RIFF"u8, 0x24, 0x10, 0, 0, .. "AVI LIST"u8]); Assert.False(Integridade.NaoEVideo(c));
        Temporario.Apagar(c);
        foreach (var f in Directory.EnumerateFiles(Media(), "*.m*")) Assert.False(Integridade.NaoEVideo(f));
    }

    static string Media([System.Runtime.CompilerServices.CallerFilePath] string aqui = "") => Path.Combine(Path.GetDirectoryName(aqui)!, "..", "media");

    [Fact]
    public void InstaladorTrocadoNaoAbre()
    {
        var c = Path.GetTempFileName();
        File.WriteAllBytes(c, [1, 2, 3]);
        var m = new Manifesto("1.0.1", "x.exe", 3, Convert.ToHexStringLower(SHA256.HashData([1, 2, 3])));
        using (var f = Atualizador.Travar(c, m)) Assert.NotNull(f);
        File.WriteAllBytes(c, [1, 2, 4]);
        Assert.Null(Atualizador.Travar(c, m));
        Temporario.Apagar(c);
    }
}
