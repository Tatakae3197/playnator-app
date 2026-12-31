using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnator.Core;

namespace Playnator;

/// <summary>
/// Janela transparente sobre o vídeo. Some por completo quando não há nada a mostrar,
/// para o Windows poder entregar o vídeo direto ao monitor.
/// </summary>
public partial class Controles : Window
{
    readonly DispatcherTimer _sumir = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer _recado = new();
    readonly MainWindow _dono;
    bool _barras;
    ButtonBase? _menuDe;
    IReadOnlyList<Capitulo> _capitulos = [];
    double _duracao;

    public event Action<double>? PulouPara;
    public event Action<double>? MudouVolume;
    public bool BarrasVisiveis => _barras;
    /// <summary>Devolve a cena deste ponto do filme, se houver. As que ficam prontas depois chegam por MostrarCena.</summary>
    public Func<double, BitmapSource?> Cena { get; set; } = _ => null;

    public Controles(MainWindow dono)
    {
        InitializeComponent();
        _dono = dono;
        Owner = dono;
        Barras.Visibility = Visibility.Collapsed;
        _sumir.Tick += (_, _) => { if (!MouseEmCima() && _menuDe is null && !Tempo.Arrastando && !MiniTempo.Arrastando) EsconderBarras(); };
        _recado.Tick += (_, _) => { _recado.Stop(); Recado.Visibility = Visibility.Collapsed; Atualizar(); };
        MouseMove += (_, _) => MostrarBarras();
        Processo.Mudou += () => { _dono.AtualizarCursor(); Atualizar(); };
        Tempo.Pulou += t => PulouPara?.Invoke(t);
        MiniTempo.Pulou += t => PulouPara?.Invoke(t);
        Tempo.Passou += Passar;
        Mini.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (e.ClickCount == 2) _dono.AlternarJanelinha(); else _dono.ArrastarJanela(); };
        Mini.MouseWheel += (_, e) => _dono.MudarVolume(e.Delta > 0 ? 5 : -5);
        Volume.ValueChanged += (_, e) => { if (Volume.IsMouseOver) MudouVolume?.Invoke(e.NewValue); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Nunca toma o foco do teclado da janela principal.
        var h = new WindowInteropHelper(this).Handle;
        Win.SetWindowLongPtrW(h, -20, Win.GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80);
        HwndSource.FromHwnd(h)!.AddHook(Mensagens);
    }

    /// <summary>Na janelinha, a beirada passa direto para a janela de baixo, que muda de tamanho.</summary>
    nint Mensagens(nint h, int msg, nint w, nint l, ref bool tratado)
    {
        if (msg != 0x84 || !_dono.EmJanelinha || Win.Canto(h, l) == 0) return 0;
        tratado = true;
        return -1;
    }

    bool MouseEmCima() => !_dono.EmJanelinha && (Topo.IsMouseOver || Base.IsMouseOver || Menu.IsMouseOver);

    public void MostrarBarras()
    {
        _sumir.Stop();
        _sumir.Start();
        if (_barras) return;
        _barras = true;
        (Barras.Visibility, Mini.Visibility) = _dono.EmJanelinha ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        _dono.AtualizarRelogio();
        _dono.AtualizarCursor();
        Atualizar();
    }

    public void EsconderBarras()
    {
        _sumir.Stop();
        FecharMenu();
        _barras = false;
        Barras.Visibility = Mini.Visibility = Previa.Visibility = Visibility.Collapsed;
        _dono.AtualizarCursor();
        Atualizar();
    }

    public void EsconderTudo()
    {
        EsconderBarras();
        TecnicoAberto = false;
        Processo.Fechar();
        PainelTecnico.Visibility = Recado.Visibility = Visibility.Collapsed;
        Atualizar();
    }

    void Atualizar()
    {
        var precisa = _dono.Tocando && _dono.WindowState != WindowState.Minimized
            && (_barras || PainelTecnico.IsVisivel() || Recado.IsVisivel() || Processo.IsVisivel());
        if (precisa) { if (!IsVisible) { Show(); Win.PorAtrasDasIrmas(new WindowInteropHelper(this).Handle, _dono.Handle); } Encaixar(); }
        else if (IsVisible) Hide();
    }

    /// <summary>Cobre exatamente a área do vídeo, em pixels reais.</summary>
    public void Encaixar()
    {
        if (!IsVisible || _dono.Video.Handle == 0 || !Win.GetWindowRect(_dono.Video.Handle, out var r)) return;
        Win.SetWindowPos(new WindowInteropHelper(this).Handle, 0, r.L, r.T, r.W, r.H, 0x10 | 0x04);
    }

    public void MostrarRecado(string texto, double segundos = 1.6)
    {
        RecadoTexto.Text = texto;
        Recado.Visibility = Visibility.Visible;
        _recado.Stop();
        _recado.Interval = TimeSpan.FromSeconds(segundos);
        _recado.Start();
        Atualizar();
    }

    /// <summary>Andamento da legenda, visível só junto dos controles para não atrapalhar o filme.</summary>
    public void MostrarEstado(string? t)
    {
        EstadoLegenda.Text = t ?? "";
        EstadoLegenda.Visibility = t is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// O que o app está fazendo pela legenda, no meio da tela. Na janelinha não cabe; lá fica só o texto junto dos controles.
    /// </summary>
    public void MostrarProcesso(string? t)
    {
        if (_dono.EmJanelinha && t is not null) return;
        Processo.Mostrar(t, t is null ? "" : t.StartsWith("Baixando") ? "É só desta vez. Você pode continuar vendo o filme enquanto baixa."
            : t.StartsWith("Conferindo") ? "O app compara a legenda com as falas do filme, para elas aparecerem na hora certa."
            : t.StartsWith("Traduzindo") || t.StartsWith("Ligando") ? "As primeiras falas aparecem logo. O resto continua enquanto você assiste."
            : "Leva alguns segundos.", "Continuar vendo o filme");
    }

    public void Posicao(double segundos, double duracao, double guardado = 0)
    {
        _duracao = duracao;
        (_dono.EmJanelinha ? MiniTempo : Tempo).Mostrar(segundos, duracao, guardado);
        Relogio.Text = $"{Hora(Tempo.Arrastando ? Tempo.Mostrado : segundos)} / {Hora(duracao)}";
    }

    static string Hora(double s) => TimeSpan.FromSeconds(double.IsFinite(s) ? Math.Max(0, s) : 0).ToString(@"h\:mm\:ss");

    // ---------- Filme e capítulos ----------

    public void MostrarFilme(string titulo, string detalhe, ImageSource? capa)
    {
        TituloFilme.Text = titulo;
        DetalheFilme.Text = detalhe;
        DetalheFilme.Visibility = detalhe == "" ? Visibility.Collapsed : Visibility.Visible;
        CapaImagem.ImageSource = capa;
        CapaFilme.Visibility = capa is null ? Visibility.Collapsed : Visibility.Visible;
    }

    public void MostrarCapitulos(IReadOnlyList<Capitulo> l)
    {
        _capitulos = l;
        Tempo.Capitulos(l);
        MiniTempo.Capitulos(l);
        Capitulos.Visibility = l.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Passar(double? t, double x)
    {
        if (t is not { } s || _duracao <= 0 || _menuDe is not null) { Previa.Visibility = Visibility.Collapsed; return; }
        PreviaTempo.Text = Hora(s);
        var c = Playnator.Core.Capitulos.Em(_capitulos, s);
        PreviaCapitulo.Text = c >= 0 && _capitulos.Count > 1 ? _capitulos[c].Nome : "";
        PreviaCapitulo.Visibility = PreviaCapitulo.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        MostrarCena(Cena(s));
        Previa.Visibility = Visibility.Visible;
        Previa.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var largura = Previa.DesiredSize.Width;
        Canvas.SetLeft(Previa, Math.Clamp(28 + x - largura / 2, 12, Math.Max(12, ActualWidth - largura - 12)));
    }

    public void MostrarCena(BitmapSource? b)
    {
        // A cena anterior fica apagada até a nova chegar, para não parecer que é deste ponto.
        if (b is null) { PreviaCaixa.Opacity = 0.3; if (PreviaImagem.ImageSource is null) PreviaCaixa.Visibility = Visibility.Collapsed; return; }
        PreviaCaixa.Opacity = 1;
        PreviaImagem.ImageSource = b;
        PreviaCaixa.Height = Math.Clamp(240.0 * b.PixelHeight / b.PixelWidth, 90, 180);
        PreviaCaixa.Visibility = Visibility.Visible;
    }

    /// <summary>Usado pelo autoteste, que não tem mouse.</summary>
    internal void Simular(double? t) => Passar(t, (t ?? 0) / Math.Max(1, _duracao) * Tempo.ActualWidth);

    /// <summary>Outro filme: a cena do anterior não pode aparecer.</summary>
    public void EsquecerCena() { PreviaImagem.ImageSource = null; PreviaCaixa.Visibility = Visibility.Collapsed; }

    public void FecharMenu() { Menu.Visibility = Visibility.Collapsed; _menuDe = null; }

    public sealed record Item(string Texto, bool Marcado, Action Acao, string? Detalhe = null);

    public void AlternarMenu(ButtonBase botao, string titulo, IEnumerable<Item> itens)
    {
        if (_menuDe == botao) { FecharMenu(); return; }
        _menuDe = botao;
        Previa.Visibility = Visibility.Collapsed;
        MenuTitulo.Text = titulo;
        MenuLista.Children.Clear();
        Button? atual = null;
        foreach (var i in itens)
        {
            var linha = new DockPanel();
            var marca = new TextBlock
            {
                Text = i.Marcado ? "\uE73E" : "", FontFamily = (FontFamily)FindResource("Icones"), Foreground = (Brush)FindResource("Luz"),
                Width = 26, VerticalAlignment = VerticalAlignment.Center,
            };
            linha.Children.Add(marca);
            var textos = new StackPanel();
            textos.Children.Add(new TextBlock { Text = i.Texto, TextWrapping = TextWrapping.Wrap });
            if (i.Detalhe is not null)
                textos.Children.Add(new TextBlock { Text = i.Detalhe, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = (Brush)FindResource("Apagado") });
            linha.Children.Add(textos);
            var b = new Button { Content = linha, Style = (Style)FindResource("Opcao") };
            b.Click += (_, _) => { FecharMenu(); i.Acao(); };
            MenuLista.Children.Add(b);
            if (i.Marcado) atual = b;
        }
        Menu.Visibility = Visibility.Visible;
        // Numa lista comprida, como a de capítulos, o marcado já aparece.
        MenuRolagem.ScrollToTop();
        if (atual is not null) Dispatcher.BeginInvoke(atual.BringIntoView, DispatcherPriority.Loaded);
    }

    public bool TecnicoAberto { get; private set; }
    public bool MenuAberto => Menu.IsVisivel();
    public bool TecnicoNaTela => PainelTecnico.IsVisivel();

    public void AlternarTecnico()
    {
        TecnicoAberto = !TecnicoAberto;
        // Só aparece quando os dados chegam, para não piscar vazio.
        if (!TecnicoAberto) PainelTecnico.Visibility = Visibility.Collapsed;
        Atualizar();
    }

    public void MostrarTecnico(IReadOnlyList<(string Nome, string Valor)> dados)
    {
        if (!TecnicoAberto) return;
        Tecnico.Children.Clear();
        Tecnico.RowDefinitions.Clear();
        for (var i = 0; i < dados.Count; i++)
        {
            Tecnico.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var n = new TextBlock { Text = dados[i].Nome, Foreground = (Brush)FindResource("Apagado"), Margin = new Thickness(0, 3, 24, 3) };
            var v = new TextBlock { Text = dados[i].Valor, Margin = new Thickness(0, 3, 0, 3), MaxWidth = 460, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(n, i); Grid.SetRow(v, i); Grid.SetColumn(v, 1);
            Tecnico.Children.Add(n); Tecnico.Children.Add(v);
        }
        PainelTecnico.Visibility = Visibility.Visible;
        Atualizar();
    }
}

static class Extensoes
{
    public static bool IsVisivel(this UIElement e) => e.Visibility == Visibility.Visible;
}
