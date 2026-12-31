namespace Playnator.Core;

/// <summary>
/// Como um fundo é montado. Listas de (posição de 0 a 1, quanto de 0 a 1), com transição macia entre os pontos.
/// </summary>
/// <param name="Aparece">Quanto da imagem aparece, do alto ao fim da área dela.</param>
/// <param name="Lado">Escuro que protege o texto, da esquerda para a direita.</param>
/// <param name="Alto">Escuro no alto, atrás dos botões: quanto, e até onde ele vai em relação à área da imagem.</param>
/// <param name="Forca">Força da luz que a cor do filme joga na sala.</param>
public sealed record Receita((double Em, double Quanto)[] Aparece, (double Em, double Quanto)[] Lado, (double Quanto, double Ate) Alto, double Forca)
{
    public static readonly Receita Sala = new([], [], default, 0.34);
    public static readonly Receita Destaque = new([(0, 1), (0.42, 1), (1, 0)], [(0, 0.9), (0.72, 0), (1, 0)], (0.72, 0.26), 0.34);
    public static readonly Receita Ficha = new([(0, 0.38), (1, 0)], [], default, 0.2);
    public static readonly Receita Colecao = new([(0, 0.4), (0.8, 0)], [], default, 0.2);
}

/// <summary>
/// Pinta o fundo de uma tela inteira: a imagem do filme se desfaz na sala escura, acesa pela cor dele. Sai opaco, com um
/// granulado que ninguém vê, porque um degradê escuro feito com camadas transparentes mostra faixas.
/// </summary>
public static class Pintura
{
    /// <summary>A cor da sala, em azul, verde e vermelho.</summary>
    public static readonly (byte B, byte G, byte R) Sala = (12, 10, 10);

    static double Ler((double Em, double Quanto)[] p, double x)
    {
        if (p.Length == 0) return 0;
        for (var i = 1; i < p.Length; i++)
            if (x < p[i].Em) return p[i - 1].Quanto + (p[i].Quanto - p[i - 1].Quanto) * Macio((x - p[i - 1].Em) / (p[i].Em - p[i - 1].Em));
        return p[^1].Quanto;
    }

    /// <summary>Começa e termina devagar, para o olho não achar a linha onde o escuro começa.</summary>
    static double Macio(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <param name="foto">Pontos em azul, verde, vermelho e um byte sem uso, ou null para só a luz.</param>
    /// <param name="area">Altura que a imagem ocupa, a partir do alto. Ela cobre a área inteira, centrada na largura.</param>
    public static byte[] Montar(byte[]? foto, int fl, int fa, int l, int a, int area, (byte B, byte G, byte R) luz, Receita r)
    {
        var saida = new byte[l * a * 4];
        var lado = new float[l];
        var longe = new float[l];
        for (var x = 0; x < l; x++)
        {
            lado[x] = (float)Ler(r.Lado, (double)x / l);
            var d = ((x + 0.5) / l - 0.72) / 0.95;
            longe[x] = (float)(d * d);
        }
        var escala = foto is null ? 1 : Math.Max((double)l / fl, (double)area / fa);
        var sobra = (fl * escala - l) / 2;
        // De onde sai cada coluna na foto, uma vez só.
        var (coluna, fracao) = (new int[l], new float[l]);
        for (var x = 0; x < l && foto is not null; x++)
        {
            var fx = Math.Clamp((x + 0.5 + sobra) / escala - 0.5, 0, fl - 1.001);
            (coluna[x], fracao[x]) = (Math.Max(0, (int)fx) * 4, (float)(fx - (int)fx));
        }
        Parallel.For(0, a, y =>
        {
            var baixo = (y + 0.5) / a / 1.15;
            var dy = (float)(baixo * baixo);
            var v = (float)y / Math.Max(1, area);
            var aparece = foto is null || y >= area ? 0 : (float)Ler(r.Aparece, v);
            var alto = r.Alto.Ate > 0 && v < r.Alto.Ate ? (float)(r.Alto.Quanto * (1 - Macio(v / r.Alto.Ate))) : 0;
            var fy = foto is null ? 0 : Math.Clamp((y + 0.5) / escala - 0.5, 0, Math.Max(0, fa - 1.001));
            var (y0, ty) = ((int)fy * fl * 4, (float)(fy - (int)fy));
            var y1 = Math.Min((int)fy + 1, fa - 1) * fl * 4;
            var o = y * l * 4;
            var sorte = (uint)y * 2654435761u | 1;
            for (var x = 0; x < l; x++, o += 4)
            {
                var claro = (float)r.Forca * Math.Max(0, 1 - MathF.Sqrt(longe[x] + dy));
                var b = Sala.B + (luz.B - Sala.B) * claro;
                var g = Sala.G + (luz.G - Sala.G) * claro;
                var v0 = Sala.R + (luz.R - Sala.R) * claro;
                if (aparece > 0)
                {
                    var escuro = 1 - (1 - lado[x]) * (1 - alto);
                    var (c, tx) = (coluna[x], fracao[x]);
                    var d = Math.Min(4, (fl - 1) * 4 - c);
                    float Cor(int k)
                    {
                        float p = foto![y0 + c + k], q = foto[y0 + c + d + k], s = foto[y1 + c + k], t = foto[y1 + c + d + k];
                        p += (q - p) * tx; s += (t - s) * tx;
                        return p + (s - p) * ty;
                    }
                    b += (Cor(0) * (1 - escuro) + Sala.B * escuro - b) * aparece;
                    g += (Cor(1) * (1 - escuro) + Sala.G * escuro - g) * aparece;
                    v0 += (Cor(2) * (1 - escuro) + Sala.R * escuro - v0) * aparece;
                }
                // Granulado de menos de um tom, para o degradê não formar faixas.
                sorte ^= sorte << 13; sorte ^= sorte >> 17; sorte ^= sorte << 5;
                var grao = ((sorte & 0xFFFF) + (sorte >> 16)) / 65536f - 0.5f;
                saida[o] = (byte)Math.Clamp(b + grao, 0, 255);
                saida[o + 1] = (byte)Math.Clamp(g + grao, 0, 255);
                saida[o + 2] = (byte)Math.Clamp(v0 + grao, 0, 255);
                saida[o + 3] = 255;
            }
        });
        return saida;
    }
}
