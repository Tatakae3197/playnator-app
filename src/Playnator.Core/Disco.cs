using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Playnator.Core;

/// <summary>
/// Quanto o disco do filme aguenta. Um pendrive lento lê pouco mais que o filme pede: sem este cuidado, cada pessoa
/// que entra tomaria a leitura de quem convidou, e a imagem engasgaria para todos.
/// </summary>
public static class Disco
{
    /// <summary>Daqui para cima o disco não é o gargalo, e nada é dosado.</summary>
    public const double Folgado = 200;

    /// <summary>
    /// Leitura real em MB por segundo, sem a memória do Windows, em seis pontos do filme. Leva no máximo um segundo e pouco.
    /// Zero quando não deu para medir.
    /// </summary>
    public static double Velocidade(string caminho)
    {
        const int Pedaco = 1 << 20, Setor = 4096;
        if (Integridade.NaNuvem(caminho)) return 0;
        // 0x20000000 é a leitura direta do Windows, que exige memória e posição alinhadas ao setor.
        using var a = File.OpenHandle(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, (FileOptions)0x20000000);
        var tamanho = RandomAccess.GetLength(a);
        if (tamanho < 64L * Pedaco) return 0;
        var memoria = GC.AllocateUninitializedArray<byte>(Pedaco + Setor, pinned: true);
        var sobra = (int)(Marshal.UnsafeAddrOfPinnedArrayElement(memoria, 0) % Setor);
        var b = memoria.AsMemory(sobra == 0 ? 0 : Setor - sobra, Pedaco);
        var t = Stopwatch.StartNew();
        long lidos = 0;
        for (var ponto = 0; ponto < 6 && t.Elapsed.TotalSeconds < 1.2; ponto++)
        {
            var onde = (long)((ponto + 0.5) / 6 * (tamanho - 8L * Pedaco)) / Pedaco * Pedaco;
            for (var i = 0; i < 4 && t.Elapsed.TotalSeconds < 1.2; i++) lidos += RandomAccess.Read(a, b.Span, onde + (long)i * Pedaco);
        }
        return lidos / 1e6 / Math.Max(1e-4, t.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// Quantas pessoas cabem além de quem convidou. Guarda um quinto do disco de folga e, para quem convidou, uma vez e
    /// meia a média do filme, porque cenas agitadas passam da média.
    /// </summary>
    /// <param name="disco">MB por segundo.</param>
    /// <param name="filme">Média do filme, em Mbps.</param>
    public static int Pessoas(double disco, double filme) => disco <= 0 || filme <= 0 ? ServidorJunto.MaximoDeEnvios
        : (int)Math.Clamp(Math.Floor((disco * 0.8 - filme / 8 * 1.5) / (filme / 8 * 1.2)), 1, ServidorJunto.MaximoDeEnvios);

    /// <summary>Bytes por segundo que os convidados podem tirar do disco, somados. Zero é sem limite.</summary>
    public static double ParaOsOutros(double disco, double filme) => disco <= 0 || filme <= 0 || disco >= Folgado ? 0
        : Math.Max(filme / 8 * 1.2, disco * 0.8 - filme / 8 * 1.5) * 1e6;

    /// <summary>Mesmo sozinho, este filme vai engasgar neste disco.</summary>
    public static bool Lento(double disco, double filme) => disco > 0 && filme > 0 && disco < filme / 8 * 1.4;
    /// <summary>Sozinho vai bem, mas com alguém junto pode engasgar.</summary>
    public static bool Justo(double disco, double filme) => disco > 0 && filme > 0 && disco < filme / 8 * 3;
}
