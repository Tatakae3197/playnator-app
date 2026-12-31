namespace Playnator.Core;

/// <summary>Escolhe a frequência da tela.</summary>
public static class Frequencia
{
    // 24 contra 23,976 dá 0,1001%. O mpv compensa isso acelerando o áudio de forma imperceptível.
    const double Tolerancia = 0.0015;

    /// <summary>O Windows informa a frequência arredondada para baixo: 23 é 23,976 e 119 é 119,88.</summary>
    public static double Exata(int hz) => hz switch
    {
        23 or 29 or 47 or 59 or 71 or 95 or 119 or 143 or 239 => (hz + 1) * 1000.0 / 1001.0,
        _ => hz,
    };

    /// <summary>Erro relativo até o múltiplo inteiro mais próximo da taxa do filme.</summary>
    public static double Erro(double fps, double hz)
    {
        var n = Math.Max(1, Math.Round(hz / fps));
        return Math.Abs(hz / (n * fps) - 1);
    }

    /// <summary>Tão perto que nem o áudio precisa de ajuste. É o caso de 119,88 Hz para 23,976.</summary>
    public static bool Exato(double fps, double hz) => Erro(fps, hz) < 0.00005;

    public static bool EhMultiplo(double fps, double hz) => Erro(fps, hz) <= Tolerancia;

    /// <summary>Devolve o modo escolhido, ou null quando não há o que decidir.</summary>
    public static int? Escolher(double fps, IEnumerable<int> modos)
    {
        // Abaixo de 23 Hz não é modo de tela real (0 e 1 significam "padrão do hardware").
        var lista = modos.Where(m => m >= 23).Distinct().ToList();
        if (lista.Count == 0 || !double.IsFinite(fps) || fps < 10 || fps > 240) return null;

        var multiplos = lista.Where(m => EhMultiplo(fps, Exata(m))).ToList();
        if (multiplos.Count == 0) return lista.Max();

        // 120 Hz tem a mesma fluidez de 144 e redesenha a tela menos vezes. Sem ele, vale o maior.
        // Entre quase iguais, como 119 e 120, vale o mais exato.
        var maior = multiplos.Any(m => m is 119 or 120) ? 120 : multiplos.Max(Exata);
        return multiplos.Where(m => Math.Abs(Exata(m) / maior - 1) < 0.003)
                        .OrderBy(m => Erro(fps, Exata(m))).First();
    }
}
