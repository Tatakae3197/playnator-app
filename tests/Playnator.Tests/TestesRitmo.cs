using Playnator.Core;
using Xunit;

public class RitmoTestes
{
    /// <summary>Simula um gargalo com fila e atraso, sem relógio de verdade.</summary>
    [Theory]
    [InlineData(300, 0.02)]
    [InlineData(100, 0.05)]
    [InlineData(20, 0.03)]
    public void EncontraAVelocidadeDaConexao(double mbps, double ida)
    {
        double t = 0, livre = 0;
        var r = new Ritmo(() => t);
        var chegadas = new Queue<(double Quando, long Total)>();
        long total = 0, visto = 0, marca = 0;
        double ultimo = 0, conta = 0;
        for (; t < 12; t += 0.0005)
        {
            if (t > 6 && marca == 0) marca = visto;
            while (r.Espera(16384) == 0)
            {
                r.Saiu(16384);
                livre = Math.Max(livre, t) + 16384 * 8 / (mbps * 1e6);
                chegadas.Enqueue((livre + ida / 2, total += 16384));
            }
            while (chegadas.TryPeek(out var c) && c.Quando <= t) { chegadas.Dequeue(); (visto, ultimo) = (c.Total, c.Quando); }
            if (visto > 0 && t - conta > 0.025) { conta = t; r.Chegou(visto, ultimo, t - ultimo); }
        }
        var vazao = (visto - marca) * 8 / 6.0 / 1e6;
        Assert.InRange(vazao, mbps * 0.8, mbps * 1.01);
        Assert.True(livre - t < 0.25, $"fila de {livre - t:0.00} s");
    }

    /// <summary>A conexão cai para 1 Mbps por 6 segundos e volta. O envio precisa voltar junto.</summary>
    [Fact]
    public void VoltaDepoisDeUmaQueda()
    {
        double t = 0, livre = 0, ultimo = 0, conta = 0;
        var r = new Ritmo(() => t);
        var chegadas = new Queue<(double Quando, long Total)>();
        long total = 0, visto = 0, marca = 0;
        for (; t < 25; t += 0.0005)
        {
            var mbps = t is > 6 and < 12 ? 1.0 : 100;
            if (t > 18 && marca == 0) marca = visto;
            for (int n; r.Espera(n = r.Pedaco) == 0;)
            {
                r.Saiu(n);
                livre = Math.Max(livre, t) + n * 8 / (mbps * 1e6);
                chegadas.Enqueue((livre + 0.02, total += n));
            }
            while (chegadas.TryPeek(out var c) && c.Quando <= t) { chegadas.Dequeue(); (visto, ultimo) = (c.Total, c.Quando); }
            if (visto > 0 && t - conta > 0.025) { conta = t; r.Chegou(visto, ultimo, t - ultimo); }
        }
        Assert.InRange((visto - marca) * 8 / 7.0 / 1e6, 70, 101);
    }
}
