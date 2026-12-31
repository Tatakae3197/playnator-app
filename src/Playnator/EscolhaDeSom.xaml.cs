using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Playnator.Core;

namespace Playnator;

/// <summary>Pergunta onde a pessoa ouve. A escolha vale na hora, até no meio do filme. Aparece nas boas-vindas, nos Ajustes e numa janela própria.</summary>
public partial class EscolhaDeSom : UserControl
{
    sealed record Lugar(Onde Onde, string Nome, string Resumo, string Exemplos, string Ouve, string Porque);

    static readonly Lugar[] Lugares =
    [
        new(Onde.Fone, "Fone ou duas caixas", "Headset, fone Bluetooth, TV, notebook ou caixinhas",
            "Headset gamer, AirPods e outros fones Bluetooth, fone com fio ou IEM, som da TV, do monitor ou do notebook, caixa Bluetooth e soundbar ligada por Bluetooth.",
            "As vozes e os sons da frente, dos lados e de trás, juntos nos dois lados. O canal extra do subwoofer fica de fora, como é o padrão nessa soma. Não entra nenhum efeito.",
            "Um fone só tem lado esquerdo e direito. Sem juntar, as vozes, que ficam na caixa do centro, podem sumir ou ficar baixas."),
        new(Onde.Caixas, "Caixas 5.0, 5.1 ou 7.1", "Várias caixas pela sala, ligadas ao computador",
            "Kit 5.1 de computador ligado por vários cabos, ou caixas em volta do sofá com centro, laterais e subwoofer que aparecem no Windows como 5.1 ou 7.1.",
            "Cada som na caixa certa: vozes no centro, carro passando por trás, grave no subwoofer.",
            "O filme já vem separado por caixa, e o app respeita essa separação. Com fone, não escolha esta: as vozes podem sumir."),
        new(Onde.Receiver, "Receiver ou soundbar por HDMI", "Aparelho que entende Dolby Atmos, TrueHD ou DTS",
            "Receiver de home theater ou soundbar com Dolby Atmos, ligados por HDMI, direto no computador ou passando pela TV.",
            "O som do disco, intacto. Quem separa os canais e o Atmos é o aparelho.",
            "É o único jeito de ter o Dolby Atmos de verdade. O volume fica no controle do aparelho. Em ligação, não escolha esta: enquanto o filme toca, os outros programas ficam sem som nesse aparelho."),
    ];

    public static string Nome(Onde o) => Lugares.First(l => l.Onde == o).Nome;

    readonly MainWindow _j;
    readonly Dictionary<Onde, (RadioButton Botao, ToggleButton Dica, Border Cartao)> _itens = [];
    readonly StackPanel _caixas = new() { Margin = new Thickness(50, 0, 20, 16) };
    readonly List<(string Nome, TextBlock Texto)> _luzes = [];
    readonly bool _simulado;
    (int Canais, uint Mascara)? _formato;
    Mpv? _teste;
    TextBlock? _estado;
    Button? _botaoTeste;

    /// <summary>Caixas por onde o teste passou. Usado pelo autoteste.</summary>
    internal List<string> Passou { get; } = [];
    internal bool Testando => _teste is not null;

    /// <param name="simulado">Saída inventada, para o autoteste, que roda sem placa de som.</param>
    public EscolhaDeSom(MainWindow j, (int, uint)? simulado = null)
    {
        InitializeComponent();
        _j = j;
        (_simulado, _formato) = (simulado is not null, simulado ?? SomDoWindows.Canais());
        foreach (var l in Lugares) Montar(l);
        var atual = j.Preferencias.Onde ?? Onde.Fone;
        _itens[atual].Botao.IsChecked = true;
        Marcar(atual);
        foreach (var (onde, (botao, _, _)) in _itens) botao.Checked += (_, _) => Escolher(onde);
        Unloaded += (_, _) => PararTeste();
    }

    /// <summary>A pessoa pode ter acabado de configurar as caixas no Windows. Chamar quando a janela volta para a frente.</summary>
    public void Conferir() { if (!_simulado && !Testando && SomDoWindows.Canais() is var f && f != _formato) { _formato = f; MostrarCaixas(); } }

    /// <summary>Seguir em frente sem mexer também é uma resposta: vale o que está marcado.</summary>
    public void Confirmar() { PararTeste(); if (_j.Preferencias.Onde is null) _j.DefinirSom(Marcado); }

    Onde Marcado => _itens.First(i => i.Value.Botao.IsChecked == true).Key;

    static Brush Cor(string nome) => (Brush)Application.Current.FindResource(nome);
    static TextBlock Texto(string t, bool apagado = false) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Cor(apagado ? "Apagado" : "Texto") };

    void Montar(Lugar l)
    {
        var titulo = new StackPanel();
        titulo.Children.Add(new TextBlock { Text = l.Nome, FontSize = 16, FontWeight = FontWeights.SemiBold });
        titulo.Children.Add(Texto(l.Resumo, true));
        var botao = new RadioButton { Content = titulo, Style = Aparencia.Estilo("Escolha"), GroupName = "Onde" };
        AutomationProperties.SetName(botao, l.Nome);
        var dica = new ToggleButton { Style = (Style)FindResource("Dica") };
        AutomationProperties.SetName(dica, "Explicar: " + l.Nome);

        var explica = new StackPanel { Margin = new Thickness(50, 0, 20, 16), Visibility = Visibility.Collapsed };
        foreach (var (t, corpo) in new[] { ("Escolha se você usa", l.Exemplos), ("O que você ouve", l.Ouve), ("Por que escolher", l.Porque) })
        {
            explica.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Foreground = Cor("Luz"), Margin = new Thickness(0, 6, 0, 1) });
            explica.Children.Add(Texto(corpo));
        }
        dica.Checked += (_, _) => { explica.Visibility = Visibility.Visible; foreach (var (o, i) in _itens) if (o != l.Onde) i.Dica.IsChecked = false; };
        dica.Unchecked += (_, _) => explica.Visibility = Visibility.Collapsed;

        var linha = new DockPanel();
        DockPanel.SetDock(dica, Dock.Right);
        linha.Children.Add(dica);
        linha.Children.Add(botao);
        var tudo = new StackPanel();
        tudo.Children.Add(linha);
        tudo.Children.Add(explica);
        if (l.Onde == Onde.Caixas) tudo.Children.Add(_caixas);
        var cartao = new Border { Child = tudo, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1.5), Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x24)), Margin = new Thickness(0, 0, 0, 10) };
        _itens[l.Onde] = (botao, dica, cartao);
        Lista.Children.Add(cartao);
    }

    void Marcar(Onde onde)
    {
        foreach (var (o, i) in _itens) i.Cartao.BorderBrush = Cor(o == onde ? "Luz" : "Linha");
        _caixas.Visibility = onde == Onde.Caixas ? Visibility.Visible : Visibility.Collapsed;
        PararTeste();
        if (onde == Onde.Caixas) MostrarCaixas();
    }

    internal void Escolher(Onde onde)
    {
        if (_itens[onde].Botao.IsChecked != true) { _itens[onde].Botao.IsChecked = true; return; }
        Marcar(onde);
        _j.DefinirSom(onde);
    }

    internal void Explicar(Onde onde) => _itens[onde].Dica.IsChecked = true;

    // ---------- Caixas ----------

    void MostrarCaixas()
    {
        _caixas.Children.Clear();
        _luzes.Clear();
        (_estado, _botaoTeste) = (null, null);
        if (_formato is not { } f) { _caixas.Children.Add(Texto("Não encontrei nenhuma saída de som no Windows.")); return; }
        if (f.Canais <= 2)
        {
            _caixas.Children.Add(Texto("Falta um passo: o Windows está mandando só dois canais. Na janela que abrir, selecione suas caixas, clique em Configurar e escolha 5.1 ou 7.1. Se não tiver subwoofer, desmarque ele ali."));
            Botao("Abrir a configuração do Windows", () => Process.Start(new ProcessStartInfo("control.exe", "mmsys.cpl,,0") { UseShellExecute = true }));
            return;
        }
        _estado = Texto($"O Windows está em {TesteCaixas.Nome(f.Canais, f.Mascara)}. O teste toca uma caixa por vez.");
        _caixas.Children.Add(_estado);
        var luzes = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (_, nome) in TesteCaixas.Ordem(f.Canais, f.Mascara))
        {
            var t = new TextBlock { Text = nome, FontSize = 13, Foreground = Cor("Apagado") };
            _luzes.Add((nome, t));
            luzes.Children.Add(new Border { Child = t, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(0, 0, 6, 6), Background = Cor("Linha") });
        }
        _caixas.Children.Add(luzes);
        _botaoTeste = Botao("Testar as caixas", () => { if (Testando) { PararTeste(); } else Testar(); });
    }

    Button Botao(string t, Action acao)
    {
        var b = new Button { Content = t, Style = Aparencia.Estilo("Leve"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        b.Click += (_, _) => acao();
        _caixas.Children.Add(b);
        return b;
    }

    internal void Testar()
    {
        if (Testando || _formato is not { Canais: > 2 } f) return;
        Passou.Clear();
        var arquivo = Pastas.Arquivo("teste-das-caixas.wav");
        try
        {
            File.WriteAllBytes(arquivo, TesteCaixas.Wav(f.Canais, f.Mascara));
            var opcoes = new Dictionary<string, string>
            {
                ["config"] = "no", ["vid"] = "no", ["idle"] = "yes", ["load-scripts"] = "no", ["audio-channels"] = "auto-safe", ["audio-fallback-to-null"] = "no",
                ["volume"] = _j.Preferencias.Volume.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            if (_j.SemSom) opcoes["ao"] = "null";
            var m = _teste = new Mpv(opcoes, ["time-pos"]);
            m.Mudou += (_, v) => Dispatcher.BeginInvoke(() => { if (_teste == m) Acender(Mpv.Numero(v)); });
            m.Terminou += erro => Dispatcher.BeginInvoke(() =>
            {
                if (_teste != m) return;
                PararTeste();
                if (_estado is not null) _estado.Text = erro is null ? "Se alguma ficou muda ou trocada, confira os cabos e a configuração do Windows." : "Não consegui tocar nas suas caixas.";
            });
            m.Iniciar();
            m.Comando("loadfile", arquivo);
            if (_botaoTeste is not null) _botaoTeste.Content = "Parar o teste";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException or InvalidOperationException)
        {
            Log.Escrever("teste das caixas: " + e.Message);
            if (_estado is not null) _estado.Text = "Não consegui tocar o teste.";
        }
    }

    void Acender(double t)
    {
        if (!double.IsFinite(t)) return;
        var n = Math.Clamp((int)(t / TesteCaixas.Passo), 0, _luzes.Count - 1);
        if (Passou.LastOrDefault() == _luzes[n].Nome) return;
        Passou.Add(_luzes[n].Nome);
        for (var i = 0; i < _luzes.Count; i++) Luz(i, i == n);
        if (_estado is not null) _estado.Text = "Tocando agora: " + _luzes[n].Nome.ToLowerInvariant();
    }

    void Luz(int i, bool acesa)
    {
        var t = _luzes[i].Texto;
        t.Foreground = acesa ? new SolidColorBrush(Color.FromRgb(0x1A, 0x12, 0x06)) : Cor("Apagado");
        ((Border)t.Parent).Background = Cor(acesa ? "Luz" : "Linha");
    }

    void PararTeste()
    {
        if (_teste is not { } m) return;
        _teste = null;
        m.Dispose();
        for (var i = 0; i < _luzes.Count; i++) Luz(i, false);
        if (_botaoTeste is not null) _botaoTeste.Content = "Testar as caixas";
        try { File.Delete(Pastas.Arquivo("teste-das-caixas.wav")); } catch (IOException) { }
    }

}
