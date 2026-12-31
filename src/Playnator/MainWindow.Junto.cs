using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using Playnator.Core;

namespace Playnator;

/// <summary>Assistir junto: um convida, os outros entram. A pausa e o ponto do filme valem para todos; som e legenda são de cada um.</summary>
public partial class MainWindow
{
    JuntoAnfitriao? _anfitriao;
    JuntoConvidado? _convidado;
    JanelaJunto? _janelaJunto;
    JanelaPorteiro? _porteiro;
    internal JanelaPorteiro? Porteiro => _porteiro;
    readonly HashSet<string> _carregando = [];
    bool _pausadoPorEspera, _avisouCarregando, _comprimido, _abrindoConvidado;
    int _filmeJunto, _travadas, _audioConvidado;
    double _tempoAntes;
    string? _legendaEnviada;
    DateTime _corrigido;
    Qualidades _qualidadeAtual = Qualidades.Original;

    internal JuntoAnfitriao? Anfitriao => _anfitriao;
    internal JuntoConvidado? Convidado => _convidado;
    internal bool Pausado => _pausado;
    internal double Agora => _tempo;
    internal Config Preferencias => _config;
    static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    void JuntoClique(object s, RoutedEventArgs e) => MostrarJunto();

    internal void MostrarJunto()
    {
        if (_janelaJunto is not null) { _janelaJunto.Activate(); return; }
        if (_telaCheia) SairTelaCheia();
        _janelaJunto = new JanelaJunto(this) { Owner = this };
        _janelaJunto.Closed += (_, _) => _janelaJunto = null;
        _janelaJunto.Show();
    }

    internal void MostrarQr() => _janelaJunto?.ComQr();
    internal void EntrarPeloLink(string link) { MostrarJunto(); _janelaJunto!.Perguntar(link); }

    // ---------- Quem convida ----------

    internal async Task Convidar()
    {
        if (_anfitriao is not null) return;
        var a = _anfitriao = new JuntoAnfitriao();
        FicarAcordado();
        a.Servidor.Tempo = () => _tempo;
        a.Servidor.Recebeu += p => Dispatcher.BeginInvoke(() => Atender(a, p));
        a.Mudou += () => Dispatcher.BeginInvoke(() => _janelaJunto?.Atualizar());
        a.Sumiu += quem => Dispatcher.BeginInvoke(() => Sumiu(a, quem));
        a.Portaria.Mudou += () => Dispatcher.BeginInvoke(() => AtenderPorta(a));
        var antiga = 0;
        a.Servidor.VersaoAntiga += () => { if (Interlocked.Exchange(ref antiga, 1) == 0) Dispatcher.BeginInvoke(() => Falhar("Alguém tentou entrar com um Playnator antigo. Peça para atualizar, ou para abrir o link no navegador.")); };
        a.Servidor.Aperto = quem => _transmitindo is { } t ? t.Aperto(quem) : DiscoApertado(a) ? "disco" : null;
        if (Tocando && !_preparando) _ = AnunciarFilme();
        try { await a.Iniciar(); }
        catch { if (_anfitriao == a) PararJunto(); throw; }
    }

    /// <summary>Alguém com o link quer entrar: pergunta no canto da tela, por cima de tudo.</summary>
    void AtenderPorta(JuntoAnfitriao a)
    {
        if (_anfitriao != a) return;
        _janelaJunto?.Atualizar();
        if (_porteiro is not null) { _porteiro.Atualizar(); return; }
        if (a.Portaria.Esperando.Count == 0) return;
        Log.Escrever("junto: alguém pediu para entrar");
        var w = _porteiro = new JanelaPorteiro(a.Portaria, _transmitindo is null ? "Com o seu link, para assistir junto com você. Só deixe se você conhece." : "Com o seu link, para ver o que você está transmitindo. Só deixe se você conhece.", () => _janelaJunto?.Atualizar());
        w.Closed += (_, _) => { if (_porteiro == w) _porteiro = null; };
        w.Show();
        if (!IsActive) Win.Chamar(Handle);
    }

    /// <summary>O disco do filme não entrega o que todos juntos pedem.</summary>
    bool DiscoApertado(JuntoAnfitriao a) => _leitura > 0 && _media > 0
        && (Disco.Lento(_leitura, _media) || a.Servidor.LeituraMaxima is > 0 and var max && max * 8 / 1e6 / Math.Max(1, a.Pessoas.Count()) < _media * 1.1);

    /// <summary>Quanto o que está passando pede para cada pessoa, na qualidade máxima, em Mbps.</summary>
    internal double Precisa => _transmitindo?.Dados.Teto ?? (Tocando ? _media : 0);

    async Task AnunciarFilme()
    {
        if (_anfitriao is not { } a || _mpv is not { } m || _caminho is not { } caminho || _convidado is not null || _transmitindo is not null) return;
        var (sessao, titulo) = (_sessao, _controles.TituloFilme.Text);
        var s = await Task.Run(async () =>
        {
            for (var i = 0; i < 30 && m.Ler("video-params/gamma") is null; i++) await Task.Delay(100);
            var faixas = m.LerFaixas();
            var audio = faixas.FirstOrDefault(f => f.Tipo == "audio" && f.Selecionada);
            var altura = m.LerNumero("height");
            var comeco = m.LerNumero("demuxer-start-time");
            return new Sessao(Sessao.Atual, _config.Id, _config.Nome, 0, titulo, new FileInfo(caminho).Length,
                m.LerNumero("duration") is var d && double.IsFinite(d) ? d : 0, double.IsFinite(altura) ? (int)altura : 0, audio?.IndiceNoArquivo ?? 0, false, 0,
                faixas.FirstOrDefault(f => f.Tipo == "video" && f.Selecionada)?.Codec ?? "", m.Ler("video-params/gamma") is "pq" or "hlg",
                [.. faixas.Where(f => f.IndiceNoArquivo is not null && f.Tipo == "audio").Select(f => new Trilha(f.IndiceNoArquivo!.Value, true, Faixas.Nome(f)))],
                double.IsFinite(comeco) ? comeco : 0);
        });
        if (sessao != _sessao || !Tocando || _anfitriao != a) return;
        _legendaEnviada = null;
        // O filme novo pode estar em outro disco.
        (a.Servidor.Lugares, a.Servidor.LeituraMaxima) = (ServidorJunto.MaximoDeEnvios, 0);
        a.Servidor.Trocar(s with { Filme = ++_filmeJunto }, caminho);
        AjustarAoDisco();
        Log.Escrever($"junto: anunciou filme, {s.Media:0.#} Mbps, {s.Codec}, hdr {s.Hdr}");
        a.Servidor.Avisar(_pausado, null);
        await AnunciarLegenda();
    }

    /// <summary>Manda a legenda que está na tela. As de imagem, do disco, só seguem no arquivo original.</summary>
    async Task AnunciarLegenda()
    {
        if (_anfitriao is not { } a || _mpv is not { } m || _caminho is not { } caminho || _convidado is not null || _filmeJunto == 0 || _transmitindo is not null) return;
        var f = (await Task.Run(m.LerFaixas)).FirstOrDefault(x => x.Tipo == "sub" && x.Selecionada);
        var chave = f is null ? "" : f.ArquivoExterno is { } x ? x + File.GetLastWriteTimeUtc(x).Ticks : "faixa" + f.IndiceNoArquivo;
        if (chave == _legendaEnviada) return;
        _legendaEnviada = chave;
        byte[] srt = [];
        if (f is not null && f.Codec is not ("hdmv_pgs_subtitle" or "dvd_subtitle" or "dvb_subtitle"))
            srt = await Task.Run(async () =>
            {
                var ms = new MemoryStream();
                string[] entrada = f.ArquivoExterno is { } y ? ["-i", y, "-map", "0:s:0"] : ["-i", caminho, "-map", $"0:{f.IndiceNoArquivo}"];
                await foreach (var b in Processos.Ffmpeg([.. entrada, "-f", "srt", "pipe:1"], 1 << 16, default)) ms.Write(b.Span);
                return ms.ToArray();
            });
        if (_anfitriao == a && _legendaEnviada == chave) a.Servidor.TrocarLegenda(srt);
    }

    void Atender(JuntoAnfitriao a, Pedido p)
    {
        if (_anfitriao != a) return;
        if (_transmitindo is not null)
        {
            if (p.Acao == "saiu") a.Saiu(p.Quem);
            if (p.Acao is "entrou" or "saiu") { Log.Escrever("ao vivo: alguém " + p.Acao); _janelaJunto?.Atualizar(); Avisar(p.Quem + (p.Acao == "entrou" ? " entrou na transmissão." : " saiu da transmissão.")); }
            return;
        }
        if (!Tocando || _preparando) return;
        Log.Escrever($"junto: {p.Acao} {p.Tempo:0.0}");
        switch (p.Acao)
        {
            case "entrou": _controles.MostrarRecado(p.Quem + " entrou", 3); break;
            case "voltou": _controles.MostrarRecado(p.Quem + " voltou", 3); break;
            // Já estava parado à espera de alguém: agora fica parado mesmo depois que ele carregar.
            case "pausar" when _pausadoPorEspera: _pausadoPorEspera = false; a.Servidor.Avisar(true, null); break;
            case "pausar" when !Parado: PausarLocal(true); _pausadoPorEspera = false; _controles.MostrarRecado(p.Quem + " pausou", 2.5); break;
            // Alguém ainda está carregando: o filme volta sozinho assim que ele terminar.
            case "tocar" when _carregando.Count > 0: _pausadoPorEspera = true; a.Servidor.Avisar(true, _carregando.First()); break;
            case "tocar" when Parado: SoltarEspera(); PausarLocal(false); _controles.MostrarRecado(p.Quem + " continuou o filme", 2.5); break;
            case "pular": PularPara(p.Tempo); _controles.MostrarRecado(p.Quem + " mudou o ponto do filme", 2.5); break;
            case "carregando":
                _carregando.Add(p.Quem);
                if (!Parado)
                {
                    _pausadoPorEspera = true;
                    PausarLocal(true);
                    _controles.MostrarRecado($"Esperando {p.Quem} carregar", 5);
                }
                a.Servidor.Avisar(true, _pausadoPorEspera ? p.Quem : null);
                _ = Desistir(p.Quem);
                break;
            case "pronto" or "saiu":
                _carregando.Remove(p.Quem);
                if (p.Acao == "saiu") { a.Saiu(p.Quem); _controles.MostrarRecado(p.Quem + " saiu", 3); }
                if (_carregando.Count == 0 && _pausadoPorEspera) { _pausadoPorEspera = false; PausarLocal(false); }
                else a.Servidor.Avisar(Parado, _pausadoPorEspera ? _carregando.FirstOrDefault() : null); // senão os outros continuam vendo "Esperando"
                break;
        }
    }

    /// <summary>A pessoa parou de responder sem se despedir: a internet dela caiu ou o computador dormiu.</summary>
    void Sumiu(JuntoAnfitriao a, string quem)
    {
        if (_anfitriao != a) return;
        Log.Escrever("junto: alguém perdeu a conexão");
        if (Tocando) _controles.MostrarRecado(quem + " perdeu a conexão. Volta sozinho se a internet voltar", 5);
        if (_carregando.Remove(quem) && _carregando.Count == 0 && _pausadoPorEspera) { _pausadoPorEspera = false; PausarLocal(false); }
        _janelaJunto?.Atualizar();
    }

    /// <summary>Quem caiu no meio não pode segurar o filme dos outros.</summary>
    async Task Desistir(string quem)
    {
        await Task.Delay(45000);
        if (_carregando.Remove(quem) && _carregando.Count == 0 && _pausadoPorEspera) { _pausadoPorEspera = false; PausarLocal(false); }
    }

    void SoltarEspera() { _querEm = default; _pausadoPorEspera = false; _carregando.Clear(); }
    bool _quer;
    DateTime _querEm;
    /// <summary>O mpv demora a confirmar uma pausa. Até lá vale o que foi pedido, senão dois pedidos seguidos se atropelam.</summary>
    bool Parado => (DateTime.UtcNow - _querEm).TotalSeconds < 2 ? _quer : _pausado;
    void PausarLocal(bool v) { (_quer, _querEm) = (v, DateTime.UtcNow); _mpv?.Definir("pause", v ? "yes" : "no"); }

    internal void PararJunto()
    {
        EsquecerTransmissao();
        _porteiro?.Close();
        _anfitriao?.Dispose();
        _anfitriao = null;
        FicarAcordado();
        SoltarEspera();
        if (_convidado is { } c)
        {
            _convidado = null;
            _comprimido = false;
            if (c.Cliente is not null && c.Sessao is not null) { using var t = new CancellationTokenSource(1000); try { Task.Run(() => c.Cliente.Pedir(new(c.Nome, "saiu", 0), t.Token)).Wait(1200); } catch (AggregateException) { } }
            c.Dispose();
            if (Tocando || _abrindoConvidado) { _mpv?.Comando("stop"); if (Tocando) FecharFilme(); }
            _abrindoConvidado = false;
        }
        _janelaJunto?.Atualizar();
    }

    // ---------- Quem entra ----------

    internal async Task<JuntoConvidado> Entrar(string link, Action? esperando = null)
    {
        PararJunto();
        VoltarParaEstante();
        var c = _convidado = new JuntoConvidado { Nome = Nomes.Limpo(_config.Nome, 40) is { Length: > 0 } nome ? nome : "Convidado" };
        try { await c.Ligar(link, esperando); }
        catch { if (_convidado == c) { _convidado = null; c.Dispose(); } throw; }
        return c;
    }

    internal void AssistirConvidado()
    {
        if (_convidado is not { } c) return;
        _travadas = 0;
        _aperto = default;
        _audioConvidado = 0;
        // Uma sessão ruim não pode deixar a próxima em qualidade baixa.
        (_reducao, _quedas, _calma, _baixouEm, _subiuEm) = (1, 0, 2, default, default);
        _ = Seguir(c);
        _ = Pedir("entrou");
    }

    Task Pedir(string acao, double tempo = 0) => _convidado is { } c ? Mandar(c, acao, tempo) : Task.CompletedTask;
    static async Task Mandar(JuntoConvidado c, string acao, double tempo)
    {
        try { await c.Cliente.Pedir(new(c.Nome, acao, tempo), c.Parar.Token); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { Log.Escrever("junto: pedido não chegou"); }
    }

    Andamento? _andamento;
    DateTime _andamentoEm;
    double Alvo => _andamento is not { } a ? 0 : a.Pausado ? a.Tempo : a.Tempo + (DateTime.UtcNow - _andamentoEm).TotalSeconds;

    /// <summary>O filme parou de chegar. O Seguir abre de novo assim que a conexão responder.</summary>
    bool _reabrir;
    /// <summary>Último ponto que tocou de verdade. O motor zera o tempo quando o fluxo acaba.</summary>
    double _ultimo;
    readonly Queue<DateTime> _reaberturas = [];

    /// <summary>Chamado quando o fluxo acaba. Só o fim do filme de verdade encerra a sessão.</summary>
    bool CaiuNoMeio(string? erro)
    {
        if (_convidado is not { } c || c.Parar.IsCancellationRequested || c.Sessao is not { } s || erro is null && _ultimo > s.Duracao - 20) return false;
        while (_reaberturas.TryPeek(out var q) && (DateTime.UtcNow - q).TotalSeconds > 90) _reaberturas.Dequeue();
        // Se nem reabrindo toca, o problema não é a conexão.
        if (_reaberturas.Count >= 5) return false;
        _reaberturas.Enqueue(DateTime.UtcNow);
        Log.Escrever($"junto: o filme parou em {_ultimo:0.0}, vou reabrir");
        _reabrir = true;
        return true;
    }

    async Task Seguir(JuntoConvidado c)
    {
        const double Desiste = 180;
        var (seq, falhas, filme, legenda) = (-1, 0, 0, -1);
        var (pausou, caiu) = (DateTime.MinValue, DateTime.MinValue);
        (_reabrir, var geracao) = (false, c.Geracao);
        while (_convidado == c)
        {
            try
            {
                // Logo depois de um acerto, confere de novo sem esperar o próximo aviso.
                if (_buscando || _reabrir || (DateTime.UtcNow - pausou).TotalSeconds < 3 || (DateTime.UtcNow - _corrigido).TotalSeconds < 5 || (DateTime.UtcNow - _assentou).TotalSeconds < 4) { await Task.Delay(300, c.Parar.Token); seq = -1; }
                var a = await c.Cliente.Andamento(seq, c.Medida?.Ida ?? 0.03, c.Nome, c.Parar.Token);
                if (_convidado != c) return;
                if (a.Fim) { var nome = c.Sessao?.Nome; PararJunto(); Avisar(nome is null ? "A sessão terminou." : nome + " encerrou a sessão."); return; }
                var antes = _andamento;
                (_andamento, _andamentoEm, falhas) = (a, DateTime.UtcNow, 0);
                if (_reabrir || geracao != c.Geracao)
                {
                    if (geracao != c.Geracao) { Log.Escrever("junto: a conexão voltou"); _controles.MostrarRecado("A conexão voltou", 2.5); _ = Pedir("voltou"); }
                    (_reabrir, geracao, seq) = (false, c.Geracao, -1);
                    // Se enquanto isso o filme mudou, o caminho normal abre o novo logo abaixo.
                    if (a.Filme == filme && c.Sessao is not null) { await Task.Delay(300); AbrirConvidado(c); continue; }
                }
                var novo = seq >= 0 && a.Seq != seq;
                seq = a.Seq;
                if (antes is not null && antes.Pausado != a.Pausado) pausou = DateTime.UtcNow;
                if (a.Filme != filme || a.Legenda != legenda)
                {
                    c.Sessao = await c.Cliente.Sessao(c.Parar.Token);
                    if (c.Sessao is null)
                    {
                        if (Tocando) { PausarLocal(true); _controles.MostrarRecado("Esperando escolherem outro filme", 5); }
                        await Task.Delay(1500, c.Parar.Token);
                        seq = -1;
                        continue;
                    }
                    if (c.Sessao.Filme != filme) { (filme, legenda) = (c.Sessao.Filme, -1); _audioConvidado = 0; AbrirConvidado(c); }
                    if (c.Sessao.Vivo is not null) legenda = c.Sessao.Legenda;
                    if (c.Sessao.Legenda != legenda) { legenda = c.Sessao.Legenda; await ReceberLegenda(c); }
                }
                if (!Tocando || _preparando || c.Sessao?.Vivo is not null) continue;
                if (a.Esperando is { } q && q != c.Nome) _controles.MostrarRecado($"Esperando {q} carregar", 5);
                if (!_avisouCarregando && a.Pausado != _pausado) PausarLocal(a.Pausado);
                Acertar(novo && antes is not null && Math.Abs(antes.Tempo - a.Tempo) > 6);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
            {
                if (_convidado != c) return;
                if (++falhas == 1) caiu = DateTime.UtcNow;
                if (falhas < 3) { await Task.Delay(700); continue; }
                // As perguntas atrasam quando o filme ocupa a conexão inteira. Se ele continua chegando, está tudo bem.
                if (_mpv is { } m && await Task.Run(() => m.LerNumero("cache-speed")) > 50_000) { falhas = 1; caiu = DateTime.UtcNow; continue; }
                if ((DateTime.UtcNow - caiu).TotalSeconds > Desiste)
                {
                    PararJunto();
                    Avisar("A conexão caiu e não voltou. Peça o link de novo quando a internet estabilizar.");
                    return;
                }
                if (falhas == 3) Log.Escrever("junto: a conexão caiu, tentando voltar");
                if (Tocando) _controles.MostrarRecado("A conexão caiu. Tentando voltar", 9);
                // Um caminho novo entre os dois computadores, com o mesmo convite.
                await c.Religar((DateTime.UtcNow - caiu).TotalSeconds > 40);
                await Task.Delay(500);
            }
        }
    }

    double _adianto;
    bool _buscando, _aprender;
    DateTime _assentou;

    /// <summary>
    /// Traz o filme para o ponto de quem convidou. O pulo leva um tempo diferente em cada computador,
    /// então a sobra do primeiro acerto vira adiantamento dos próximos. Só confere com o filme já assentado.
    /// </summary>
    void Acertar(bool pulou)
    {
        if (_avisouCarregando || _andamento is not { } a) return;
        var agora = DateTime.UtcNow;
        // O aviso de fim pode não vir se o pulo foi instantâneo.
        if (_buscando && (agora - _corrigido).TotalSeconds < 3) return;
        _buscando = false;
        var d = _tempo - Alvo;
        var parado = a.Pausado && _pausado;
        if ((agora - _corrigido).TotalSeconds < 0.4 || !pulou && (agora - _assentou).TotalSeconds < (parado ? 0.3 : 1.2)) return;
        if (_aprender && !parado) { _aprender = false; if (Math.Abs(d) < 3) _adianto = Math.Clamp(_adianto - d, 0, 3); }
        if (Math.Abs(d) <= (parado ? 0.04 : 0.35)) return;
        (_corrigido, _aprender) = (agora, !parado);
        Log.Escrever($"junto: acertou {d:0.00} s, adianto {_adianto:0.00}");
        if (_comprimido && Math.Abs(d) > 4) AbrirConvidado(_convidado!);
        else { _buscando = true; _mpv?.Comando("seek", Num(Alvo + (parado ? 0 : _adianto)), "absolute+exact"); }
    }

    void Assentou(bool buscando) { if (_buscando && !buscando) _assentou = DateTime.UtcNow; _buscando = buscando; }

    internal void AbrirConvidado(JuntoConvidado c)
    {
        if (c.Sessao is not { } s) return;
        if (s.Vivo is not null) { AbrirAoVivo(c); return; }
        try { _mpv ??= CriarMotor(); }
        catch (Exception e) when (e is DllNotFoundException or InvalidOperationException) { Falhar("O motor de vídeo não iniciou. Reinstale o Playnator."); return; }
        _qualidadeAtual = c.Qualidade;
        _comprimido = !_qualidadeAtual.EhOriginal;
        var inicio = Math.Max(0, Alvo);
        _abrindoConvidado = true;
        (_buscando, _aprender, _assentou) = (false, false, DateTime.UtcNow);
        _sessao++;
        _legendas.Parar();
        _caminho = null;
        _preparando = true;
        _tempo = _ultimo = inicio;
        _duracao = s.Duracao;
        Apresentar(s.Titulo, "Com " + s.Nome, null);
        PausarLocal(true);
        Carregando(true);
        var url = c.Cliente.Endereco(s, _qualidadeAtual, inicio, _audioConvidado > 0 ? _audioConvidado : s.Audio);
        var o = "cache=yes,demuxer-max-bytes=1500MiB,demuxer-max-back-bytes=200MiB,demuxer-readahead-secs=300,cache-pause-wait=5,network-timeout=30,access-references=no,ordered-chapters=no"
            + (_comprimido ? ",force-seekable=yes,rebase-start-time=no" : ",start=" + Num(inicio));
        _mpv.Comando("loadfile", url, "replace", "-1", o);
        Log.Escrever($"junto: abrindo em {inicio:0.0}, {_qualidadeAtual.Nome}");
    }

    /// <summary>Espera ter alguns segundos guardados antes de liberar quem convidou.</summary>
    async Task ComecarConvidado(int sessao)
    {
        if (AoVivo is not null) { _abrindoConvidado = false; PausarLocal(false); return; }
        for (var i = 0; i < 200 && sessao == _sessao && _convidado is not null; i++)
        {
            var (guardado, fim) = await Task.Run(() => (_mpv?.LerNumero("demuxer-cache-duration") ?? 0, _mpv?.Ler("demuxer-cache-idle") == "yes"));
            if (guardado > 4 || fim) break;
            await Task.Delay(100);
        }
        if (sessao != _sessao || _convidado is not { } c) return;
        _abrindoConvidado = false;
        Carregando(false);
        _controles.MostrarEstado($"Com {c.Sessao?.Nome}. {_qualidadeAtual.Nome}");
        await ReceberLegenda(c);
        if (_andamento is { } a) { if (!a.Pausado) PausarLocal(false); Acertar(true); }
    }

    void Carregando(bool v)
    {
        if (_convidado is null || v == _avisouCarregando) return;
        _avisouCarregando = v;
        _ = Pedir(v ? "carregando" : "pronto");
    }

    /// <summary>O mpv parou para encher a memória: quem convidou espera junto.</summary>
    void EsperandoRede(bool v)
    {
        if (_convidado is null || !Tocando || _preparando) return;
        if (AoVivo is not null) { if (v) _relogioVivo.Travou(); return; }
        Carregando(v);
        if (!v || _mpv is not { } m) return;
        var c = _convidado;
        var vez = ++_travadas;
        _ = Avisar();
        async Task Avisar()
        {
            var chegando = await Task.Run(() => m.LerNumero("cache-speed") * 8 / 1e6);
            if (_convidado != c) return;
            Apertou(chegando);
            if (vez is 3 or 8) _controles.MostrarRecado((PorQue(c) ?? "A conexão está oscilando") + ". No botão Assistir junto dá para ver o motivo", 7);
        }
    }

    // ---------- Por que travou ----------

    /// <summary>O que chegava na última vez que apertou. É o quanto a conexão leva de verdade.</summary>
    (double Mbps, DateTime Em) _aperto;
    void Apertou(double mbps) { if (double.IsFinite(mbps) && mbps > 0.2) _aperto = (mbps, DateTime.UtcNow); }

    Sinais Sinais(JuntoConvidado c, bool lento = false) => new(_andamento?.Aperto, c.Direto, lento,
        (DateTime.UtcNow - _aperto.Em).TotalMinutes < 3 ? _aperto.Mbps : c.Medida?.Velocidade ?? 0, c.Sessao is not { } s ? 0 : s.Vivo?.Teto ?? s.Media);

    /// <summary>O motivo em uma linha, só com o que já se sabe. Null quando os números não apontam ninguém.</summary>
    string? PorQue(JuntoConvidado c)
    {
        var g = Motivo.Achar(Sinais(c));
        return g == Gargalo.Nada ? null : Motivo.Curto(g, c.Sessao?.Nome ?? "quem convidou");
    }

    static readonly HttpClient HttpInternet = new() { Timeout = TimeSpan.FromSeconds(20) };
    bool _descobrindo;

    /// <summary>Procura o culpado e conta em palavras simples. Só mede a internet se o resto não explicar.</summary>
    internal async Task Descobrir()
    {
        if (_convidado is not { Sessao: { } s } c || _mpv is not { } m || _descobrindo) return;
        _descobrindo = true;
        var quadro = _controles.Processo;
        try
        {
            quadro.Fechar();
            quadro.PodeCancelar = false;
            quadro.Mostrar("Procurando o motivo", "Leva alguns segundos. O vídeo continua.", "Continuar vendo");
            Task<(double, double)> Ler() => Task.Run(() => (m.LerNumero("frame-drop-count") + m.LerNumero("decoder-frame-drop-count"), m.LerNumero("container-fps")));
            var (antes, _) = await Ler();
            await Task.Delay(2500, c.Parar.Token);
            var (depois, fps) = await Ler();
            var sinais = Sinais(c, depois - antes > (fps is > 0 and < 500 ? fps : 60) * 2.5 * 0.08);
            var g = Motivo.Achar(sinais);
            if (g == Gargalo.Internet)
            {
                quadro.Mostrar("Medindo a sua internet", "Leva alguns segundos. O vídeo pode engasgar um pouco agora.", "Continuar vendo");
                var minha = await Internet.Baixar(HttpInternet, c.Parar.Token);
                // O vídeo também ocupa a internet durante o teste.
                var junto = await Task.Run(() => m.LerNumero("cache-speed") * 8 / 1e6);
                if (minha > 0) g = Motivo.Achar(sinais = sinais with { Minha = minha + (double.IsFinite(junto) ? junto : 0) });
            }
            Log.Escrever($"motivo: {g}, aperto {sinais.Aperto}, direto {sinais.Direto}, lento {sinais.Lento}, chega {sinais.Entre:0.#}, precisa {sinais.Precisa:0.#}, internet {sinais.Minha:0.#} Mbps");
            if (_convidado == c && Tocando) quadro.Concluir(Motivo.Curto(g, s.Nome), Motivo.Longo(g, s.Nome, sinais));
        }
        catch (OperationCanceledException) { quadro.Fechar(); }
        finally { _descobrindo = false; quadro.PodeCancelar = true; }
    }

    async Task ReceberLegenda(JuntoConvidado c)
    {
        await _umaPorVez.WaitAsync();
        try
        {
            if (!Tocando || _mpv is not { } m || c.Sessao is not { } s) return;
            var sessao = _sessao;
            var b = s.TemLegenda ? await c.Cliente.Legenda(c.Parar.Token) : [];
            var arquivo = Path.Combine(Directory.CreateDirectory(Pastas.Arquivo("junto")).FullName, "legenda.srt");
            await File.WriteAllBytesAsync(arquivo, b);
            await Task.Run(() =>
            {
                var antigas = m.LerFaixas().Where(f => f.Tipo == "sub" && f.Externa).ToList();
                var usar = antigas.Any(f => f.Selecionada) || !_escolheuLegenda;
                foreach (var f in antigas) m.ComandoJa("sub-remove", f.Id.ToString());
                if (b.Length > 0 && sessao == _sessao) m.ComandoJa("sub-add", arquivo, usar ? "select" : "auto", "A mesma de " + s.Nome, "pt-BR");
            });
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { Log.Escrever("junto: legenda " + e.Message); }
        finally { _umaPorVez.Release(); }
    }

    internal void TrocarQualidade(double? taxa)
    {
        if (_convidado is not { } c) return;
        c.TaxaEscolhida = taxa;
        if (c.Qualidade != _qualidadeAtual) AbrirConvidado(c);
    }

    internal async Task TestarDeNovo()
    {
        if (_convidado is not { } c) return;
        // O teste ocupa a conexão inteira; o filme espera.
        await Pedir("pausar");
        await c.Medir(null);
        c.TaxaEscolhida = null;
        _controles.MostrarRecado($"{c.Medida!.Velocidade:0} Mbps. {c.Sugerida.Nome}", 5);
        if (c.Qualidade != _qualidadeAtual) AbrirConvidado(c);
        await Pedir("tocar");
    }

    IEnumerable<Controles.Item> MenuJunto()
    {
        if (AoVivo is { } vivo)
        {
            foreach (var i in MenuAoVivo(vivo)) yield return i;
        }
        else if (_convidado is { Sessao: { } s } c)
        {
            yield return new($"Automática: {c.Sugerida.Nome}", c.TaxaEscolhida is null, () => TrocarQualidade(null), c.Medida is { } m ? $"Conexão de {m.Velocidade:0} Mbps, medida em {m.Dia}. O filme usa {s.Media:0} Mbps" : null);
            yield return new("Original, sem compressão", c.TaxaEscolhida == 0, () => TrocarQualidade(0));
            foreach (var t in new[] { 80.0, 50, 30, 20, 12, 8, 5, 3 }.Where(t => t < s.Media))
                yield return new(Conexao.ComTaxa(t, s.Altura).Nome, c.TaxaEscolhida == t, () => TrocarQualidade(t));
            yield return new("Testar a conexão de novo", false, async () => { try { await TestarDeNovo(); } catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { _controles.MostrarRecado("O teste não terminou.", 4); } }, "Leva 9 segundos, com o filme pausado");
            yield return new("Por que está travando?", false, () => _ = Descobrir(), "Descobre se é a internet, o disco ou a placa de vídeo");
            yield return new("Sair da sessão", false, PararJunto);
        }
        else
        {
            yield return new(_anfitriao is null ? "Convidar alguém" : "Ver o link e quem está junto", false, MostrarJunto);
            if (_anfitriao is not null) yield return new("Encerrar para os outros", false, PararJunto, "O filme continua só para você");
        }
    }

    IEnumerable<Controles.Item>? AudiosDoConvidado() => _comprimido && _convidado?.Sessao is { Faixas: { } t } s
        ? t.Select(f => new Controles.Item(f.Nome, f.Indice == (_audioConvidado > 0 ? _audioConvidado : s.Audio), () => { _audioConvidado = f.Indice; AbrirConvidado(_convidado); }))
        : null;

    void PularPara(double t)
    {
        if (EhAoVivo()) return;
        t = Math.Max(0, t);
        if (_convidado is not null) _ = Pedir("pular", t);
        else _mpv?.Comando("seek", Num(t), "absolute+exact");
    }

    /// <summary>Chamado a cada mudança de tempo ou pausa: conta aos outros o que mudou.</summary>
    void ContarAosOutros(bool pausa)
    {
        if (_anfitriao is not { } a || !Tocando || _preparando || _transmitindo is not null) return;
        var pulou = Math.Abs(_tempo - _tempoAntes) > 1.5;
        _tempoAntes = _tempo;
        if (pausa || pulou) a.Servidor.Avisar(Parado, _pausadoPorEspera ? _carregando.FirstOrDefault() : null);
    }
}
