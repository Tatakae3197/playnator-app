using System.Text.Json;
using Playnator.Core;
using Xunit;

public class ColecaoTestes
{
    static Ficha F(string nome, int ano = 2000, string[]? selos = null, bool visto = false, int? colecao = null, string elenco = "", double nota = 0, double dur = 0, int dias = 100) => new()
    {
        Caminho = nome + ".mkv", Nome = nome, Ano = ano, Rotulos = [.. selos ?? []], Terminado = visto, ColecaoId = colecao, ColecaoNome = colecao is null ? "" : "Saga " + colecao,
        Elenco = elenco == "" ? [] : [new(elenco, "Papel", null)], Nota = nota, Duracao = dur, Adicionado = new DateTime(2026, 12, 24).AddDays(-dias), Generos = ano > 2010 ? ["Drama"] : ["Ação"],
    };

    [Fact]
    public void FiltraEOrdena()
    {
        Ficha[] l = [F("O Zelo", 1999), F("Água", 2020, ["4K", "Dolby Vision"]), F("The Bola", 2005, ["4K", "HDR"], visto: true), F("Casa", 2015, ["1080p"], elenco: "José Ninguém", nota: 9)];
        string[] N(Filtro f) => [.. Estante.Filtrar(l, f).Select(x => x.Nome)];
        Assert.Equal(["Água", "The Bola", "Casa", "O Zelo"], N(new()));
        Assert.Equal(["Água", "The Bola"], N(new() { Selos = new HashSet<string> { "HDR" } }));
        Assert.Equal(["Água"], N(new(NaoVistos: true) { Selos = new HashSet<string> { "4K" } }));
        Assert.Equal(["Casa"], N(new("jose ning")));
        Assert.Equal(["Água"], N(new("agua")));
        Assert.Equal(["Água"], N(new("2020")));
        Assert.Equal("Casa", N(new(Ordem: Ordem.Nota))[0]);
        Assert.Equal(["Água", "Casa"], N(new(Genero: "Drama")));
    }

    [Fact]
    public void JuntaColecoes()
    {
        var c = Estante.Colecoes([F("B", 2003, colecao: 7), F("A", 2001, colecao: 7), F("Só um", 2002, colecao: 8), F("Nenhuma")]);
        Assert.Equal(["A", "B"], Assert.Single(c).Filmes.Select(f => f.Nome));
        Assert.Equal("Duna", Estante.NomeDaColecao("Duna - Coleção"));
        Assert.Equal("O Poderoso Chefão", Estante.NomeDaColecao("Coleção O Poderoso Chefão"));
        Assert.Equal("Matrix", Estante.NomeDaColecao("Matrix (Coleção)"));
    }

    [Fact]
    public void JuntaDeVariosJeitos()
    {
        Ficha P(string nome, int? ano, string direcao, string[] elenco, double nota, double min, string idade, params string[] generos)
        {
            var f = F(nome, nota: nota, dur: min * 60);
            (f.Ano, f.Direcao, f.Elenco, f.Classificacao, f.Generos) = (ano, direcao, [.. elenco.Select(n => new Ator(n, "", n + ".jpg"))], idade, [.. generos]);
            return f;
        }
        Ficha[] l = [P("Um", 1999, "Ana, Bia", ["Zeca", "Rui"], 9.1, 80, "18 anos", "Drama"), P("Dois", 1994, "Ana", ["Rui", "Zeca", "Zeca"], 7, 119, "Livre", "Drama", "Ação"),
            P("Três", 2021, "Bia", ["Rui"], 5.2, 200, "10 anos", "Ação"), P("Quatro", null, "", [], 0, 0, "")];
        string[] N(Agrupar por) => [.. Estante.Colecoes(l, por).Select(c => c.Nome + ": " + string.Join(", ", c.Filmes.Select(f => f.Nome)))];
        Assert.Empty(N(Agrupar.Sagas));
        Assert.Equal(["Ana: Dois, Um", "Bia: Um, Três"], N(Agrupar.Diretores));
        // Quem tem mais filmes vem antes, e ninguém conta duas vezes no mesmo filme.
        Assert.Equal(["Rui: Dois, Um, Três", "Zeca: Dois, Um"], N(Agrupar.Atores));
        Assert.Equal("Rui.jpg", Estante.Colecoes(l, Agrupar.Atores)[0].Foto);
        Assert.Equal(["Ação: Dois, Três", "Drama: Dois, Um"], N(Agrupar.Generos));
        Assert.Equal(["Anos 2020: Três", "Anos 90: Dois, Um"], N(Agrupar.Decadas));
        Assert.Equal(["2021: Três", "1999: Um", "1994: Dois"], N(Agrupar.Anos));
        Assert.Equal(["Nota 9 ou mais: Um", "Nota 7 a 8: Dois", "Abaixo de 6: Três"], N(Agrupar.Notas));
        Assert.Equal(["Até 1h30: Um", "De 1h30 a 2h: Dois", "Mais de 3h: Três"], N(Agrupar.Duracao));
        Assert.Equal(["Livre: Dois", "10 anos: Três", "18 anos: Um"], N(Agrupar.Idade));
        Assert.Empty(N(Agrupar.Qualidade));
    }

    [Fact]
    public void ReconheceFilmeQueMudouDeLugar()
    {
        var a = F("A"); a.Tamanho = 10;
        var b = F("B"); b.Tamanho = 20;
        var c = F("C"); c.Tamanho = 20;
        Assert.Same(a, Estante.MesmoFilme(10, [a, b]));
        Assert.Null(Estante.MesmoFilme(20, [a, b, c])); // dúvida: não mexe
        Assert.Null(Estante.MesmoFilme(5, [a]));
    }

    [Fact]
    public void DestaqueERecentes()
    {
        var meio = F("Meio");
        var novo = F("Novo", dias: 1);
        Assert.Same(meio, Estante.Destaque([meio], [novo]));
        Assert.Same(novo, Estante.Destaque([], [meio, novo]));
        Assert.Null(Estante.Destaque([], []));
        Ficha[] muitos = [.. Enumerable.Range(0, 8).Select(i => F("F" + i, dias: i * 20))];
        Assert.Equal(["F0", "F1", "F2"], Estante.Recentes(muitos, new(2026, 12, 24)).Select(f => f.Nome));
        Assert.Empty(Estante.Recentes(muitos[..3], new(2026, 12, 24)));
    }

    [Fact]
    public void CapitulosComNomeEVizinhos()
    {
        Assert.Equal("Capítulo 3", Capitulos.Nome(2, "Chapter 03"));
        Assert.Equal("Capítulo 1", Capitulos.Nome(0, "00:00:00.000"));
        Assert.Equal("A fuga", Capitulos.Nome(4, " A fuga "));
        Capitulo[] l = [new(0, "1"), new(100, "2"), new(200, "3")];
        Assert.Equal(1, Capitulos.Em(l, 150));
        Assert.Equal(200, Capitulos.Vizinho(l, 150, 1));
        Assert.Equal(100, Capitulos.Vizinho(l, 150, -1));
        Assert.Equal(0, Capitulos.Vizinho(l, 102, -1));
        Assert.Null(Capitulos.Vizinho(l, 250, 1));
        Assert.Null(Capitulos.Vizinho([], 5, 1));
    }

    [Fact]
    public void LeAFichaDoTmdb()
    {
        var d = Tmdb.LerDetalhes(JsonDocument.Parse("""
            {"id":5,"title":"Duna: Parte Dois","original_title":"Dune: Part Two","release_date":"2024-02-27","overview":"Areia","vote_average":8.1,"poster_path":"/p.jpg",
             "genres":[{"id":1,"name":"Aventura"}],"belongs_to_collection":{"id":9,"name":"Duna - Coleção"},
             "credits":{"crew":[{"job":"Producer","name":"X"},{"job":"Director","name":"Denis Villeneuve"}],"cast":[{"name":"Zendaya","character":"Chani","profile_path":"/z.jpg"}]},
             "videos":{"results":[{"site":"YouTube","type":"Trailer","key":"en-1","iso_639_1":"en","official":true},{"site":"YouTube","type":"Trailer","key":"pt_1","iso_639_1":"pt"},{"site":"YouTube","type":"Trailer","key":"a b","iso_639_1":"pt"}]},
             "release_dates":{"results":[{"iso_3166_1":"US","release_dates":[{"certification":"PG-13"}]},{"iso_3166_1":"BR","release_dates":[{"certification":""},{"certification":"14"}]}]},
             "images":{"logos":[{"file_path":"/a.svg","iso_639_1":"pt"},{"file_path":"/b.png","iso_639_1":"en"}]}}
            """).RootElement);
        Assert.Equal(("Denis Villeneuve", "14 anos", "pt_1", 9, "Duna", "/b.png"), (d.Direcao, d.Classificacao, d.Trailer, d.ColecaoId, d.ColecaoNome, d.Logo));
        Assert.Equal(new Ator("Zendaya", "Chani", "/z.jpg"), Assert.Single(d.Elenco));
        // Filme pouco conhecido vem quase sem nada.
        var pouco = Tmdb.LerDetalhes(JsonDocument.Parse("""{"id":1,"title":"X","belongs_to_collection":null}""").RootElement);
        Assert.Equal(("", "", null, null), (pouco.Direcao, pouco.Classificacao, pouco.Trailer, pouco.ColecaoId));
    }

    /// <summary>O fundo nunca fica mais escuro que a sala, e no fim da imagem só sobra a sala com a luz.</summary>
    [Fact]
    public void FundoSemRiscosNemEmenda()
    {
        const int L = 200, A = 120, Area = 80;
        var foto = Enumerable.Repeat(new byte[] { 200, 120, 90, 0 }, 64 * 36).SelectMany(x => x).ToArray();
        foreach (var r in new[] { Receita.Destaque, Receita.Ficha, Receita.Colecao })
        {
            var (com, sem) = (Pintura.Montar(foto, 64, 36, L, A, Area, (40, 90, 150), r), Pintura.Montar(null, 0, 0, L, A, Area, (40, 90, 150), r));
            for (var i = 0; i < com.Length; i += 4)
            {
                Assert.True(com[i] >= Pintura.Sala.B - 1 && com[i + 1] >= Pintura.Sala.G - 1 && com[i + 2] >= Pintura.Sala.R - 1);
                if (i / 4 / L >= Area - 1) Assert.True(Math.Abs(com[i] - sem[i]) <= 1);
            }
            Assert.True(com[(5 * L + L - 9) * 4] > sem[(5 * L + L - 9) * 4] + 10);
        }
    }

    /// <summary>Quem vem da 0.9.1 não pode perder o ponto dos filmes nem as capas.</summary>
    [Fact]
    public void LeAEstanteDaVersaoAnterior()
    {
        var f = System.Text.Json.JsonSerializer.Deserialize<Ficha>("""
            {"Caminho":"D:\\Filmes\\A.mkv","Tamanho":70000000000,"Nome":"A","Ano":2019,"Serie":false,"Adicionado":"2026-12-22T10:00:00-03:00","Duracao":7000.5,"Rotulos":["4K"],
             "Sondado":true,"ProcuradoNoTmdb":true,"Sinopse":"S","Capa":"x-capa.jpg","Quadro":"x-quadro.jpg","Fundo":null,"Posicao":1234.5,"VistoEm":"2026-12-23T21:00:00-03:00","Terminado":false}
            """)!;
        Assert.Equal((1234.5, "x-capa.jpg", 70000000000), (f.Posicao, f.Capa, f.Tamanho));
        // Falta ler o que a versão nova guarda a mais.
        Assert.Equal((0, false), (f.Sonda, f.Detalhado));
    }

    [Fact]
    public void GravacaoSobreviveAArquivoEstragado()
    {
        var c = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        Guarda.Salvar(c, new List<int> { 1 });
        Guarda.Salvar(c, new List<int> { 1, 2 });
        File.WriteAllBytes(c, new byte[64]); // é o que sobra quando a luz cai durante a gravação
        Assert.Single(Guarda.Ler<List<int>>(c)!);
        Guarda.Salvar(c, new List<int> { 1, 2, 3 });
        File.Delete(c);
        Assert.Single(Guarda.Ler<List<int>>(c)!); // o estragado não apagou a cópia boa
        Assert.Null(Guarda.Ler<List<int>>(c + "x"));
    }
}
