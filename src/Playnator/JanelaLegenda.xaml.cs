using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Playnator;

public partial class JanelaLegenda : Window
{
    readonly EstiloLegenda _e;
    readonly Action _mudou;
    int _linha;

    public JanelaLegenda(EstiloLegenda estilo, Action mudou)
    {
        InitializeComponent();
        (_e, _mudou) = (estilo, mudou);
        Aparencia.Vestir(this);
        Montar();
    }

    void Montar()
    {
        Campos.Children.Clear();
        Campos.RowDefinitions.Clear();
        _linha = 0;
        var fontes = Fonts.SystemFontFamilies.Select(f => f.Source).Append(_e.Fonte).Distinct().OrderBy(x => x).ToList();
        var fonte = new ComboBox { ItemsSource = fontes, SelectedItem = _e.Fonte };
        fonte.SelectionChanged += (_, _) => Aplicar(() => _e.Fonte = (string)fonte.SelectedItem);
        Linha("Fonte", fonte);
        Deslizar("Tamanho", 24, 80, 1, _e.Tamanho, v => _e.Tamanho = v, v => $"{v:0}");
        Linha("Cor", Cores());
        var negrito = new CheckBox { IsChecked = _e.Negrito, VerticalAlignment = VerticalAlignment.Center };
        negrito.Click += (_, _) => Aplicar(() => _e.Negrito = negrito.IsChecked == true);
        Linha("Negrito", negrito);
        Deslizar("Contorno", 0, 6, 0.5, _e.Contorno, v => _e.Contorno = v, v => $"{v:0.#}");
        Deslizar("Sombra", 0, 6, 0.5, _e.Sombra, v => _e.Sombra = v, v => $"{v:0.#}");
        Deslizar("Caixa escura", 0, 100, 5, _e.Fundo, v => _e.Fundo = v, v => v == 0 ? "sem" : $"{v:0}%");
        Deslizar("Altura", -4, 40, 1, _e.Altura, v => _e.Altura = v, v => v == 0 ? "normal" : v == -4 ? "borda" : $"{v:+0;-0}");
        Deslizar("Brilho em HDR", 60, 600, 10, _e.Brilho, v => _e.Brilho = v, v => $"{v:0} nits");
        Mostrar();
    }

    WrapPanel Cores()
    {
        var p = new WrapPanel();
        var codigo = new TextBox { Text = _e.Cor, Width = 84, Height = 30, Padding = new Thickness(8, 0, 4, 0), ToolTip = "Qualquer cor, no formato #RRGGBB" };
        foreach (var (nome, cor) in new[] { ("Branco", "#FFFFFF"), ("Marfim", "#F4EBD0"), ("Amarelo", "#FFE45C"), ("Cinza", "#C4C4C4") })
        {
            var b = new Button { ToolTip = nome, Width = 34, Height = 34, Margin = new Thickness(0, 0, 4, 0), Style = Aparencia.Estilo("Botao"), Focusable = true, Cursor = System.Windows.Input.Cursors.Hand,
                Content = new System.Windows.Shapes.Ellipse { Width = 22, Height = 22, Fill = (Brush)new BrushConverter().ConvertFromString(cor)! } };
            System.Windows.Automation.AutomationProperties.SetName(b, nome);
            b.Click += (_, _) => codigo.Text = cor;
            p.Children.Add(b);
        }
        codigo.TextChanged += (_, _) => { if (System.Text.RegularExpressions.Regex.IsMatch(codigo.Text, "^#[0-9a-fA-F]{6}$")) Aplicar(() => _e.Cor = codigo.Text.ToUpperInvariant()); };
        p.Children.Add(codigo);
        return p;
    }

    void Linha(string nome, FrameworkElement campo, TextBlock? valor = null)
    {
        Campos.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        var t = new TextBlock { Text = nome, VerticalAlignment = VerticalAlignment.Center };
        campo.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(campo, nome);
        Grid.SetRow(t, _linha); Grid.SetRow(campo, _linha); Grid.SetColumn(campo, 1);
        Campos.Children.Add(t); Campos.Children.Add(campo);
        if (valor is null) Grid.SetColumnSpan(campo, 2);
        else { Grid.SetRow(valor, _linha); Grid.SetColumn(valor, 2); Campos.Children.Add(valor); }
        _linha++;
    }

    void Deslizar(string nome, double min, double max, double passo, double atual, Action<double> definir, Func<double, string> mostrar)
    {
        var valor = new TextBlock { Text = mostrar(atual), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Foreground = (Brush)FindResource("Apagado") };
        var s = new Slider { Minimum = min, Maximum = max, Value = atual, TickFrequency = passo, IsSnapToTickEnabled = true, SmallChange = passo, LargeChange = passo * 4, Style = (Style)FindResource("Trilho"), Focusable = true };
        s.ValueChanged += (_, e) => { var v = Math.Round(e.NewValue, 2); valor.Text = mostrar(v); Aplicar(() => definir(v)); };
        Linha(nome, s, valor);
    }

    void Aplicar(Action mudar) { mudar(); Mostrar(); _mudou(); }

    void Mostrar()
    {
        Exemplo.FontFamily = new FontFamily(_e.Fonte);
        Exemplo.FontSize = _e.Tamanho * 0.62;
        Exemplo.FontWeight = _e.Negrito ? FontWeights.Bold : FontWeights.Normal;
        Exemplo.Foreground = (Brush)new BrushConverter().ConvertFromString(_e.Cor)!;
        Exemplo.Effect = _e.Contorno + _e.Sombra > 0 ? new DropShadowEffect { BlurRadius = 2 + _e.Contorno, ShadowDepth = _e.Sombra, Opacity = 1, Color = Colors.Black } : null;
        Caixa.Background = new SolidColorBrush(Color.FromArgb((byte)(_e.Fundo * 2.55), 0, 0, 0));
    }

    void PadraoClique(object s, RoutedEventArgs e)
    {
        var p = new EstiloLegenda();
        foreach (var x in typeof(EstiloLegenda).GetProperties()) x.SetValue(_e, x.GetValue(p));
        Montar();
        _mudou();
    }
}
