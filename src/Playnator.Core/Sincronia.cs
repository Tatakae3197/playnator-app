namespace Playnator.Core;

/// <summary>Trecho de áudio do filme: 8 kHz, mono, 16 bits.</summary>
public sealed record Trecho(double Inicio, short[] Amostras);

/// <summary>O tempo certo é Escala * tempo + Atraso.</summary>
public sealed record Ajuste(double Escala, double Atraso, double Confianca)
{
    public bool Confiavel => Confianca >= Sincronia.Minima;
    public bool Precisa => Math.Abs(Atraso) > 0.12 || Math.Abs(Escala - 1) > 1e-6;
    public List<Fala> Aplicar(IEnumerable<Fala> falas) =>
        [.. falas.Select(f => f with { Inicio = f.Inicio * Escala + Atraso, Fim = f.Fim * Escala + Atraso })];
}

/// <summary>Compara quando a legenda diz que há fala com quando o áudio tem voz.</summary>
public static class Sincronia
{
    public const int Taxa = 8000;
    public const double Minima = 4.8;
    const double Passo = 0.05, Alcance = 60;
    // Medido em filme sintético: o cálculo puxa a legenda um pouco para antes.
    const double Desvio = 0.08;
    // Legendas feitas para outra velocidade de vídeo atrasam cada vez mais.
    static readonly double[] Escalas = [1, 25 / 23.976, 23.976 / 25, 24 / 23.976, 23.976 / 24, 25.0 / 24, 24.0 / 25];

    /// <summary>Escolhe trechos com bastante diálogo, espalhados pelo filme.</summary>
    public static List<double> Escolher(IReadOnlyList<Fala> falas, double duracao, int quantos = 6, double tamanho = 90)
    {
        var r = new List<double>();
        for (var i = 0; i < quantos; i++)
        {
            double ini = duracao * (0.05 + 0.87 * i / quantos), fim = duracao * (0.05 + 0.87 * (i + 1) / quantos) - tamanho;
            var (melhor, nota) = (Math.Max(0, ini), -1.0);
            for (var t = ini; t < fim; t += 15)
            {
                // Metade do trecho falada é o ideal: tudo falado não tem borda para comparar.
                var fala = falas.Where(f => f.Fim > t && f.Inicio < t + tamanho).Sum(f => f.Fim - f.Inicio) / tamanho;
                var n = 1 - Math.Abs(fala - 0.5);
                if (n > nota) (melhor, nota) = (t, n);
            }
            r.Add(melhor);
        }
        return r;
    }

    static float[] Voz(short[] s)
    {
        var q = (int)(Taxa * Passo);
        var v = new float[s.Length / q];
        for (var i = 0; i < v.Length; i++)
        {
            double e = 0;
            for (var k = i * q; k < (i + 1) * q; k++) e += (double)s[k] * s[k];
            v[i] = (float)Math.Log10(e / q + 100);
        }
        // Compara com a vizinhança de 20 s, para trilha alta não parecer fala.
        var meia = (int)(10 / Passo);
        var soma = new double[v.Length + 1];
        for (var i = 0; i < v.Length; i++) soma[i + 1] = soma[i] + v[i];
        var r = new float[v.Length];
        for (var i = 0; i < v.Length; i++)
        {
            int a = Math.Max(0, i - meia), b = Math.Min(v.Length, i + meia);
            r[i] = Math.Clamp((float)(v[i] - (soma[b] - soma[a]) / (b - a)), -1.2f, 1.2f);
        }
        return r;
    }

    public static Ajuste Calcular(IReadOnlyList<Fala> falas, IReadOnlyList<Trecho> trechos)
    {
        var vozes = trechos.Where(t => t.Amostras.Length > Taxa * 20).Select(t => (t.Inicio, V: Voz(t.Amostras))).ToList();
        if (vozes.Count == 0 || falas.Count < 5) return new(1, 0, 0);
        var n = (int)(Alcance / Passo);
        Ajuste melhor = new(1, 0, 0);
        foreach (var escala in Escalas)
        {
            var curva = new double[2 * n + 1];
            var fimTotal = falas[^1].Fim * escala + Alcance * 2;
            var mapa = new bool[(int)(fimTotal / Passo) + 1];
            foreach (var f in falas)
            {
                // A legenda fica na tela depois que a fala acaba; estima quanto dura a voz.
                var ini = f.Inicio * escala;
                var fim = ini + Math.Min((f.Fim - f.Inicio) * escala, 0.4 + f.Texto.Length * 0.06);
                for (var k = Math.Max(0, (int)(ini / Passo)); k < Math.Min(mapa.Length, (int)(fim / Passo)); k++) mapa[k] = true;
            }
            var usados = 0;
            foreach (var (inicio, v) in vozes)
            {
                double sv = 0, svv = 0;
                foreach (var x in v) { sv += x; svv += (double)x * x; }
                var dv = Math.Sqrt(svv / v.Length - sv / v.Length * (sv / v.Length));
                if (dv < 0.02) continue; // silêncio
                usados++;
                var k0 = (int)(inicio / Passo);
                Parallel.For(0, curva.Length, d =>
                {
                    double soma = 0; var ligados = 0;
                    var desloca = k0 - (d - n);
                    for (var i = 0; i < v.Length; i++)
                    {
                        var k = i + desloca;
                        if (k >= 0 && k < mapa.Length && mapa[k]) { soma += v[i]; ligados++; }
                    }
                    var p = (double)ligados / v.Length;
                    if (p is < 0.03 or > 0.97) return;
                    curva[d] += (soma / v.Length - p * sv / v.Length) / (dv * Math.Sqrt(p * (1 - p)));
                });
            }
            if (usados == 0) continue;
            var media = curva.Average();
            var desvio = Math.Sqrt(curva.Average(c => (c - media) * (c - media)));
            if (desvio < 1e-9) continue;
            var pico = Array.IndexOf(curva, curva.Max());
            var confianca = (curva[pico] - media) / desvio;
            // Mudar a velocidade exige vantagem clara.
            if (escala != 1) confianca -= 0.4;
            // Um pico fraco, mesmo isolado, não é fala.
            if (curva[pico] / usados < 0.18) confianca = Math.Min(confianca, Minima - 1);
            if (confianca > melhor.Confianca) melhor = new(escala, Math.Round((pico - n) * Passo + Desvio, 2), confianca);
        }
        return melhor;
    }
}
