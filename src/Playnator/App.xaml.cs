using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Windows;
using Playnator.Core;

namespace Playnator;

public partial class App : Application
{
    // Uma pasta de dados própria é outra instância: é assim que o teste abre dois Playnators.
    static readonly string Sufixo = Environment.GetEnvironmentVariable("PLAYNATOR_DADOS") is { } d ? "." + Path.GetFileName(d) : "";
    static readonly string Canal = "Playnator.Abrir" + Sufixo;
    Mutex? _unico;

    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool SetDllDirectoryW(string pasta);

    protected override void OnStartup(StartupEventArgs e)
    {
        // Ao abrir um filme com dois cliques, a pasta atual é a dele. Uma DLL deixada lá com o nome certo, como a de uma
        // placa que este computador não tem, poderia ser carregada no lugar da verdadeira.
        var origem = Environment.CurrentDirectory;
        SetDllDirectoryW("");
        Environment.CurrentDirectory = AppContext.BaseDirectory;
        base.OnStartup(e);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
        var args = e.Args.ToList();
        string? teste = null;
        var legendas = false;
        if (args.Count > 1 && args[0] == "--autoteste-legendas") { legendas = true; args[0] = "--autoteste"; }
        if (args.Count > 1 && args[0] == "--autoteste") { teste = args[1]; args.RemoveRange(0, 2); }
        var junto = args.Count > 1 && args[0] is "--autoteste-junto" or "--autoteste-entrar" or "--autoteste-transmitir" or "--autoteste-ao-vivo" ? args[0] : null;
        if (junto is not null) { teste = args[1]; args.RemoveRange(0, 2); }
        var filme = args.FirstOrDefault();

        _unico = new Mutex(true, "Playnator.Unico" + Sufixo, out var primeiro);
        if (!primeiro)
        {
            // Já está aberto: entrega o filme para a janela existente.
            Enviar(filme is null ? "" : Convite.Ler(filme) is not null ? filme : Path.GetFullPath(filme, origem));
            Shutdown();
            return;
        }

        Log.Iniciar();
        var avisado = DateTime.MinValue;
        DispatcherUnhandledException += (_, x) =>
        {
            Log.Escrever("erro: " + x.Exception);
            x.Handled = teste is null;
            if (teste is not null || (DateTime.UtcNow - avisado).TotalSeconds < 60) return;
            avisado = DateTime.UtcNow;
            (MainWindow as MainWindow)?.Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.Avisar("Algo deu errado agora. Se o app ficar estranho, feche e abra de novo. Dá para relatar em Ajustes, Sobre."));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { Log.Escrever("erro fatal: " + x.ExceptionObject); Tela.Restaurar(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Tela.Restaurar();
        SessionEnding += (_, _) => Tela.Restaurar();
        Tela.RecuperarDeFalha();

        var janela = new MainWindow { SemSom = teste is not null };
        MainWindow = janela;
        janela.Show();
        _ = Escutar(janela);
        if (junto is not null) { _ = new AutotesteJunto(janela, teste!).Rodar(junto![12..], filme!); return; }
        if (teste is null) janela.Receber(filme is not null);
        if (filme is not null && Convite.Ler(filme) is not null) janela.EntrarPeloLink(filme);
        else if (filme is not null) janela.Abrir(Path.GetFullPath(filme, origem));
        if (teste is not null) _ = legendas ? new Autoteste(janela, teste).RodarLegendas(filme!) : new Autoteste(janela, teste).Rodar(filme!);
    }

    static void Enviar(string caminho)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", Canal, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            c.Connect(3000);
            using var w = new StreamWriter(c);
            w.Write(caminho);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { }
    }

    static async Task Escutar(MainWindow janela)
    {
        while (true)
        {
            try
            {
                await using var s = new NamedPipeServerStream(Canal, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await s.WaitForConnectionAsync();
                using var r = new StreamReader(s);
                var caminho = await r.ReadToEndAsync();
                if (janela.WindowState == WindowState.Minimized) janela.WindowState = WindowState.Normal;
                janela.Activate();
                if (Convite.Ler(caminho) is not null) janela.EntrarPeloLink(caminho);
                else if (caminho != "") janela.Abrir(caminho);
            }
            catch (IOException e) { Log.Escrever("canal: " + e.Message); await Task.Delay(1000); }
        }
    }
}
