using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Playnator.Core;

namespace Playnator;

public enum Fonte { Automatica, OutraDaInternet, Traduzir }

/// <summary>O que o serviço precisa saber do filme aberto.</summary>
public sealed record FilmeAberto(string Caminho, List<Faixa> Faixas, Faixa? Audio, double Duracao, double Fps, Func<double> Posicao);

/// <summary>Procura a legenda do jeito mais rápido ao mais demorado, sem nunca atrasar o filme.</summary>
public sealed class ServicoLegendas : IDisposable
{
    static readonly HttpClient Http = CriarHttp();
    static HttpClient CriarHttp() => new() { Timeout = TimeSpan.FromSeconds(100), MaxResponseContentBufferSize = 20 << 20 };
    public static readonly string Versao = typeof(ServicoLegendas).Assembly.GetName().Version!.ToString(3);
    /// <summary>Como se fala: 1.0, e 1.0.1 quando há correção.</summary>
    public static string VersaoCurta => Versao.EndsWith(".0") ? Versao[..^2] : Versao;

    CancellationTokenSource _parar = new();
    readonly HashSet<long> _usadas = [];
    string? _filme;

    /// <summary>Caminho do arquivo e de onde ele veio. Pode repetir o mesmo caminho com mais falas.</summary>
    public event Action<string, string>? Pronta;
    /// <summary>Andamento para mostrar junto dos controles, ou null.</summary>
    public event Action<string?>? Estado;
    public event Action<string>? Recado;

    public void Parar() { _parar.Cancel(); _parar = new(); Estado?.Invoke(null); }
    public void Dispose() => _parar.Cancel();

    public async Task Procurar(FilmeAberto f, Fonte fonte)
    {
        Parar();
        var ct = _parar.Token;
        if (_filme != f.Caminho) { _filme = f.Caminho; _usadas.Clear(); }
        try { await Task.Run(() => Seguir(f, fonte, ct), ct); }
        catch (OperationCanceledException) { }
        catch (AvisoException e) { Log.Escrever("legenda: " + e.Message); if (!ct.IsCancellationRequested) Recado?.Invoke(e.Message); }
        catch (HttpRequestException e) { Log.Escrever("legenda: " + e); if (!ct.IsCancellationRequested) Recado?.Invoke("Sem conexão para buscar a legenda."); }
        catch (Exception e) { Log.Escrever("legenda: " + e); if (!ct.IsCancellationRequested) Recado?.Invoke("Não consegui preparar a legenda."); }
        finally { if (!ct.IsCancellationRequested) Estado?.Invoke(null); }
    }

    async Task Seguir(FilmeAberto f, Fonte fonte, CancellationToken ct)
    {
        if (fonte == Fonte.Automatica)
        {
            // Passos 1 e 2: arquivo ao lado e legenda completa do disco já foram escolhidos ao abrir.
            var atual = Faixas.EscolherLegenda(f.Faixas, f.Audio);
            if (f.Audio is not null && Faixas.Portugues(f.Audio)) return;
            if (atual is not null && !Faixas.SoLetreiros(atual)) return;
            if (File.Exists(Reserva(f.Caminho))) { Entregar(Reserva(f.Caminho), "Legenda gerada antes pelo Playnator"); return; }
            if (File.Exists(Parcial(f.Caminho))) fonte = Fonte.Traduzir; // continua a tradução interrompida
        }

        var conta = Cofre.Ler();
        var site = conta is null ? null : new OpenSubtitles(Http, conta, Versao);
        if (fonte == Fonte.OutraDaInternet && site is null) throw new AvisoException("Primeiro informe a sua conta da OpenSubtitles em Ajustes.");

        if (site is not null && fonte is Fonte.Automatica or Fonte.OutraDaInternet)
        {
            // Passo 3.
            Estado?.Invoke("Procurando legenda na OpenSubtitles");
            try
            {
                if (await DaInternet(site!, f, "pt-br,pt-pt", ct) is { } l)
                {
                    Entregar(Gravar(f.Caminho, l.Falas), "Legenda da OpenSubtitles" + (l.Conferida ? ", sincronia conferida" : ""));
                    return;
                }
            }
            // Site fora do ar ou limite esgotado: ainda dá para traduzir.
            catch (Exception e) when (fonte == Fonte.Automatica && e is AvisoException or HttpRequestException) { Log.Escrever("OpenSubtitles: " + e.Message); Recado?.Invoke(e is AvisoException ? e.Message : "A OpenSubtitles não respondeu."); }
            if (fonte == Fonte.OutraDaInternet) throw new AvisoException("Não achei outra legenda em português para este filme.");
        }
        // Quase 6 GB nunca são baixados sem a pessoa pedir: a internet dela pode ser limitada, e o disco, pequeno.
        if (fonte == Fonte.Automatica && !IaPronta)
            throw new AvisoException(site is null
                ? "Sem legenda em português no disco. Informe a sua conta da OpenSubtitles em Ajustes."
                : "Não achei legenda em português. O botão de legenda também traduz do inglês aqui no computador.");
        await Traduzida(f, site, ct);
    }

    // ---------- OpenSubtitles ----------

    async Task<(List<Fala> Falas, bool Conferida)?> DaInternet(OpenSubtitles site, FilmeAberto f, string idiomas, CancellationToken ct)
    {
        var (nome, ano) = Filme.NomeEAno(f.Caminho);
        await site.Entrar(ct);
        var achadas = (await site.Buscar(Filme.Hash(f.Caminho), nome, ano, f.Fps, idiomas, ct)).Where(c => !_usadas.Contains(c.Arquivo))
            // Brasil antes de Portugal, sempre.
            .OrderBy(c => c.Idioma == "pt-pt").ThenByDescending(c => c.Nota).ToList();
        Log.Escrever($"OpenSubtitles: \"{nome}\" {ano}, {idiomas}: {achadas.Count} achadas");
        List<Fala>? reserva = null;
        List<Trecho>? trechos = null;
        // Baixa no máximo três, para poupar o limite diário.
        foreach (var c in achadas.Take(3))
        {
            var falas = await site.Baixar(c, ct);
            _usadas.Add(c.Arquivo);
            Estado?.Invoke("Conferindo a sincronia da legenda");
            trechos ??= await LerTrechos(f, falas, ct);
            var a = Sincronia.Calcular(falas, trechos);
            Log.Escrever($"legenda {c.Arquivo} ({c.Lancamento}): escala {a.Escala:0.0000}, atraso {a.Atraso}, confiança {a.Confianca:0.0}");
            if (a.Confiavel) return (a.Precisa ? a.Aplicar(falas) : falas, true);
            if (c.HashIgual) return (falas, false);
            reserva ??= falas;
        }
        return reserva is null ? null : (reserva, false);
    }

    static async Task<List<Trecho>> LerTrechos(FilmeAberto f, List<Fala> falas, CancellationToken ct)
    {
        var r = new List<Trecho>();
        if (f.Audio is not { IndiceNoArquivo: { } indice }) return r;
        foreach (var t in Sincronia.Escolher(falas, f.Duracao))
        {
            var pcm = new List<byte>();
            // Num arquivo com defeito o som pode não existir, e a procura leria o disco inteiro. O normal são oito segundos.
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                // -readrate limita a leitura do disco, para o filme não engasgar.
                await foreach (var b in Processos.Ffmpeg(["-ss", t.ToString(System.Globalization.CultureInfo.InvariantCulture), "-readrate", "12", "-t", "90", "-i", f.Caminho, "-map", $"0:{indice}",
                "-af", Leitores.Filtro(f.Audio.Canais >= 6) + ",highpass=f=200,lowpass=f=3400", "-ar", "8000", "-ac", "1", "-f", "s16le", "pipe:1"], 1 << 16, limite.Token)) pcm.AddRange(b.Span);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Log.Escrever("legenda: o som demorou demais para ser lido"); return []; }
            var s = new short[pcm.Count / 2];
            Buffer.BlockCopy(pcm.ToArray(), 0, s, 0, s.Length * 2);
            r.Add(new(t, s));
        }
        return r;
    }

    // ---------- Tradução ----------

    async Task Traduzida(FilmeAberto f, OpenSubtitles? site, CancellationToken ct)
    {
        var filme = Filme.NomeEAno(f.Caminho).Nome;
        List<Fala>? inteira = null;
        Dictionary<int, string>? feitas = null;
        string origem = "", idioma = "inglês";

        if (LerParcial(f.Caminho) is { } p) (inteira, feitas, origem, idioma) = (p.Falas, p.Feitas, p.Origem, p.Idioma);

        // Passo 4: texto da internet e, se não houver, texto que já esteja no arquivo.
        if (inteira is null && site is not null)
        {
            Estado?.Invoke("Procurando legenda em inglês");
            try { if (await DaInternet(site, f, "en", ct) is { } l) (inteira, origem) = (l.Falas, "traduzida do inglês, da OpenSubtitles"); }
            catch (Exception e) when (e is AvisoException or HttpRequestException) { Log.Escrever("OpenSubtitles em inglês: " + e.Message); }
        }
        if (inteira is null)
        {
            var en = f.Faixas.Where(x => x.Tipo == "sub" && x.IndiceNoArquivo is not null && !x.Externa && Faixas.Ingles(x) && !Faixas.SoLetreiros(x) && !Faixas.Comentario(x))
                .OrderBy(x => x.ParaSurdos).ToList();
            if (en.FirstOrDefault(x => x.Codec is "subrip" or "ass" or "mov_text" or "webvtt" or "text") is { } texto)
            {
                Estado?.Invoke("Lendo a legenda em inglês do disco");
                var b = new List<byte>();
                await foreach (var x in Processos.Ffmpeg(["-i", f.Caminho, "-map", $"0:{texto.IndiceNoArquivo}", "-f", "srt", "pipe:1"], 1 << 16, ct)) b.AddRange(x.Span);
                inteira = Legenda.LimparTudo(Legenda.Ler(Legenda.Decodificar([.. b])));
                origem = "traduzida do inglês do disco";
                if (inteira.Count == 0) inteira = null;
            }
        }
        if (inteira is null)
            throw new AvisoException(site is null
                ? "Sem legenda em português no disco. Informe a sua conta da OpenSubtitles em Ajustes."
                : "Não achei legenda em português nem em inglês para este filme.");
        await Baixar(Modelo.Traducao, ct);

        Estado?.Invoke("Ligando a IA de tradução");
        using var servidor = new ServidorDeTraducao(Modelo.Traducao.Caminho);
        var tradutor = new Tradutor(servidor.Http, servidor.Endereco, filme, idioma);
        tradutor.Juntar(inteira);
        if (feitas is not null) tradutor.Retomar(feitas);
        await servidor.Esperar(ct);

        var provisorio = Path.Combine(Directory.CreateDirectory(Pastas.Arquivo("legendas")).FullName, Marca(f.Caminho) + ".pt-BR.srt");
        while (tradutor.Proximas(f.Posicao()) is { Count: > 0 } quais)
        {
            await tradutor.Traduzir(quais, ct);
            // O último bloco já sai na versão final.
            if (tradutor.Prontas >= tradutor.Total) break;
            File.WriteAllText(provisorio, Legenda.Escrever(tradutor.Resultado()), new UTF8Encoding(true));
            Pronta?.Invoke(provisorio, "Legenda " + origem);
            GravarParcial(f.Caminho, new(inteira, tradutor.Feitas(), origem, idioma));
            Estado?.Invoke($"Traduzindo a legenda: {100.0 * tradutor.Prontas / tradutor.Total:0}%");
        }
        Entregar(Gravar(f.Caminho, tradutor.Resultado()), "Legenda " + origem);
        try { File.Delete(Parcial(f.Caminho)); File.Delete(Parcial(f.Caminho) + ".antes"); File.Delete(provisorio); } catch (IOException) { }
    }

    public static async Task BaixarTudo(Action<string> estado, CancellationToken ct)
    {
        await Modelo.Traducao.Baixar(Http, new Andamento(p => estado($"Baixando a IA de tradução: {p:0%} de {Modelo.Traducao.Tamanho / 1e9:0.0} GB")), ct);
    }

    public static bool IaPronta => Modelo.Traducao.Pronto;

    async Task Baixar(Modelo m, CancellationToken ct)
    {
        if (m.Pronto) return;
        Recado?.Invoke($"Baixando a IA de {m.Nome}, só desta vez: {m.Tamanho / 1e9:0.0} GB");
        await m.Baixar(Http, new Andamento(p => Estado?.Invoke($"Baixando a IA de {m.Nome}: {p:0%}")), ct);
    }

    /// <summary>Avisa no máximo uma vez por ponto percentual.</summary>
    sealed class Andamento(Action<double> avisar) : IProgress<double>
    {
        int _ultimo = -1;
        public void Report(double v) { var i = (int)(v * 100); if (i != _ultimo) { _ultimo = i; avisar(v); } }
    }

    // ---------- Arquivos ----------

    void Entregar(string caminho, string origem) => Pronta?.Invoke(caminho, origem);

    static string Gravar(string filme, List<Fala> falas)
    {
        var texto = Legenda.Escrever(falas);
        var aoLado = Path.ChangeExtension(filme, null) + ".pt-BR.srt";
        try
        {
            // Nunca apaga uma legenda que já estava lá: ela vira cópia.
            if (File.Exists(aoLado)) File.Move(aoLado, aoLado + ".anterior", true);
            File.WriteAllText(aoLado, texto, new UTF8Encoding(true));
            return aoLado;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Escrever("sem permissão na pasta do filme: " + e.Message);
            var reserva = Reserva(filme);
            File.WriteAllText(reserva, texto, new UTF8Encoding(true));
            return reserva;
        }
    }

    /// <summary>Usada quando não dá para gravar ao lado do filme.</summary>
    public static string Reserva(string filme) => Path.Combine(Directory.CreateDirectory(Pastas.Arquivo("legendas")).FullName, Marca(filme) + ".final.srt");

    static string Marca(string filme) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(filme.ToLowerInvariant())))[..16];

    sealed record Andamentos(List<Fala> Falas, Dictionary<int, string> Feitas, string Origem, string Idioma);
    static string Parcial(string filme) => Path.Combine(Directory.CreateDirectory(Pastas.Arquivo("legendas")).FullName, Marca(filme) + ".json");
    static void GravarParcial(string filme, Andamentos a) => Guarda.Salvar(Parcial(filme), a);
    static Andamentos? LerParcial(string filme) => Guarda.Ler<Andamentos>(Parcial(filme));

    // ---------- Ajuste manual ----------

    static readonly string CaminhoAjustes = Pastas.Arquivo("ajustes.json");
    static Dictionary<string, double> Ajustes() => Guarda.Ler<Dictionary<string, double>>(CaminhoAjustes) ?? [];
    public static double LerAjuste(string filme) => Ajustes().GetValueOrDefault(Marca(filme));
    public static void GravarAjuste(string filme, double s)
    {
        var a = Ajustes();
        if (Math.Abs(s) < 0.01) a.Remove(Marca(filme)); else a[Marca(filme)] = s;
        Guarda.Salvar(CaminhoAjustes, a);
    }
}
