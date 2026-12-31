using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Playnator.Core;

public sealed record Fala(double Inicio, double Fim, string Texto);

/// <summary>Leitura, limpeza e gravação de legendas em texto (.srt).</summary>
public static partial class Legenda
{
    [GeneratedRegex(@"(\d+):(\d+):(\d+)[,.](\d+)\s*-->\s*(\d+):(\d+):(\d+)[,.](\d+)")] private static partial Regex Tempos();
    [GeneratedRegex(@"<[^>]*>|\{\\[^}]*\}")] private static partial Regex Marcas();

    /// <summary>Legendas antigas em português costumam vir em Windows-1252, e não em UTF-8.</summary>
    public static string Decodificar(byte[] b)
    {
        if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b.Length > 1 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252).GetString(b);
        }
    }

    public static List<Fala> Ler(string srt)
    {
        var lista = new List<Fala>();
        var linhas = srt.Replace("\r", "").Split('\n');
        for (var i = 0; i < linhas.Length; i++)
        {
            var m = Tempos().Match(linhas[i]);
            if (!m.Success) continue;
            double T(int g) => int.Parse(m.Groups[g].Value) * 3600 + int.Parse(m.Groups[g + 1].Value) * 60 + int.Parse(m.Groups[g + 2].Value)
                + double.Parse("0." + m.Groups[g + 3].Value, CultureInfo.InvariantCulture);
            var texto = new List<string>();
            while (i + 1 < linhas.Length && !Tempos().IsMatch(linhas[i + 1])) texto.Add(linhas[++i].Trim());
            // O número da próxima fala fica grudado no fim do bloco.
            if (i + 1 < linhas.Length && texto.Count > 0 && int.TryParse(texto[^1], out _)) texto.RemoveAt(texto.Count - 1);
            var t = string.Join("\n", texto.Where(x => x != ""));
            if (t != "" && T(5) > T(1)) lista.Add(new(T(1), T(5), t));
        }
        return [.. lista.OrderBy(f => f.Inicio)];
    }

    static string Hora(double s)
    {
        var ms = (long)Math.Round(Math.Max(0, s) * 1000);
        return $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00},{ms % 1000:000}";
    }

    public static string Escrever(IEnumerable<Fala> falas)
    {
        var sb = new StringBuilder();
        var n = 0;
        foreach (var f in falas.Where(f => f.Fim > 0 && f.Texto != ""))
            sb.Append(++n).Append("\r\n").Append(Hora(f.Inicio)).Append(" --> ").Append(Hora(f.Fim)).Append("\r\n")
              .Append(f.Texto.Replace("\n", "\r\n")).Append("\r\n\r\n");
        return sb.ToString();
    }

    /// <summary>Tira marcas de formatação e propaganda. Null quando não sobra fala.</summary>
    public static string? Limpar(string texto)
    {
        var t = Marcas().Replace(texto, "").Trim();
        var propaganda = new[] { "opensubtitles", "www.", "http", "subtitles by", "synced and corrected", "legendas por", "advertise your product" };
        return t == "" || propaganda.Any(p => t.Contains(p, StringComparison.OrdinalIgnoreCase)) ? null : t;
    }

    public static List<Fala> LimparTudo(IEnumerable<Fala> falas) =>
        [.. falas.Select(f => (f, t: Limpar(f.Texto))).Where(x => x.t is not null).Select(x => x.f with { Texto = x.t! })];

    /// <summary>Divide em até duas linhas equilibradas. Falas de duas pessoas já vêm separadas por hífen.</summary>
    public static string Quebrar(string texto, int maximo = 42)
    {
        var t = texto.Trim();
        if (t.Split('\n') is { Length: > 1 } partes)
        {
            if (partes.All(p => p.TrimStart().StartsWith('-')) || partes.All(p => p.Length <= maximo) && partes.Length == 2) return t;
            t = string.Join(" ", partes.Select(p => p.Trim()));
        }
        if (t.Length <= maximo) return t;
        var melhor = -1;
        var nota = double.MaxValue;
        for (var i = 1; i < t.Length - 1; i++)
        {
            if (t[i] != ' ') continue;
            var n = Math.Abs(i - (t.Length - i - 1)) - (",.;:?!".Contains(t[i - 1]) ? 10 : 0);
            if (n < nota) (nota, melhor) = (n, i);
        }
        return melhor < 0 ? t : t[..melhor] + "\n" + t[(melhor + 1)..];
    }
}
