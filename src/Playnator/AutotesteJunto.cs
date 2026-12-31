using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Input;

namespace Playnator;

/// <summary>Dois Playnators e um navegador na mesma máquina, ligados pelo link de verdade.</summary>
sealed class AutotesteJunto(MainWindow j, string saida)
{
    readonly Dictionary<string, object?> _r = [];
    string Em(string nome) => Path.Combine(saida, nome);

    public async Task Rodar(string qual, string alvo)
    {
        var codigo = 1;
        try { await (qual switch { "junto" => Convidar(alvo), "transmitir" => Transmitir(), "ao-vivo" => AoVivo(alvo), _ => Entrar(alvo) }); _r["ok"] = true; codigo = 0; }
        catch (Exception e) { _r["erro"] = e.ToString(); await Foto("erro"); }
        File.WriteAllText(Em("resultado.json"), JsonSerializer.Serialize(_r, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        System.Windows.Application.Current.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
        j.Close();
        System.Windows.Application.Current.Shutdown(codigo);
    }

    int _entraram;
    /// <summary>Faz o papel de quem convidou: vê quem bateu e deixa entrar.</summary>
    async Task AtenderPorta()
    {
        if (j.Porteiro is not { IsVisible: true } w) return;
        if (_entraram++ == 0) { await Task.Delay(500); await Foto("7-porteiro"); }
        w.Responder(true);
        await Task.Delay(200);
    }

    async Task Transmitir()
    {
        (j.Width, j.Height) = (820, 520);
        j.Preferencias.Nome = "Anfitrião";
        await Foto("1-inicio");
        var w = new JanelaTransmitir(j) { Owner = j };
        w.Show();
        await Esperar(() => w.Pronta, "a lista de telas");
        await Task.Delay(500);
        await Foto("2-escolher");
        w.Comecar();
        var telas = await Telas.Monitores();
        _r["telas"] = telas.Select(t => t.Alvo.ToString()).ToArray();
        await j.Transmitir(new Transmissor(telas[0].Alvo, 24, 0, true, SomTransmitido.TudoMenosLigacao));
        await Task.Delay(500);
        await Foto("3-link");
        File.WriteAllText(Em("local.txt"), $"http://127.0.0.1:{j.Anfitriao!.Servidor.Porta}/{j.Anfitriao.Servidor.Senha}/");
        File.WriteAllText(Em("app.tmp"), j.Anfitriao.LinkDoApp ?? "");
        File.Move(Em("app.tmp"), Em("app.txt"));
        var enviando = new HashSet<string>();
        for (var i = 0; i < 3000 && !File.Exists(Em("fim.txt")); i++)
        {
            await AtenderPorta();
            if (i % 20 == 0 && j.Transmitindo is { } t) foreach (var x in t.Enviando) enviando.Add(x);
            if (File.Exists(Em("trocar.txt"))) { File.Delete(Em("trocar.txt")); await j.Transmitir(new Transmissor(telas[0].Alvo, 24, 480, false, SomTransmitido.Nenhum)); _r["resumo"] = j.Transmitindo!.Resumo(); await Foto("4-trocou"); }
            await Task.Delay(100);
        }
        _r["enviando"] = enviando.ToArray();
        _r["entraram"] = _entraram;
        _r["pessoas"] = j.Anfitriao.Pessoas.ToArray();
        j.PararJunto();
        await Task.Delay(1500);
        if (System.Diagnostics.Process.GetProcessesByName("transmissor").Length > 0) throw new InvalidOperationException("Sobrou uma captura ligada.");
    }

    async Task AoVivo(string arquivoDoLink)
    {
        (j.Width, j.Height) = (820, 520);
        j.Preferencias.Nome = "Convidado";
        j.Preferencias.PerfilLeve = true;
        var c = await j.Entrar(File.ReadAllText(arquivoDoLink));
        await c.Medir(null);
        _r["velocidade"] = Math.Round(c.Medida!.Velocidade);
        _r["sessao"] = c.Sessao!.ToString();
        j.MostrarJunto();
        await Task.Delay(600);
        await Foto("5-entrou");
        foreach (System.Windows.Window w in j.OwnedWindows) if (w is JanelaJunto) w.Close();
        j.AssistirConvidado();
        await Esperar(() => j.Tocando && j.Motor!.LerNumero("time-pos") > 2, "a transmissão abrir aqui", 60);
        var (t0, r0) = (j.Motor!.LerNumero("time-pos"), DateTime.UtcNow);
        var guardado = new List<double>();
        for (var i = 0; i < 60; i++) { guardado.Add(j.Motor.LerNumero("demuxer-cache-time") - j.Motor.LerNumero("time-pos")); await Task.Delay(200); }
        _r["ritmo"] = Math.Round((j.Motor.LerNumero("time-pos") - t0) / (DateTime.UtcNow - r0).TotalSeconds, 3);
        _r["guardado"] = $"média {guardado.Average():0.00}, máximo {guardado.Max():0.00}";
        _r["imagem"] = j.Motor.Ler("video-format") + " " + j.Motor.Ler("video-params/pixelformat") + " " + j.Motor.Ler("video-params/w") + "x" + j.Motor.Ler("video-params/h") + " " + j.Motor.Ler("video-params/gamma") + ", som " + j.Motor.Ler("audio-codec-name") + " " + j.Motor.Ler("audio-params/format");
        _r["perdidos"] = j.Motor.Ler("frame-drop-count");
        await Foto("6-ao-vivo");
        Tecla(Key.Space);
        await Task.Delay(500);
        if (j.Pausado) throw new InvalidOperationException("Ao vivo não pode pausar.");
        if ((double)_r["ritmo"]! is < 0.9 or > 1.1 || guardado.Average() > 1.5) throw new InvalidOperationException("Não acompanhou o ao vivo.");
        // Quem transmite muda o que mostra: tem de abrir sozinho.
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(arquivoDoLink)!, "trocar.txt"), "x");
        await Esperar(() => j.Tocando && j.Motor.LerNumero("video-params/h") == 480 && j.Motor.LerNumero("time-pos") > 1, "a troca do que aparece", 60);
        _r["depoisDaTroca"] = j.Motor.Ler("video-params/w") + "x" + j.Motor.Ler("video-params/h");
    }

    async Task Convidar(string filme)
    {
        // O servidor de compilação desenha tudo no processador; janela pequena para os dois caberem.
        (j.Width, j.Height) = (820, 520);
        j.Preferencias.PerfilLeve = true;
        j.Preferencias.Nome = "Anfitrião";
        j.Abrir(filme);
        await Esperar(() => j.Tocando && j.Agora > 1, "o filme começar");
        Tecla(Key.Space);
        await Esperar(() => j.Pausado, "a pausa");
        Tecla(Key.S);
        await Task.Delay(500);
        j.MostrarJunto();
        await Task.Delay(500);
        await Foto("1-escolher");
        await j.Convidar();
        await Task.Delay(500);
        await Foto("2-link");
        File.WriteAllText(Em("app.tmp"), j.Anfitriao!.LinkDoApp ?? "");
        File.WriteAllText(Em("local.txt"), $"http://127.0.0.1:{j.Anfitriao.Servidor.Porta}/{j.Anfitriao.Servidor.Senha}/");
        _r["linkApp"] = j.Anfitriao.LinkDoApp is not null;
        File.Move(Em("app.tmp"), Em("app.txt"));
        // Conta o próprio relógio para os outros conferirem.
        for (var i = 0; i < 9000 && !File.Exists(Em("fim.txt")); i++)
        {
            await AtenderPorta();
            try { File.WriteAllText(Em("relogio.txt"), string.Create(CultureInfo.InvariantCulture, $"{(DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds:0};{j.Agora:0.000};{(j.Pausado ? 1 : 0)}")); } catch (IOException) { }
            if (File.Exists(Em("abrir.txt"))) { var f = File.ReadAllText(Em("abrir.txt")).Trim(); File.Delete(Em("abrir.txt")); j.Abrir(f, true); await Esperar(() => j.Tocando && j.Agora > 1.5, "o outro filme"); Tecla(Key.Space); await Esperar(() => j.Pausado, "a pausa"); }
            if (j.Anfitriao.Link is { } web && !File.Exists(Em("web.txt"))) { File.WriteAllText(Em("web.tmp"), web); File.Move(Em("web.tmp"), Em("web.txt")); j.MostrarJunto(); j.MostrarQr(); await Task.Delay(400); await Foto("8-qr"); foreach (System.Windows.Window w in j.OwnedWindows) if (w is JanelaJunto) w.Close(); }
            await Task.Delay(100);
        }
        _r["linkWeb"] = j.Anfitriao.Link is not null;
        _r["pessoas"] = j.Anfitriao.Pessoas.ToArray();
        _r["enviados"] = j.Anfitriao.Servidor.Enviados;
        _r["entraram"] = _entraram;
        // O serviço de teste de velocidade é de fora: conta o resultado, mas não reprova por causa dele.
        using (var http = new System.Net.Http.HttpClient()) _r["internet"] = $"baixa {await Core.Internet.Baixar(http, default):0} Mbps, envia {await Core.Internet.Enviar(http, default):0} Mbps";
        if (_entraram == 0) throw new InvalidOperationException("Entraram sem pedir licença.");
        await Foto("3-fim");
        if (!(bool)_r["linkApp"]!) throw new InvalidOperationException("Faltou o link.");
    }

    string _anfitriao = "";
    (double Tempo, bool Pausado) Outro()
    {
        for (var i = 0; ; i++)
            try
            {
                using var f = new StreamReader(new FileStream(Path.Combine(_anfitriao, "relogio.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                var p = f.ReadToEnd().Split(';');
                var t = double.Parse(p[1], CultureInfo.InvariantCulture);
                var parado = p[2] == "1";
                return (parado ? t : t + ((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds - double.Parse(p[0], CultureInfo.InvariantCulture)) / 1000, parado);
            }
            catch (Exception e) when (i < 50 && e is IOException or IndexOutOfRangeException or FormatException) { Thread.Sleep(10); }
    }

    async Task Entrar(string arquivoDoLink)
    {
        _anfitriao = Path.GetDirectoryName(arquivoDoLink)!;
        (j.Width, j.Height) = (820, 520);
        j.Preferencias.PerfilLeve = true;
        j.Preferencias.Nome = "Convidado";
        var c = await j.Entrar(File.ReadAllText(arquivoDoLink));
        await c.Medir(null);
        _r["velocidade"] = Math.Round(c.Medida!.Velocidade);
        _r["ida"] = c.Medida.Ida;
        _r["direto"] = c.Direto;
        if (c.Direto != true) throw new InvalidOperationException("Não leu o caminho do túnel.");
        _r["sessao"] = c.Sessao!.ToString();
        _r["sugerida"] = c.Sugerida.Nome;
        j.MostrarJunto();
        await Task.Delay(600);
        await Foto("4-entrou");
        foreach (System.Windows.Window w in j.OwnedWindows) if (w is JanelaJunto) w.Close();
        j.TrocarQualidade(0);
        j.AssistirConvidado();
        await Esperar(() => j.Tocando && j.Motor!.LerNumero("time-pos") > 0.5, "o filme abrir aqui");
        await Task.Delay(1500);
        await Esperar(() => j.Motor!.LerFaixas().Any(f => f is { Tipo: "sub", Externa: true, Selecionada: true }), "a legenda");
        _r["faixasRecebidas"] = j.Motor!.LerFaixas().Select(f => (f.Selecionada ? "* " : "  ") + f.Tipo + ": " + Core.Faixas.Nome(f)).ToArray();
        Tecla(Key.Space);
        await Esperar(() => !Outro().Pausado, "quem convidou começar a tocar");
        var (t0, r0) = (j.Agora, DateTime.UtcNow);
        await Task.Delay(12000);
        _r["ritmo"] = Math.Round((j.Agora - t0) / (DateTime.UtcNow - r0).TotalSeconds, 2);
        await Convergir("diferencaTocando", 0.6);
        Tecla(Key.Space);
        await Esperar(() => Outro().Pausado && j.Pausado, "a pausa nos dois");
        await Task.Delay(2500);
        Comparar("diferencaPausado", 0.1);
        var antes = Outro().Tempo;
        Tecla(Key.Right);
        await Esperar(() => Outro().Tempo > antes + 8, "o pulo em quem convidou");
        await Task.Delay(3000);
        Comparar("diferencaDepoisDoPulo", 0.1);
        await Foto("5-original");

        // A internet cai no meio: tem de voltar sozinho para o mesmo ponto.
        Tecla(Key.Space);
        await Esperar(() => !Outro().Pausado, "voltar a tocar antes da queda");
        await Task.Delay(1500);
        var geracao = c.Geracao;
        c.Derrubar();
        await Esperar(() => c.Geracao > geracao && j.Tocando && j.Motor.LerNumero("time-pos") > 1 && !Outro().Pausado, "a volta depois da queda", 90);
        await Task.Delay(4000);
        await Convergir("diferencaDepoisDaQueda", 0.6);
        Tecla(Key.Space);
        await Esperar(() => Outro().Pausado && j.Pausado, "a pausa depois da queda");

        j.TrocarQualidade(3);
        await Esperar(() => j.Motor.Ler("path")?.Contains("/menor/") == true && j.Motor.LerNumero("time-pos") > 5, "a versão comprimida", 60);
        await Task.Delay(3000);
        _r["comprimido"] = j.Motor.Ler("video-format") + " " + j.Motor.Ler("video-params/pixelformat") + " " + j.Motor.Ler("video-params/w") + "x" + j.Motor.Ler("video-params/h") + " " + j.Motor.Ler("video-params/gamma");
        Comparar("diferencaComprimidoPausado", 0.15);
        Tecla(Key.Space);
        await Esperar(() => !Outro().Pausado, "voltar a tocar comprimido");
        await Task.Delay(8000);
        await Convergir("diferencaComprimidoTocando", 0.6);
        j.Sobreposicao.MostrarBarras();
        j.Sobreposicao.Junto.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Task.Delay(500);
        await Foto("6-comprimido");
        Tecla(Key.Space);
        await Esperar(() => Outro().Pausado, "a última pausa");
        j.PararJunto();
        await Task.Delay(1000);
    }

    /// <summary>A máquina de testes engasga; o que importa é os dois voltarem ao mesmo ponto e ficarem nele.</summary>
    async Task Convergir(string nome, double limite)
    {
        var seguidas = 0;
        for (var i = 0; i < 60 && seguidas < 4; i++) { seguidas = Math.Abs(j.Agora - Outro().Tempo) <= limite ? seguidas + 1 : 0; if (seguidas < 4) await Task.Delay(500); }
        Comparar(nome, limite);
    }

    void Comparar(string nome, double limite)
    {
        var d = Math.Round(j.Agora - Outro().Tempo, 3);
        _r[nome] = d;
        if (Math.Abs(d) > limite) throw new InvalidOperationException($"{nome}: {d} s");
    }

    void Tecla(Key k) => j.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, System.Windows.PresentationSource.FromVisual(j)!, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    async Task Foto(string nome)
    {
        File.WriteAllText(Em(nome + ".pedir"), "");
        for (var i = 0; i < 80 && File.Exists(Em(nome + ".pedir")); i++) await Task.Delay(100);
    }
    static async Task Esperar(Func<bool> ok, string oque, int segundos = 40)
    {
        for (var i = 0; i < segundos * 10; i++) { if (ok()) return; await Task.Delay(100); }
        throw new TimeoutException("Demorou demais: " + oque);
    }
}
