namespace Playnator.Core;

/// <summary>
/// Diz quanto de um arquivo está vazio. Programas de torrent reservam o tamanho inteiro logo no começo, então um filme
/// que mal começou a baixar parece completo. Tocar um desses faria o player varrer o disco inteiro atrás do filme.
/// </summary>
public static class Integridade
{
    const int Bloco = 16 * 1024;

    /// <summary>
    /// Arquivo que só existe no OneDrive ou parecido: ler qualquer pedaço faria o Windows baixar o filme inteiro.
    /// </summary>
    public static bool NaNuvem(string caminho)
    {
        // Offline, baixar ao abrir e baixar ao ler.
        try { return ((int)File.GetAttributes(caminho) & (0x1000 | 0x40000 | 0x400000)) != 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Todo formato de vídeo começa com bytes que não são texto. Um arquivo só de texto com nome de filme pode ser uma lista
    /// de endereços, que faria o motor abrir coisas na rede sem ninguém pedir.
    /// </summary>
    public static bool NaoEVideo(string caminho)
    {
        var b = new byte[512];
        using var f = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var n = f.ReadAtLeast(b, b.Length, false);
        return !b.AsSpan(0, n).ContainsAnyInRange((byte)0, (byte)8) && !b.AsSpan(0, n).ContainsAnyInRange((byte)14, (byte)31);
    }

    /// <summary>De 0, inteiro, a 1, vazio. Lê só amostras espalhadas: um filme de verdade não tem nenhuma toda zerada.</summary>
    public static double Vazio(string caminho)
    {
        if (NaNuvem(caminho)) return 0;
        using var a = File.OpenHandle(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.RandomAccess);
        var tamanho = RandomAccess.GetLength(a);
        if (tamanho < 200 * Bloco) return 0;
        var primeira = Medir(64);
        // Só gasta mais leituras com quem já parece ter falhas.
        return primeira == 0 ? 0 : Medir(400);

        double Medir(int amostras)
        {
            var b = new byte[Bloco];
            var vazias = 0;
            for (var i = 0; i < amostras; i++)
            {
                var n = RandomAccess.Read(a, b, (long)((i + 0.5) / amostras * (tamanho - Bloco)));
                if (n > 0 && !b.AsSpan(0, n).ContainsAnyExcept((byte)0)) vazias++;
            }
            return (double)vazias / amostras;
        }
    }

    public static bool Incompleto(double vazio) => vazio >= 0.01;
    /// <summary>Falta tanto que não há filme para ver.</summary>
    public static bool Perdido(double vazio) => vazio >= 0.4;

    public static string Falta(double vazio) => vazio >= 0.95 ? "quase tudo" : $"cerca de {Math.Max(1, Math.Round(vazio * 100)):0}%";
}
