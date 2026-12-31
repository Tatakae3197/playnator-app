using Playnator.Core;
using Xunit;

public class RelatoTestes
{
    static readonly string[] Nomes = ["Duna", "Duna Parte Dois", "MariaPC", "Maria"];

    [Theory]
    [InlineData("2026-12-31 10:19:03.123 arquivo: Error opening C:\\Users\\Maria\\Videos\\Duna Parte Dois (2024).mkv: No such file", "10:19:03 arquivo: Error opening [arquivo]: No such file")]
    [InlineData("OpenSubtitles: \"Duna\" 2024, pt-BR: 4 achadas", "OpenSubtitles: [texto] 2024, pt-BR: 4 achadas")]
    [InlineData("legenda 771 (Dune.Part.Two.2024.REPACK (4K)): escala 1.0010, atraso 0.2", "legenda 771: escala 1.0010, atraso 0.2")]
    [InlineData("cloudflared.exe: ERR https://abc-def.trycloudflare.com/0123456789abcdef0123456789abcdef/ falhou", "cloudflared.exe: ERR [link] falhou")]
    [InlineData("túnel: relay use1-1.relay.iroh.network 200.150.10.4:5512 e 2804:14c:5bb1:8a00::1 limit", "túnel: relay use1-1.relay.iroh.network [ip] e [ip] limit")]
    [InlineData("junto: playnator://endpointadnuimu4mwopk5p6muwackx3b6k4ddrbmofnpzrezt4hzdjdx7bouaibadaaaaqc6koae/00 x", "junto: [link] x")]
    [InlineData("erro: \\\\SERVIDOR\\filmes\\a.mkv", "erro: [arquivo]")]
    [InlineData("conta maria.silva+x@exemplo.com.br", "conta [e-mail]")]
    [InlineData("ao vivo: a conexão apertou, chegando 12.1 Mbps, guardado 0.30 s, de 28 para 9 Mbps", "ao vivo: a conexão apertou, chegando 12.1 Mbps, guardado 0.30 s, de 28 para 9 Mbps")]
    public void TiraOQueEPessoal(string entra, string sai) => Assert.Equal(sai, Relato.Limpar(entra, Nomes));

    [Fact]
    public void RegistroComecaPelosNomesLongos()
    {
        var r = Relato.Registro(["a", "abrindo duna parte dois", "de MariaPC, x " + new string('y', 20) + string.Concat(Enumerable.Repeat(" zz", 200))], [.. Nomes, "x", " "], 2);
        Assert.StartsWith("abrindo [nome]\nde [nome]PC, x yyyy".Replace("[nome]PC", "[nome]"), r);
        Assert.EndsWith("...", r);
    }

    [Fact]
    public void MontaSemFecharOQuadro()
    {
        var t = Relato.Tecnico(" Playnator 1.0.1 ", "```oi```");
        Assert.StartsWith("Playnator 1.0.1\n", t);
        Assert.Equal(2, t.Split("```").Length - 1);
    }
}
