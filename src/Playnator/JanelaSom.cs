using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Playnator;

/// <summary>A pergunta "Onde você está ouvindo?" numa janela, para trocar no meio do filme.</summary>
sealed class JanelaSom : Window
{
    public EscolhaDeSom Som { get; }

    public JanelaSom(MainWindow j, (int, uint)? simulado = null)
    {
        Aparencia.Vestir(this);
        Title = "Som";
        Owner = j;
        Width = 600;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Som = new(j, simulado);

        var d = new DockPanel { Margin = new Thickness(28, 18, 28, 24) };
        void Por(UIElement e, Dock onde) { DockPanel.SetDock(e, onde); d.Children.Add(e); }
        Por(new TextBlock { Text = "Onde você está ouvindo?", Style = Aparencia.Estilo("TituloGrande"), FontSize = 34, LineHeight = 38 }, Dock.Top);
        Por(new TextBlock { Text = "Na dúvida, clique no i para ver exemplos. Dá para trocar quando quiser, nos Ajustes.", Style = Aparencia.Estilo("Explica"), Margin = new Thickness(0, 2, 0, 16) }, Dock.Top);
        var pronto = new Button { Content = "Pronto", Style = Aparencia.Estilo("Cheio"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), IsDefault = true, IsCancel = true };
        pronto.Click += (_, _) => Close();
        Por(pronto, Dock.Bottom);
        d.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = Som });
        Content = d;

        SourceInitialized += (_, _) => MaxHeight = Area().Height - 70;
        SizeChanged += (_, e) => { if (e.PreviousSize.Height > 0) Caber(e.NewSize.Height - e.PreviousSize.Height); };
        Activated += (_, _) => Som.Conferir();
        Closed += (_, _) => Som.Confirmar();
    }

    Rect Area()
    {
        var r = Win.AreaUtil(new WindowInteropHelper(this).Handle);
        var e = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new(r.L / e, r.T / e, r.W / e, r.H / e);
    }

    /// <summary>Abrir um exemplo aumenta a janela; ela se ajeita para não sair da tela.</summary>
    void Caber(double cresceu)
    {
        var a = Area();
        Top = Math.Max(a.Top + 10, Math.Min(Top - cresceu / 2, a.Bottom - 20 - ActualHeight));
    }
}
