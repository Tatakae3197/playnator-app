using Playnator.Core;
using Xunit;

public class TestesCaixas
{
    [Fact]
    public void OrdemDaVolta()
    {
        Assert.Equal(["Frente esquerda", "Centro", "Frente direita", "Lado direito", "Atrás à direita", "Atrás à esquerda", "Lado esquerdo", "Subwoofer"],
            TesteCaixas.Ordem(8, 0x63F).Select(x => x.Nome));
        Assert.Equal([0, 2, 1, 7, 5, 4, 6, 3], TesteCaixas.Ordem(8, 0x63F).Select(x => x.Canal));
        Assert.Equal(["Frente esquerda", "Frente direita", "Caixa 3"], TesteCaixas.Ordem(3, 0x3).Select(x => x.Nome));
        Assert.Equal(["5.1", "5.1", "7.1", "5.0", "dois canais"], new[] { (6, 0x3Fu), (6, 0x60Fu), (8, 0x63Fu), (5, 0x37u), (2, 3u) }.Select(x => TesteCaixas.Nome(x.Item1, x.Item2)));
    }

    [Theory, InlineData(6, 0x60F), InlineData(8, 0x63F)]
    public void SoUmaCaixaPorVez(int canais, uint mascara)
    {
        var b = TesteCaixas.Wav(canais, mascara);
        Assert.Equal(b.Length - 8, BitConverter.ToInt32(b, 4));
        Assert.Equal(b.Length - 68, BitConverter.ToInt32(b, 64));
        var quadros = (int)(48000 * TesteCaixas.Passo);
        var ordem = TesteCaixas.Ordem(canais, mascara);
        for (var p = 0; p < ordem.Count; p++)
            for (var c = 0; c < canais; c++)
            {
                var maior = 0;
                for (var i = 0; i < quadros; i++) maior = Math.Max(maior, Math.Abs((int)BitConverter.ToInt16(b, 68 + ((p * quadros + i) * canais + c) * 2)));
                Assert.Equal(c == ordem[p].Canal, maior > 0);
                Assert.True(maior < 20000);
            }
    }
}
