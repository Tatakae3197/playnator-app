using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Playnator;

/// <summary>Primeira abertura: a pasta dos filmes, onde a pessoa ouve e, se quiser, capas e legendas.</summary>
sealed class BoasVindas : Grid
{
    readonly MainWindow _j;
    readonly Action _fim;
    readonly StackPanel _p = new() { MaxWidth = 640, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(48, 24, 48, 24) };
    readonly EscolhaDeSom _som;
    int _passo;

    public BoasVindas(MainWindow j, Action fim)
    {
        (_j, _fim, _som) = (j, fim, new(j));
        Background = Aparencia.Cor("Fundo");
        var sala = new Fundo();
        Children.Add(sala);
        _ = sala.Mostrar(null, System.Windows.Media.Color.FromRgb(0xA5, 0x74, 0x2E));
        Children.Add(new ScrollViewer { Content = _p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        j.Activated += Conferir;
        Mostrar();
    }

    void Conferir(object? s, EventArgs e) => _som.Conferir();

    void Titulo(string t) => _p.Children.Add(new TextBlock { Text = t, Style = Aparencia.Estilo("TituloGrande"), FontSize = 58, LineHeight = 58, Margin = new Thickness(0, 0, 0, 12) });
    void Texto(string t, double baixo = 24) => _p.Children.Add(new TextBlock { Text = t, Style = Aparencia.Estilo("Explica"), FontSize = 16, LineHeight = 25, Margin = new Thickness(0, 0, 0, baixo) });
    void Botoes(params (string Texto, bool Cheio, Action Acao)[] l)
    {
        var w = new WrapPanel();
        foreach (var (t, cheio, acao) in l)
        {
            var b = new Button { Content = t, Style = Aparencia.Estilo(cheio ? "Cheio" : "Leve"), Margin = new Thickness(0, 0, 10, 10), IsDefault = cheio };
            b.Click += (_, _) => acao();
            w.Children.Add(b);
        }
        _p.Children.Add(w);
        _p.Children.Add(new TextBlock { Text = $"Passo {_passo + 1} de 3", Foreground = Aparencia.Cor("Apagado"), Margin = new Thickness(0, 14, 0, 0) });
    }

    internal void Avancar() { if (_passo == 1) _som.Confirmar(); _passo++; Mostrar(); }

    void Mostrar()
    {
        _p.Children.Clear();
        if (Aparencia.Anima) _p.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        switch (_passo)
        {
            case 0:
                Titulo("Onde estão os seus filmes?");
                Texto("Escolha a pasta e o Playnator monta a estante. Ele só lê os arquivos, não move nem altera nada.");
                Botoes(("Escolher pasta", true, () => { if (_j.EscolherPasta()) Avancar(); }), ("Depois", false, Avancar));
                break;
            case 1:
                Titulo("Onde você está ouvindo?");
                Texto("Disso depende o filme sair com todas as vozes. Na dúvida, clique no i.", 18);
                _p.Children.Add(_som);
                _som.Margin = new Thickness(0, 0, 0, 14);
                Botoes(("Continuar", true, Avancar));
                break;
            case 2:
                Titulo("Capas e legendas");
                Texto("Dois sites grátis completam o app, cada um com a sua chave. O TMDB traz capa, sinopse e elenco em português. A OpenSubtitles traz a legenda de quem não veio com ela. Dá para fazer agora ou depois, em Ajustes.");
                Botoes(("Ir para a estante", true, Terminar), ("Configurar agora", false, () => { Terminar(); _j.AbrirAjustes(JanelaAjustes.Estante); }));
                break;
        }
    }

    internal void Terminar() { _j.Activated -= Conferir; _fim(); }
}
