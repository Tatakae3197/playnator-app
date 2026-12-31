using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Playnator.Core;

namespace Playnator;

/// <summary>Tela inicial: destaque, estante, coleções, ficha do filme, pastas e atualização.</summary>
public partial class MainWindow
{
    internal Biblioteca Estante_ { get; } = new();
    readonly DispatcherTimer _sumirAviso = new() { Interval = TimeSpan.FromSeconds(6) };
    readonly DispatcherTimer _disco = new() { Interval = TimeSpan.FromSeconds(2) };
    Item? _ficha, _destaque;
    ItemColecao? _colecao;
    static readonly (Ordem Ordem, string Nome)[] Ordens = [(Ordem.Nome, "Por nome"), (Ordem.Recentes, "Mais novos na estante"), (Ordem.Ano, "Lançamento"), (Ordem.Nota, "Nota"), (Ordem.Duracao, "Mais curtos")];

    void LigarEstante()
    {
        ListaFilmes.ItemsSource = Estante_.Filmes;
        ListaContinuar.ItemsSource = Estante_.Continuar;
        ListaRecentes.ItemsSource = Estante_.Recentes;
        ListaColecoes.ItemsSource = Estante_.Colecoes;
        OrdemDosFilmes.ItemsSource = Ordens.Select(o => o.Nome).ToList();
        OrdemDosFilmes.SelectedIndex = Math.Max(0, Array.FindIndex(Ordens, o => o.Ordem == _config.Ordem));
        Estante_.JuntarPor(_config.Colecoes);
        Estante_.Ocupado = () => Tocando;
        Estante_.Estado += t => EstadoBiblioteca.Text = t ?? "";
        Estante_.Recado += Avisar;
        Estante_.Mudou += ArrumarEstante;
        _disco.Tick += (_, _) => { _disco.Stop(); if (!Tocando) _ = Estante_.Atualizar(); };
        (DestaqueFundo.Receita, FichaFundo.Receita, ColecaoFundo.Receita) = (Receita.Destaque, Receita.Ficha, Receita.Colecao);
        SizeChanged += (_, _) => Medir();
        // Ao rolar, o alto da tela ganha fundo para o texto continuar legível.
        Inicio.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.OriginalSource == Rolagem || e.OriginalSource == FichaRolagem || e.OriginalSource == ColecaoRolagem) ClarearAlto();
        }));
        _sumirAviso.Tick += (_, _) => { _sumirAviso.Stop(); Aparencia.Esconder(Aviso); };
        PreviewTextInput += Digitou;
        ArrumarEstante();
        Loaded += async (_, _) => { Medir(); if (LuzDaSala.Vazio) _ = LuzDaSala.Mostrar(null, Fundo.Padrao); ApagarInstaladores(); _ = VerificarVersao(false); await Estante_.Atualizar(); };
    }

    void Medir()
    {
        Imagens.Escala = Math.Min(2.5, VisualTreeHelper.GetDpi(this).DpiScaleX);
        CaixaBusca.Width = Math.Clamp(ActualWidth - 900, 120, 280);
        Destaque.Height = Math.Clamp(ActualHeight * 0.64, 360, 820);
        DestaqueFundo.Area = Destaque.Height * 1.12;
        FichaCaixa.Visibility = ActualWidth < 960 ? Visibility.Collapsed : Visibility.Visible;
    }

    void ClarearAlto()
    {
        var rolagem = PaginaFicha.IsVisivel() ? FichaRolagem : PaginaColecao.IsVisivel() ? ColecaoRolagem : Rolagem;
        SombraDoAlto.Opacity = Math.Clamp(rolagem.VerticalOffset / 140, 0, 1);
        DestaqueFundo.Opacity = Destaque.Visibility == Visibility.Visible ? 1 - Math.Clamp((Rolagem.VerticalOffset - 30) / (Destaque.Height * 0.7), 0, 1) : 0;
    }

    void ArrumarEstante()
    {
        var tem = Estante_.Pastas_.Count > 0 || Estante_.Destaque is not null;
        Vazio.Visibility = tem ? Visibility.Collapsed : Visibility.Visible;
        Rolagem.Visibility = CaixaBusca.Visibility = tem ? Visibility.Visible : Visibility.Collapsed;
        static void Secao(UIElement e, int n) => e.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        Secao(SecaoContinuar, Estante_.Continuar.Count);
        Secao(SecaoRecentes, Estante_.Recentes.Count);
        Secao(SecaoColecoes, Estante_.Colecoes.Count);
        MontarTipos();
        var f = Estante_.Filtro;
        var n = Estante_.Filmes.Count;
        TituloFilmes.Text = f.Busca != "" ? $"Resultados para \"{f.Busca}\"" : !f.Vazio ? n == 1 ? "1 filme" : $"{n} filmes" : n > 0 ? $"Todos os filmes, {n}" : "Filmes";
        OrdemDosFilmes.Visibility = n > 1 ? Visibility.Visible : Visibility.Hidden;
        SemFilmes.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        SemFilmes.Text = !f.Vazio ? "Nenhum filme assim na estante." : Estante_.Pastas_.Count == 0 ? "Clique na pasta, no alto da tela, para escolher onde estão os filmes." : "Nenhum filme encontrado nas pastas escolhidas.";
        MontarFiltros();
        // Procurando alguma coisa, o resultado vem no lugar do destaque.
        var destaque = f.Vazio && Estante_.Destaque is not null;
        Destaque.Visibility = destaque ? Visibility.Visible : Visibility.Collapsed;
        CabecaFilmes.Margin = new Thickness(0, destaque ? 0 : 92, 20, 12);
        if (destaque) MostrarDestaque(Estante_.Destaque!);
        ClarearAlto();
        if (_ficha is not null && PaginaFicha.IsVisivel() && _fichaMostrada != Marca(_ficha.Ficha)) MostrarFicha(_ficha);
    }

    // ---------- Tipos de coleção ----------

    static readonly Dictionary<Agrupar, string> NomesDosTipos = new()
    {
        [Agrupar.Sagas] = "Sagas", [Agrupar.Diretores] = "Diretores", [Agrupar.Atores] = "Atores", [Agrupar.Generos] = "Gêneros", [Agrupar.Decadas] = "Décadas", [Agrupar.Anos] = "Lançamento",
        [Agrupar.Notas] = "Notas", [Agrupar.Duracao] = "Duração", [Agrupar.Qualidade] = "Imagem e som", [Agrupar.Idade] = "Classificação",
    };
    string? _tiposMontados;

    void MontarTipos()
    {
        TodasAsColecoes.Visibility = Estante_.Colecoes.Count > 4 ? Visibility.Visible : Visibility.Hidden;
        var chave = string.Join('|', Estante_.Tipos) + "#" + Estante_.Tipo;
        if (chave == _tiposMontados) return;
        _tiposMontados = chave;
        TiposDeColecao.Children.Clear();
        foreach (var t in Estante_.Tipos)
        {
            var b = new ToggleButton { Content = NomesDosTipos[t], IsChecked = t == Estante_.Tipo, Style = Aparencia.Estilo("Filtro") };
            b.Click += (_, _) => { _tiposMontados = null; EscolherTipo(t); };
            TiposDeColecao.Children.Add(b);
        }
    }

    internal void EscolherTipo(Agrupar t)
    {
        _config.Colecoes = t;
        _config.Salvar();
        Estante_.JuntarPor(t);
    }

    void TodasClique(object s, RoutedEventArgs e) => ListaColecoes.Style = (Style)FindResource(TodasAsColecoes.IsChecked == true ? "Grade" : "Fileira");

    // ---------- Filtros e busca ----------

    string? _filtrosMontados;

    void MontarFiltros()
    {
        var f = Estante_.Filtro;
        var chave = string.Join('|', Estante_.Selos) + "#" + string.Join('|', Estante_.Generos) + "#" + f.NaoVistos + string.Join('|', f.Selos.Order()) + f.Genero;
        if (chave == _filtrosMontados) return;
        _filtrosMontados = chave;
        Filtros.Children.Clear();
        void Chave(string nome, bool ligado, Func<Filtro> muda)
        {
            var b = new ToggleButton { Content = nome, IsChecked = ligado, Style = Aparencia.Estilo("Filtro") };
            b.Click += (_, _) => Estante_.Filtrar(muda());
            Filtros.Children.Add(b);
        }
        Chave("Não vistos", f.NaoVistos, () => Estante_.Filtro with { NaoVistos = !Estante_.Filtro.NaoVistos });
        foreach (var s in Estante_.Selos.Concat(f.Selos).Distinct())
            Chave(s, f.Selos.Contains(s), () => Estante_.Filtro with { Selos = Estante_.Filtro.Selos.Contains(s) ? Estante_.Filtro.Selos.Where(x => x != s).ToHashSet() : [.. Estante_.Filtro.Selos, s] });
        if (Estante_.Generos.Count > 1)
        {
            var g = new ComboBox { Width = 180, Margin = new Thickness(4, 0, 0, 8), ItemsSource = Estante_.Generos.Prepend("Todos os gêneros").ToList(), SelectedItem = f.Genero ?? "Todos os gêneros" };
            System.Windows.Automation.AutomationProperties.SetName(g, "Gênero");
            g.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(() => Estante_.Filtrar(Estante_.Filtro with { Genero = g.SelectedIndex <= 0 ? null : (string)g.SelectedItem }));
            Filtros.Children.Add(g);
        }
    }

    void OrdemMudou(object s, SelectionChangedEventArgs e)
    {
        if (OrdemDosFilmes.SelectedIndex < 0) return;
        _config.Ordem = Ordens[OrdemDosFilmes.SelectedIndex].Ordem;
        Estante_.Filtrar(Estante_.Filtro with { Ordem = _config.Ordem });
    }

    void BuscaMudou(object s, TextChangedEventArgs e)
    {
        DicaBusca.Visibility = Busca.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        LimparBusca.Visibility = Busca.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        FecharPaginas();
        Estante_.Filtrar(Estante_.Filtro with { Busca = Busca.Text.Trim() });
        Rolagem.ScrollToTop();
    }

    void LimparBuscaClique(object s, RoutedEventArgs e) => Busca.Text = "";

    /// <summary>Na estante, é só começar a digitar.</summary>
    void Digitou(object s, TextCompositionEventArgs e)
    {
        if (Tocando || _apresentando || !CaixaBusca.IsVisivel() || PaginaFicha.IsVisivel() || Keyboard.FocusedElement is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem || e.Text.Length != 1 || !char.IsLetterOrDigit(e.Text[0])) return;
        Busca.Focus();
        Busca.Text += e.Text;
        Busca.CaretIndex = Busca.Text.Length;
        e.Handled = true;
    }

    // ---------- Destaque ----------

    static string Marca(Ficha f) => $"{f.Caminho}|{f.Nome}|{f.Fundo}|{f.Quadro}|{f.Logo}|{f.Capa}|{f.Detalhado}|{f.Sonda}|{f.Posicao:0}|{f.Terminado}";
    string _destaqueMostrado = "", _fichaMostrada = "";

    static string Meta(Ficha f) => string.Join("\u2003", new[] { f.Ano?.ToString() ?? "", Catalogo.Duracao(f.Duracao), f.Classificacao, f.Nota > 0 ? $"Nota {f.Nota:0.0}" : "" }.Where(x => x != ""));

    void MostrarDestaque(Item i)
    {
        var f = i.Ficha;
        if (_destaqueMostrado == Marca(f)) return;
        (_destaque, _destaqueMostrado) = (i, Marca(f));
        DestaqueNome.Text = f.Nome;
        DestaqueMeta.Text = Meta(f);
        DestaqueMeta.Visibility = DestaqueMeta.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        DestaqueSelos.ItemsSource = f.Rotulos;
        DestaqueSinopse.Text = f.Sinopse;
        DestaqueSinopse.Visibility = f.Sinopse == "" ? Visibility.Collapsed : Visibility.Visible;
        DestaqueAssistir.Content = f.Posicao > 0 ? f.Duracao > 0 ? "Continuar, " + char.ToLower(i.Falta[0]) + i.Falta[1..] : "Continuar" : "Assistir";
        DestaqueProgresso.Value = i.Progresso;
        DestaqueProgresso.Visibility = i.ComProgresso;
        _ = Logo(f, DestaqueLogo, DestaqueNome, () => _destaque == i);
        _ = Imagem();
        async Task Imagem()
        {
            var foto = await Imagens.Abrir(f.Fundo ?? f.Quadro, (int)Math.Clamp(ActualWidth, 1280, 2560));
            if (_destaque != i || foto is null) return;
            // A sala pega a cor do filme, como a parede atrás de uma tela acesa.
            var luz = await Task.Run(() => Imagens.Luz(foto));
            if (_destaque != i) return;
            _ = LuzDaSala.Mostrar(null, luz);
            _ = DestaqueFundo.Mostrar(foto, luz);
        }
    }

    /// <summary>O título desenhado do filme, quando existe e aparece bem no escuro. Senão, o nome escrito.</summary>
    static async Task Logo(Ficha f, Image onde, TextBlock texto, Func<bool> ainda)
    {
        void Mostrar(bool logo) => (onde.Visibility, texto.Visibility) = logo ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        if (f.Logo is not null && f.Logo == onde.Tag as string) { Mostrar(true); return; }
        Mostrar(false);
        onde.Tag = null;
        if (f.Logo is null || await Imagens.Abrir(f.Logo, 440) is not { } b || !await Task.Run(() => Imagens.Claro(b)) || !ainda()) return;
        (onde.Source, onde.Tag) = (b, f.Logo);
        System.Windows.Automation.AutomationProperties.SetName(onde, f.Nome);
        Mostrar(true);
    }

    void DestaqueAssistirClique(object s, RoutedEventArgs e) { if (_destaque is { } i) Abrir(i.Ficha.Caminho); }
    void DestaqueFichaClique(object s, RoutedEventArgs e) { if (_destaque is { } i) MostrarFicha(i); }

    internal void Avisar(string texto)
    {
        AvisoTexto.Text = texto;
        Aparencia.Mostrar(Aviso);
        _sumirAviso.Stop();
        _sumirAviso.Interval = TimeSpan.FromSeconds(Math.Clamp(texto.Length * 0.09, 5, 12));
        _sumirAviso.Start();
    }

    // ---------- Pastas ----------

    void PastasClique(object s, RoutedEventArgs e)
    {
        MenuPastas.Children.Clear();
        void Novo(string t, Action a)
        {
            var b = new Button { Content = new TextBlock { Text = t, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 }, Style = Aparencia.Estilo("Opcao"), Focusable = true, Cursor = Cursors.Hand };
            b.Click += (_, _) => { PopupPastas.IsOpen = false; a(); };
            MenuPastas.Children.Add(b);
        }
        Novo("Abrir só um arquivo", () => AbrirClique(s, e));
        Novo("Procurar filmes novos", () => _ = Estante_.Atualizar());
        Novo("Juntar uma pasta", () => EscolherPasta());
        Novo("Ver e tirar pastas", () => AbrirAjustes(JanelaAjustes.Estante));
        PopupPastas.IsOpen = true;
    }

    void JuntarPastaClique(object s, RoutedEventArgs e) => EscolherPasta();

    internal bool EscolherPasta(Window? dona = null)
    {
        var d = new OpenFolderDialog { Title = "Escolha a pasta dos filmes", Multiselect = true };
        if (d.ShowDialog(dona ?? this) != true) return false;
        foreach (var p in d.FolderNames) Estante_.Juntar(p);
        _ = Estante_.Atualizar();
        return true;
    }

    /// <summary>A roda do mouse sobre a fileira continua rolando a página. Com Shift, anda na fileira.</summary>
    void RodaNaFileira(object s, MouseWheelEventArgs e) => Roda(s, e, Rolagem);
    void RodaNaFicha(object s, MouseWheelEventArgs e) => Roda(s, e, FichaRolagem);
    static void Roda(object s, MouseWheelEventArgs e, ScrollViewer pagina)
    {
        e.Handled = true;
        if (Keyboard.Modifiers == ModifierKeys.Shift && VisualTreeHelper.GetChildrenCount((DependencyObject)s) > 0 && VisualTreeHelper.GetChild((DependencyObject)s, 0) is ScrollViewer f) f.ScrollToHorizontalOffset(f.HorizontalOffset - e.Delta);
        else pagina.ScrollToVerticalOffset(pagina.VerticalOffset - e.Delta);
    }

    // ---------- Ficha do filme ----------

    void AbrirFicha(object s, RoutedEventArgs e) { if (((FrameworkElement)s).DataContext is Item i) MostrarFicha(i); }
    void ContinuarClique(object s, RoutedEventArgs e) { if (((FrameworkElement)s).DataContext is Item i) Abrir(i.Ficha.Caminho); }

    static void Linha(Grid g, string nome, string valor, bool moldura = false)
    {
        if (valor == "") return;
        var n = g.RowDefinitions.Count;
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var dentro = moldura ? new Thickness(16, 9, 16, 10) : new Thickness(0, 3, 16, 3);
        void Por(string t, int coluna, string cor)
        {
            var b = new Border { Child = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Foreground = Aparencia.Cor(cor) }, Padding = dentro, BorderBrush = Aparencia.Cor("Linha"), BorderThickness = new Thickness(0, moldura && n > 0 ? 1 : 0, 0, 0) };
            Grid.SetRow(b, n); Grid.SetColumn(b, coluna);
            g.Children.Add(b);
        }
        Por(nome, 0, "Apagado");
        Por(valor, 1, "Texto");
    }

    sealed record Rosto(string Nome, string Papel, BitmapSource? Foto);

    internal void MostrarFicha(Item i)
    {
        var f = i.Ficha;
        var nova = _ficha != i || !PaginaFicha.IsVisivel();
        (_ficha, _fichaMostrada) = (i, Marca(f));
        FichaNome.Text = f.Nome;
        FichaOriginal.Text = f.TituloOriginal;
        FichaOriginal.Visibility = f.TituloOriginal == "" || f.TituloOriginal == f.Nome ? Visibility.Collapsed : Visibility.Visible;
        FichaMeta.Text = Meta(f);
        FichaMeta.Visibility = FichaMeta.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        FichaSelos.ItemsSource = f.Rotulos;
        FichaSinopse.Text = f.Sinopse;
        FichaSinopse.Visibility = f.Sinopse == "" ? Visibility.Collapsed : Visibility.Visible;
        FichaAssistir.Content = f.Posicao > 0 ? "Continuar de " + TimeSpan.FromSeconds(f.Posicao).ToString(@"h\:mm\:ss") : "Assistir";
        FichaComeco.Visibility = f.Posicao > 0 ? Visibility.Visible : Visibility.Collapsed;
        FichaTrailer.Visibility = f.Trailer is null ? Visibility.Collapsed : Visibility.Visible;
        FichaVisto.Content = f.Terminado ? "Marcar como não visto" : "Marcar como visto";
        FichaErrado.Visibility = f.Serie ? Visibility.Collapsed : Visibility.Visible;

        FichaDados.Children.Clear();
        FichaDados.RowDefinitions.Clear();
        Linha(FichaDados, "Direção", f.Direcao);
        Linha(FichaDados, "Gênero", string.Join(", ", f.Generos));

        FichaArquivo.Children.Clear();
        FichaArquivo.RowDefinitions.Clear();
        Linha(FichaArquivo, "Imagem", f.Imagem, true);
        Linha(FichaArquivo, "Som", string.Join("\n", f.Audios), true);
        Linha(FichaArquivo, "Legendas", string.Join(", ", f.Legendas), true);
        if (!i.Ligado) Linha(FichaArquivo, "Atenção", "O disco deste arquivo está desligado.", true);
        else if (Integridade.Incompleto(f.Vazio)) Linha(FichaArquivo, "Atenção", $"Arquivo incompleto: falta {Integridade.Falta(f.Vazio)}. O download não terminou ou a cópia parou no meio.", true);
        Linha(FichaArquivo, "Arquivo", $"{Path.GetFileName(f.Caminho)}\n{f.Tamanho / 1e9:0.0} GB, em {Path.GetDirectoryName(f.Caminho)}", true);

        FichaCopias.ItemsSource = Estante_.OutrasCopias(i);
        FichaCopias.Visibility = FichaCopias.HasItems ? Visibility.Visible : Visibility.Collapsed;

        var irmaos = Estante_.DaColecao(f).ToList();
        ListaDaColecao.ItemsSource = irmaos;
        FichaColecao.Text = "Também em " + f.ColecaoNome;
        SecaoDaColecao.Visibility = irmaos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SecaoElenco.Visibility = f.Elenco.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool Ainda() => _ficha == i;
        _ = Logo(f, FichaLogo, FichaNome, Ainda);
        _ = Imagens_();
        async Task Imagens_()
        {
            if (nova) { FichaFundo.Limpar(); (FichaCapa.ImageSource, FichaElenco.ItemsSource) = (null, null); }
            var (capa, fundo) = (Imagens.Abrir(f.Capa ?? f.Quadro, 264), Imagens.Abrir(f.Fundo ?? f.Quadro, (int)Math.Clamp(ActualWidth, 1280, 2560)));
            if (await capa is var c && Ainda()) FichaCapa.ImageSource = c;
            if (await fundo is { } b && await Task.Run(() => Imagens.Luz(b)) is var luz && Ainda()) _ = FichaFundo.Mostrar(b, luz);
            var rostos = await Task.WhenAll(f.Elenco.Select(async a => new Rosto(a.Nome, a.Papel, await Imagens.Abrir(a.Foto, 84))));
            if (Ainda()) FichaElenco.ItemsSource = rostos;
        }
        if (!nova) return;
        FichaRolagem.ScrollToTop();
        Aparencia.Mostrar(PaginaFicha);
        BotaoVoltar.Visibility = Visibility.Visible;
        ClarearAlto();
        FichaAssistir.Focus();
    }

    void FecharFicha()
    {
        if (_ficha is null) return;
        _ficha = null;
        Aparencia.Esconder(PaginaFicha, () => { if (_ficha is not null) return; FichaFundo.Limpar(); FichaElenco.ItemsSource = null; });
        BotaoVoltar.Visibility = _colecao is null ? Visibility.Collapsed : Visibility.Visible;
        Dispatcher.BeginInvoke(ClarearAlto, DispatcherPriority.Background);
    }

    void AssistirClique(object s, RoutedEventArgs e) { if (_ficha is { } i) Abrir(i.Ficha.Caminho); }
    void CopiaClique(object s, RoutedEventArgs e) { if (((FrameworkElement)s).DataContext is Item i) MostrarFicha(i); }
    void DoComecoClique(object s, RoutedEventArgs e) { if (_ficha is { } i) Abrir(i.Ficha.Caminho, doComeco: true); }
    void VistoClique(object s, RoutedEventArgs e) { if (_ficha is { } i) { Estante_.MarcarVisto(i, !i.Ficha.Terminado); MostrarFicha(i); } }
    void TrailerClique(object s, RoutedEventArgs e) { if (_ficha?.Ficha.Trailer is { } t) Process.Start(new ProcessStartInfo("https://www.youtube.com/watch?v=" + t) { UseShellExecute = true }); }

    void FilmeErradoClique(object s, RoutedEventArgs e)
    {
        if (_ficha is not { } i) return;
        if (Biblioteca.Site() is null)
        {
            Avisar("Para buscar capas e sinopses, falta a chave grátis do TMDB.");
            AbrirAjustes(JanelaAjustes.Estante);
            return;
        }
        if (new JanelaFilmeErrado(this, i).ShowDialog() == true && _ficha == i) MostrarFicha(i);
    }

    // ---------- Coleção ----------

    void ColecaoClique(object s, RoutedEventArgs e) { if (((FrameworkElement)s).DataContext is ItemColecao c) MostrarColecao(c); }

    internal void MostrarColecao(ItemColecao c)
    {
        _colecao = c;
        ColecaoNome.Text = c.Nome;
        var vistos = c.Filmes.Count(i => i.Ficha.Terminado);
        ColecaoMeta.Text = $"{c.Detalhe}\u2003{Catalogo.Duracao(c.Filmes.Sum(i => i.Ficha.Duracao))}" + (vistos > 0 ? $"\u2003{(vistos == c.Filmes.Count ? vistos == 1 ? "visto" : "todos vistos" : vistos == 1 ? "1 visto" : vistos + " vistos")}" : "");
        ColecaoFilmes.ItemsSource = c.Filmes;
        ColecaoFundo.Limpar();
        ColecaoRolagem.ScrollToTop();
        Aparencia.Mostrar(PaginaColecao);
        BotaoVoltar.Visibility = Visibility.Visible;
        ClarearAlto();
        _ = Fundo();
        async Task Fundo()
        {
            var f = c.Filmes.Select(i => i.Ficha).OrderByDescending(x => x.Fundo is not null).ThenByDescending(x => x.Nota).First();
            var b = await Imagens.Abrir(f.Fundo ?? f.Quadro, (int)Math.Clamp(ActualWidth, 1280, 2560));
            if (b is not null && await Task.Run(() => Imagens.Luz(b)) is var luz && _colecao == c) _ = ColecaoFundo.Mostrar(b, luz);
        }
    }

    void FecharColecao()
    {
        if (_colecao is null) return;
        _colecao = null;
        Aparencia.Esconder(PaginaColecao, () => { if (_colecao is null) ColecaoFundo.Limpar(); });
        BotaoVoltar.Visibility = Visibility.Collapsed;
        Dispatcher.BeginInvoke(ClarearAlto, DispatcherPriority.Background);
    }

    void FecharPaginas() { FecharFicha(); FecharColecao(); }

    /// <summary>Volta uma tela. Devolve false quando já está na estante.</summary>
    bool VoltarPagina()
    {
        if (_ficha is not null) FecharFicha();
        else if (_colecao is not null) FecharColecao();
        else if (Busca.Text != "") Busca.Text = "";
        else return false;
        return true;
    }
    void VoltarClique(object s, RoutedEventArgs e) => VoltarPagina();

    // ---------- Atualização ----------

    static readonly HttpClient HttpAtualizacao = new() { Timeout = TimeSpan.FromMinutes(20), MaxResponseContentBufferSize = 4 << 20 };
    static string PastaDeInstaladores => Path.Combine(Path.GetTempPath(), "Playnator-atualizacao");
    NovaVersao? _nova;
    bool _atualizando;

    void AjustesClique(object s, RoutedEventArgs e) => AbrirAjustes();

    async void AtualizarClique(object s, RoutedEventArgs e)
    {
        if (_atualizando) return;
        if (_nova is null) await VerificarVersao(true);
        else await Instalar(_nova);
    }

    internal async Task VerificarVersao(bool pedido)
    {
        if (_atualizando) return;
        var chave = Cofre.LerTexto("atualizacao");
        try
        {
            if (pedido) BotaoAtualizar.Content = "Procurando...";
            _nova = await new Atualizador(HttpAtualizacao, chave).Verificar(typeof(App).Assembly.GetName().Version!, default);
            if (_nova is null && pedido) Avisar("Você já está na versão mais recente.");
        }
        catch (AvisoException x) { if (pedido) Avisar(x.Message); else Log.Escrever("atualização: " + x.Message); }
        catch (Exception x) when (x is HttpRequestException or OperationCanceledException) { if (pedido) Avisar("Sem conexão para procurar atualização."); }
        BotaoAtualizar.Content = _nova is null ? "Atualizar" : "Atualizar para " + _nova.Manifesto.Versao;
        BotaoAtualizar.Style = Aparencia.Estilo(_nova is null ? "Leve" : "Cheio");
    }

    /// <summary>Nada disso pode ser interrompido por uma atualização.</summary>
    bool EmUso => Tocando || _anfitriao is not null || _convidado is not null || _transmitindo is not null;

    async Task Instalar(NovaVersao n)
    {
        _atualizando = true;
        try
        {
            var destino = Path.Combine(Directory.CreateDirectory(PastaDeInstaladores).FullName, $"Playnator-{Guid.NewGuid():N}.exe");
            var ultimo = -1;
            await Task.Run(() => new Atualizador(HttpAtualizacao, Cofre.LerTexto("atualizacao")).Baixar(n, destino, p =>
            {
                var i = (int)(p * 100);
                if (i != ultimo) { ultimo = i; Dispatcher.BeginInvoke(() => { BotaoAtualizar.Content = $"Baixando {i}%"; Processo.Mostrar($"Baixando o Playnator {n.Manifesto.Versao}: {i}%", "Quando terminar, ele instala e abre de novo sozinho."); }); }
            }, default));
            Processo.Fechar();
            if (EmUso) { BotaoAtualizar.Content = "Instala ao terminar"; if (!Tocando) Avisar("A atualização já baixou. Ela instala sozinha quando a sessão terminar."); }
            while (EmUso) await Task.Delay(1000);
            BotaoAtualizar.Content = "Instalando...";
            Processo.Mostrar("Instalando a versão nova", "O Playnator fecha e abre de novo sozinho.");
            using var preso = await Task.Run(() => Atualizador.Travar(destino, n.Manifesto)) ?? throw new AvisoException("O instalador mudou depois de baixado, então não vou abrir. Tente atualizar de novo.");
            Process.Start(new ProcessStartInfo(destino, "/SILENT /SUPPRESSMSGBOXES /NORESTART /REABRIR=1") { UseShellExecute = true });
            Close();
        }
        catch (Exception x) when (x is AvisoException or HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            Log.Escrever("atualização: " + x);
            Processo.Fechar();
            Avisar(x is AvisoException ? x.Message : "A atualização não terminou. Tente de novo.");
            BotaoAtualizar.Content = "Atualizar para " + n.Manifesto.Versao;
        }
        finally { _atualizando = false; }
    }

    /// <summary>
    /// O instalador já usado não serve para mais nada e ocupa quase 200 MB. Espera um pouco, porque ele mesmo abre o app
    /// antes de fechar. As versões até a 0.9.1 deixavam os seus soltos na pasta temporária, com um nome que só o app usa.
    /// </summary>
    async void ApagarInstaladores()
    {
        await Task.Delay(20_000);
        if (_atualizando) return;
        await Task.Run(() =>
        {
            try
            {
                var velhos = new DirectoryInfo(Path.GetTempPath()).EnumerateFiles("Playnator-*.exe").Where(f => System.Text.RegularExpressions.Regex.IsMatch(f.Name, "^Playnator-[0-9a-f]{32}\\.exe$"));
                var pasta = new DirectoryInfo(PastaDeInstaladores);
                foreach (var f in velhos.Concat(pasta.Exists ? pasta.EnumerateFiles("Playnator-*.exe") : []).ToList())
                    try { var n = f.Length; f.Delete(); Log.Escrever($"instalador antigo apagado, {n / 1e6:0} MB"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        });
    }
}
