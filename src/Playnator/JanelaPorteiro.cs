using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Playnator.Core;

namespace Playnator;

/// <summary>
/// "Ana quer entrar", no canto da tela, por cima do filme ou do jogo. Não toma o teclado de quem está jogando: só o
/// clique do mouse responde, e assim ninguém deixa um estranho entrar apertando espaço sem querer.
/// </summary>
sealed class JanelaPorteiro : Window
{
    readonly Portaria _porta;
    readonly string _para;
    readonly Action _mudou;
    readonly TextBlock _titulo = new() { Style = Aparencia.Estilo("Titulo"), FontSize = 25, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _nota = new() { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Foreground = Aparencia.Cor("Apagado"), Margin = new Thickness(0, 6, 0, 16) };
    readonly Button _sim = new() { Content = "Deixar entrar", Style = Aparencia.Estilo("Cheio"), Margin = new Thickness(0, 0, 10, 0), Focusable = false }, _nao = new() { Content = "Recusar", Style = Aparencia.Estilo("Leve"), Focusable = false };
    readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Win.Ret _area = Win.AreaDoMouse();
    Visitante? _atual;
    int _fila;

    public JanelaPorteiro(Portaria porta, string para, Action mudou)
    {
        (_porta, _para, _mudou) = (porta, para, mudou);
        Aparencia.Vestir(this);
        Title = "Playnator: alguém quer entrar";
        (Width, SizeToContent, WindowStyle, ResizeMode) = (400, SizeToContent.Height, WindowStyle.None, ResizeMode.NoResize);
        (Topmost, ShowActivated, Background, BorderBrush, BorderThickness) = (true, false, Aparencia.Cor("PainelCheio"), Aparencia.Cor("Linha"), new Thickness(1));
        (WindowStartupLocation, Left, Top) = (WindowStartupLocation.Manual, -4000, -4000);
        var botoes = new WrapPanel();
        botoes.Children.Add(_sim);
        botoes.Children.Add(_nao);
        var p = new StackPanel { Margin = new Thickness(24, 20, 24, 22) };
        foreach (var x in new UIElement[] { _titulo, _nota, botoes }) p.Children.Add(x);
        Content = p;
        AutomationProperties.SetLiveSetting(_titulo, AutomationLiveSetting.Assertive);
        _sim.Click += (_, _) => Responder(true);
        _nao.Click += (_, _) => Responder(false);
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Win.SemTeclado(h);
            Win.Cantos(h, true);
            Win.ForaDaCaptura(h);
        };
        ContentRendered += (_, _) => Encostar();
        SizeChanged += (_, _) => Encostar();
        _relogio.Tick += (_, _) => Atualizar();
        _relogio.Start();
        Closed += (_, _) => _relogio.Stop();
        Atualizar();
    }

    void Encostar()
    {
        if (new WindowInteropHelper(this).Handle is var h && h == 0 || !Win.GetWindowRect(h, out var r)) return;
        Win.SetWindowPos(h, -1, _area.R - r.W - 24, _area.B - r.H - 24, 0, 0, 1 | 0x10);
    }

    // Num monitor com outra escala, o tamanho muda depois de a janela chegar lá.
    protected override void OnDpiChanged(DpiScale antes, DpiScale depois) { base.OnDpiChanged(antes, depois); Dispatcher.BeginInvoke(Encostar, DispatcherPriority.Background); }

    /// <summary>Mostra o primeiro da fila. Sem ninguém esperando, a janela some.</summary>
    public void Atualizar()
    {
        var l = _porta.Esperando;
        if (l.Count != _fila) { _fila = l.Count; _mudou(); }
        if (l.Count == 0) { if (IsLoaded) Close(); return; }
        if (_atual != l[0]) _titulo.Text = (_atual = l[0]).Nome + " quer entrar";
        _nota.Text = _para + (l.Count > 1 ? $" Depois, há mais {l.Count - 1} esperando." : "");
    }

    internal void Responder(bool entra)
    {
        if (_atual is not { } v) return;
        _atual = null;
        _porta.Responder(v.Passe, entra);
    }
}
