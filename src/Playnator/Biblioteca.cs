using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Playnator.Core;

namespace Playnator;

/// <summary>Cartão da estante. As imagens abrem fora da thread da tela, para a rolagem não travar.</summary>
public sealed class Item(Ficha f) : INotifyPropertyChanged
{
    sealed class Guardada { public string? De; public ImageSource? Foto; }

    public Ficha Ficha { get; } = f;
    public event PropertyChangedEventHandler? PropertyChanged;
    readonly Guardada _capa = new(), _paisagem = new();

    public string Nome => Ficha.Nome;
    public string Detalhe => string.Join("   ", new[] { Ficha.Ano?.ToString() ?? "", Catalogo.Duracao(Ficha.Duracao) }.Where(x => x != ""));
    /// <summary>O disco deste arquivo está conectado.</summary>
    public bool Ligado { get; private set; } = true;
    public void Ligar(bool v) { if (v == Ligado) return; Ligado = v; Mudou(); }
    public string Aviso => !Ligado ? "Disco desligado" : Integridade.Incompleto(Ficha.Vazio) ? "Incompleto" : "";
    public Visibility ComAviso => Aviso == "" ? Visibility.Collapsed : Visibility.Visible;
    public double Luz => Aviso == "" ? 1 : 0.4;
    /// <summary>Como esta cópia aparece na ficha de outra.</summary>
    public string Copia => $"Outra cópia: {string.Join(", ", Ficha.Rotulos.Prepend($"{Ficha.Tamanho / 1e9:0.0} GB").Append(Aviso.ToLowerInvariant()).Where(x => x != ""))}, em {Path.GetDirectoryName(Ficha.Caminho)}";
    public string Falta => Ficha.Duracao > 0 ? $"Faltam {Catalogo.Duracao(Math.Max(60, Ficha.Duracao - Ficha.Posicao))}" : "";
    public double Progresso => Ficha.Duracao > 0 && !Ficha.Terminado ? Math.Clamp(Ficha.Posicao / Ficha.Duracao, 0, 1) : 0;
    public Visibility ComProgresso => Progresso > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Visto => Ficha.Terminado ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NomeNaCapa => Ficha.Capa is null ? Visibility.Visible : Visibility.Collapsed;

    public ImageSource? Capa => Pegar(_capa, Ficha.Capa ?? Ficha.Quadro, 164, nameof(Capa));
    public ImageSource? Paisagem => Pegar(_paisagem, Ficha.Fundo ?? Ficha.Quadro ?? Ficha.Capa, 288, nameof(Paisagem));

    ImageSource? Pegar(Guardada g, string? arquivo, int largura, string nome)
    {
        if (g.De != arquivo) { g.De = arquivo; _ = Carregar(g, arquivo, largura, nome); }
        return g.Foto;
    }

    async Task Carregar(Guardada g, string? arquivo, int largura, string nome)
    {
        var foto = await Imagens.Abrir(arquivo, largura);
        if (g.De != arquivo) return; // trocou enquanto abria
        g.Foto = foto;
        PropertyChanged?.Invoke(this, new(nome));
    }

    public void Mudou() => PropertyChanged?.Invoke(this, new(null));
}

/// <summary>Uma coleção na estante, com as capas dos primeiros filmes e, se for de um ator, o rosto dele.</summary>
public sealed class ItemColecao(Colecao c, List<Item> filmes) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    ImageSource? _rosto;
    bool _pedido;
    public ImageSource? Rosto { get { if (!_pedido) { _pedido = true; _ = Carregar(); } return _rosto; } }
    async Task Carregar() { if (await Imagens.Abrir(Colecao.Foto, 72) is { } b) { _rosto = b; PropertyChanged?.Invoke(this, new(nameof(Rosto))); } }
    public Visibility ComRosto => Colecao.Foto is null ? Visibility.Collapsed : Visibility.Visible;
    public Colecao Colecao { get; } = c;
    public List<Item> Filmes { get; } = filmes;
    public string Nome => Colecao.Nome;
    public string Detalhe => Filmes.Count == 1 ? "1 filme" : $"{Filmes.Count} filmes";
    public Item Primeiro => Filmes[0];
    public Item? Segundo => Filmes.Count > 1 ? Filmes[1] : null;
    public Visibility ComSegundo => Filmes.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    public Item? Terceiro => Filmes.Count > 2 ? Filmes[2] : null;
}

/// <summary>Abre as imagens guardadas já no tamanho em que vão aparecer.</summary>
public static class Imagens
{
    public static readonly string Pasta = Directory.CreateDirectory(Pastas.Arquivo("capas")).FullName;
    static readonly SemaphoreSlim Fila = new(3);
    /// <summary>Ampliação da tela no Windows. Com 150%, a imagem precisa de 1,5 vez mais pontos.</summary>
    public static double Escala { get; set; } = 1;

    public static async Task<BitmapSource?> Abrir(string? arquivo, int largura)
    {
        if (arquivo is null) return null;
        var pontos = (int)Math.Ceiling(largura * Escala);
        await Fila.WaitAsync();
        try { return await Task.Run(() => Ler(Path.Combine(Pasta, arquivo), pontos)); }
        finally { Fila.Release(); }
    }

    static BitmapImage? Ler(string caminho, int pontos)
    {
        try
        {
            using var f = File.OpenRead(caminho);
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = pontos;
            b.StreamSource = f;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or FormatException or ArgumentException or OverflowException) { return null; }
    }

    /// <summary>Abre uma imagem que veio da internet, sem guardar.</summary>
    public static BitmapSource? DosBytes(byte[] b, int pontos)
    {
        try
        {
            var i = new BitmapImage();
            i.BeginInit();
            i.CacheOption = BitmapCacheOption.OnLoad;
            if (pontos > 0) i.DecodePixelWidth = pontos;
            i.StreamSource = new MemoryStream(b);
            i.EndInit();
            i.Freeze();
            return i;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FormatException or ArgumentException) { return null; }
    }

    /// <summary>O fundo original chega a 4K e vários megabytes; na estante bastam 2560 pontos.</summary>
    public static byte[] Reduzir(byte[] b, int largura)
    {
        if (DosBytes(b, largura) is not { } i) return b;
        var e = new JpegBitmapEncoder { QualityLevel = 92 };
        e.Frames.Add(BitmapFrame.Create(i));
        using var m = new MemoryStream();
        e.Save(m);
        return m.Length < b.Length ? m.ToArray() : b;
    }

    /// <summary>Cor que mais marca a imagem, escurecida. É a luz que o filme joga na sala.</summary>
    public static Color Luz(BitmapSource foto)
    {
        var p = new FormatConvertedBitmap(new TransformedBitmap(foto, new ScaleTransform(32.0 / foto.PixelWidth, 18.0 / foto.PixelHeight)), PixelFormats.Bgr32, null, 0);
        var b = new byte[p.PixelWidth * p.PixelHeight * 4];
        p.CopyPixels(b, p.PixelWidth * 4, 0);
        double r = 0, g = 0, a = 0, peso = 0;
        for (var i = 0; i < b.Length; i += 4)
        {
            double maior = Math.Max(b[i], Math.Max(b[i + 1], b[i + 2])), menor = Math.Min(b[i], Math.Min(b[i + 1], b[i + 2]));
            // Pontos coloridos contam muito mais que os cinza.
            var w = 0.02 + (maior - menor) / 255 * (maior / 255);
            (r, g, a, peso) = (r + b[i + 2] * w, g + b[i + 1] * w, a + b[i] * w, peso + w);
        }
        (r, g, a) = (r / peso, g / peso, a / peso);
        var k = 150 / Math.Max(60, Math.Max(r, Math.Max(g, a)));
        return Color.FromRgb((byte)Math.Min(255, r * k), (byte)Math.Min(255, g * k), (byte)Math.Min(255, a * k));
    }

    /// <summary>Um título desenhado em preto sumiria no fundo escuro.</summary>
    public static bool Claro(BitmapSource logo)
    {
        var p = new FormatConvertedBitmap(logo, PixelFormats.Bgra32, null, 0);
        var b = new byte[p.PixelWidth * p.PixelHeight * 4];
        p.CopyPixels(b, p.PixelWidth * 4, 0);
        double soma = 0, peso = 0;
        for (var i = 0; i < b.Length; i += 16) { var w = b[i + 3] / 255.0; soma += (b[i] * 0.07 + b[i + 1] * 0.72 + b[i + 2] * 0.21) * w; peso += w; }
        return peso > 0 && soma / peso > 95;
    }
}

/// <summary>Pastas, estante, capas e ponto de cada filme.</summary>
public sealed class Biblioteca
{
    /// <summary>Sobe quando a leitura do arquivo passa a guardar mais coisas.</summary>
    const int VersaoDaSonda = 3;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 40 << 20 };
    static readonly string Caminho = Pastas.Arquivo("biblioteca.json");

    sealed class Guardado { public List<string> Pastas { get; set; } = []; public Dictionary<string, Ficha> Filmes { get; set; } = []; }
    readonly Guardado _g;
    readonly Dictionary<Ficha, Item> _itens = [];
    CancellationTokenSource _parar = new();

    public ObservableCollection<Item> Filmes { get; } = [];
    public ObservableCollection<Item> Continuar { get; } = [];
    public ObservableCollection<Item> Recentes { get; } = [];
    public ObservableCollection<ItemColecao> Colecoes { get; } = [];
    /// <summary>Os jeitos de juntar que dão alguma coleção nesta estante.</summary>
    public IReadOnlyList<Agrupar> Tipos { get; private set; } = [];
    public Agrupar Tipo { get; private set; }
    Agrupar _querido;
    public void JuntarPor(Agrupar por) { _querido = por; Mostrar(); }
    public Item? Destaque { get; private set; }
    public IReadOnlyList<string> Pastas_ => _g.Pastas;
    public Filtro Filtro { get; private set; } = new();
    /// <summary>Selos e gêneros que existem nesta estante. Filtro que não acharia nada não aparece.</summary>
    public IReadOnlyList<string> Selos { get; private set; } = [];
    public IReadOnlyList<string> Generos { get; private set; } = [];
    public int Total { get; private set; }
    /// <summary>Enquanto um filme toca, a estante não usa o disco.</summary>
    public Func<bool> Ocupado { get; set; } = () => false;
    /// <summary>Andamento para mostrar no alto, ou null.</summary>
    public event Action<string?>? Estado;
    /// <summary>Algo que a pessoa precisa saber uma vez.</summary>
    public event Action<string>? Recado;
    public event Action? Mudou;

    public Biblioteca()
    {
        _g = Guarda.Ler<Guardado>(Caminho) ?? new();
        _g.Filmes = new(_g.Filmes, StringComparer.OrdinalIgnoreCase);
    }

    void Salvar()
    {
        try { Guarda.Salvar(Caminho, _g); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Escrever("biblioteca: " + e.Message); }
    }

    public void Juntar(string pasta)
    {
        if (!_g.Pastas.Contains(pasta, StringComparer.OrdinalIgnoreCase)) _g.Pastas.Add(pasta);
        Salvar();
    }

    public void Tirar(string pasta) { _g.Pastas.RemoveAll(p => p.Equals(pasta, StringComparison.OrdinalIgnoreCase)); Salvar(); }

    public void Filtrar(Filtro f) { Filtro = f; Mostrar(); }

    internal Item Cartao(Ficha f) => _itens.TryGetValue(f, out var i) ? i : _itens[f] = new(f);
    public Item? Achar(string caminho) => _g.Filmes.TryGetValue(caminho, out var f) ? Cartao(f) : null;
    public IEnumerable<Item> DaColecao(Ficha f) => f.ColecaoId is not { } id ? [] : _copias.Select(c => c[0]).Where(x => x.ColecaoId == id && x.TmdbId != f.TmdbId).OrderBy(x => x.Ano).Select(Cartao);
    /// <summary>Os outros arquivos do mesmo filme.</summary>
    public IReadOnlyList<Item> OutrasCopias(Item i) => [.. (_copias.FirstOrDefault(c => c.Contains(i.Ficha)) ?? []).Where(f => f != i.Ficha).Select(Cartao)];
    List<List<Ficha>> _copias = [];
    /// <summary>Pastas que não abriram na última leitura, com a barra no fim.</summary>
    HashSet<string> _desligadas = [];
    bool Ligado(Ficha f) => !_desligadas.Any(p => f.Caminho.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>Quanto do arquivo está vazio. O que já foi conferido inteiro não é lido de novo.</summary>
    public async Task<double> Conferir(string caminho)
    {
        var f = _g.Filmes.GetValueOrDefault(caminho);
        if (f is { Sonda: >= 3, Vazio: 0 }) return 0;
        double v;
        try { v = await Task.Run(() => Integridade.Vazio(caminho)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
        if (f is not null && f.Vazio != v) { f.Vazio = v; Salvar(); Cartao(f).Mudou(); }
        return v;
    }

    bool NaPasta(Ficha f) => _g.Pastas.Any(p => f.Caminho.StartsWith(Path.TrimEndingDirectorySeparator(p) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    /// <summary>Tudo o que a estante conhece, inclusive o que está fora da vista.</summary>
    internal List<Ficha> TodasAsFichas() => [.. _g.Filmes.Values];
    IEnumerable<Ficha> Visiveis() => _g.Filmes.Values.Where(f => f.Sumiu is null && NaPasta(f));

    void Mostrar()
    {
        foreach (var f in Visiveis()) Cartao(f).Ligar(Ligado(f));
        _copias = Estante.Copias(Visiveis(), Ligado);
        var todos = _copias.Select(c => c[0]).ToList();
        // Um filme aberto de fora das pastas também aparece aqui, a não ser que ele já esteja na estante.
        var chaves = todos.Select(Estante.Chave).ToHashSet();
        var parados = todos.Where(f => Ligado(f) && !Integridade.Perdido(f.Vazio)).Concat(_g.Filmes.Values.Where(f => f.Sumiu is null && !NaPasta(f) && !chaves.Contains(Estante.Chave(f)) && f.Posicao > 0 && File.Exists(f.Caminho)))
            .Where(f => f is { Posicao: > 0, Terminado: false, VistoEm: not null }).OrderByDescending(f => f.VistoEm).Take(12).ToList();
        var bons = todos.Where(f => Cartao(f).Aviso == "").ToList();
        Total = todos.Count;
        Selos = [.. Estante.Selos.Where(s => todos.Count(f => Estante.TemSelo(f, s)) is var n && n > 0 && n < todos.Count)];
        Generos = [.. todos.SelectMany(f => f.Generos).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];
        var d = Estante.Destaque(parados, bons.Count > 0 ? bons : todos);
        Destaque = d is null ? null : Cartao(d);
        Trocar(Filmes, Estante.Filtrar(todos, Filtro).Select(Cartao));
        // O primeiro já está em destaque no alto.
        Trocar(Continuar, Filtro.Vazio ? parados.Skip(1).Select(Cartao) : []);
        Trocar(Recentes, Filtro.Vazio ? Estante.Recentes(bons, DateTime.Now).Select(Cartao) : []);
        var porTipo = Enum.GetValues<Agrupar>().ToDictionary(t => t, t => Filtro.Vazio ? Estante.Colecoes(todos, t) : []);
        Tipos = [.. porTipo.Where(x => x.Value.Count > 0).Select(x => x.Key)];
        Tipo = Tipos.Count == 0 || Tipos.Contains(_querido) ? _querido : Tipos[0];
        var colecoes = porTipo[Tipo];
        if (!colecoes.Select(c => (c.Id, string.Join('|', c.Filmes.Select(f => f.Caminho)))).SequenceEqual(Colecoes.Select(c => (c.Colecao.Id, string.Join('|', c.Colecao.Filmes.Select(f => f.Caminho))))))
        {
            Colecoes.Clear();
            foreach (var c in colecoes) Colecoes.Add(new(c, [.. c.Filmes.Select(Cartao)]));
        }
        Mudou?.Invoke();
    }

    static void Trocar(ObservableCollection<Item> onde, IEnumerable<Item> novos)
    {
        var l = novos.ToList();
        if (onde.SequenceEqual(l)) return;
        onde.Clear();
        foreach (var i in l) onde.Add(i);
    }

    /// <summary>Relê as pastas e completa capas e duração aos poucos. Chamar na thread da interface.</summary>
    public async Task Atualizar()
    {
        _parar.Cancel();
        _parar = new();
        var ct = _parar.Token;
        // Na abertura, espera um instante para já nascer sabendo quais discos estão ligados.
        var ver = Task.Run(() => _g.Pastas.ToArray().Where(p => !Directory.Exists(p)).Select(p => Path.TrimEndingDirectorySeparator(p) + Path.DirectorySeparatorChar).ToHashSet(StringComparer.OrdinalIgnoreCase));
        if (_copias.Count > 0 || await Task.WhenAny(ver, Task.Delay(700)) != ver) Mostrar();
        var desligadas = await ver;
        if (ct.IsCancellationRequested) return;
        _desligadas = desligadas;
        Mostrar();
        if (_g.Pastas.Count == 0) { Estado?.Invoke(null); return; }
        Estado?.Invoke("Procurando filmes");
        string? falta = null;
        try
        {
            var achados = new List<FileInfo>();
            var lidas = new List<string>();
            foreach (var pasta in _g.Pastas.ToList())
            {
                // Disco externo desligado: mantém os filmes na lista em vez de esquecer tudo.
                if (_desligadas.Contains(Path.TrimEndingDirectorySeparator(pasta) + Path.DirectorySeparatorChar)) { falta = pasta; continue; }
                achados.AddRange(await Task.Run(() => Catalogo.Procurar(pasta, ct), ct));
                lidas.Add(Path.TrimEndingDirectorySeparator(pasta) + Path.DirectorySeparatorChar);
            }
            Juntar(achados, lidas);
            Salvar();
            Mostrar();
            await Completar(ct);
            if (falta is null) Faxina();
            Estado?.Invoke(falta is null ? null : $"Não encontrei {falta}. O disco está conectado?");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { } // outra leitura já começou e cuida do aviso
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Escrever("biblioteca: " + e); Estado?.Invoke(null); }
    }

    void Juntar(List<FileInfo> achados, List<string> lidas)
    {
        var vivos = achados.Select(a => a.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in _g.Filmes.Values)
            if (vivos.Contains(f.Caminho)) f.Sumiu = null;
            else if (f.Sumiu is null && lidas.Any(r => f.Caminho.StartsWith(r, StringComparison.OrdinalIgnoreCase))) f.Sumiu = DateTime.Now;
        foreach (var a in achados)
        {
            if (_g.Filmes.TryGetValue(a.FullName, out var f) && f.Tamanho == a.Length) continue;
            if (Estante.MesmoFilme(a.Length, _g.Filmes.Values.Where(x => x.Sumiu is not null)) is { } antigo)
            {
                Log.Escrever("biblioteca: um filme mudou de lugar e continua com o mesmo ponto");
                _g.Filmes.Remove(antigo.Caminho);
                (antigo.Caminho, antigo.Sumiu) = (a.FullName, null);
                _g.Filmes[a.FullName] = antigo;
                Cartao(antigo).Mudou();
                continue;
            }
            var (nome, ano, serie) = Catalogo.Nome(a.FullName);
            _g.Filmes[a.FullName] = new()
            {
                Caminho = a.FullName, Tamanho = a.Length, Nome = nome, Ano = ano, Serie = serie,
                // Quando o arquivo chegou neste disco, e não quando o app o viu pela primeira vez.
                Adicionado = f?.Adicionado ?? (a.CreationTime < DateTime.Now ? a.CreationTime : DateTime.Now),
                Posicao = f?.Posicao ?? 0, VistoEm = f?.VistoEm, Terminado = f?.Terminado ?? false,
            };
        }
        // Depois de um ano, o filme não volta mais.
        foreach (var k in _g.Filmes.Where(x => x.Value.Sumiu < DateTime.Now.AddYears(-1)).Select(x => x.Key).ToList()) _g.Filmes.Remove(k);
    }

    async Task Completar(CancellationToken ct)
    {
        var tmdb = Cofre.LerTexto("tmdb") is { } chave ? new Tmdb(Http, chave) : null;
        bool Falta(Ficha f) => tmdb is not null && !f.Serie && !f.SemTmdb && (!f.ProcuradoNoTmdb || f.TmdbId is not null && !f.Detalhado || f.TmdbId is null && f.Capa is not null);
        var fila = Visiveis().Where(f => Falta(f) || Ligado(f) && (f.Sonda < VersaoDaSonda || f.Vazio > 0)).ToList();
        for (var i = 0; i < fila.Count; i++)
        {
            var f = fila[i];
            while (Ocupado()) await Task.Delay(1000, ct);
            if (f.Sonda < VersaoDaSonda || Falta(f)) Estado?.Invoke($"Preparando a estante: {i + 1} de {fila.Count}");
            if (Falta(f))
            {
                try { await Detalhar(tmdb!, f, ct); }
                // Um problema com o site nunca impede de ler os filmes. Tenta de novo na próxima abertura.
                catch (AvisoException e) { tmdb = null; Recado?.Invoke(e.Message + " Confira em Ajustes, Estante."); }
                catch (HttpRequestException e) { Log.Escrever("TMDB: " + e.Message); if (e.StatusCode is null) tmdb = null; }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Log.Escrever("TMDB: demorou demais"); tmdb = null; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException) { Log.Escrever("TMDB: " + e.Message); }
                Cartao(f).Mudou();
            }
            if (Ligado(f) && (f.Sonda < VersaoDaSonda || f.Vazio > 0) && File.Exists(f.Caminho) && !Integridade.NaNuvem(f.Caminho))
            {
                var antes = f.Vazio;
                try
                {
                    f.Vazio = await Task.Run(() => Integridade.Vazio(f.Caminho), ct);
                    // De um arquivo quase vazio não sai nada, e procurar faria o disco trabalhar à toa.
                    if ((f.Sonda < 2 || f.Vazio != antes) && !Integridade.Perdido(f.Vazio) && !Integridade.NaoEVideo(f.Caminho)) await Task.Run(() => Sondar(f, ct), ct);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException) { Log.Escrever("sonda: " + e.Message); }
                f.Sonda = VersaoDaSonda;
                Cartao(f).Mudou();
            }
            if (i % 10 == 9) { Salvar(); Mostrar(); }
        }
        if (fila.Count > 0) { Salvar(); Mostrar(); }
    }

    // ---------- TMDB ----------

    async Task Detalhar(Tmdb tmdb, Ficha f, CancellationToken ct)
    {
        if (f.TmdbId is null)
        {
            var (nome, ano, _) = Catalogo.Nome(f.Caminho);
            if (await tmdb.Buscar(nome, ano, ct) is not { } achado) { f.ProcuradoNoTmdb = true; return; }
            f.TmdbId = achado.Id;
        }
        var d = await tmdb.Detalhar(f.TmdbId.Value, ct);
        var m = d.Filme;
        // As imagens primeiro: se a internet cair no meio, a ficha antiga continua inteira.
        var capa = m.Capa is null ? null : await Guardar(f, "capa", await tmdb.Imagem(m.Capa, "w500", ct), ct);
        var fundo = m.Fundo is null ? null : await Guardar(f, "fundo", await Reduzido(m.Fundo), ct);
        var logo = d.Logo is null ? null : await Guardar(f, "logo", await tmdb.Imagem(d.Logo, "w500", ct), ct);
        var elenco = new List<Ator>();
        foreach (var a in d.Elenco) elenco.Add(a with { Foto = a.Foto is null ? null : await Rosto(a.Foto) });
        (f.Nome, f.Ano, f.Sinopse, f.TituloOriginal, f.Nota) = (m.Titulo == "" ? f.Nome : m.Titulo, m.Ano ?? f.Ano, m.Sinopse, m.TituloOriginal, m.Nota);
        (f.Generos, f.Direcao, f.Elenco, f.Classificacao, f.Trailer) = (d.Generos, d.Direcao, elenco, d.Classificacao, d.Trailer);
        (f.ColecaoId, f.ColecaoNome, f.Capa, f.Fundo, f.Logo) = (d.ColecaoId, d.ColecaoNome, capa, fundo, logo);
        f.ProcuradoNoTmdb = f.Detalhado = true;

        async Task<byte[]> Reduzido(string caminho) { var b = await tmdb.Imagem(caminho, "original", ct); return await Task.Run(() => Imagens.Reduzir(b, 2560), ct); }
        async Task<string?> Rosto(string caminho)
        {
            // A mesma pessoa aparece em vários filmes.
            var nome = "rosto-" + Path.GetFileName(caminho);
            var onde = Path.Combine(Imagens.Pasta, nome);
            if (File.Exists(onde)) return nome;
            try { await File.WriteAllBytesAsync(onde, await tmdb.Imagem(caminho, "w185", ct), ct); return nome; }
            catch (HttpRequestException) { return null; }
        }
    }

    static async Task<string> Guardar(Ficha f, string tipo, byte[] b, CancellationToken ct)
    {
        // O número do filme no nome faz a imagem nova aparecer quando a pessoa corrige um filme errado.
        var nome = $"{Marca(f.Caminho)}-{tipo}-{f.TmdbId}{(tipo == "logo" ? ".png" : ".jpg")}";
        await File.WriteAllBytesAsync(Path.Combine(Imagens.Pasta, nome), b, ct);
        return nome;
    }

    static string Marca(string c) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(c.ToLowerInvariant())))[..16];

    public static Tmdb? Site() => Cofre.LerTexto("tmdb") is { } chave ? new(Http, chave) : null;

    /// <summary>A pessoa apontou o filme certo. Com null, vale só o nome do arquivo.</summary>
    public async Task Corrigir(Item i, DadosDoFilme? certo)
    {
        var f = i.Ficha;
        f.Limpar();
        if (certo is null) f.SemTmdb = f.ProcuradoNoTmdb = true;
        else
        {
            f.TmdbId = certo.Id;
            if (Site() is { } tmdb) await Detalhar(tmdb, f, default);
        }
        Salvar();
        i.Mudou();
        Mostrar();
    }

    /// <summary>Com chave nova, procura as capas outra vez.</summary>
    public void RefazerCapas() { foreach (var f in _g.Filmes.Values.Where(f => !f.Detalhado)) f.ProcuradoNoTmdb = false; Salvar(); }

    /// <summary>Apaga imagens de filmes que não existem mais.</summary>
    void Faxina()
    {
        var usadas = _g.Filmes.Values.SelectMany(f => new[] { f.Capa, f.Fundo, f.Logo, f.Quadro }.Concat(f.Elenco.Select(a => a.Foto))).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        try { foreach (var a in new DirectoryInfo(Imagens.Pasta).EnumerateFiles().Where(a => !usadas.Contains(a.Name) && a.LastWriteTime < DateTime.Now.AddDays(-1)).ToList()) a.Delete(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Escrever("faxina: " + e.Message); }
    }

    // ---------- O arquivo ----------

    /// <summary>Duração, qualidade, faixas e um quadro do filme, que serve de capa quando não há outra.</summary>
    static async Task Sondar(Ficha f, CancellationToken ct)
    {
        string texto;
        using (var p = Processos.Abrir("ffmpeg.exe", ["-nostdin", "-hide_banner", "-i", f.Caminho])) texto = await Terminar(p, Integridade.Incompleto(f.Vazio) ? 10 : 60, ct);
        var s = Catalogo.Sondar(texto);
        (f.Duracao, f.Rotulos, f.Imagem, f.Audios, f.Legendas) = (s.Duracao, s.Rotulos, s.Imagem, s.Audios, s.Legendas);
        // As cenas até a 0.9.1 eram pequenas demais para o destaque do início.
        if (f.Quadro?.EndsWith("-cena.jpg") == true && File.Exists(Path.Combine(Imagens.Pasta, f.Quadro))) return;
        var nome = Marca(f.Caminho) + "-cena.jpg";
        var saida = Path.Combine(Imagens.Pasta, nome);
        using (var p = Processos.Abrir("ffmpeg.exe", ["-nostdin", "-hide_banner", "-v", "error", "-y", "-ss", ((int)(s.Duracao * 0.22)).ToString(), "-skip_frame", "nokey", "-i", f.Caminho,
            "-map", "0:v:0", "-an", "-sn", "-vf", $"scale=1600:-2,{(s.Hdr ? Miniaturas.CorComum : "")}thumbnail=6,format=yuv420p", "-frames:v", "1", "-q:v", "3", saida]))
        {
            var erro = await Terminar(p, Integridade.Incompleto(f.Vazio) ? 10 : 90, ct);
            if (File.Exists(saida) && new FileInfo(saida).Length > 0) f.Quadro = nome; else Log.Escrever("quadro: " + Log.Curto(erro));
        }
    }

    static async Task<string> Terminar(Process p, int segundos, CancellationToken ct)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(segundos));
        using var parar = limite.Token.Register(() => Processos.Matar(p));
        var erro = p.StandardError.ReadToEndAsync(CancellationToken.None);
        await p.StandardOutput.ReadToEndAsync(CancellationToken.None);
        await p.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return await erro;
    }

    // ---------- Continuar de onde parou ----------

    public double PosicaoDe(string caminho) => _g.Filmes.TryGetValue(caminho, out var f) && !f.Terminado ? f.Posicao : 0;

    public void Lembrar(string caminho, double posicao, double duracao, bool acabou)
    {
        if (!acabou && (duracao < 60 || posicao < 30)) return;
        if (!_g.Filmes.TryGetValue(caminho, out var f))
        {
            // O disco pode ter sido desligado no meio do filme.
            var arquivo = new FileInfo(caminho);
            if (!arquivo.Exists) return;
            var (nome, ano, serie) = Catalogo.Nome(caminho);
            f = _g.Filmes[caminho] = new() { Caminho = caminho, Tamanho = arquivo.Length, Nome = nome, Ano = ano, Serie = serie, Adicionado = DateTime.Now };
        }
        // Nos créditos finais já conta como visto.
        f.Terminado = acabou || duracao > 0 && posicao > duracao * 0.94;
        f.Posicao = f.Terminado ? 0 : posicao;
        f.VistoEm = DateTime.Now;
        if (f.Duracao <= 0) f.Duracao = duracao;
        Salvar();
        Cartao(f).Mudou();
    }

    public void MarcarVisto(Item i, bool visto)
    {
        foreach (var f in OutrasCopias(i).Select(x => x.Ficha).Append(i.Ficha)) (f.Terminado, f.Posicao) = (visto, 0);
        Salvar();
        i.Mudou();
        Mostrar();
    }
}
