using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Playnator.Core;

namespace Playnator;

public partial class JanelaAjustes : Window
{
    readonly CancellationTokenSource _parar = new();
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    public bool CapasMudaram { get; private set; }

    /// <summary>Seções que outras telas abrem direto.</summary>
    public const string Estante = "Estante", Atualizacao = "Atualizacao";

    readonly MainWindow _j;
    readonly EscolhaDeSom _som;

    static readonly (string Tecla, string Faz)[] Teclas_ =
    [
        ("Espaço", "Pausar ou tocar"), ("← e →", "Voltar ou avançar 10 segundos"), ("Page Up e Page Down", "Capítulo anterior ou próximo"), ("Home", "Começo do filme"), ("↑ e ↓, ou roda do mouse", "Volume"), ("M", "Silenciar"),
        ("F, ou dois cliques", "Tela cheia"), ("J", "Janelinha por cima dos outros programas"), ("S", "Trocar a legenda"), ("Z e X", "Adiantar ou atrasar a legenda em 0,1 segundo"), ("A", "Trocar o áudio"),
        ("P", "Foto da cena. Com Shift, junto com a legenda"), ("I", "Painel técnico"), ("Esc", "Sair da tela cheia ou da janelinha"), ("Backspace", "Voltar para a estante"), ("Ctrl F, ou só digitar", "Buscar na estante"),
    ];

    public JanelaAjustes(MainWindow j, string? secao = null)
    {
        InitializeComponent();
        Aparencia.Vestir(this);
        (_j, Owner) = (j, j);
        Closed += (_, _) => { _parar.Cancel(); _som!.Confirmar(); };
        LugarDoSom.Child = _som = new(j);
        Activated += (_, _) => _som.Conferir();
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };

        var p = j.Preferencias;
        (PerfilCinema.IsChecked, PerfilLeve.IsChecked, Suavizar.IsChecked) = (!p.PerfilLeve, p.PerfilLeve, p.Suavizar);
        NomeJunto.Text = p.Nome;
        if (Cofre.Ler() is { } c)
        {
            (Usuario.Text, Senha.Password, Chave.Password) = (c.Usuario, c.Senha, c.Chave);
            Resultado.Text = "Conta configurada.";
        }
        ChaveTmdb.Password = Cofre.LerTexto("tmdb") ?? "";
        TextoVersao.Text = $"Você está na versão {ServicoLegendas.VersaoCurta}. O app procura versões novas ao abrir, avisa no botão Atualizar e nunca instala com um filme ou uma sessão aberta.";
        NomeEVersao.Text = "Playnator " + ServicoLegendas.VersaoCurta;
        foreach (var (tecla, faz) in Teclas_) Linha(tecla, faz);
        MostrarIa();
        MostrarPastas();
        (secao switch { Estante => AbaEstante, Atualizacao => AbaAtualizacao, _ => AbaSom }).IsChecked = true;
    }

    void Linha(string tecla, string faz)
    {
        var n = ListaDeTeclas.RowDefinitions.Count;
        ListaDeTeclas.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var a = new TextBlock { Text = tecla, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 16, 6), TextWrapping = TextWrapping.Wrap };
        var b = new TextBlock { Text = faz, Foreground = Aparencia.Cor("Apagado"), Margin = new Thickness(0, 6, 0, 6), TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(a, n); Grid.SetRow(b, n); Grid.SetColumn(b, 1);
        ListaDeTeclas.Children.Add(a); ListaDeTeclas.Children.Add(b);
    }

    internal void Abrir(int n) => new[] { AbaSom, AbaImagem, AbaLegendas, AbaEstante, AbaJunto, AbaTeclas, AbaAtualizacao, AbaSobre }[n].IsChecked = true;

    void AbaMudou(object s, RoutedEventArgs e)
    {
        foreach (var (aba, pagina) in new (RadioButton, StackPanel)[] { (AbaSom, Som), (AbaImagem, Imagem), (AbaLegendas, Legendas), (AbaEstante, Estante_), (AbaJunto, Junto), (AbaTeclas, Teclas), (AbaAtualizacao, Atualizacao_), (AbaSobre, Sobre) })
            if (aba == s) Aparencia.Mostrar(pagina, 140); else pagina.Visibility = Visibility.Collapsed;
        Rolagem.ScrollToTop();
    }

    void PerfilClique(object s, RoutedEventArgs e) => _j.TrocarPerfil(PerfilLeve.IsChecked == true);
    void SuavizarClique(object s, RoutedEventArgs e) => _j.DefinirSuavizar(Suavizar.IsChecked == true);
    void AparenciaClique(object s, RoutedEventArgs e) => _j.AbrirAparencia(this);
    void NomeMudou(object s, RoutedEventArgs e) { if (NomeJunto.Text.Trim() is { Length: > 0 } n) { _j.Preferencias.Nome = n; _j.Preferencias.Salvar(); } }
    void NovidadesClique(object s, RoutedEventArgs e) => new JanelaNovidades { Owner = this }.ShowDialog();
    void LicencasClique(object s, RoutedEventArgs e) => Site(System.IO.Path.Combine(AppContext.BaseDirectory, "LICENCAS.txt"));
    void RelatoClique(object s, RoutedEventArgs e) => new JanelaRelato(_j) { Owner = this }.ShowDialog();
    void RegistroClique(object s, RoutedEventArgs e) => Site(Pastas.Dados);

    void MostrarPastas()
    {
        ListaDePastas.Children.Clear();
        foreach (var p in _j.Estante_.Pastas_)
        {
            var tirar = new Button { Content = "Tirar", Style = Aparencia.Estilo("Opcao"), Focusable = true, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Só sai da estante. Os arquivos continuam onde estão" };
            tirar.Click += (_, _) => { _j.Estante_.Tirar(p); _ = _j.Estante_.Atualizar(); MostrarPastas(); };
            DockPanel.SetDock(tirar, Dock.Right);
            var linha = new DockPanel { Width = 600 };
            linha.Children.Add(tirar);
            linha.Children.Add(new TextBlock { Text = p, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = p });
            ListaDePastas.Children.Add(new Border { Child = linha, Padding = new Thickness(0, 4, 0, 4), BorderBrush = Aparencia.Cor("Linha"), BorderThickness = new Thickness(0, 0, 0, 1) });
        }
    }

    void PastaClique(object s, RoutedEventArgs e) { if (_j.EscolherPasta(this)) MostrarPastas(); }

    static void Site(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    void SiteTmdbClique(object s, RoutedEventArgs e) => Site("https://www.themoviedb.org/settings/api");

    async void TmdbClique(object s, RoutedEventArgs e) => await Guardar("tmdb", ChaveTmdb.Password, SalvarTmdb, ResultadoTmdb, async c =>
    {
        await new Tmdb(Http, c).Testar(_parar.Token);
        CapasMudaram = true;
        return "Funcionou. As capas entram quando você fechar os ajustes.";
    });

    async Task Guardar(string nome, string valor, Button botao, TextBlock resultado, Func<string, Task<string>> testar)
    {
        valor = valor.Trim();
        if (valor == "") { Cofre.SalvarTexto(nome, ""); resultado.Text = "Chave removida."; return; }
        botao.IsEnabled = false;
        resultado.Text = "Testando...";
        try
        {
            var texto = await testar(valor);
            Cofre.SalvarTexto(nome, valor);
            resultado.Text = texto;
        }
        catch (AvisoException x) { resultado.Text = x.Message; }
        catch (HttpRequestException) { resultado.Text = "Sem conexão com o site. Confira a internet."; }
        catch (OperationCanceledException) { resultado.Text = "O site demorou demais. Tente de novo."; }
        finally { botao.IsEnabled = true; }
    }

    void MostrarIa()
    {
        var pronta = ServicoLegendas.IaPronta;
        TextoIa.Text = pronta
            ? "Pronta. Traduz na sua placa de vídeo, sem internet e sem custo."
            : "Traduz na sua placa de vídeo, sem custo. O download é feito uma vez só e ocupa 5,8 GB. O app só baixa se você pedir.";
        Baixar.Visibility = pronta ? Visibility.Collapsed : Visibility.Visible;
    }

    void SiteClique(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://www.opensubtitles.com/en/consumers") { UseShellExecute = true });

    async void TestarClique(object s, RoutedEventArgs e)
    {
        var c = new Conta(Chave.Password.Trim(), Usuario.Text.Trim(), Senha.Password);
        if (c.Chave == "" || c.Usuario == "" || c.Senha == "") { Resultado.Text = "Preencha os três campos."; return; }
        Testar.IsEnabled = false;
        Resultado.Text = "Testando...";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var limite = await new OpenSubtitles(http, c, ServicoLegendas.Versao).Entrar(_parar.Token);
            Cofre.Salvar(c);
            Resultado.Text = limite > 0 ? $"Funcionou. A sua conta baixa até {limite} legendas por dia." : "Funcionou.";
        }
        catch (AvisoException x) { Resultado.Text = x.Message; }
        catch (HttpRequestException) { Resultado.Text = "Não consegui falar com a OpenSubtitles. Confira a internet."; }
        catch (OperationCanceledException) { Resultado.Text = "A OpenSubtitles demorou demais. Tente de novo."; }
        finally { Testar.IsEnabled = true; }
    }

    async void BaixarClique(object s, RoutedEventArgs e)
    {
        Baixar.IsEnabled = false;
        try
        {
            await Task.Run(() => ServicoLegendas.BaixarTudo(t => Dispatcher.BeginInvoke(() => { TextoIa.Text = t; Processo.Mostrar(t, "São 5,8 GB, só desta vez. Se parar no meio, continua de onde estava. Fechar os ajustes interrompe.", "Esconder este quadro"); }), _parar.Token));
            MostrarIa();
        }
        catch (OperationCanceledException) { }
        catch (AvisoException x) { TextoIa.Text = x.Message; }
        finally { Baixar.IsEnabled = true; Processo.Fechar(); }
    }
}
