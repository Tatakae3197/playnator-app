using System.Text;

namespace Playnator.Core;

/// <summary>Desenha um texto como QR code, para a câmera do celular abrir. Correção média, até 213 letras.</summary>
public static class CodigoQr
{
    // Por versão, de 1 a 10, com correção média: palavras de correção por bloco e número de blocos.
    static readonly int[] Correcao = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26], Blocos = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5];
    static readonly int[][] Alinhamento = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];

    static int Palavras(int v)
    {
        var bits = (16 * v + 128) * v + 64;
        if (v >= 2) { var a = v / 7 + 2; bits -= (25 * a - 10) * a - 55; if (v >= 7) bits -= 36; }
        return bits / 8;
    }

    /// <summary>[linha, coluna], true é preto. Sem a margem branca de quatro quadradinhos, que quem desenha precisa pôr.</summary>
    public static bool[,] Criar(string texto)
    {
        var b = Encoding.UTF8.GetBytes(texto);
        var v = Enumerable.Range(1, 10).FirstOrDefault(x => Palavras(x) - Correcao[x - 1] * Blocos[x - 1] >= b.Length + (x < 10 ? 2 : 3));
        if (v == 0) throw new ArgumentException("Texto longo demais para um QR code.");
        var palavras = Intercalar(Dados(b, v), v);
        bool[,]? melhor = null;
        var menor = int.MaxValue;
        for (var m = 0; m < 8; m++)
        {
            var q = Montar(palavras, v, m);
            if (Pena(q) is var p && p < menor) (menor, melhor) = (p, q);
        }
        return melhor!;
    }

    static byte[] Dados(byte[] b, int v)
    {
        var bits = new List<bool>();
        void Por(int valor, int n) { for (var i = n - 1; i >= 0; i--) bits.Add((valor >> i & 1) != 0); }
        Por(4, 4);
        Por(b.Length, v < 10 ? 8 : 16);
        foreach (var x in b) Por(x, 8);
        var cabem = (Palavras(v) - Correcao[v - 1] * Blocos[v - 1]) * 8;
        Por(0, Math.Min(4, cabem - bits.Count));
        Por(0, (8 - bits.Count % 8) % 8);
        for (var enche = 0xEC; bits.Count < cabem; enche ^= 0xEC ^ 0x11) Por(enche, 8);
        var r = new byte[cabem / 8];
        for (var i = 0; i < bits.Count; i++) if (bits[i]) r[i / 8] |= (byte)(0x80 >> i % 8);
        return r;
    }

    static byte Vezes(int a, int b) { var r = 0; for (var i = 7; i >= 0; i--) { r = r << 1 ^ (r >> 7) * 0x11D; r ^= (b >> i & 1) * a; } return (byte)r; }

    static byte[] Divisor(int grau)
    {
        var r = new byte[grau];
        r[^1] = 1;
        var raiz = 1;
        for (var i = 0; i < grau; i++, raiz = Vezes(raiz, 2))
            for (var j = 0; j < grau; j++) { r[j] = Vezes(r[j], raiz); if (j + 1 < grau) r[j] ^= r[j + 1]; }
        return r;
    }

    static byte[] Resto(ReadOnlySpan<byte> dados, byte[] divisor)
    {
        var r = new byte[divisor.Length];
        foreach (var d in dados)
        {
            var f = (byte)(d ^ r[0]);
            Array.Copy(r, 1, r, 0, r.Length - 1);
            r[^1] = 0;
            for (var i = 0; i < r.Length; i++) r[i] ^= Vezes(divisor[i], f);
        }
        return r;
    }

    static byte[] Intercalar(byte[] dados, int v)
    {
        int blocos = Blocos[v - 1], cor = Correcao[v - 1], total = Palavras(v), curtos = blocos - total % blocos, curto = total / blocos - cor;
        var divisor = Divisor(cor);
        var partes = new List<(byte[] D, byte[] C)>();
        for (int i = 0, k = 0; i < blocos; i++) { var n = curto + (i < curtos ? 0 : 1); var d = dados[k..(k += n)]; partes.Add((d, Resto(d, divisor))); }
        var r = new List<byte>();
        for (var i = 0; i <= curto; i++) foreach (var (d, _) in partes) if (i < d.Length) r.Add(d[i]);
        for (var i = 0; i < cor; i++) foreach (var (_, c) in partes) r.Add(c[i]);
        return [.. r];
    }

    static bool[,] Montar(byte[] palavras, int v, int mascara)
    {
        var n = v * 4 + 17;
        var q = new bool[n, n];
        var fixo = new bool[n, n];
        void F(int l, int c, bool p) { if (l < 0 || c < 0 || l >= n || c >= n) return; q[l, c] = p; fixo[l, c] = true; }
        for (var i = 0; i < n; i++) { F(6, i, i % 2 == 0); F(i, 6, i % 2 == 0); }
        foreach (var (y, x) in new[] { (3, 3), (3, n - 4), (n - 4, 3) })
            for (var dy = -4; dy <= 4; dy++) for (var dx = -4; dx <= 4; dx++) F(y + dy, x + dx, Math.Max(Math.Abs(dx), Math.Abs(dy)) is not (2 or 4));
        var a = Alinhamento[v - 1];
        for (var i = 0; i < a.Length; i++) for (var j = 0; j < a.Length; j++)
                if (!(i == 0 && j == 0 || i == 0 && j == a.Length - 1 || i == a.Length - 1 && j == 0))
                    for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) F(a[i] + dy, a[j] + dx, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        // Correção média vale 0 nos dois bits de cima do formato.
        int resto = mascara;
        for (var i = 0; i < 10; i++) resto = resto << 1 ^ (resto >> 9) * 0x537;
        var formato = (mascara << 10 | resto) ^ 0x5412;
        bool B(int x, int i) => (x >> i & 1) != 0;
        for (var i = 0; i <= 5; i++) F(i, 8, B(formato, i));
        F(7, 8, B(formato, 6)); F(8, 8, B(formato, 7)); F(8, 7, B(formato, 8));
        for (var i = 9; i < 15; i++) F(8, 14 - i, B(formato, i));
        for (var i = 0; i < 8; i++) F(8, n - 1 - i, B(formato, i));
        for (var i = 8; i < 15; i++) F(n - 15 + i, 8, B(formato, i));
        F(n - 8, 8, true);
        if (v >= 7)
        {
            var r = v;
            for (var i = 0; i < 12; i++) r = r << 1 ^ (r >> 11) * 0x1F25;
            var versao = v << 12 | r;
            for (var i = 0; i < 18; i++) { F(n - 11 + i % 3, i / 3, B(versao, i)); F(i / 3, n - 11 + i % 3, B(versao, i)); }
        }
        var k = 0;
        for (var dir = n - 1; dir >= 1; dir -= 2)
        {
            if (dir == 6) dir = 5;
            for (var vert = 0; vert < n; vert++)
                for (var j = 0; j < 2; j++)
                {
                    var x = dir - j;
                    var y = (dir + 1 & 2) == 0 ? n - 1 - vert : vert;
                    if (fixo[y, x]) continue;
                    var p = k < palavras.Length * 8 && (palavras[k / 8] >> 7 - k % 8 & 1) != 0;
                    k++;
                    q[y, x] = p ^ (mascara switch
                    {
                        0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0,
                        5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    });
                }
        }
        return q;
    }

    /// <summary>Quanto o desenho atrapalha a câmera: faixas longas, blocos cheios, formas parecidas com os cantos e excesso de uma cor.</summary>
    static int Pena(bool[,] q)
    {
        int n = q.GetLength(0), p = 0, pretos = 0;
        for (var vez = 0; vez < 2; vez++)
            for (var i = 0; i < n; i++)
            {
                var corrida = 0;
                var ultimos = 0;
                for (var j = 0; j < n; j++)
                {
                    bool C(int z) => vez == 0 ? q[i, z] : q[z, i];
                    corrida = j > 0 && C(j) == C(j - 1) ? corrida + 1 : 1;
                    if (corrida == 5) p += 3; else if (corrida > 5) p++;
                    ultimos = (ultimos << 1 | (C(j) ? 1 : 0)) & 0x7FF;
                    if (j >= 10 && ultimos is 0b10111010000 or 0b00001011101) p += 40;
                    if (vez == 0 && C(j)) pretos++;
                }
            }
        for (var y = 0; y + 1 < n; y++) for (var x = 0; x + 1 < n; x++) if (q[y, x] == q[y, x + 1] && q[y, x] == q[y + 1, x] && q[y, x] == q[y + 1, x + 1]) p += 3;
        return p + Math.Abs(pretos * 20 - n * n * 10) / (n * n) * 10;
    }
}
