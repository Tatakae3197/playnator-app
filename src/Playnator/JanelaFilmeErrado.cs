using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Playnator.Core;

namespace Playnator;

/// <summary>Para quando o app achou o filme errado: busca de novo e a pessoa aponta o certo.</summary>
sealed class JanelaFilmeErrado : Window
{
    readonly MainWindow _j;
    readonly Item _item;
    readonly TextBox _nome;
    readonly StackPanel _lista = new();
    readonly TextBlock _estado = new() { Style = Aparencia.Estilo("Explica"), Margin = new Thickness(0, 4, 0, 8) };
    int _vez;

    public JanelaFilmeErrado(MainWindow j, Item item)
    {
        Aparencia.Vestir(this);
        (_j, _item, Owner, Title) = (j, item, j, "Filme errado?");
        (Width, Height, MinWidth, MinHeight, WindowStartupLocation) = (720, 700, 520, 400, WindowStartupLocation.CenterOwner);
        var d = new DockPanel { Margin = new Thickness(30, 18, 24, 22) };
        void Por(UIElement e, Dock onde) { DockPanel.SetDock(e, onde); d.Children.Add(e); }
        Por(new TextBlock { Text = "Qual é o filme certo?", Style = Aparencia.Estilo("TituloGrande"), FontSize = 36 }, Dock.Top);
        var busca = new DockPanel { Margin = new Thickness(0, 8, 6, 4) };
        var botao = new Button { Content = "Buscar", Style = Aparencia.Estilo("Cheio"), Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
        botao.Click += (_, _) => _ = Buscar();
        DockPanel.SetDock(botao, Dock.Right);
        _nome = new TextBox { Text = Catalogo.Nome(item.Ficha.Caminho).Nome, FontSize = 15 };
        AutomationProperties.SetName(_nome, "Nome do filme");
        busca.Children.Add(botao);
        busca.Children.Add(_nome);
        Por(busca, Dock.Top);
        Por(_estado, Dock.Top);
        var nenhum = new Button { Content = "Nenhum destes: usar só o nome do arquivo", Style = Aparencia.Estilo("Leve"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
        nenhum.Click += (_, _) => _ = Escolher(null);
        Por(nenhum, Dock.Bottom);
        d.Children.Add(new ScrollViewer { Content = _lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Content = d;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) => { _nome.Focus(); _nome.SelectAll(); _ = Buscar(); };
    }

    async Task Buscar()
    {
        var vez = ++_vez;
        _lista.Children.Clear();
        if (_nome.Text.Trim() == "" || Biblioteca.Site() is not { } tmdb) { _estado.Text = "Escreva o nome do filme."; return; }
        _estado.Text = "Procurando...";
        try
        {
            var l = await tmdb.Procurar(_nome.Text.Trim(), default);
            if (vez != _vez) return;
            Mostrar(l);
            await Task.WhenAll(l.Zip(_lista.Children.Cast<Button>()).Where(x => x.First.Capa is not null).Select(async x =>
            {
                try { var b = await tmdb.Imagem(x.First.Capa!, "w185", default); if (await Task.Run(() => Imagens.DosBytes(b, 0)) is { } i) ((Border)x.Second.Tag).Background = new ImageBrush(i) { Stretch = Stretch.UniformToFill }; }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
            }));
        }
        catch (AvisoException e) { _estado.Text = e.Message; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException) { if (vez == _vez) _estado.Text = "Sem conexão com o TMDB. Confira a internet."; }
    }

    internal void Mostrar(List<DadosDoFilme> l)
    {
        _lista.Children.Clear();
        _estado.Text = l.Count == 0 ? "Nada com esse nome. Tente o título original ou só uma parte dele." : "Clique no filme certo.";
        foreach (var f in l)
        {
            var capa = new Border { Width = 62, Height = 93, CornerRadius = new CornerRadius(4), Background = Aparencia.Cor("Campo"), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top };
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = f.Titulo + (f.Ano is { } a ? $", {a}" : ""), FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (f.TituloOriginal != "" && f.TituloOriginal != f.Titulo) t.Children.Add(new TextBlock { Text = f.TituloOriginal, Foreground = Aparencia.Cor("Apagado"), TextWrapping = TextWrapping.Wrap });
            if (f.Sinopse != "") t.Children.Add(new TextBlock { Text = f.Sinopse, Style = Aparencia.Estilo("Explica"), MaxHeight = 42, TextTrimming = TextTrimming.WordEllipsis, Margin = new Thickness(0, 4, 0, 0) });
            var linha = new DockPanel { Width = double.NaN };
            linha.Children.Add(capa);
            linha.Children.Add(t);
            var b = new Button { Content = linha, Tag = capa, Style = Aparencia.Estilo("Opcao"), Focusable = true, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(-11, 0, 4, 0) };
            AutomationProperties.SetName(b, $"{f.Titulo} {f.Ano}");
            b.Click += (_, _) => _ = Escolher(f);
            _lista.Children.Add(b);
        }
    }

    async Task Escolher(DadosDoFilme? f)
    {
        ++_vez;
        IsEnabled = false;
        _estado.Text = "Buscando a capa e os detalhes...";
        try { await _j.Estante_.Corrigir(_item, f); DialogResult = true; }
        catch (AvisoException e) { _estado.Text = e.Message; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or System.IO.IOException) { Log.Escrever("TMDB: " + e.Message); _estado.Text = "Não consegui buscar os detalhes. Tente de novo."; }
        finally { IsEnabled = true; }
    }
}
