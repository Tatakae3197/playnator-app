using System.Windows;
using System.Windows.Controls;

namespace Playnator;

/// <summary>O que mudou na versão, uma vez depois de atualizar e sempre à mão em Ajustes, Sobre.</summary>
sealed class JanelaNovidades : Window
{
    /// <summary>Muda quando há novidade que vale a pena contar. Correção pequena não abre janela.</summary>
    public const string Desta = "1.0.2";

    static readonly (string Icone, string Titulo, string Texto)[] Lista =
    [
        ("\uE8EA", "Celular no 4G e no 5G", "O link do assistir junto abre no iPhone e no Android também fora do Wi-Fi. Se a operadora barrar a ligação direta, a página acha outro caminho sozinha."),
        ("\uE8F1", "Coleções do seu jeito", "A estante junta os filmes por saga, diretor, ator, gênero, década, lançamento, nota, duração, imagem e som e classificação."),
        ("\uE716", "Você decide quem entra", "Quem abre o seu link pede para entrar, e um aviso aparece no canto da tela. Sem o seu sim, ninguém vê nada."),
        ("\uE9D9", "Por que travou", "No botão Assistir junto, o app procura o motivo e diz o que fazer: a sua internet, a do outro, o disco ou a placa de vídeo."),
        ("\uED14", "QR code no convite", "Aponte a câmera do celular e o filme abre no navegador, sem mandar link."),
        ("\uE8C8", "A cópia certa do filme", "O mesmo filme em duas pastas vira um cartaz só, e o app abre a cópia que está inteira."),
    ];

    public JanelaNovidades()
    {
        Aparencia.Vestir(this);
        Title = "O que há de novo";
        (Width, SizeToContent, ResizeMode, WindowStartupLocation) = (640, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner);
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        var d = new DockPanel { Margin = new Thickness(34, 20, 34, 26) };
        void Por(UIElement e, Dock onde) { DockPanel.SetDock(e, onde); d.Children.Add(e); }
        Por(new TextBlock { Text = "Playnator " + Desta, Style = Aparencia.Estilo("TituloGrande"), FontSize = 50, LineHeight = 54, Margin = new Thickness(0, 0, 0, 12) }, Dock.Top);
        var fechar = new Button { Content = "Fechar", Style = Aparencia.Estilo("Cheio"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0), IsDefault = true, IsCancel = true };
        fechar.Click += (_, _) => Close();
        Por(fechar, Dock.Bottom);
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = new GridLength(42) });
        g.ColumnDefinitions.Add(new());
        foreach (var (icone, titulo, texto) in Lista)
        {
            var n = g.RowDefinitions.Count;
            g.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var i = new TextBlock { Text = icone, FontFamily = Aparencia.Letra("Icones"), FontSize = 20, Foreground = Aparencia.Cor("Luz"), Margin = new Thickness(0, 9, 0, 0) };
            var t = new StackPanel { Margin = new Thickness(0, 5, 0, 7) };
            t.Children.Add(new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeights.SemiBold });
            t.Children.Add(new TextBlock { Text = texto, Style = Aparencia.Estilo("Explica") });
            Grid.SetRow(i, n); Grid.SetRow(t, n); Grid.SetColumn(t, 1);
            g.Children.Add(i); g.Children.Add(t);
        }
        d.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = g });
        Content = d;
    }
}
