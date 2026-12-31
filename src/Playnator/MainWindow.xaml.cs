using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Playnator.Core;

namespace Playnator;

public partial class MainWindow : Window
{
    static readonly string[] Extensoes = Catalogo.Extensoes;

    readonly Config _config = Config.Ler();
    readonly DispatcherTimer _relogioTecnico = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer _reavaliar = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly DispatcherTimer _clique = new() { Interval = TimeSpan.FromMilliseconds(230) };
    readonly ServicoLegendas _legendas = new();
    Controles _controles = null!;
    string? _caminho;
    bool _escolheuLegenda, _avisouLegenda;
    double _ajuste;
    DateTime _lembrado;
    Mpv? _mpv;
    List<Faixa> _faixas = [];
    double _tempo, _duracao;
    bool _pausado, _mudo, _telaCheia, _preparando, _lendoTecnico;
    string? _monitor;
    Win.Posicao _posicaoAntes;
    nint _estiloAntes;
    int _sessao;

    internal nint Handle => new WindowInteropHelper(this).Handle;
    public bool Tocando { get; private set; }
    internal Mpv? Motor => _mpv;
    internal Controles Sobreposicao => _controles;
    /// <summary>Usado pelo autoteste, porque o servidor de compilação não tem placa de som.</summary>
    internal bool SemSom { get; init; }
    internal bool EmTelaCheia => _telaCheia;

    public MainWindow()
    {
        InitializeComponent();
        LigarEstante();
        SourceInitialized += (_, _) =>
        {
            Win.BarraEscura(Handle);
            HwndSource.FromHwnd(Handle)!.AddHook(Mensagens);
            _controles = new Controles(this);
            LigarControles();
            Posicionar();
            SizeChanged += (_, _) => Dispatcher.BeginInvoke(() => _controles.Encaixar(), DispatcherPriority.Loaded);
            LocationChanged += (_, _) => { _controles.Encaixar(); ConferirMonitor(); };
            DpiChanged += (_, _) => Medir();
            StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) _controles.EsconderTudo(); };
        };
        Video.Moveu += () => _controles.MostrarBarras();
        // Espera um instante antes de pausar: se vier o segundo clique, era para a tela cheia e o filme nem para.
        _clique.Tick += (_, _) => { _clique.Stop(); Pausar(); };
        Video.Clicou += () => { if (_controles.MenuAberto) { _controles.FecharMenu(); return; } _clique.Stop(); _clique.Start(); };
        Video.DuploClique += () => { if (_clique.IsEnabled) _clique.Stop(); else Pausar(); if (EmJanelinha) AlternarJanelinha(); else AlternarTelaCheia(); };
        Video.Arrastou += ArrastarJanela;
        Video.Rolou += d => MudarVolume(d > 0 ? 5 : -5);
        PreviewKeyDown += Teclas;
        DragOver += (_, e) => { e.Effects = Solto(e) is null ? DragDropEffects.None : DragDropEffects.Copy; e.Handled = true; };
        Drop += (_, e) => { if (Solto(e) is { } f) { if (EhLegenda(f)) UsarLegendaDoArquivo(f); else Abrir(f); } };
        Closing += (_, _) => Encerrar();
        _legendas.Estado += t => Dispatcher.BeginInvoke(() => { EstadoLegenda = t; _controles.MostrarEstado(t); if (Tocando || t is null) _controles.MostrarProcesso(t); });
        _controles.Processo.Cancelou += () => { _legendas.Parar(); _controles.MostrarRecado("Legenda cancelada. Ela pode ser procurada de novo no botão de legenda", 4); };
        _legendas.Recado += t => Dispatcher.BeginInvoke(() => { if (Tocando) _controles.MostrarRecado(t, 5); });
        _legendas.Pronta += (c, o) => Dispatcher.BeginInvoke(() => UsarLegenda(c, o));
        _relogioTecnico.Tick += (_, _) => AtualizarTecnico();
        _reavaliar.Tick += (_, _) => { _reavaliar.Stop(); Reavaliar(); };
    }

    static bool EhLegenda(string f) => Path.GetExtension(f).ToLowerInvariant() is ".srt" or ".ass" or ".ssa" or ".sub" or ".vtt" or ".sup";

    /// <summary>Filme em qualquer hora; legenda, só com um filme aberto.</summary>
    string? Solto(DragEventArgs e) => (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(f => Extensoes.Contains(Path.GetExtension(f).ToLowerInvariant()) || Tocando && _convidado is null && EhLegenda(f));

    void LigarControles()
    {
        var c = _controles;
        c.Tocar.Click += (_, _) => Pausar();
        c.Voltar.Click += (_, _) => Pular(-10);
        c.Avancar.Click += (_, _) => Pular(10);
        c.Mudo.Click += (_, _) => Silenciar();
        c.TelaCheia.Click += (_, _) => AlternarTelaCheia();
        c.Janelinha.Click += (_, _) => AlternarJanelinha();
        c.MiniVoltar.Click += (_, _) => AlternarJanelinha();
        c.MiniTocar.Click += (_, _) => Pausar();
        c.MiniFechar.Click += (_, _) => VoltarParaEstante();
        c.Capitulos.Click += (_, _) => c.AlternarMenu(c.Capitulos, "Capítulos", _capitulos.Select((x, i) => new Controles.Item(x.Nome, i == Core.Capitulos.Em(_capitulos, _tempo), () => PularPara(x.Inicio), TimeSpan.FromSeconds(Math.Round(x.Inicio)).ToString(@"h\:mm\:ss"))));
        c.Cena = t => _miniaturas?.Pedir(t);
        c.Pasta.Click += AbrirClique;
        c.Estante.Click += (_, _) => VoltarParaEstante();
        c.PulouPara += PularPara;
        c.Junto.Click += (_, _) => { if (_convidado is null && _anfitriao is null) MostrarJunto(); else c.AlternarMenu(c.Junto, "Assistir junto", MenuJunto()); };
        c.MudouVolume += v => DefinirVolume(v, false);
        c.Audios.Click += (_, _) => c.AlternarMenu(c.Audios, "Áudio",
            AudiosDoConvidado() ?? _faixas.Where(f => f.Tipo == "audio").Select(f => new Controles.Item(Faixas.Nome(f), f.Selecionada, () => Selecionar("aid", f))));
        c.Legendas.Click += (_, _) => c.AlternarMenu(c.Legendas, "Legenda",
            AoVivo is not null ? [new Controles.Item("Ao vivo não tem legenda separada", true, () => { })] : _faixas.Where(f => f.Tipo == "sub").Select(f => new Controles.Item(Faixas.Nome(f), f.Selecionada, () => Selecionar("sid", f)))
                   .Prepend(new("Sem legenda", !_faixas.Any(f => f.Tipo == "sub" && f.Selecionada), () => Selecionar("sid", null)))
                   .Concat(_convidado is not null ? [new Controles.Item("Aparência da legenda", false, AbrirAparencia, "Fonte, tamanho, cor, altura e brilho")] : [
                       new("Abrir do computador", false, EscolherLegenda, "Ou arraste o arquivo para o filme"),
                       new("Buscar outra na OpenSubtitles", false, () => ProcurarLegenda(Fonte.OutraDaInternet), "Se a atual estiver errada"),
                       new("Traduzir do inglês com IA", false, () => ProcurarLegenda(Fonte.Traduzir), ServicoLegendas.IaPronta ? null : "Baixa 5,8 GB na primeira vez. Precisa de uma boa placa de vídeo"),
                       new("Aparência da legenda", false, AbrirAparencia, "Fonte, tamanho, cor, altura e brilho"),
                       new("Adiantar 0,1 segundo", false, () => AjustarLegenda(-0.1), "Tecla Z"),
                       new("Atrasar 0,1 segundo", false, () => AjustarLegenda(0.1), "Tecla X"),
                   ]));
        c.Ajustes.Click += (_, _) => c.AlternarMenu(c.Ajustes, "Ajustes",
        [
            new("Cinema", !_config.PerfilLeve, () => TrocarPerfil(false), "Fiel ao original, sem filtros"),
            new("Leve", _config.PerfilLeve, () => TrocarPerfil(true), "Para computadores mais fracos"),
            new("Onde você está ouvindo", false, MudarSom, EscolhaDeSom.Nome(_config.Onde ?? Onde.Fone)),
            new("Suavizar movimento", _config.Suavizar, () => DefinirSuavizar(!_config.Suavizar), "Só ajuda em telas sem 120, 144 ou 24 Hz"),
            new("Aparência da legenda", false, AbrirAparencia, "Fonte, tamanho, cor, altura e brilho"),
            new("Guardar uma foto da cena", false, () => _ = Fotografar(), "Tecla P. Vai para Imagens, Playnator"),
            new("Painel técnico", c.TecnicoAberto, AlternarTecnico, "Tecla I"),
            new("Mais ajustes", false, () => AbrirAjustes(), "Som, legendas, estante e atualização"),
        ]);
    }

    // ---------- Abrir e fechar o filme ----------

    void AbrirClique(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Title = "Abrir filme", Filter = "Filmes|" + string.Join(";", Extensoes.Select(x => "*" + x)) + "|Todos os arquivos|*.*" };
        if (d.ShowDialog(this) == true) Abrir(d.FileName);
    }

    public void Abrir(string caminho) => Abrir(caminho, false);

    public void Abrir(string caminho, bool doComeco)
    {
        if (_convidado is not null) { Falhar("Você está assistindo junto. Saia da sessão para abrir outro filme."); return; }
        LembrarPosicao();
        if (!File.Exists(caminho)) { Falhar("Não encontrei esse arquivo. Confira se o disco está conectado."); return; }
        try { if (Integridade.NaoEVideo(caminho)) { Falhar("Esse arquivo não é um filme, apesar do nome. Não vou abrir."); return; } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Falhar("O Windows não deixou ler esse arquivo. Outro programa pode estar usando."); return; }
        try { _mpv ??= CriarMotor(); }
        catch (Exception e) when (e is DllNotFoundException or InvalidOperationException)
        {
            Log.Escrever("motor: " + e);
            Falhar("O motor de vídeo não iniciou. Reinstale o Playnator.");
            return;
        }
        Log.Escrever("abrindo filme");
        _sessao++;
        _legendas.Parar();
        _caminho = caminho;
        _escolheuLegenda = _avisouLegenda = false;
        _preparando = true;
        _tempo = _ultimo = _duracao = 0;
        Apresentar(caminho);
        _mpv.Definir("pause", "yes"); // só começa depois que a tela estiver pronta
        // Volta ao normal; quem mede o disco liga de novo se precisar.
        foreach (var (k, v) in new[] { ("cache", "auto"), ("demuxer-readahead-secs", "1"), ("demuxer-max-bytes", "150MiB") }) _mpv.Definir(k, v);
        var inicio = doComeco ? 0 : Estante_.PosicaoDe(caminho);
        // Volta alguns segundos, para retomar a cena.
        inicio = Math.Max(0, inicio - 5);
        _mpv.Comando("loadfile", caminho, "replace", "-1", "start=" + inicio.ToString("0.#", CultureInfo.InvariantCulture));
        _continuando = inicio > 0;
        _ = Conferir(caminho, _sessao);
    }

    /// <summary>Um download pela metade pode ter o tamanho certo e estar vazio por dentro. Confere enquanto o filme abre.</summary>
    async Task Conferir(string caminho, int sessao)
    {
        _buracos.Clear();
        var vazio = await Estante_.Conferir(caminho);
        if (sessao != _sessao || !Integridade.Incompleto(vazio)) return;
        Log.Escrever($"arquivo incompleto: {vazio:P0} vazio");
        if (Integridade.Perdido(vazio)) Largar($"Esse arquivo está incompleto: falta {Integridade.Falta(vazio)} do filme. O download não terminou ou a cópia parou no meio.");
        else _controles.MostrarRecado($"Esse arquivo está incompleto: falta {Integridade.Falta(vazio)}. O filme pode pular ou parar no meio", 8);
    }

    readonly Queue<DateTime> _buracos = [];

    /// <summary>Num buraco grande o motor leria o disco inteiro atrás da continuação. Pequeno, ele pula e segue.</summary>
    async Task NoBuraco()
    {
        if (_convidado is not null || _caminho is null) return;
        var (sessao, antes) = (_sessao, _tempo);
        _buracos.Enqueue(DateTime.UtcNow);
        while (_buracos.TryPeek(out var q) && (DateTime.UtcNow - q).TotalSeconds > 20) _buracos.Dequeue();
        if (_buracos.Count < 8)
        {
            if (_buracos.Count > 1) return;
            await Task.Delay(6000);
            if (sessao != _sessao || _tempo != antes) return;
            if (Tocando && !_preparando && _pausado && await Task.Run(() => _mpv?.Ler("seeking")) != "yes") return;
            if (sessao != _sessao) return;
        }
        Largar("Falta um pedaço grande deste arquivo, e não dá para continuar daqui. O download pode não ter terminado.");
    }

    /// <summary>Para tudo o que estiver lendo o arquivo e volta à estante com a explicação.</summary>
    void Largar(string porque)
    {
        Log.Escrever("arquivo: " + porque);
        LembrarPosicao();
        _caminho = null; // se o motor acabou de abrir o arquivo, o aviso dele chega tarde e não vale mais
        _mpv?.Comando("stop");
        FecharFilme();
        Avisar(porque);
    }

    Mpv CriarMotor()
    {
        // A janela de vídeo precisa existir antes de o mpv iniciar.
        Video.Visibility = Visibility.Visible;
        UpdateLayout();
        var opcoes = Qualidade.Iniciais(Video.Handle, _config);
        if (SemSom) opcoes["ao"] = "null";
        // O teste em máquinas sem placa de vídeo não aguenta decodificar 4K e transmitir ao mesmo tempo.
        if (SemSom && Environment.GetEnvironmentVariable("PLAYNATOR_SEM_VIDEO") is not null) (opcoes["vo"], opcoes["vd-lavc-skipframe"]) = ("null", "nonkey");
        var m = new Mpv(opcoes, ["time-pos", "duration", "pause", "volume", "mute", "track-list", "aid", "sid", "paused-for-cache", "seeking", "chapter-list/count"]);
        m.AntesDasFaixas += () =>
        {
            var todas = m.LerFaixas();
            var audio = Faixas.EscolherAudio(todas);
            var legenda = Faixas.EscolherLegenda(todas, audio);
            m.DefinirJa("aid", audio?.Id.ToString() ?? "auto");
            m.DefinirJa("sid", legenda?.Id.ToString() ?? "no");
        };
        m.Mudou += (n, v) => Dispatcher.BeginInvoke(() => Mudou(n, v));
        m.Carregado += () => Dispatcher.BeginInvoke(async () => await Preparar());
        m.Buraco += () => Dispatcher.BeginInvoke(() => _ = NoBuraco());
        m.AudioReconfigurado += () => Dispatcher.BeginInvoke(async () => await ConferirAudio());
        m.Terminou += erro => Dispatcher.BeginInvoke(() =>
        {
            // Um arquivo pela metade também "acaba": isso não é ter visto o filme.
            var cedo = erro is null && _convidado is null && Tocando && !_preparando && _duracao > 60 && _ultimo < _duracao * 0.9;
            LembrarPosicao(acabou: erro is null && !cedo);
            if (cedo) { Log.Escrever($"arquivo: acabou em {_ultimo:0} de {_duracao:0}"); FecharFilme(); Avisar("O arquivo acabou antes do fim do filme. O download pode não ter terminado, ou a cópia parou no meio."); return; }
            if (_convidado is not null && erro is not null) Log.Escrever("junto: " + erro);
            if (AoVivo is not null) { _ = VoltarAoVivo(); return; }
            if (CaiuNoMeio(erro)) return;
            if (_convidado is { } conv && !conv.Parar.IsCancellationRequested) PararJunto(); else FecharFilme();
            if (erro is not null) { Log.Escrever("arquivo: " + erro); Falhar("Não consegui tocar esse arquivo. Ele pode estar incompleto ou em um formato que não conheço."); }
        });
        m.Iniciar();
        return m;
    }

    async Task Preparar()
    {
        if (_caminho is null && _convidado is null) return;
        var sessao = _sessao;
        Tocando = true;
        Inicio.Visibility = Visibility.Collapsed;
        Video.Visibility = Visibility.Visible;
        AtualizarFaixas();
        _ = LerCapitulos();
        // Abre em janela. Tela cheia só quando a pessoa pede; aí a frequência também muda.
        await AjustarFrequencia();
        if (sessao != _sessao || !Tocando) return;
        _preparando = false;
        AtualizarCursor();
        if (_convidado is not null) { _mpv!.Definir("sub-delay", "0"); _ = ComecarConvidado(sessao); return; }
        _mpv!.Definir("pause", "no");
        _tempoAntes = _tempo;
        _ = PrepararCenas(sessao);
        _ = VigiarQuadros(sessao);
        _ = MedirDisco(sessao, _caminho!);
        _ = AnunciarFilme();
        _ajuste = ServicoLegendas.LerAjuste(_caminho!);
        _mpv.Definir("sub-delay", _ajuste.ToString("0.##", CultureInfo.InvariantCulture));
        if (_continuando) _controles.MostrarRecado("Continuando de onde parou. A tecla Home volta ao começo", 4);
        ProcurarLegenda(Fonte.Automatica);
    }

    bool _continuando, _avisouQuadros;
    /// <summary>Leitura do disco deste filme, em MB por segundo, e a média do filme, em Mbps. Zero enquanto não se sabe.</summary>
    double _leitura, _media;

    /// <summary>Em HD lento ou pendrive, lê bem adiante, e limita quantos podem assistir junto.</summary>
    async Task MedirDisco(int sessao, string caminho)
    {
        (_leitura, _media) = (0, 0);
        await Task.Delay(1500);
        if (sessao != _sessao || !Tocando || _duracao < 60) return;
        double v, media;
        try
        {
            media = new FileInfo(caminho).Length * 8.0 / _duracao / 1e6;
            v = await Task.Run(() => Disco.Velocidade(caminho));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { Log.Escrever("disco: " + e.Message); return; }
        if (sessao != _sessao || !Tocando) return;
        (_leitura, _media) = (v, media);
        Log.Escrever($"disco: {v:0} MB/s, filme {media:0} Mbps");
        if (v is > 0 and < Disco.Folgado && _mpv is { } m)
        {
            m.Definir("demuxer-max-bytes", "600MiB");
            m.Definir("demuxer-readahead-secs", "60");
            m.Definir("cache", "yes");
        }
        if (Disco.Lento(v, media)) _controles.MostrarRecado($"Este disco é lento para este filme e pode engasgar. Copie o filme para o disco do computador", 8);
        AjustarAoDisco();
    }

    /// <summary>Diz ao servidor quantas pessoas cabem e quanto elas podem ler, conforme o disco deste filme.</summary>
    void AjustarAoDisco()
    {
        if (_anfitriao is not { } a || _transmitindo is not null || _convidado is not null || _leitura <= 0) return;
        var cabem = Disco.Pessoas(_leitura, _media);
        (a.Servidor.Lugares, a.Servidor.LeituraMaxima) = (cabem, Disco.ParaOsOutros(_leitura, _media));
        a.Servidor.PorqueCheio = $"Não cabe mais gente: o disco de {_config.Nome} já está no limite com este filme.";
        if (cabem < ServidorJunto.MaximoDeEnvios) Log.Escrever($"junto: o disco aguenta {cabem} pessoas, leitura até {a.Servidor.LeituraMaxima / 1e6:0} MB/s");
        if (Disco.Justo(_leitura, _media) && !_avisouDisco)
        {
            _avisouDisco = true;
            _controles.MostrarRecado("O disco deste filme é lento, e com alguém junto pode engasgar. No disco do computador ele vai melhor", 8);
        }
        _janelaJunto?.Atualizar();
    }
    bool _avisouDisco;

    /// <summary>Placa fraca para o perfil Cinema: a pessoa não tem como adivinhar que existe outro mais leve.</summary>
    async Task VigiarQuadros(int sessao)
    {
        if (_avisouQuadros || _config.PerfilLeve || SemSom) return;
        await Task.Delay(8000); // a abertura e a troca de tela sempre perdem alguns
        for (var i = 0; i < 6 && sessao == _sessao; i++)
        {
            if (_mpv is not { } m) return;
            Task<(double, double, double)> Ler() => Task.Run(() => (m.LerNumero("frame-drop-count") + m.LerNumero("decoder-frame-drop-count"), m.LerNumero("time-pos"), m.LerNumero("container-fps")));
            var (antes, t0, fps) = await Ler();
            await Task.Delay(15000);
            if (sessao != _sessao || !Tocando || _config.PerfilLeve) return;
            var (depois, t1, _) = await Ler();
            // Só vale um trecho corrido, sem pausa e sem pulo.
            if (!(Math.Abs(t1 - t0 - 15) < 1.5) || !(depois - antes > 15 * fps * 0.08)) continue;
            _avisouQuadros = true;
            Log.Escrever($"perdeu {depois - antes:0} quadros em 15 s no perfil Cinema");
            _controles.MostrarRecado("A imagem está engasgando neste computador. No botão de ajustes, experimente o perfil Leve", 8);
            return;
        }
    }

    void LembrarPosicao(bool acabou = false)
    {
        if (Tocando && !_preparando && _caminho is not null) Estante_.Lembrar(_caminho, _tempo, _duracao, acabou);
    }

    internal void VoltarParaEstante()
    {
        if (!Tocando) return;
        if (_convidado is not null) { PararJunto(); return; }
        LembrarPosicao();
        _mpv?.Comando("stop");
        FecharFilme();
    }

    void FecharFilme()
    {
        _sessao++;
        _legendas.Parar();
        Tocando = _preparando = false;
        SoltarEspera();
        if (_convidado is null && _transmitindo is null) _anfitriao?.Servidor.Trocar(null, null);
        _clique.Stop();
        EsquecerCenas();
        _midia?.Fechar();
        _controles.EsconderTudo();
        _relogioTecnico.Stop();
        SairDaJanelinha();
        SairTelaCheia();
        Video.Visibility = Visibility.Hidden;
        Inicio.Visibility = Visibility.Visible;
        Title = "Playnator";
        if (_ficha is { } aberta) MostrarFicha(aberta);
        _ = Estante_.Atualizar();
        Activate();
    }

    void Falhar(string texto)
    {
        if (!Tocando) Avisar(texto);
        else _controles.MostrarRecado(texto, 5);
    }

    void Encerrar()
    {
        LembrarPosicao();
        PararJunto();
        GuardarLugar();
        _config.Salvar();
        Tocando = false;
        EsquecerCenas();
        _midia?.Dispose();
        _legendas.Dispose();
        _controles.Hide();
        Tela.Restaurar();
        _mpv?.Dispose();
        _mpv = null;
    }

    // ---------- Tela cheia e frequência ----------

    public void AlternarTelaCheia()
    {
        if (!Tocando) return;
        SairDaJanelinha();
        if (_telaCheia) SairTelaCheia();
        else { EntrarTelaCheia(); _ = AjustarFrequencia(); }
    }

    void EntrarTelaCheia()
    {
        _posicaoAntes = new() { Tam = System.Runtime.InteropServices.Marshal.SizeOf<Win.Posicao>() };
        Win.GetWindowPlacement(Handle, ref _posicaoAntes);
        _estiloAntes = Win.GetWindowLongPtrW(Handle, -16);
        _telaCheia = true;
        Win.SetWindowLongPtrW(Handle, -16, _estiloAntes & ~(nint)(0x00C00000 | 0x00040000 | 0x01000000)); // sem título, borda e maximizado
        CobrirMonitor();
        AtualizarCursor();
        _controles.TelaCheia.Content = "\uE73F";
        Activate();
    }

    void CobrirMonitor()
    {
        var (dev, r) = Win.Monitor(Handle);
        _monitor = dev;
        Win.SetWindowPos(Handle, 0, r.L, r.T, r.W, r.H, 0x20 | 0x200);
        Dispatcher.BeginInvoke(() => _controles.Encaixar(), DispatcherPriority.Loaded);
    }

    void SairTelaCheia()
    {
        if (!_telaCheia) return;
        _telaCheia = false;
        AtualizarCursor();
        Win.SetWindowLongPtrW(Handle, -16, _estiloAntes);
        Win.SetWindowPlacement(Handle, ref _posicaoAntes);
        Win.SetWindowPos(Handle, 0, 0, 0, 0, 0, 0x20 | 0x200 | 1 | 2 | 4);
        _controles.TelaCheia.Content = "\uE740";
        _ = Task.Run(Tela.Restaurar);
    }

    async Task AjustarFrequencia()
    {
        if (!_telaCheia || _mpv is not { } m) return;
        var dev = Win.Monitor(Handle).Dispositivo;
        var mudou = await Task.Run(() =>
        {
            var fps = _convidado?.Sessao?.Vivo is { } vivo ? vivo.Quadros == 24 ? 24000 / 1001.0 : vivo.Quadros : m.LerNumero("container-fps");
            var r = Tela.Ajustar(dev, fps);
            // Se a pessoa saiu da tela cheia durante a troca, desfaz.
            if (!_telaCheia) Tela.Restaurar();
            return r;
        });
        // A tela pisca ao trocar. Espera a imagem voltar antes de tocar.
        if (mudou) await Task.Delay(1500);
        await Sincronizar();
    }

    /// <summary>Com a frequência exata, o áudio sai sem nenhum ajuste de velocidade.</summary>
    async Task Sincronizar()
    {
        if (_mpv is not { } m || AoVivo is not null) return;
        var dev = Win.Monitor(Handle).Dispositivo;
        var exata = await Task.Run(() => Tela.Modo(dev) is { } t && Frequencia.Exato(m.LerNumero("container-fps"), Frequencia.Exata(t.Hz)));
        foreach (var (k, v) in Qualidade.Sincronia(_config, exata)) if (k is "video-sync" or "interpolation") m.Definir(k, v);
    }

    JanelaLegenda? _aparencia;
    void AbrirAparencia() => AbrirAparencia(this);
    internal void AbrirAparencia(Window dona)
    {
        if (_aparencia is not null) { _aparencia.Activate(); return; }
        var (_, r) = Win.Monitor(Handle);
        var escala = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        _aparencia = new JanelaLegenda(_config.Legenda, () =>
        {
            foreach (var (k, v) in _config.Legenda.ParaMotor()) _mpv?.Definir(k, v);
            _mpv?.Definir("sub-pos", _config.Legenda.Posicao(_controles.BarrasVisiveis));
        }) { Owner = dona, Left = r.R / escala - 470, Top = r.T / escala + 60 };
        _aparencia.Closed += (_, _) => { _aparencia = null; _config.Salvar(); };
        _aparencia.Show();
    }

    nint Mensagens(nint h, int msg, nint w, nint l, ref bool tratado)
    {
        if (msg == 0x7E) { _reavaliar.Stop(); _reavaliar.Start(); } // WM_DISPLAYCHANGE
        // WM_DEVICECHANGE: um disco foi ligado ou desligado. O Windows avisa várias vezes e demora um pouco a abrir o disco.
        if (msg == 0x219 && w is 0x8000 or 0x8004) { _disco.Stop(); _disco.Start(); }
        return MensagensDaJanelinha(h, msg, w, l, ref tratado);
    }

    void ConferirMonitor()
    {
        if (_telaCheia && Win.Monitor(Handle).Dispositivo != _monitor) { _reavaliar.Stop(); _reavaliar.Start(); }
    }

    /// <summary>A tela mudou: outra resolução, outra frequência ou outro monitor.</summary>
    void Reavaliar()
    {
        if (!_telaCheia) { _controles.Encaixar(); return; }
        var trocou = Win.Monitor(Handle).Dispositivo != _monitor;
        CobrirMonitor();
        if (trocou) _ = AjustarFrequencia();
    }

    // ---------- Comandos ----------

    void Pausar()
    {
        if (!Tocando || _preparando || EhAoVivo()) return;
        if (_convidado is not null) { _ = Pedir(_andamento?.Pausado == true ? "tocar" : "pausar", _tempo); return; }
        SoltarEspera();
        _mpv?.Comando("cycle", "pause");
    }

    internal void Pular(int s)
    {
        if (!Tocando || EhAoVivo()) return;
        if (_convidado is not null) PularPara(Alvo + s);
        else _mpv?.Comando("seek", s.ToString(CultureInfo.InvariantCulture), "relative+exact");
        _controles.MostrarRecado(s > 0 ? $"Avançou {s} segundos" : $"Voltou {-s} segundos", 1);
    }

    internal void MudarVolume(double d) { if (Tocando) DefinirVolume(Math.Clamp(Math.Round(_config.Volume + d), 0, 100), true); }

    internal void DefinirVolume(double v, bool avisar)
    {
        _config.Volume = v;
        _mpv?.Definir("volume", v.ToString("0.#", CultureInfo.InvariantCulture));
        if (_mudo) Silenciar();
        if (avisar) _controles.MostrarRecado(_config.AudioDireto ? "No áudio direto, use o volume do receiver" : $"Volume {v:0}%");
    }

    void Silenciar() => _mpv?.Comando("cycle", "mute");

    void Selecionar(string tipo, Faixa? f)
    {
        if (tipo == "sid") _escolheuLegenda = true;
        _mpv?.Definir(tipo, f?.Id.ToString() ?? "no");
        _controles.MostrarRecado(f is null ? "Sem legenda" : Faixas.Nome(f), 2.5);
    }

    // ---------- Legendas ----------

    internal string? EstadoLegenda { get; private set; }

    internal void AbrirAjustes(string? secao = null)
    {
        var j = new JanelaAjustes(this, secao);
        EnquantoIsso(() => j.ShowDialog());
        if (j.CapasMudaram) { Estante_.RefazerCapas(); _ = Estante_.Atualizar(); }
        _ = VerificarVersao(false);
    }

    /// <summary>Pausa enquanto uma janela está aberta. Junto com alguém não: a pausa valeria para todos.</summary>
    void EnquantoIsso(Action a)
    {
        var pausei = Tocando && !_pausado && _convidado is null && _anfitriao is null;
        if (pausei) Pausar();
        a();
        if (pausei && Tocando && _pausado) Pausar();
    }

    internal async void ProcurarLegenda(Fonte fonte)
    {
        if (!Tocando || _mpv is not { } m || _caminho is not { } caminho) return;
        if (fonte != Fonte.Automatica) { _escolheuLegenda = _avisouLegenda = false; }
        var (faixas, duracao, fps) = await Task.Run(() => (m.LerFaixas(), m.LerNumero("duration"), m.LerNumero("container-fps")));
        if (caminho != _caminho || !Tocando) return;
        var audio = faixas.FirstOrDefault(f => f.Tipo == "audio" && f.Selecionada) ?? Faixas.EscolherAudio(faixas);
        await _legendas.Procurar(new(caminho, faixas, audio, double.IsFinite(duracao) ? duracao : 0, fps, () => _tempo), fonte);
    }

    readonly SemaphoreSlim _umaPorVez = new(1);

    /// <summary>Coloca a legenda na tela. A cada bloco traduzido, a versão nova substitui a anterior.</summary>
    async void UsarLegenda(string arquivo, string origem)
    {
        await _umaPorVez.WaitAsync();
        try
        {
            if (!Tocando || _mpv is not { } m) return;
            var (sessao, primeira, manual) = (_sessao, !_avisouLegenda, _escolheuLegenda);
            _avisouLegenda = true;
            // Já dá para ler: o que falta traduzir segue por trás.
            _controles.Processo.Recolher();
            await Task.Run(() =>
            {
                var minhas = Pastas.Arquivo("legendas");
                var antigas = m.LerFaixas().Where(f => f.Tipo == "sub" && f.ArquivoExterno is { } x
                    && (Path.GetFullPath(x).StartsWith(minhas, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Path.GetFullPath(x), Path.GetFullPath(arquivo), StringComparison.OrdinalIgnoreCase))).ToList();
                // Se a pessoa escolheu outra legenda no meio do caminho, não rouba a escolha.
                var usar = antigas.Any(f => f.Selecionada) || !manual && (primeira || antigas.Count == 0);
                foreach (var f in antigas) m.ComandoJa("sub-remove", f.Id.ToString());
                if (sessao == _sessao)
                    m.ComandoJa("sub-add", arquivo, usar ? "select" : "auto", origem.Replace("Legenda ", "").Replace("da OpenSubtitles", "OpenSubtitles"), "pt-BR");
            });
            if (primeira && Tocando) _controles.MostrarRecado(origem, 3);
        }
        finally { _umaPorVez.Release(); }
    }

    void EscolherLegenda()
    {
        var d = new OpenFileDialog { Title = "Abrir legenda", Filter = "Legendas|*.srt;*.ass;*.ssa;*.sub;*.vtt;*.sup|Todos os arquivos|*.*", InitialDirectory = Path.GetDirectoryName(_caminho) };
        if (d.ShowDialog(this) == true) UsarLegendaDoArquivo(d.FileName);
    }

    void UsarLegendaDoArquivo(string arquivo)
    {
        if (!Tocando || _mpv is not { } m || _convidado is not null) return;
        _legendas.Parar();
        _escolheuLegenda = true;
        m.Comando("sub-add", arquivo, "select", Path.GetFileNameWithoutExtension(arquivo));
        _controles.MostrarRecado("Legenda aberta: " + Path.GetFileName(arquivo), 3);
    }

    void AjustarLegenda(double s)
    {
        if (!Tocando || _caminho is null) return;
        _ajuste = Math.Round(_ajuste + s, 2);
        _mpv?.Definir("sub-delay", _ajuste.ToString("0.##", CultureInfo.InvariantCulture));
        ServicoLegendas.GravarAjuste(_caminho, _ajuste);
        _controles.MostrarRecado(_ajuste == 0 ? "Legenda no tempo original" : $"Legenda {(_ajuste < 0 ? "adiantada" : "atrasada")} em {Math.Abs(_ajuste):0.0} s");
    }

    void ProximaFaixa(string tipo, string propriedade)
    {
        var lista = _faixas.Where(f => f.Tipo == tipo).ToList();
        if (!Tocando || lista.Count == 0) { if (Tocando) _controles.MostrarRecado(tipo == "sub" ? "Este filme não tem legendas" : "Este filme não tem áudio"); return; }
        var i = lista.FindIndex(f => f.Selecionada) + 1;
        Selecionar(propriedade, i < lista.Count ? lista[i] : tipo == "sub" ? null : lista[0]);
    }

    internal void TrocarPerfil(bool leve)
    {
        _config.PerfilLeve = leve;
        foreach (var (k, v) in Qualidade.Perfil(leve)) _mpv?.Definir(k, v);
        _config.Salvar();
        if (Tocando) _controles.MostrarRecado(leve ? "Perfil Leve" : "Perfil Cinema");
    }

    bool _apresentando;

    /// <summary>
    /// Na primeira abertura, três passos. Quem abriu direto um filme só responde onde ouve, para não perder o filme de
    /// vista. Quem já usava vê uma vez o que mudou.
    /// </summary>
    internal void Receber(bool comFilme)
    {
        var novo = _config.Onde is null;
        if (novo && !comFilme) { MostrarBoasVindas(); return; }
        if (novo) MudarSom();
        if (comFilme || _config.Novidades == JanelaNovidades.Desta) return;
        _config.Novidades = JanelaNovidades.Desta;
        _config.Salvar();
        if (_config.Apresentado || Estante_.Pastas_.Count > 0) new JanelaNovidades { Owner = this }.ShowDialog();
    }

    internal BoasVindas MostrarBoasVindas()
    {
        BoasVindas? b = null;
        b = new(this, () =>
        {
            _apresentando = false;
            (_config.Apresentado, _config.Novidades) = (true, JanelaNovidades.Desta);
            _config.Salvar();
            Aparencia.Esconder(b!, () => Inicio.Children.Remove(b!));
        });
        _apresentando = true;
        Inicio.Children.Add(b);
        return b;
    }

    internal void MudarSom() => EnquantoIsso(() => new JanelaSom(this).ShowDialog());

    internal void DefinirSom(Onde onde)
    {
        if (_config.Onde == onde) return;
        _config.Onde = onde;
        AplicarSincronia();
    }

    internal void DefinirSuavizar(bool v) { _config.Suavizar = v; AplicarSincronia(); }

    void AplicarSincronia()
    {
        foreach (var (k, v) in Qualidade.Sincronia(_config)) _mpv?.Definir(k, v);
        _config.Salvar();
        _mpv?.Comando("ao-reload");
        _ = Sincronizar();
    }

    async Task ConferirAudio()
    {
        if (Tocando && !SemSom && _mpv is { } motor && await Task.Run(() => motor.Ler("current-ao")) == "null")
        {
            _controles.MostrarRecado("Não encontrei nenhuma saída de som no Windows.", 5);
            return;
        }
        if (!_config.AudioDireto || !Tocando || _mpv is not { } m) return;
        var sessao = _sessao;
        await Task.Delay(1500);
        if (sessao != _sessao || !_config.AudioDireto) return;
        var (codec, formato) = await Task.Run(() => (m.Ler("current-tracks/audio/codec"), m.Ler("audio-out-params/format")));
        if (codec is "truehd" or "ac3" or "eac3" or "dts" && formato is not null && !formato.StartsWith("spdif"))
            _controles.MostrarRecado("A saída de som não aceitou o áudio direto. Tocando decodificado.", 5);
    }

    void Teclas(object s, KeyEventArgs e)
    {
        if (!Tocando)
        {
            if (e.Key == Key.Escape && !_apresentando || e.Key == Key.Back && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase) e.Handled = VoltarPagina();
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && CaixaBusca.IsVisivel()) { Busca.Focus(); Busca.SelectAll(); e.Handled = true; }
            return;
        }
        switch (e.Key)
        {
            case Key.Space: if (!e.IsRepeat) Pausar(); break;
            case Key.Left: Pular(-10); break;
            case Key.Right: Pular(10); break;
            case Key.Up: MudarVolume(5); break;
            case Key.Down: MudarVolume(-5); break;
            case Key.F: AlternarTelaCheia(); break;
            case Key.Escape: if (EmJanelinha) SairDaJanelinha(); else SairTelaCheia(); break;
            case Key.J: AlternarJanelinha(); break;
            case Key.P: _ = Fotografar(Keyboard.Modifiers == ModifierKeys.Shift); break;
            case Key.PageDown: PularCapitulo(1); break;
            case Key.PageUp: PularCapitulo(-1); break;
            case Key.A: ProximaFaixa("audio", "aid"); break;
            case Key.S: ProximaFaixa("sub", "sid"); break;
            case Key.I: AlternarTecnico(); break;
            case Key.M: Silenciar(); break;
            case Key.Home: PularPara(0); break;
            case Key.Back: VoltarParaEstante(); break;
            case Key.Z: AjustarLegenda(-0.1); break;
            case Key.X: AjustarLegenda(0.1); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---------- Estado vindo do motor ----------

    void Mudou(string nome, string? v)
    {
        switch (nome)
        {
            case "time-pos":
                if (_abrindoConvidado && Mpv.Numero(v) is var z && !double.IsFinite(z)) break;
                _tempo = OuZero(v);
                if (_tempo > 0) _ultimo = _tempo;
                ContarAosOutros(false);
                if (_tempo > 0 && (DateTime.UtcNow - _lembrado).TotalSeconds > 15) { _lembrado = DateTime.UtcNow; LembrarPosicao(); }
                if (_controles.IsVisible) AtualizarRelogio();
                _midia?.Andamento(_pausado, _tempo, _duracao, false); break;
            case "duration": if (!_comprimido && AoVivo is null) _duracao = OuZero(v); break;
            case "seeking": Assentou(v == "yes"); break;
            case "paused-for-cache": EsperandoRede(v == "yes"); break;
            case "chapter-list/count": _ = LerCapitulos(); break;
            case "pause":
                _pausado = v == "yes";
                _controles.Tocar.Content = _controles.MiniTocar.Content = _pausado ? "\uE768" : "\uE769";
                ContarAosOutros(true);
                if (Tocando) _midia?.Andamento(_pausado, _tempo, _duracao, true);
                break;
            case "volume": _controles.Volume.Value = Mpv.Numero(v) is var x && double.IsNaN(x) ? 100 : x; break;
            case "mute": _mudo = v == "yes"; _controles.Mudo.Content = _mudo ? "\uE74F" : "\uE767"; break;
            case "track-list" or "aid" or "sid": if (Tocando) { AtualizarFaixas(); if (nome == "sid") _ = AnunciarLegenda(); } break;
        }
    }

    /// <summary>O motor não informa tempo nem duração enquanto abre ou fecha um arquivo.</summary>
    static double OuZero(string? v) => Mpv.Numero(v) is var x && double.IsFinite(x) ? x : 0;

    internal void AtualizarRelogio() => _controles.Posicao(_tempo, _duracao);

    async void AtualizarFaixas()
    {
        if (_mpv is { } m) _faixas = await Task.Run(m.LerFaixas);
    }

    /// <summary>O mouse só some na tela cheia, e só junto com os botões. Em janela ele fica sempre à vista.</summary>
    public void AtualizarCursor()
    {
        Video.EsconderCursor = Tocando && _telaCheia && !_controles.BarrasVisiveis && !_controles.Processo.Aberto;
        // Com os controles na tela, a legenda sobe para não ficar atrás deles.
        if (Tocando) _mpv?.Definir("sub-pos", _config.Legenda.Posicao(_controles.BarrasVisiveis));
        // Sem movimento o Windows não pergunta de novo qual é o cursor.
        if (Tocando && Win.MouseSobre(Video.Handle)) Win.SetCursor(Video.EsconderCursor ? 0 : Win.Seta);
    }

    // ---------- Painel técnico ----------

    void AlternarTecnico()
    {
        if (!Tocando) return;
        _controles.AlternarTecnico();
        if (_controles.TecnicoAberto) { AtualizarTecnico(); _relogioTecnico.Start(); } else _relogioTecnico.Stop();
    }

    async void AtualizarTecnico()
    {
        if (_lendoTecnico || _mpv is not { } m) return;
        _lendoTecnico = true;
        try
        {
            var dev = Win.Monitor(Handle).Dispositivo;
            var dados = await Task.Run(() => DadosTecnicos(m, dev));
            _controles.MostrarTecnico(dados);
        }
        finally { _lendoTecnico = false; }
    }

    static string Som_(Mpv m, string formato)
    {
        var (sai, entra) = (m.LerNumero("audio-out-params/samplerate"), m.LerNumero("audio-params/samplerate"));
        var bits = formato switch { "s16" => "16 bits", "s24" => "24 bits", "s32" => "24 ou 32 bits", "float" or "floatp" => "32 bits", _ => formato };
        return $"{m.Ler("audio-out-params/hr-channels")}, {sai / 1000:0.#} kHz, {bits}" + (sai == entra ? ", taxa original" : $", convertido de {entra / 1000:0.#} kHz");
    }

    internal static List<(string, string)> DadosTecnicos(Mpv m, string dev)
    {
        var faixas = m.LerFaixas();
        var video = faixas.FirstOrDefault(f => f.Tipo == "video" && f.Selecionada);
        var fps = m.LerNumero("container-fps");
        var tela = Tela.Modo(dev);
        var hz = tela is { } t ? Frequencia.Exata(t.Hz) : double.NaN;
        string Hdr(string p) => m.Ler(p + "/gamma") switch { "pq" => "HDR10", "hlg" => "HLG", "scrgb" => "HDR", null => "-", _ => "SDR" };
        var origem = Hdr("video-params");
        if (video?.DolbyVision is { } dv) origem = $"Dolby Vision, perfil {dv}";
        var pico = m.LerNumero("video-target-params/max-luma");
        var saida = Hdr("video-target-params");
        if (saida is not ("SDR" or "-") && pico > 0)
        {
            saida += $", até {pico:0} nits";
            if (Tela.BrilhoDeclarado(dev) is { } d) saida += Edid.Exagerada(pico, d) ? $". A tela declara {d:0}: vale refazer a calibração do Windows" : $" (a tela declara {d:0})";
        }
        var hw = m.Ler("hwdec-current");
        var formato = m.Ler("audio-out-params/format");
        var audio = faixas.FirstOrDefault(f => f.Tipo == "audio" && f.Selecionada);
        var ritmo = double.IsNaN(hz) || double.IsNaN(fps) ? "" : Frequencia.EhMultiplo(fps, hz)
            ? $", cada quadro aparece {Math.Max(1, Math.Round(hz / fps)):0}x" : ", sem múltiplo exato";
        return
        [
            ("Filme", $"{m.Ler("video-params/w")} x {m.Ler("video-params/h")}, {(video?.Codec ?? "-").ToUpperInvariant()}, {fps:0.###} quadros/s"),
            ("Tela", tela is { } x ? $"{x.Largura} x {x.Altura}, {hz:0.###} Hz{ritmo}" : "-"),
            ("Cor do filme", origem),
            ("Saída para a tela", saida),
            ("Decodificação", hw is null or "" or "no" ? "Processador" : $"Placa de vídeo, {hw}"),
            ("Quadros perdidos", $"{m.Ler("frame-drop-count") ?? "0"} na exibição, {m.Ler("decoder-frame-drop-count") ?? "0"} na decodificação"),
            ("Áudio do filme", audio is null ? "-" : Faixas.Nome(audio)),
            ("Saída de som", formato is null ? "-" : formato.StartsWith("spdif") ? "Direto para o receiver" : Som_(m, formato)),
        ];
    }
}
