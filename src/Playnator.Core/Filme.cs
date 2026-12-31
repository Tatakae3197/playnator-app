using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace Playnator.Core;

public static partial class Filme
{
    /// <summary>Impressão digital da OpenSubtitles: tamanho somado aos primeiros e últimos 64 KB.</summary>
    public static string? Hash(string caminho)
    {
        using var f = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        const int bloco = 65536;
        if (f.Length < bloco * 2) return null;
        var soma = (ulong)f.Length;
        var b = new byte[bloco];
        foreach (var inicio in new[] { 0, f.Length - bloco })
        {
            f.Position = inicio;
            f.ReadExactly(b);
            for (var i = 0; i < bloco; i += 8) soma = unchecked(soma + BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(i)));
        }
        return soma.ToString("x16");
    }

    [GeneratedRegex(@"(?<!\d)(19[2-9]\d|20\d\d)(?!\d|p)")] private static partial Regex Ano();
    [GeneratedRegex(@"(?i)\b(2160p|1080p|720p|4k|uhd|blu-?ray|bd-?rip|web-?dl|webrip|remux|hdr10\+?|hdr|dolby.?vision|dv|x26[45]|h\.?26[45]|hevc|avc|truehd|atmos|dts(-hd)?|extended|director'?s.cut|remastered|imax|proper|multi|dual)\b.*")]
    private static partial Regex Tecnico();

    /// <summary>Tira o nome e o ano do arquivo. Se o arquivo não ajudar, tenta a pasta.</summary>
    public static (string Nome, int? Ano) NomeEAno(string caminho)
    {
        var arquivo = Ler(Path.GetFileNameWithoutExtension(caminho));
        var pasta = Path.GetFileName(Path.GetDirectoryName(caminho) ?? "");
        if (arquivo.Ano is null && !string.IsNullOrEmpty(pasta) && Ler(pasta) is { Ano: not null, Nome.Length: > 1 } p) return p;
        // Nomes que o MakeMKV cria não dizem nada: title_t00.
        if (arquivo.Ano is null && Regex.IsMatch(arquivo.Nome, @"(?i)^(title|disc|disco|filme|movie)?\s*t?\d*$") && !string.IsNullOrEmpty(pasta)) return Ler(pasta);
        return arquivo;
    }

    static (string Nome, int? Ano) Ler(string bruto)
    {
        var t = Regex.Replace(bruto, @"[._]", " ");
        int? ano = null;
        // O último ano vale: "2001 A Space Odyssey 1968". Um ano logo no começo é parte do título.
        var m = Ano().Matches(t).LastOrDefault(x => x.Index > 0);
        if (m is not null && t[..m.Index].Trim(' ', '(', '[', '-').Length > 0) { ano = int.Parse(m.Value); t = t[..m.Index]; }
        t = Tecnico().Replace(t, "");
        t = Regex.Replace(t, @"[\[\](){}]", " ");
        // Remux do MakeMKV: "Nome do Filme_t00".
        t = Regex.Replace(t, @"(?i)\st\d\d$", "");
        return (Regex.Replace(t, @"\s+", " ").Trim(' ', '-'), ano);
    }
}
