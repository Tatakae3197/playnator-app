using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using Playnator.Core;

namespace Playnator;

/// <summary>Transmitir a tela, e assistir à tela de outra pessoa.</summary>
public partial class MainWindow
{
    Transmissor? _transmitindo;
    internal Transmissor? Transmitindo => _transmitindo;

    // ---------- Quem transmite ----------

    /// <summary>Quem transmite pode ficar longe do mouse por horas: o computador e a tela não podem dormir no meio.</summary>
    void FicarAcordado() => Win.Acordado(_transmitindo is not null || _anfitriao is not null, _transmitindo is not null);

    void TransmitirClique(object s, RoutedEventArgs e) { if (_transmitindo is not null) MostrarJunto(); else EscolherTransmissao(); }

    internal void EscolherTransmissao()
    {
        if (_convidado is not null) { Falhar("Você está assistindo com alguém. Saia da sessão para transmitir."); return; }
        var w = new JanelaTransmitir(this) { Owner = this };
        if (w.ShowDialog() == true && w.Escolhido is { } t) _ = Transmitir(t);
    }

    internal async Task Transmitir(Transmissor t)
    {
        EsquecerTransmissao();
        _transmitindo = t;
        FicarAcordado();
        t.Acabou += motivo => Dispatcher.BeginInvoke(() => { if (_transmitindo == t) { PararJunto(); Avisar(motivo); } });
        BotaoTransmitir.Content = "Transmitindo";
        BotaoTransmitir.Style = (Style)FindResource("Cheio");
        var primeira = _anfitriao is null;
        try
        {
            var convite = primeira ? Convidar() : Task.CompletedTask;
            var a = _anfitriao!;
            a.Servidor.Transmitir = t.Abrir;
            // Ao vivo o disco não trabalha: quem limita é a placa de vídeo, e o transmissor avisa quando ela chega lá.
            (a.Servidor.Lugares, a.Servidor.LeituraMaxima) = (ServidorJunto.MaximoDeEnvios, 0);
            _ = EncerrarSozinha(a, t);
            t.NoLimite += n => Dispatcher.BeginInvoke(() =>
            {
                if (_anfitriao != a || _transmitindo != t || n >= a.Servidor.Lugares) return;
                a.Servidor.Lugares = n;
                a.Servidor.PorqueCheio = $"Não cabe mais gente: o computador de {_config.Nome} já está no limite.";
                Log.Escrever($"ao vivo: no limite com {n} pessoas");
                _janelaJunto?.Atualizar();
            });
            var d = t.Dados;
            a.Servidor.Trocar(new Sessao(Sessao.AoVivo, _config.Id, _config.Nome, ++_filmeJunto, "Ao vivo de " + _config.Nome, 0, 0, d.Altura, 0, false, 0, Vivo: d), null);
            a.Servidor.Avisar(false, null);
            Log.Escrever($"ao vivo: transmitindo {d}");
            MostrarJunto();
            _janelaJunto!.Atualizar();
            await convite;
            if (_anfitriao == a && primeira && (a.Link ?? a.LinkDoApp) is { } l) _janelaJunto?.Copiar(l);
            _janelaJunto?.Atualizar();
        }
        catch (AvisoException e) { PararJunto(); Avisar(e.Message); }
    }

    /// <summary>Uma transmissão esquecida deixaria a tela à disposição de quem ainda tem o link.</summary>
    async Task EncerrarSozinha(JuntoAnfitriao a, Transmissor t)
    {
        for (var desde = DateTime.UtcNow; _anfitriao == a && _transmitindo == t; await Task.Delay(30_000))
        {
            if (a.Pessoas.Any()) desde = DateTime.UtcNow;
            if ((DateTime.UtcNow - desde).TotalMinutes < 30) continue;
            Log.Escrever("ao vivo: encerrada, ninguém assistia");
            PararJunto();
            _janelaJunto?.Atualizar();
            Avisar("Ninguém assistia há 30 minutos, então a transmissão foi encerrada.");
            return;
        }
    }

    void EsquecerTransmissao()
    {
        if (_transmitindo is null) return;
        _transmitindo = null;
        FicarAcordado();
        _anfitriao?.Servidor.Trocar(null, null);
        BotaoTransmitir.Content = "Transmitir tela";
        BotaoTransmitir.Style = (Style)FindResource("Leve");
    }

    // ---------- Quem assiste ----------

    Transmissao? AoVivo => _convidado?.Sessao?.Vivo;
    RelogioVivo _relogioVivo = new();
    double _reducao = 1;
    int _quedas;
    DateTime _abriuVivo;

    bool EhAoVivo()
    {
        if (AoVivo is null) return false;
        _controles.MostrarRecado("É ao vivo: não dá para pausar nem voltar", 2.5);
        return true;
    }

    void AbrirAoVivo(JuntoConvidado c)
    {
        if (c.Sessao is not { Vivo: { } v } s) return;
        try { _mpv ??= CriarMotor(); }
        catch (Exception e) when (e is DllNotFoundException or InvalidOperationException) { Falhar("O motor de vídeo não iniciou. Reinstale o Playnator."); return; }
        var q = c.Qualidade;
        if (_reducao < 1) q = Conexao.ComTaxa(Math.Max(2, q.Taxa * _reducao), v.Altura);
        _qualidadeAtual = q;
        _comprimido = false;
        _abrindoConvidado = true;
        _legendas.Parar();
        _caminho = null;
        _preparando = !Tocando;
        (_tempo, _duracao) = (0, 0);
        _abriuVivo = DateTime.UtcNow;
        var sessao = ++_sessao;
        Apresentar(s.Titulo, "", null);
        _relogioVivo = new(Math.Max(0.25, (c.Medida?.Ida ?? 0) + 0.2));
        _ = Abrir();
        async Task Abrir()
        {
            var dev = Win.Monitor(Handle).Dispositivo;
            var hdr = v.Hdr && (await Telas.Monitores()).Any(t => t.Alvo.Tela == dev && t.Alvo.Hdr);
            if (sessao != _sessao || _mpv is not { } m) return;
            // Guarda o mínimo e começa no primeiro quadro que chegar.
            var o = "cache=yes,cache-pause=yes,cache-pause-initial=yes,cache-pause-wait=" + Num(_relogioVivo.Alvo) + ",demuxer-readahead-secs=20,demuxer-max-bytes=200MiB,demuxer-max-back-bytes=20MiB"
                + ",demuxer-lavf-probesize=65536,demuxer-lavf-analyzeduration=0.1,demuxer-lavf-o-add=fflags=+nobuffer,video-sync=audio,interpolation=no,audio-pitch-correction=no,audio-buffer=0.1,network-timeout=20,start=none,sid=no,access-references=no";
            var url = c.Cliente.Vivo(s, q, _config.SemAv1 ? "hevc,avc" : "av1,hevc,avc", hdr, sessao);
            m.Comando("loadfile", url, "replace", "-1", o);
            Log.Escrever($"ao vivo: abrindo, {q.Nome}, hdr {hdr}");
            await Acompanhar(c, sessao, url);
        }
    }

    /// <summary>Fica perto do ao vivo e baixa a qualidade se a conexão não estiver dando conta.</summary>
    async Task Acompanhar(JuntoConvidado c, int sessao, string url)
    {
        var relogio = Stopwatch.StartNew();
        var (velocidade, conferiu, pulou, comecou, vazao) = (1.0, false, -9.0, false, 0.0);
        while (sessao == _sessao && _convidado == c)
        {
            await Task.Delay(100);
            if (_mpv is not { } m || !Tocando || _preparando) continue;
            // Ao reabrir, o motor ainda pode responder com os números do fluxo anterior: eles não valem para este.
            var (de, fim, tempo, parado, chegando) = await Task.Run(() => (m.Ler("path"), m.LerNumero("demuxer-cache-time"), m.LerNumero("time-pos"), m.Ler("paused-for-cache") == "yes", m.LerNumero("cache-speed") * 8 / 1e6));
            if (sessao != _sessao || de != url || !double.IsFinite(fim) || !double.IsFinite(tempo)) continue;
            if (!comecou) { comecou = true; relogio.Restart(); _abriuVivo = DateTime.UtcNow; continue; }
            var (v, salto, baixar) = _relogioVivo.Passo(relogio.Elapsed.TotalSeconds, fim, tempo, parado);
            if (chegando > 0) vazao = vazao * 0.95 + chegando * 0.05;
            // Se nem pulando alcança, quem está lento é este computador: insistir só congelaria a imagem.
            if (salto is { } x && relogio.Elapsed.TotalSeconds - pulou > 4) { pulou = relogio.Elapsed.TotalSeconds; m.Comando("seek", Num(x), "absolute+exact"); await Task.Delay(400); continue; }
            if (v != velocidade) m.Definir("speed", Num(velocidade = v));
            // Uma troca seguida da outra seria pior que a conexão ruim: espera ver o efeito da anterior.
            if (baixar && _qualidadeAtual.Taxa > 3 && (DateTime.UtcNow - _baixouEm).TotalSeconds > 20)
            {
                var nova = Transmissao.Baixar(_qualidadeAtual.Taxa, vazao);
                Log.Escrever($"ao vivo: a conexão apertou, chegando {vazao:0.#} Mbps, guardado {fim - tempo:0.00} s, de {_qualidadeAtual.Taxa:0.#} para {nova:0.#} Mbps");
                _reducao = nova / Math.Max(1, c.Qualidade.Taxa);
                (_baixouEm, _calma) = (DateTime.UtcNow, (DateTime.UtcNow - _subiuEm).TotalSeconds < 40 ? 15 : 2);
                Apertou(vazao);
                _controles.MostrarRecado(PorQue(c) is { } porque ? porque + ". Baixando um pouco a qualidade" : "A conexão apertou. Baixando um pouco a qualidade", 5);
                AbrirAoVivo(c);
                return;
            }
            // Passou o aperto: tenta subir um degrau. Se não couber, só tenta de novo bem depois.
            if (_reducao < 1 && Math.Min((DateTime.UtcNow - _baixouEm).TotalMinutes, (DateTime.UtcNow - _subiuEm).TotalMinutes) > _calma && !parado && fim - tempo > _relogioVivo.Alvo * 0.7)
            {
                (_reducao, _subiuEm) = (Math.Min(1, _reducao / 0.6), DateTime.UtcNow);
                Log.Escrever($"ao vivo: tentando subir para {_reducao:0.00}");
                AbrirAoVivo(c);
                return;
            }
            if (!conferiu && (DateTime.UtcNow - _abriuVivo).TotalSeconds > 4)
            {
                conferiu = true;
                _quedas = 0;
                var (hw, codec) = await Task.Run(() => (m.Ler("hwdec-current"), m.Ler("video-format")));
                Log.Escrever($"ao vivo: recebendo {codec}, decodificação {hw}, guardado {fim - tempo:0.00} s");
                // Sem AV1 na placa, em resolução alta o processador não acompanha: H.265 resolve.
                if (codec == "av1" && hw is null or "" or "no" && AoVivo is { } d && d.Largura * (double)d.Altura * d.Quadros > 1.3e8 && !_config.SemAv1) { _config.SemAv1 = true; _config.Salvar(); AbrirAoVivo(c); return; }
            }
        }
    }

    DateTime _baixouEm, _subiuEm;
    /// <summary>Minutos sem aperto antes de tentar uma qualidade maior.</summary>
    double _calma = 2;

    /// <summary>O fluxo acabou: ou a janela mudou de tamanho, ou a transmissão terminou.</summary>
    async Task VoltarAoVivo()
    {
        if (_convidado is not { } c || c.Parar.IsCancellationRequested) return;
        var filme = c.Sessao?.Filme;
        _sessao++;
        await Task.Delay(Math.Min(3000, 200 + 400 * _quedas++));
        if (_convidado != c || c.Sessao is not { Vivo: not null } s || s.Filme != filme) return;
        try { if (await c.Cliente.Sessao(c.Parar.Token) is { Vivo: not null } nova && nova.Filme == filme) { if (_quedas < 12) { AbrirAoVivo(c); return; } } }
        // Sem resposta, a queda é da conexão: quem cuida de voltar é o Seguir.
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { if (_convidado == c) _reabrir = true; return; }
        if (_convidado != c) return;
        PararJunto();
        Avisar("A transmissão terminou.");
    }

    IEnumerable<Controles.Item> MenuAoVivo(Transmissao v)
    {
        var c = _convidado!;
        void Trocar(double? t) { c.TaxaEscolhida = t; _reducao = 1; AbrirAoVivo(c); }
        yield return new("Automática: " + c.Sugerida.Nome, c.TaxaEscolhida is null, () => Trocar(null), c.Medida is { } m ? $"Conexão de {m.Velocidade:0} Mbps, medida em {m.Dia}" : null);
        foreach (var t in new[] { v.Teto, 80.0, 50, 30, 20, 12, 8, 5 }.Where(t => t <= v.Teto).Distinct()) yield return new(Conexao.ComTaxa(t, v.Altura).Nome + (t == v.Teto ? ", máxima" : ""), c.TaxaEscolhida == t, () => Trocar(t));
        yield return new("Por que está travando?", false, () => _ = Descobrir(), "Descobre se é a internet, o disco ou a placa de vídeo");
        yield return new("Sair da transmissão", false, PararJunto);
    }
}
