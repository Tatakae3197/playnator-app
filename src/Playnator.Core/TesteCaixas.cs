namespace Playnator.Core;

/// <summary>Som de teste que passa por uma caixa de cada vez, na ordem em que elas cercam a pessoa.</summary>
public static class TesteCaixas
{
    const int Taxa = 48000;
    public const double Passo = 2;

    static readonly (uint Bit, string Nome)[] Volta =
    [
        (0x1, "Frente esquerda"), (0x4, "Centro"), (0x2, "Frente direita"), (0x400, "Lado direito"), (0x20, "Atrás à direita"),
        (0x100, "Atrás no meio"), (0x10, "Atrás à esquerda"), (0x200, "Lado esquerdo"), (0x8, "Subwoofer"),
    ];

    /// <summary>Canais na ordem do teste, com a posição de cada um dentro do áudio.</summary>
    public static List<(int Canal, string Nome)> Ordem(int canais, uint mascara)
    {
        // O áudio guarda os canais em ordem crescente de bit.
        var bits = Enumerable.Range(0, 32).Select(b => 1u << b).Where(b => (mascara & b) != 0).Take(canais).ToList();
        var l = Volta.Where(v => bits.Contains(v.Bit)).Select(v => (bits.IndexOf(v.Bit), v.Nome)).ToList();
        for (var i = 0; i < canais; i++) if (l.All(x => x.Item1 != i)) l.Add((i, $"Caixa {i + 1}"));
        return l;
    }

    public static string Nome(int canais, uint mascara) => (canais, (mascara & 8) != 0) switch
    {
        (1, _) => "um canal", (2, _) => "dois canais", (5, false) => "5.0", (6, true) => "5.1", (7, false) => "7.0", (8, true) => "7.1", _ => $"{canais} canais",
    };

    public static byte[] Wav(int canais, uint mascara)
    {
        var ordem = Ordem(canais, mascara);
        var (porPasso, tocando) = ((int)(Taxa * Passo), (int)(Taxa * 1.6));
        var dados = porPasso * ordem.Count * canais * 2;
        using var m = new MemoryStream(68 + dados);
        using var w = new BinaryWriter(m);
        w.Write("RIFF"u8); w.Write(60 + dados); w.Write("WAVEfmt "u8); w.Write(40);
        w.Write((ushort)0xFFFE); w.Write((ushort)canais); w.Write(Taxa); w.Write(Taxa * canais * 2); w.Write((ushort)(canais * 2)); w.Write((ushort)16);
        w.Write((ushort)22); w.Write((ushort)16); w.Write(mascara); w.Write(new Guid("00000001-0000-0010-8000-00aa00389b71").ToByteArray());
        w.Write("data"u8); w.Write(dados);
        var sorte = new Random(1);
        foreach (var (canal, nome) in ordem)
        {
            double suave = 0;
            for (var i = 0; i < porPasso; i++)
            {
                double v = 0;
                if (i < tocando)
                {
                    // Chiado macio, fácil de localizar. No subwoofer, só um grave.
                    suave += 0.15 * (sorte.NextDouble() * 2 - 1 - suave);
                    v = nome == "Subwoofer" ? 0.25 * Math.Sin(2 * Math.PI * 50 * i / Taxa) : suave * 0.6;
                    v *= Math.Min(1, Math.Min(i, tocando - i) / (Taxa * 0.08));
                }
                for (var c = 0; c < canais; c++) w.Write(c == canal ? (short)(Math.Clamp(v, -1, 1) * 32767) : (short)0);
            }
        }
        return m.ToArray();
    }
}
