using Playnator.Core;
using Xunit;

public class FrequenciaTestes
{
    const double Cinema = 24000.0 / 1001;

    [Theory]
    [InlineData(new[] { 48, 60, 75, 100, 120, 144, 165, 180 }, 120)]
    [InlineData(new[] { 60, 120 }, 120)]
    [InlineData(new[] { 60, 119, 120 }, 119)]      // prefere o mais exato
    [InlineData(new[] { 60, 144 }, 144)]
    [InlineData(new[] { 23, 24, 30, 50, 59, 60 }, 23)] // TV de 60 Hz
    [InlineData(new[] { 24, 60 }, 24)]
    [InlineData(new[] { 60, 165 }, 165)]           // sem múltiplo, a maior
    [InlineData(new[] { 60 }, 60)]
    [InlineData(new[] { 0, 1, 60 }, 60)]
    public void Filme23976(int[] modos, int esperado) => Assert.Equal(esperado, Frequencia.Escolher(Cinema, modos));

    [Theory]
    [InlineData(25.0, 50)]
    [InlineData(24.0, 120)]
    [InlineData(60000.0 / 1001, 119)]
    [InlineData(30000.0 / 1001, 119)]
    public void OutrasTaxas(double fps, int esperado) =>
        Assert.Equal(esperado, Frequencia.Escolher(fps, new[] { 24, 50, 60, 119, 120 }));

    [Theory]
    [InlineData(0.0)]
    [InlineData(double.NaN)]
    [InlineData(1000.0)]
    public void TaxaInvalidaNaoMexe(double fps) => Assert.Null(Frequencia.Escolher(fps, new[] { 60, 120 }));

    [Fact]
    public void ExatoSoEm11988()
    {
        Assert.True(Frequencia.Exato(Cinema, Frequencia.Exata(119)));
        Assert.False(Frequencia.Exato(Cinema, 120));
        Assert.True(Frequencia.Exato(24, 120));
    }

    [Fact]
    public void BrilhoDoMonitor()
    {
        var e = new byte[256];
        e[128] = 2; e[130] = 20;
        new byte[] { 0x23, 9, 7, 7, 0xE6, 6, 5, 1, 115, 96, 0 }.CopyTo(e, 132); // outro bloco antes do de HDR
        Assert.Equal(604, Edid.BrilhoMaximo(e));
        Assert.True(Edid.Exagerada(4200, 604));
        Assert.False(Edid.Exagerada(728, 604));
        Assert.Null(Edid.BrilhoMaximo(new byte[128]));
    }

    [Fact] public void SemModosNaoMexe() => Assert.Null(Frequencia.Escolher(Cinema, []));
}

public class FaixasTestes
{
    static Faixa A(int id, string? idioma, bool padrao = false, string? titulo = null, string codec = "truehd", string? perfil = null, int canais = 8) =>
        new() { Id = id, Tipo = "audio", Idioma = idioma, Padrao = padrao, Titulo = titulo, Codec = codec, Perfil = perfil, Canais = canais };
    static Faixa L(int id, string? idioma, bool forcada = false, string? titulo = null, bool externa = false) =>
        new() { Id = id, Tipo = "sub", Idioma = idioma, Forcada = forcada, Titulo = titulo, Externa = externa };

    [Fact]
    public void Nomes()
    {
        Assert.Equal("Inglês, TrueHD Atmos 7.1", Faixas.Nome(A(1, "eng", perfil: "Dolby TrueHD + Dolby Atmos")));
        Assert.Equal("Inglês, DTS-HD MA 5.1", Faixas.Nome(A(1, "en", codec: "dts", perfil: "DTS-HD MA", canais: 6)));
        Assert.Equal("Inglês, Dolby Digital 2.0, comentários", Faixas.Nome(A(1, "eng", titulo: "Director Commentary", codec: "ac3", canais: 2)));
        Assert.Equal("Português (Brasil), só letreiros", Faixas.Nome(L(1, "pt-BR", forcada: true)));
        Assert.Equal("Português (Portugal)", Faixas.Nome(L(1, "por", titulo: "Portuguese (Iberian)")));
        Assert.Equal("Português", Faixas.Nome(L(1, "por")));
        Assert.Equal("Idioma desconhecido", Faixas.Nome(L(1, null)));
    }

    [Fact]
    public void AudioOriginal()
    {
        Assert.Equal(2, Faixas.EscolherAudio([A(1, "eng", titulo: "Commentary"), A(2, "jpn")])!.Id);
        Assert.Equal(1, Faixas.EscolherAudio([A(1, "eng"), A(2, "por", padrao: true)])!.Id);
        Assert.Equal(1, Faixas.EscolherAudio([A(1, "por", padrao: true), A(2, "eng")])!.Id); // filme nacional
        Assert.Null(Faixas.EscolherAudio([]));
    }

    [Fact]
    public void LegendaIgnoraLetreiros()
    {
        var ingles = A(1, "eng");
        Assert.Equal(3, Faixas.EscolherLegenda([L(1, "eng"), L(2, "por", forcada: true), L(3, "por")], ingles)!.Id);
        Assert.Equal(3, Faixas.EscolherLegenda([L(1, "pt-PT"), L(2, "por"), L(3, "pt-BR")], ingles)!.Id);
        Assert.Equal(4, Faixas.EscolherLegenda([L(3, "pt-BR"), L(4, "por", externa: true)], ingles)!.Id);
        Assert.Null(Faixas.EscolherLegenda([L(1, "eng")], ingles));
    }

    [Fact]
    public void AudioEmPortuguesSoComLetreiros()
    {
        var dublado = A(1, "por");
        Assert.Equal(2, Faixas.EscolherLegenda([L(1, "por"), L(2, "por", forcada: true)], dublado)!.Id);
        Assert.Null(Faixas.EscolherLegenda([L(1, "por")], dublado));
    }
}
