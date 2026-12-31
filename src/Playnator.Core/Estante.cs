using System.Globalization;
using System.Text.RegularExpressions;

namespace Playnator.Core;

public sealed record Ator(string Nome, string Papel, string? Foto);

/// <summary>O que fica guardado de cada filme.</summary>
public sealed class Ficha
{
    public string Caminho { get; set; } = "";
    public long Tamanho { get; set; }
    public string Nome { get; set; } = "";
    public int? Ano { get; set; }
    public bool Serie { get; set; }
    public DateTime Adicionado { get; set; }
    public double Duracao { get; set; }
    /// <summary>4K, Dolby Vision, HDR, Atmos.</summary>
    public List<string> Rotulos { get; set; } = [];

    // Do próprio arquivo.
    /// <summary>Sobe quando a leitura do arquivo passa a guardar mais coisas, para reler os antigos.</summary>
    public int Sonda { get; set; }
    public string Imagem { get; set; } = "";
    public List<string> Audios { get; set; } = [];
    public List<string> Legendas { get; set; } = [];
    public string? Quadro { get; set; }
    /// <summary>Quanto do arquivo está vazio, de 0 a 1. Acontece com download pela metade.</summary>
    public double Vazio { get; set; }

    // Do TMDB.
    public bool ProcuradoNoTmdb { get; set; }
    public bool Detalhado { get; set; }
    /// <summary>A pessoa disse que nenhum resultado serve.</summary>
    public bool SemTmdb { get; set; }
    public int? TmdbId { get; set; }
    public string TituloOriginal { get; set; } = "";
    public string Sinopse { get; set; } = "";
    public double Nota { get; set; }
    public string Classificacao { get; set; } = "";
    public string Direcao { get; set; } = "";
    public string? Trailer { get; set; }
    public List<string> Generos { get; set; } = [];
    public List<Ator> Elenco { get; set; } = [];
    public int? ColecaoId { get; set; }
    public string ColecaoNome { get; set; } = "";
    public string? Capa { get; set; }
    public string? Fundo { get; set; }
    /// <summary>O título desenhado do próprio filme, como no cartaz.</summary>
    public string? Logo { get; set; }

    // De quem assiste.
    public double Posicao { get; set; }
    public DateTime? VistoEm { get; set; }
    public bool Terminado { get; set; }
    /// <summary>O arquivo saiu da pasta. Fica guardado por um tempo, caso só tenha mudado de lugar ou de nome.</summary>
    public DateTime? Sumiu { get; set; }

    /// <summary>Esquece tudo o que veio do TMDB.</summary>
    public void Limpar()
    {
        (ProcuradoNoTmdb, Detalhado, SemTmdb, TmdbId, ColecaoId) = (false, false, false, null, null);
        TituloOriginal = Sinopse = Classificacao = Direcao = ColecaoNome = "";
        Trailer = Capa = Fundo = Logo = null;
        Nota = 0;
        (Generos, Elenco) = ([], []);
        (Nome, Ano, Serie) = Catalogo.Nome(Caminho);
    }
}

public enum Ordem { Nome, Recentes, Ano, Nota, Duracao }

public sealed record Filtro(string Busca = "", bool NaoVistos = false, string? Genero = null, Ordem Ordem = Ordem.Nome)
{
    public IReadOnlySet<string> Selos { get; init; } = new HashSet<string>();
    public bool Vazio => Busca == "" && !NaoVistos && Genero is null && Selos.Count == 0;
}

public sealed record Colecao(string Id, string Nome, List<Ficha> Filmes, string? Foto = null);

/// <summary>De que jeito os filmes se juntam em coleções. A ordem é a que aparece na tela.</summary>
public enum Agrupar { Sagas, Diretores, Atores, Generos, Decadas, Anos, Notas, Duracao, Qualidade, Idade }

/// <summary>Como os filmes são escolhidos, ordenados e agrupados na estante.</summary>
public static partial class Estante
{
    static readonly CompareInfo Texto = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
    const CompareOptions SemAcento = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    static bool Tem(string onde, string oque) => Texto.IndexOf(onde, oque, SemAcento) >= 0;

    /// <summary>"The Matrix" fica no M, e "O Poderoso Chefão", no P.</summary>
    static string ParaOrdenar(string n)
    {
        foreach (var a in new[] { "The ", "O ", "A ", "Os ", "As ", "Um ", "Uma " })
            if (n.Length > a.Length + 1 && n.StartsWith(a, StringComparison.OrdinalIgnoreCase)) return n[a.Length..];
        return n;
    }
    static readonly IComparer<string> Alfabeto = Comparer<string>.Create((a, b) => Texto.Compare(a, b, SemAcento));

    public static bool TemSelo(Ficha f, string selo) => selo == "HDR" ? f.Rotulos.Any(r => r is "HDR" or "Dolby Vision") : f.Rotulos.Contains(selo);

    public static bool Bate(Ficha f, string busca) => busca == "" || Tem(f.Nome, busca) || Tem(f.TituloOriginal, busca) || Tem(f.Direcao, busca)
        || Tem(f.ColecaoNome, busca) || f.Elenco.Any(a => Tem(a.Nome, busca)) || busca.Length == 4 && f.Ano?.ToString() == busca;

    public static IEnumerable<Ficha> Filtrar(IEnumerable<Ficha> todas, Filtro q)
    {
        var l = todas.Where(f => Bate(f, q.Busca) && (!q.NaoVistos || !f.Terminado) && (q.Genero is null || f.Generos.Contains(q.Genero)) && q.Selos.All(s => TemSelo(f, s)));
        var porNome = l.OrderBy(f => ParaOrdenar(f.Nome), Alfabeto).ThenBy(f => f.Ano);
        return q.Ordem switch
        {
            Ordem.Recentes => porNome.OrderByDescending(f => f.Adicionado),
            Ordem.Ano => porNome.OrderByDescending(f => f.Ano ?? 0),
            Ordem.Nota => porNome.OrderByDescending(f => f.Nota),
            Ordem.Duracao => porNome.OrderBy(f => f.Duracao <= 0).ThenBy(f => f.Duracao),
            _ => porNome,
        };
    }

    [GeneratedRegex(@"(?i)^\s*cole[cç][aã]o\s+|[\s:\-–—]*[\(\[]?\s*(cole[cç][aã]o|collection)\s*[\)\]]?\s*$")] private static partial Regex Sobra();
    public static string NomeDaColecao(string n) => Sobra().Replace(n, "").Trim() is { Length: > 0 } x ? x : n;

    /// <summary>
    /// Coleções prontas com o que a estante já sabe dos filmes. Saga e pessoa só valem com pelo menos dois filmes; nas outras,
    /// que dividem a estante inteira, nenhum filme fica de fora.
    /// </summary>
    public static List<Colecao> Colecoes(IEnumerable<Ficha> todas, Agrupar por = Agrupar.Sagas)
    {
        var l = todas.Where(f => !f.Serie).ToList();
        // Junta pela chave, na ordem do número que vem com ela.
        List<Colecao> Partes(Func<Ficha, IEnumerable<(double Ordem, string Nome)>> onde, Func<IEnumerable<Ficha>, IEnumerable<Ficha>>? arruma = null) =>
            [.. l.SelectMany(f => onde(f).Distinct().Select(x => (x, f))).GroupBy(x => x.x, x => x.f).OrderBy(g => g.Key.Ordem).ThenBy(g => g.Key.Nome, Alfabeto)
                .Select(g => new Colecao(por + "|" + g.Key.Nome, g.Key.Nome, [.. (arruma ?? Cronologia)(g)]))];
        IEnumerable<(double, string)> Um(bool vale, double ordem, string nome) => vale ? [(ordem, nome)] : [];
        // Quem tem mais filmes na estante vem primeiro; no empate, quem costuma ter o papel maior.
        List<Colecao> Pessoas(Func<Ficha, IEnumerable<(string Nome, string? Foto)>> quem) =>
            [.. l.SelectMany(f => quem(f).Where(p => p.Nome != "").DistinctBy(p => p.Nome).Select((p, i) => (p, i, f))).GroupBy(x => x.p.Nome).Where(g => g.Count() > 1)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Average(x => x.i)).ThenBy(g => g.Key, Alfabeto).Take(MaximoDePessoas)
                .Select(g => new Colecao(por + "|" + g.Key, g.Key, [.. Cronologia(g.Select(x => x.f))], g.Select(x => x.p.Foto).FirstOrDefault(x => x is not null)))];
        return por switch
        {
            Agrupar.Sagas => [.. l.Where(f => f.ColecaoId is not null).GroupBy(f => f.ColecaoId!.Value).Where(g => g.Count() > 1)
                .Select(g => new Colecao(por + "|" + g.Key, g.First().ColecaoNome, [.. Cronologia(g)])).OrderBy(c => ParaOrdenar(c.Nome), Alfabeto)],
            Agrupar.Diretores => Pessoas(f => f.Direcao.Split(", ").Select(n => (n, (string?)null))),
            Agrupar.Atores => Pessoas(f => f.Elenco.Select(a => (a.Nome, a.Foto))),
            Agrupar.Generos => Partes(f => f.Generos.Select(g => (0d, g))),
            Agrupar.Decadas => Partes(f => Um(f.Ano is not null, -(f.Ano ?? 0) / 10, Decada(f.Ano ?? 0))),
            Agrupar.Anos => Partes(f => Um(f.Ano is not null, -(f.Ano ?? 0), $"{f.Ano}")),
            Agrupar.Notas => Partes(f => Um(f.Nota > 0, -Math.Clamp(Math.Floor(f.Nota), 5, 9), f.Nota >= 9 ? "Nota 9 ou mais" : f.Nota < 6 ? "Abaixo de 6" : $"Nota {Math.Floor(f.Nota)} a {Math.Floor(f.Nota) + 1}"), g => g.OrderByDescending(f => f.Nota)),
            Agrupar.Duracao => Partes(f => f.Duracao switch { < 60 => [], < 5400 => [(0, "Até 1h30")], < 7200 => [(1, "De 1h30 a 2h")], < 9000 => [(2, "De 2h a 2h30")], < 10800 => [(3, "De 2h30 a 3h")], _ => [(4, "Mais de 3h")] }, g => g.OrderBy(f => f.Duracao)),
            Agrupar.Qualidade => Partes(f => Selos.Select((n, i) => ((double)i, n)).Where(x => TemSelo(f, x.n))),
            Agrupar.Idade => Partes(f => Um(f.Classificacao != "", Numero().Match(f.Classificacao) is { Success: true } m ? int.Parse(m.Value) : 0, f.Classificacao)),
            _ => [],
        };
    }

    /// <summary>Os selos que interessam na hora de escolher, do mais ao menos comum.</summary>
    public static readonly string[] Selos = ["4K", "Dolby Vision", "HDR", "Atmos", "DTS:X"];
    const int MaximoDePessoas = 60;
    [GeneratedRegex(@"\d{1,3}")] private static partial Regex Numero();
    static IEnumerable<Ficha> Cronologia(IEnumerable<Ficha> l) => l.OrderBy(f => f.Ano ?? 9999).ThenBy(f => f.Nome, Alfabeto);
    static string Decada(int ano) => ano / 10 * 10 is var d && d is >= 1930 and < 2000 ? $"Anos {d % 100}" : $"Anos {d}";

    /// <summary>Chegaram há pouco. Estante pequena não precisa dessa fileira.</summary>
    public static List<Ficha> Recentes(IReadOnlyCollection<Ficha> todas, DateTime agora) => todas.Count < 7 ? []
        : [.. todas.Where(f => (agora - f.Adicionado).TotalDays < 60 && !f.Terminado).OrderByDescending(f => f.Adicionado).Take(12)];

    /// <summary>O filme do alto da tela: o que está pela metade ou, sem nenhum, o não visto mais novo que tenha imagem.</summary>
    public static Ficha? Destaque(IReadOnlyCollection<Ficha> continuar, IReadOnlyCollection<Ficha> todas) => continuar.FirstOrDefault()
        ?? todas.Where(f => !f.Terminado).OrderByDescending(f => f.Fundo is not null).ThenByDescending(f => f.Adicionado).FirstOrDefault()
        ?? todas.OrderByDescending(f => f.Fundo is not null).ThenByDescending(f => f.VistoEm).FirstOrDefault();

    /// <summary>
    /// O mesmo filme em mais de um arquivo é um cartaz só. O primeiro de cada grupo é o melhor para abrir: em disco
    /// ligado, inteiro, o que está sendo visto e, por fim, o de melhor imagem.
    /// </summary>
    public static List<List<Ficha>> Copias(IEnumerable<Ficha> todas, Func<Ficha, bool> ligado) =>
        [.. todas.GroupBy(Chave).Select(g =>
        {
            var l = g.OrderByDescending(ligado).ThenBy(f => Integridade.Incompleto(f.Vazio)).ThenBy(f => f.Vazio)
                .ThenByDescending(f => f is { Posicao: > 0, Terminado: false } ? f.VistoEm : null)
                .ThenByDescending(f => TemSelo(f, "4K")).ThenByDescending(f => f.Tamanho).ThenBy(f => f.Caminho, StringComparer.OrdinalIgnoreCase).ToList();
            Igualar(l);
            return l;
        })];

    /// <summary>Sem o ano, nome igual não basta: existem dois Halloween, dois Suspiria. Aí só vale se o arquivo for do mesmo tamanho.</summary>
    public static string Chave(Ficha f) => f.Serie ? "s" + f.Caminho : f.TmdbId is { } id ? "t" + id : "n" + f.Nome.ToUpperInvariant() + (f.Ano?.ToString() ?? "|" + f.Tamanho);

    /// <summary>O ponto do filme vale para todas as cópias iguais. Uma versão de outra duração tem o próprio ponto.</summary>
    static void Igualar(List<Ficha> copias)
    {
        var melhor = copias[0];
        if (copias.Skip(1).Where(f => f.VistoEm is not null && !Integridade.Incompleto(f.Vazio)
                && (f.Tamanho == melhor.Tamanho || melhor.Duracao > 0 && Math.Abs(f.Duracao - melhor.Duracao) < melhor.Duracao * 0.01)).MaxBy(f => f.VistoEm) is { } outra
            && (melhor.VistoEm is null || outra.VistoEm > melhor.VistoEm))
            (melhor.Posicao, melhor.VistoEm, melhor.Terminado) = (outra.Posicao, outra.VistoEm, outra.Terminado);
    }

    /// <summary>
    /// Arquivo que mudou de nome ou de pasta continua sendo o mesmo filme. Dois filmes nunca têm exatamente o mesmo
    /// tamanho em bytes; se houver dúvida, não mexe.
    /// </summary>
    public static Ficha? MesmoFilme(long tamanho, IEnumerable<Ficha> sumidos) => sumidos.Where(f => f.Tamanho == tamanho).Take(2).ToList() is [var um] ? um : null;
}

public sealed record Capitulo(double Inicio, string Nome);

public static partial class Capitulos
{
    [GeneratedRegex(@"(?i)^\s*(chapter|cap[ií]tulo|cap\.?|chapitre|kapitel)?\s*\d+\s*$|^\d+:\d+")] private static partial Regex SemNome();

    /// <summary>Quase todo disco só numera os capítulos.</summary>
    public static string Nome(int n, string? titulo) => string.IsNullOrWhiteSpace(titulo) || SemNome().IsMatch(titulo) ? $"Capítulo {n + 1}" : titulo.Trim();

    public static int Em(IReadOnlyList<Capitulo> l, double t)
    {
        var r = -1;
        for (var i = 0; i < l.Count && l[i].Inicio <= t + 0.05; i++) r = i;
        return r;
    }

    /// <summary>Voltar leva ao começo do capítulo atual e, logo depois dele, ao anterior.</summary>
    public static double? Vizinho(IReadOnlyList<Capitulo> l, double t, int sentido)
    {
        if (l.Count == 0) return null;
        var i = Em(l, t);
        if (sentido > 0) return i + 1 < l.Count ? l[i + 1].Inicio : null;
        if (i < 0) return 0;
        return t - l[i].Inicio > 4 || i == 0 ? l[i].Inicio : l[i - 1].Inicio;
    }
}
