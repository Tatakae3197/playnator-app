using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Playnator.Core;

namespace Playnator;

/// <summary>Relatar um problema. A pessoa vê e corrige tudo antes, e nada sai do computador sem ela.</summary>
sealed class JanelaRelato : Window
{
    const string Pagina = "https://github.com/" + Atualizador.Repositorio + "/issues/new?title=&body=Cole%20aqui%20o%20relato%3A%20Ctrl%2BV";
    readonly TextBox _oque = Caixa(96), _vai = Caixa(190);
    readonly TextBlock _aviso = new() { Style = Aparencia.Estilo("Explica"), Foreground = Aparencia.Cor("Luz"), Margin = new Thickness(0, 10, 0, 0) };
    internal bool Pronto { get; private set; }
    internal string Texto => _vai.Text;

    static TextBox Caixa(double altura) => new()
    {
        Height = altura, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0),
    };

    public JanelaRelato(MainWindow j)
    {
        Aparencia.Vestir(this);
        Title = "Relatar problema";
        (Width, SizeToContent, ResizeMode, WindowStartupLocation) = (640, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner);
        var p = new StackPanel { Margin = new Thickness(34, 24, 34, 28) };
        void Paragrafo(string t, string estilo, double acima = 0) => p.Children.Add(new TextBlock { Text = t, Style = Aparencia.Estilo(estilo), Margin = new Thickness(0, acima, 0, 0), TextWrapping = TextWrapping.Wrap });
        Paragrafo("Relatar problema", "TituloGrande");
        Paragrafo("O relato fica em uma página pública do GitHub, onde é preciso ter conta, que é grátis. Sem conta, copie e mande para quem te passou o app.", "Explica", 6);
        p.Children.Add(new TextBlock { Text = "O que aconteceu", Margin = new Thickness(0, 18, 0, 0) });
        p.Children.Add(_oque);
        p.Children.Add(new TextBlock { Text = "O que vai junto", Margin = new Thickness(0, 16, 0, 0) });
        p.Children.Add(_vai);
        Paragrafo("Nomes de filmes, pastas, pessoas, links e endereços já foram tirados. Leia e apague o que não quiser contar.", "Explica", 8);
        System.Windows.Automation.AutomationProperties.SetName(_oque, "O que aconteceu");
        System.Windows.Automation.AutomationProperties.SetName(_vai, "O que vai junto");
        (_vai.FontSize, _vai.Text) = (12.5, "Juntando as informações.");
        var botoes = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        void Botao(string t, string estilo, Action a) { var b = new Button { Content = t, Style = Aparencia.Estilo(estilo), Margin = new Thickness(0, 0, 10, 0) }; b.Click += (_, _) => a(); botoes.Children.Add(b); }
        Botao("Copiar e abrir o GitHub", "Cheio", () => { if (Copiar()) { Process.Start(new ProcessStartInfo(Pagina) { UseShellExecute = true }); _aviso.Text = "Copiado. Na página que abriu, aperte Ctrl+V no lugar do texto."; } });
        Botao("Só copiar", "Leve", () => { if (Copiar()) _aviso.Text = "Copiado."; });
        Botao("Fechar", "Leve", Close);
        p.Children.Add(botoes);
        p.Children.Add(_aviso);
        Content = p;
        Loaded += async (_, _) => { _oque.Focus(); await Juntar(j); };
    }

    async Task Juntar(MainWindow j)
    {
        var nomes = new List<string> { Environment.UserName, Environment.MachineName, j.Preferencias.Nome };
        foreach (var f in j.Estante_.TodasAsFichas()) nomes.AddRange([f.Nome, Path.GetFileNameWithoutExtension(f.Caminho), Path.GetFileName(Path.GetDirectoryName(f.Caminho)) ?? ""]);
        var (som, leve) = (j.Preferencias.Onde, j.Preferencias.PerfilLeve);
        var telas = await Telas.Monitores();
        var (computador, registro) = await Task.Run(() => (Descrever(telas.Select(t => t.Alvo), som, leve), Relato.Registro(Ultimas(), nomes)));
        _vai.Text = Relato.Tecnico(computador, registro);
        Pronto = true;
    }

    bool Copiar()
    {
        try { Clipboard.SetDataObject("### O que aconteceu\n\n" + (_oque.Text.Trim() is { Length: > 0 } t ? t : "Não contou.") + "\n\n### Computador\n\n" + _vai.Text.Trim() + "\n", true); return true; }
        catch (ExternalException) { _aviso.Text = "Não consegui copiar. Tente de novo."; return false; }
    }

    static IEnumerable<string> Ultimas()
    {
        try
        {
            using var f = new FileStream(Pastas.Arquivo("playnator.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            f.Position = Math.Max(0, f.Length - 60_000);
            using var r = new StreamReader(f, Encoding.UTF8);
            return r.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(f.Length > 60_000 ? 1 : 0).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    static string Descrever(IEnumerable<Alvo> telas, Onde? som, bool leve)
    {
        string Ler(string chave, string nome) => Registry.LocalMachine.OpenSubKey(chave)?.GetValue(nome)?.ToString()?.Trim() ?? "";
        var l = new List<string>
        {
            $"Playnator {ServicoLegendas.Versao}, {RuntimeInformation.OSDescription.Replace("Microsoft ", "")}",
            "Processador: " + Ler(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"),
            $"Memória: {Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0)} GB",
        };
        const string Placas = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
        for (var i = 0; i < 8; i++)
            if (Ler($@"{Placas}\{i:0000}", "DriverDesc") is { Length: > 0 } placa) l.Add($"Placa de vídeo: {placa}, driver {Ler($@"{Placas}\{i:0000}", "DriverVersion")}");
        foreach (var t in telas) l.Add($"Tela: {t.Largura} x {t.Altura}, {t.Hz} Hz{(t.Hdr ? ", HDR" : "")}");
        l.Add($"Som: {som?.ToString() ?? "não escolheu"}. Imagem: {(leve ? "leve" : "cinema")}");
        return string.Join("\n", l);
    }
}
