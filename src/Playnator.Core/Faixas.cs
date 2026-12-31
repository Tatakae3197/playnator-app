namespace Playnator.Core;

public sealed record Faixa
{
    public int Id { get; init; }
    public string Tipo { get; init; } = "";
    public string? Idioma { get; init; }
    public string? Titulo { get; init; }
    public string? Codec { get; init; }
    public string? Perfil { get; init; }
    public int Canais { get; init; }
    public string? Layout { get; init; }
    public bool Padrao { get; init; }
    public bool Forcada { get; init; }
    public bool Externa { get; init; }
    public string? ArquivoExterno { get; init; }
    public bool ParaSurdos { get; init; }
    public bool Selecionada { get; init; }
    public int? DolbyVision { get; init; }
    /// <summary>Posição no arquivo, como o ffmpeg conta. Null em arquivos externos.</summary>
    public int? IndiceNoArquivo { get; init; }
}

/// <summary>Nomes claros das faixas e a escolha automática ao abrir o filme.</summary>
public static class Faixas
{
    static readonly Dictionary<string, string> Idiomas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "Inglês", ["eng"] = "Inglês", ["es"] = "Espanhol", ["spa"] = "Espanhol",
        ["fr"] = "Francês", ["fre"] = "Francês", ["fra"] = "Francês", ["de"] = "Alemão", ["ger"] = "Alemão", ["deu"] = "Alemão",
        ["it"] = "Italiano", ["ita"] = "Italiano", ["ja"] = "Japonês", ["jpn"] = "Japonês", ["ko"] = "Coreano", ["kor"] = "Coreano",
        ["zh"] = "Chinês", ["chi"] = "Chinês", ["zho"] = "Chinês", ["ru"] = "Russo", ["rus"] = "Russo",
        ["nl"] = "Holandês", ["dut"] = "Holandês", ["nld"] = "Holandês", ["sv"] = "Sueco", ["swe"] = "Sueco",
        ["no"] = "Norueguês", ["nor"] = "Norueguês", ["nob"] = "Norueguês", ["da"] = "Dinamarquês", ["dan"] = "Dinamarquês",
        ["fi"] = "Finlandês", ["fin"] = "Finlandês", ["pl"] = "Polonês", ["pol"] = "Polonês", ["cs"] = "Tcheco", ["cze"] = "Tcheco", ["ces"] = "Tcheco",
        ["hu"] = "Húngaro", ["hun"] = "Húngaro", ["tr"] = "Turco", ["tur"] = "Turco", ["ar"] = "Árabe", ["ara"] = "Árabe",
        ["he"] = "Hebraico", ["heb"] = "Hebraico", ["hi"] = "Hindi", ["hin"] = "Hindi", ["th"] = "Tailandês", ["tha"] = "Tailandês",
        ["el"] = "Grego", ["gre"] = "Grego", ["ell"] = "Grego", ["ro"] = "Romeno", ["rum"] = "Romeno", ["ron"] = "Romeno",
        ["uk"] = "Ucraniano", ["ukr"] = "Ucraniano", ["vi"] = "Vietnamita", ["vie"] = "Vietnamita", ["id"] = "Indonésio", ["ind"] = "Indonésio",
        ["is"] = "Islandês", ["ice"] = "Islandês", ["isl"] = "Islandês", ["ca"] = "Catalão", ["cat"] = "Catalão",
    };

    static bool Contem(string? texto, params string[] partes) =>
        texto is not null && partes.Any(p => texto.Contains(p, StringComparison.OrdinalIgnoreCase));

    static string Base(string? idioma) => (idioma ?? "").Split('-', '_')[0].ToLowerInvariant();

    public static bool Portugues(Faixa f) => Base(f.Idioma) is "pt" or "por" or "pob" or "ptb"
        || (Base(f.Idioma) is "" or "und" && Contem(f.Titulo, "portugu"));

    public static bool Ingles(Faixa f) => Base(f.Idioma) is "en" or "eng";

    static bool Portugal(Faixa f) => Contem(f.Idioma, "pt-PT", "pt_PT") || Contem(f.Titulo, "portugal", "europe", "iber", "pt-pt");

    static bool Brasil(Faixa f) => !Portugal(f) && (Base(f.Idioma) is "pob" or "ptb"
        || Contem(f.Idioma, "pt-BR", "pt_BR") || Contem(f.Titulo, "brasil", "brazil", "pt-br"));

    /// <summary>Legenda que só traduz placas e letreiros, sem os diálogos.</summary>
    public static bool SoLetreiros(Faixa f) => f.Forcada || Contem(f.Titulo, "forced", "forçad", "forcad", "letreiro", "signs");

    public static bool Comentario(Faixa f) => Contem(f.Titulo, "comment", "comentári", "comentari", "descriptive", "audiodescri", "audio descri");

    public static string NomeIdioma(Faixa f)
    {
        if (Portugues(f)) return Brasil(f) ? "Português (Brasil)" : Portugal(f) ? "Português (Portugal)" : "Português";
        var b = Base(f.Idioma);
        if (b is "" or "und" or "zxx" or "mis") return "Idioma desconhecido";
        return Idiomas.TryGetValue(b, out var nome) ? nome : b.ToUpperInvariant();
    }

    public static string NomeFormato(Faixa f)
    {
        var perfil = f.Perfil ?? "";
        var atmos = Contem(perfil, "atmos");
        return (f.Codec ?? "").ToLowerInvariant() switch
        {
            "truehd" => atmos ? "TrueHD Atmos" : "TrueHD",
            "eac3" => atmos ? "Dolby Digital Plus Atmos" : "Dolby Digital Plus",
            "ac3" => "Dolby Digital",
            "dts" => Contem(perfil, "DTS:X") ? "DTS:X" : Contem(perfil, "MA") ? "DTS-HD MA" : Contem(perfil, "HRA") ? "DTS-HD HR" : "DTS",
            "flac" => "FLAC", "aac" => "AAC", "opus" => "Opus", "mp3" => "MP3",
            var c when c.StartsWith("pcm") => "PCM",
            var c => c.ToUpperInvariant(),
        };
    }

    public static string NomeCanais(Faixa f)
    {
        var layout = (f.Layout ?? "").Split('(')[0];
        if (layout.Length == 3 && layout[1] == '.') return layout;
        return f.Canais switch { 0 => "", 1 => "mono", 2 => "2.0", 6 => "5.1", 7 => "6.1", 8 => "7.1", var n => $"{n} canais" };
    }

    public static string Nome(Faixa f)
    {
        var nome = NomeIdioma(f);
        if (f.Tipo == "audio")
        {
            var tecnico = string.Join(" ", new[] { NomeFormato(f), NomeCanais(f) }.Where(s => s != ""));
            if (tecnico != "") nome += ", " + tecnico;
            if (Comentario(f)) nome += ", comentários";
            return nome;
        }
        if (SoLetreiros(f)) nome += ", só letreiros";
        else if (f.ParaSurdos || Contem(f.Titulo, "SDH")) nome += ", para surdos";
        if (Comentario(f)) nome += ", comentários";
        if (f.Externa) nome += Contem(f.Titulo, "OpenSubtitles", "traduzida") ? ", " + f.Titulo : ", arquivo ao lado do filme";
        return nome;
    }

    /// <summary>
    /// Áudio original. O arquivo não diz qual é, então vale a faixa padrão. Se ela for uma
    /// dublagem em português e a primeira do disco for de outro idioma, vale a primeira.
    /// </summary>
    public static Faixa? EscolherAudio(IEnumerable<Faixa> todas)
    {
        var audio = todas.Where(f => f.Tipo == "audio").ToList();
        var boas = audio.Where(f => !Comentario(f)).ToList();
        if (boas.Count == 0) return audio.FirstOrDefault();
        var padrao = boas.FirstOrDefault(f => f.Padrao) ?? boas[0];
        return Portugues(padrao) && !Portugues(boas[0]) ? boas[0] : padrao;
    }

    /// <summary>
    /// Legenda completa em português: arquivo ao lado, depois Brasil, sem região e Portugal.
    /// Com áudio em português, só os letreiros. Null deixa o filme sem legenda.
    /// </summary>
    public static Faixa? EscolherLegenda(IEnumerable<Faixa> todas, Faixa? audio)
    {
        var pt = todas.Where(f => f.Tipo == "sub" && !Comentario(f) && Portugues(f)).ToList();
        var letreiros = pt.FirstOrDefault(SoLetreiros);
        if (audio is not null && Portugues(audio)) return letreiros;
        return pt.Where(f => !SoLetreiros(f))
                 .OrderByDescending(f => f.Externa)
                 .ThenBy(f => Brasil(f) ? 0 : Portugal(f) ? 2 : 1)
                 .ThenBy(f => f.ParaSurdos || Contem(f.Titulo, "SDH"))
                 .FirstOrDefault() ?? letreiros;
    }
}
