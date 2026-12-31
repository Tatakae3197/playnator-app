using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace Playnator;

/// <summary>Escolhe o que transmitir e como.</summary>
sealed class JanelaTransmitir : Window
{
    readonly MainWindow _j;
    readonly WrapPanel _lista = new();
    readonly StackPanel _opcoes = new() { Margin = new Thickness(0, 14, 0, 0) };
    readonly Button _comecar;
    readonly List<(ToggleButton Botao, Alvo Alvo)> _cartoes = [];
    Alvo? _alvo;
    int _quadros, _altura;
    bool _hdr;
    SomTransmitido _som;
    public Transmissor? Escolhido { get; private set; }
    internal bool Pronta { get; private set; }

    public JanelaTransmitir(MainWindow j)
    {
        _j = j;
        (_quadros, _altura, _hdr) = (j.Preferencias.Quadros, j.Preferencias.AlturaTransmitida, j.Preferencias.TransmitirHdr);
        Title = "Transmitir a tela";
        (Width, Height) = (780, Math.Min(760, SystemParameters.WorkArea.Height - 20));
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Aparencia.Vestir(this);

        _comecar = new Button { Content = "Começar a transmitir", Style = Aparencia.Estilo("Cheio"), IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        _comecar.Click += (_, _) => Comecar();
        var d = new DockPanel { Margin = new Thickness(28, 20, 28, 22) };
        void Por(UIElement e, Dock onde) { DockPanel.SetDock(e, onde); d.Children.Add(e); }
        Por(new TextBlock { Text = "O que você quer mostrar?", Style = Aparencia.Estilo("TituloGrande"), Margin = new Thickness(0, 0, 0, 14) }, Dock.Top);
        Por(_comecar, Dock.Bottom);
        Por(_opcoes, Dock.Bottom);
        d.Children.Add(new ScrollViewer { Content = _lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Content = d;
        Loaded += async (_, _) => await Carregar();
    }

    static Brush Cor(string n) => Aparencia.Cor(n);

    async Task Carregar()
    {
        var telas = await Telas.Monitores();
        var alvos = telas.Select(t => (t.Alvo, t.X, t.Y)).Concat(Telas.Janelas(telas).Select(a => (a, 0, 0))).ToList();
        foreach (var (a, x, y) in alvos)
        {
            var img = await Task.Run(() => Telas.Miniatura(a, x, y));
            Cartao(a, img);
        }
        if (_cartoes.Count == 0) _lista.Children.Add(new TextBlock { Text = "Não consegui ver as telas deste computador.", Foreground = Cor("Apagado") });
        else Escolher(_cartoes[0].Alvo);
        Pronta = true;
    }

    void Cartao(Alvo a, ImageSource? img)
    {
        var p = new StackPanel();
        p.Children.Add(new Border { Width = 208, Height = 117, CornerRadius = new CornerRadius(7), Background = img is null ? Cor("Linha") : new ImageBrush(img) { Stretch = Stretch.Uniform } });
        p.Children.Add(new TextBlock { Text = a.Nome, MaxWidth = 204, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13.5, Margin = new Thickness(2, 6, 2, 0) });
        var b = new ToggleButton { Content = p, ToolTip = a.Nome, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 10, 10), Foreground = Foreground, Template = Moldura(9, new Thickness(7)) };
        AutomationProperties.SetName(b, a.Nome);
        b.Click += (_, _) => Escolher(a);
        _cartoes.Add((b, a));
        _lista.Children.Add(b);
    }

    /// <summary>Caixa que acende quando escolhida.</summary>
    ControlTemplate Moldura(double raio, Thickness dentro)
    {
        var f = new FrameworkElementFactory(typeof(Border), "F");
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(raio));
        f.SetValue(Border.PaddingProperty, dentro);
        f.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        f.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        f.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x24)));
        f.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var t = new ControlTemplate(typeof(ToggleButton)) { VisualTree = f };
        void Quando(DependencyProperty p, DependencyProperty o, Brush v) => t.Triggers.Add(new Trigger { Property = p, Value = true, Setters = { new Setter(o, v, "F") } });
        Quando(IsMouseOverProperty, Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x33)));
        Quando(IsKeyboardFocusedProperty, Border.BorderBrushProperty, Brushes.White);
        Quando(ToggleButton.IsCheckedProperty, Border.BorderBrushProperty, Cor("Luz"));
        return t;
    }

    void Escolher(Alvo a)
    {
        var mudou = _alvo is null || (_alvo.Janela == 0) != (a.Janela == 0);
        _alvo = a;
        if (mudou) _som = a.Janela == 0 ? SomTransmitido.TudoMenosLigacao : SomTransmitido.Programa;
        // Na primeira vez, o máximo que a tela mostra.
        if (_quadros == 0) _quadros = new[] { 120, 90, 60 }.FirstOrDefault(q => q <= a.Hz + 1, 60);
        foreach (var (b, x) in _cartoes) b.IsChecked = x == a;
        _comecar.IsEnabled = true;
        Opcoes();
    }

    void Opcoes()
    {
        _opcoes.Children.Clear();
        var a = _alvo!;
        Linha("Quadros por segundo", _quadros, q => _quadros = q, (24, "24"), (60, "60"), (90, "90"), (120, "120"));
        Nota(_quadros > a.Hz + 1 ? $"A sua tela está em {a.Hz} Hz, então saem no máximo {a.Hz} quadros." : _quadros switch
        {
            24 => "Só para filme, com internet fraca. O 120 mostra filme com a mesma fluidez.",
            90 => "Para internet que não aguenta 120.",
            120 => "O mais fluido. Filme de 24, vídeo de 30 e de 60 ficam todos no passo certo.",
            _ => "Bom para YouTube e para qualquer tela.",
        });
        var tamanhos = new[] { 2160, 1440, 1080, 720 }.Where(x => x < a.Altura - 20).Select(x => (x, x + "p"));
        if (!tamanhos.Any(t => t.x == _altura)) _altura = 0;
        Linha("Tamanho", _altura, x => _altura = x, [(0, $"Original, {a.Altura}p"), .. tamanhos]);
        Linha("Som", (int)_som, x => _som = (SomTransmitido)x, a.Janela != 0
            ? [((int)SomTransmitido.Programa, "Só deste programa"), ((int)SomTransmitido.Tudo, "Do computador todo"), ((int)SomTransmitido.Nenhum, "Sem som")]
            : [((int)SomTransmitido.TudoMenosLigacao, "Tudo, menos a ligação"), ((int)SomTransmitido.Tudo, "Tudo"), ((int)SomTransmitido.Nenhum, "Sem som")]);
        if (_som == SomTransmitido.TudoMenosLigacao) Nota(Telas.Ligacao() is { } l ? $"O som do {l.ProcessName} não vai junto, para a pessoa não ouvir a própria voz." : "Nenhum programa de ligação aberto agora. Ligação feita no navegador iria junto.");
        if (a.Hdr)
        {
            Linha("HDR", _hdr ? 1 : 0, x => _hdr = x == 1, (1, "Ligado"), (0, "Desligado"));
            if (_hdr) Nota("Quem tem tela HDR recebe em HDR. Para os outros, a cor é convertida.");
        }
    }

    void Linha(string nome, int atual, Action<int> muda, params (int Valor, string Texto)[] itens)
    {
        var w = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        w.Children.Add(new TextBlock { Text = nome, Width = 168, VerticalAlignment = VerticalAlignment.Center, Foreground = Cor("Apagado") });
        foreach (var (v, t) in itens)
        {
            var b = new ToggleButton { Content = new TextBlock { Text = t, FontSize = 14 }, IsChecked = v == atual, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 8, 0), Foreground = Foreground, Template = Moldura(16, new Thickness(13, 5, 13, 6)) };
            AutomationProperties.SetName(b, nome + ": " + t);
            b.Click += (_, _) => { muda(v); Opcoes(); };
            w.Children.Add(b);
        }
        _opcoes.Children.Add(w);
    }

    void Nota(string t) => _opcoes.Children.Add(new TextBlock { Text = t, FontSize = 13, Foreground = Cor("Apagado"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(170, 3, 0, 2) });

    internal void Comecar()
    {
        if (_alvo is not { } a) return;
        var p = _j.Preferencias;
        (p.Quadros, p.AlturaTransmitida, p.TransmitirHdr) = (_quadros, _altura, _hdr);
        p.Salvar();
        Escolhido = new Transmissor(a, _quadros, _altura, _hdr, _som);
        if (ComponentDispatcher.IsThreadModal) DialogResult = true;
        else Close();
    }
}
