using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Playnator;

/// <summary>
/// Quadro no meio da tela enquanto o app baixa, confere ou traduz alguma coisa. Diz o que está acontecendo, quanto falta
/// e deixa a pessoa seguir em frente: o trabalho continua por trás.
/// </summary>
public sealed partial class CartaoDeAndamento : Border
{
    [GeneratedRegex(@":?\s*(\d{1,3})%")] private static partial Regex Quanto();

    readonly TextBlock _titulo = new() { Style = Aparencia.Estilo("Titulo"), FontSize = 25, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _nota = new() { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Foreground = Aparencia.Cor("Apagado"), Margin = new Thickness(0, 6, 0, 16) };
    readonly TextBlock _numero = new() { Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    readonly ProgressBar _barra = new() { Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
    // Sem porcentagem, um traço vai e volta: uma barra parada parece travada.
    const double Traco = 110;
    readonly TranslateTransform _lugar = new();
    readonly Border _trilho;
    readonly DockPanel _linha;
    readonly Button _seguir = new() { Style = Aparencia.Estilo("Cheio"), Margin = new Thickness(0, 0, 10, 0) }, _cancelar = new() { Content = "Cancelar", Style = Aparencia.Estilo("Leve") };
    // Uma conferência de meio segundo não merece piscar na tela.
    readonly DispatcherTimer _espera = new() { Interval = TimeSpan.FromMilliseconds(500) };
    bool _recolhido, _fim;

    /// <summary>A pessoa desistiu. Sem ninguém ouvindo, o botão não aparece.</summary>
    public event Action? Cancelou;
    /// <summary>Apareceu ou sumiu.</summary>
    public event Action? Mudou;
    public bool Aberto { get; private set; }
    /// <summary>Falso para o que é rápido e não vale interromper.</summary>
    public bool PodeCancelar { get; set; } = true;

    public CartaoDeAndamento()
    {
        var linha = _linha = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        DockPanel.SetDock(_numero, Dock.Right);
        linha.Children.Add(_numero);
        _trilho = new Border
        {
            Height = 4, CornerRadius = new CornerRadius(2), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255)),
            Child = new Border { Width = Traco, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = Aparencia.Cor("Luz"), RenderTransform = _lugar },
        };
        var barras = new Grid();
        barras.Children.Add(_trilho);
        barras.Children.Add(_barra);
        linha.Children.Add(barras);
        var botoes = new WrapPanel();
        botoes.Children.Add(_seguir);
        botoes.Children.Add(_cancelar);
        var p = new StackPanel();
        foreach (var x in new UIElement[] { _titulo, _nota, linha, botoes }) p.Children.Add(x);
        Child = p;
        (Width, MaxWidth) = (440, 440);
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        (Background, BorderBrush, BorderThickness) = (Aparencia.Cor("Painel"), Aparencia.Cor("Linha"), new Thickness(1));
        (CornerRadius, Padding, Margin) = (new CornerRadius(12), new Thickness(26, 22, 26, 24), new Thickness(20));
        Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_titulo, AutomationLiveSetting.Polite);
        _seguir.Click += (_, _) => { if (_fim) Fechar(); else Recolher(); };
        _cancelar.Click += (_, _) => { Fechar(); Cancelou?.Invoke(); };
        _espera.Tick += (_, _) => { _espera.Stop(); if (!_recolhido) Trocar(true); };
    }

    /// <summary>
    /// Mostra ou atualiza. O texto pode terminar em porcentagem, como "Baixando a IA de tradução: 42%". Null encerra.
    /// </summary>
    public void Mostrar(string? texto, string nota = "", string seguir = "Continuar em segundo plano") => Mostrar(texto, nota, seguir, false);

    /// <summary>Já terminou: no lugar da barra, só o resultado e um botão para fechar.</summary>
    public void Concluir(string texto, string nota) { Fechar(); Mostrar(texto, nota, "Entendi", true); _espera.Stop(); Trocar(true); }

    void Mostrar(string? texto, string nota, string seguir, bool fim)
    {
        if (texto is null) { Fechar(); return; }
        _fim = fim;
        _linha.Visibility = fim ? Visibility.Collapsed : Visibility.Visible;
        var m = Quanto().Match(texto);
        _titulo.Text = m.Success ? texto[..m.Index].TrimEnd(':', ' ') : texto;
        _barra.Visibility = m.Success ? Visibility.Visible : Visibility.Hidden;
        _trilho.Visibility = m.Success || fim ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(_trilho, texto);
        Correr();
        _barra.Value = m.Success ? double.Parse(m.Groups[1].Value) : 0;
        _numero.Text = m.Success ? m.Groups[1].Value + "%" : "";
        _numero.Visibility = m.Success ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(_barra, _titulo.Text);
        _nota.Text = nota;
        _nota.Visibility = nota == "" ? Visibility.Collapsed : Visibility.Visible;
        _seguir.Content = seguir;
        _cancelar.Visibility = Cancelou is null || fim || !PodeCancelar ? Visibility.Collapsed : Visibility.Visible;
        if (!_recolhido && !Aberto && !_espera.IsEnabled) _espera.Start();
    }

    bool _correndo;
    /// <summary>Só anima enquanto está à vista, para não gastar a placa de vídeo à toa durante o filme.</summary>
    void Correr()
    {
        var corre = Aberto && _trilho.Visibility == Visibility.Visible && Aparencia.Anima;
        if (corre == _correndo) return;
        _correndo = corre;
        _lugar.BeginAnimation(TranslateTransform.XProperty, corre
            ? new DoubleAnimation(0, 440 - 54 - Traco, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }
            : null);
    }

    /// <summary>Sai do meio da tela, mas o trabalho continua. Só volta a aparecer no próximo trabalho.</summary>
    public void Recolher() { _espera.Stop(); _recolhido = true; Trocar(false); }

    public void Fechar() { _espera.Stop(); _recolhido = false; Trocar(false); }

    void Trocar(bool aberto)
    {
        if (Aberto == aberto) return;
        Aberto = aberto;
        Visibility = aberto ? Visibility.Visible : Visibility.Collapsed;
        Correr();
        Mudou?.Invoke();
    }
}
