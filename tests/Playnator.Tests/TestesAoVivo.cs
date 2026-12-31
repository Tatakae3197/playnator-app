using Playnator.Core;
using Xunit;

public class TestesAoVivo
{
    [Fact]
    public void Taxas()
    {
        Assert.Equal(28, Transmissao.Taxa(1920, 1080, 60));
        Assert.InRange(Transmissao.Taxa(2560, 1440, 120), 60, 75);
        Assert.InRange(Transmissao.Taxa(3840, 2160, 120), 110, 130);
        var t = new Transmissao(120, 2560, 1440, true, 65);
        Assert.Equal(new(65, 0), t.Escolher(300));
        Assert.Equal(new(30, 0), t.Escolher(50));
        Assert.Equal(new(6, 1080), t.Escolher(10));
    }

    [Fact]
    public void PedidoSoAceitaOConhecido()
    {
        Assert.Equal(new PedidoVivo(200, 0, "avc,av1", true, "aac"), PedidoVivo.Criar(9999, -5, "avc,av1,avc,--x", true, "; del"));
        Assert.Equal("avc", PedidoVivo.Criar(5, 0, null, false, null).Codecs);
    }

    [Fact]
    public void FicaPertoDoAoVivo()
    {
        // Chega em tempo real, mas com 1 segundo acumulado: tem de encostar sem pular.
        var r = new RelogioVivo();
        double tempo = 9;
        for (var t = 10.0; t < 80; t += 0.1) { var (v, salto, baixar) = r.Passo(t, t, tempo); Assert.Null(salto); Assert.False(baixar); Assert.InRange(v, 0.98, 1.02); tempo += 0.1 * v; }
        Assert.InRange(80 - tempo, 0.2, 0.45);
        // Muito atrás: vai direto.
        Assert.Equal(100 - r.Alvo, r.Passo(100, 100, 95).Salto);
        r.Travou();
        Assert.True(r.Alvo > 0.35);
    }

    [Fact]
    public void ConexaoApertadaBaixa()
    {
        var r = new RelogioVivo();
        var pediu = 0;
        for (var t = 0.0; t < 10; t += 0.1) if (r.Passo(t, t * 0.8, t * 0.8 - 0.2, parado: true).Baixar) pediu++;
        Assert.InRange(pediu, 1, 3);
    }

    [Fact]
    public void AtrasoSemPararNaoBaixa()
    {
        // O começo chega adiantado e depois assenta 1 segundo atrás, com a imagem correndo normalmente.
        var r = new RelogioVivo();
        for (var t = 0.0; t < 60; t += 0.1) Assert.False(r.Passo(t, t < 2 ? t : t - 1, (t < 2 ? t : t - 1) - 0.2, parado: t < 1).Baixar);
    }

    [Theory]
    [InlineData(65, 8, 16.25)]
    [InlineData(20, 12, 9)]
    [InlineData(20, 30, 14)]
    [InlineData(4, 0, 2)]
    public void BaixaDeUmaVez(double taxa, double chegando, double nova) => Assert.Equal(nova, Transmissao.Baixar(taxa, chegando));
}
