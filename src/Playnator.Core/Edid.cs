namespace Playnator.Core;

/// <summary>Lê do monitor o brilho máximo que ele mesmo declara em HDR.</summary>
public static class Edid
{
    public static double? BrilhoMaximo(byte[] e)
    {
        for (var bloco = 128; bloco + 128 <= e.Length; bloco += 128)
        {
            if (e[bloco] != 0x02) continue; // extensão CTA-861
            var fim = bloco + Math.Min((int)e[bloco + 2], 127);
            for (var i = bloco + 4; i < fim;)
            {
                int tipo = e[i] >> 5, n = e[i] & 0x1F;
                // Tipo 7, código 6: dados estáticos de HDR. O quarto byte é o brilho máximo.
                if (tipo == 7 && n >= 4 && i + 4 < fim && e[i + 1] == 6 && e[i + 4] > 0) return Math.Round(50 * Math.Pow(2, e[i + 4] / 32.0));
                i += n + 1;
            }
        }
        return null;
    }

    /// <summary>A calibração do Windows promete bem mais do que a tela declara?</summary>
    public static bool Exagerada(double calibrado, double? declarado) => declarado is { } d && calibrado > d * 1.6;
}
