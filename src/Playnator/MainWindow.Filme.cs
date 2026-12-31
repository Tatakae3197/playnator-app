using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Playnator.Core;
using Windows.Media;

namespace Playnator;

/// <summary>O que cerca o filme aberto: nome e capa, capítulos, cenas na barra, foto, teclas de mídia e a janelinha.</summary>
public partial class MainWindow
{
    IReadOnlyList<Capitulo> _capitulos = [];
    Miniaturas? _miniaturas;
    Midia? _midia;
    bool _procurouMidia;

    // ---------- Nome e capa ----------

    /// <summary>O nome de verdade no lugar do nome do arquivo.</summary>
    void Apresentar(string caminho)
    {
        EsquecerCenas();
        var i = Estante_.Achar(caminho);
        var (nome, ano, _) = i is null ? Catalogo.Nome(caminho) : (i.Ficha.Nome, i.Ficha.Ano, false);
        Apresentar(nome, ano?.ToString() ?? "", i?.Ficha.Capa);
    }

    void Apresentar(string titulo, string detalhe, string? capa)
    {
        Title = titulo + " - Playnator";
        _controles.MostrarFilme(titulo, detalhe, null);
        var sessao = _sessao;
        if (capa is not null) _ = Capa();
        if (!_procurouMidia) { _procurouMidia = true; if (!SemSom) LigarMidia(); }
        _ = _midia?.Mostrar(titulo, detalhe, capa, true);
        async Task Capa() { if (await Imagens.Abrir(capa, 60) is { } b && sessao == _sessao) _controles.MostrarFilme(titulo, detalhe, b); }
    }

    void LigarMidia()
    {
        _midia = Midia.Criar(Handle);
        if (_midia is null) return;
        _midia.Pulou += t => Dispatcher.BeginInvoke(() => { if (Tocando) PularPara(t); });
        _midia.Apertou += b => Dispatcher.BeginInvoke(() =>
        {
            if (!Tocando) return;
            switch (b)
            {
                case SystemMediaTransportControlsButton.Play: if (_pausado) Pausar(); break;
                case SystemMediaTransportControlsButton.Pause: if (!_pausado) Pausar(); break;
                case SystemMediaTransportControlsButton.Stop: VoltarParaEstante(); break;
                case SystemMediaTransportControlsButton.Next: if (_capitulos.Count > 1) PularCapitulo(1); else Pular(10); break;
                case SystemMediaTransportControlsButton.Previous: if (_capitulos.Count > 1) PularCapitulo(-1); else Pular(-10); break;
                case SystemMediaTransportControlsButton.FastForward: Pular(10); break;
                case SystemMediaTransportControlsButton.Rewind: Pular(-10); break;
            }
        });
    }

    // ---------- Capítulos e cenas ----------

    async Task LerCapitulos()
    {
        if (_mpv is not { } m || AoVivo is not null) return;
        var sessao = _sessao;
        var l = await Task.Run(() =>
        {
            var n = m.LerNumero("chapter-list/count");
            var r = new List<Capitulo>();
            for (var i = 0; i < (double.IsNaN(n) ? 0 : n); i++)
                if (m.LerNumero($"chapter-list/{i}/time") is var t && double.IsFinite(t)) r.Add(new(Math.Max(0, t), Capitulos.Nome(i, m.Ler($"chapter-list/{i}/title"))));
            return r;
        });
        if (sessao != _sessao) return;
        _capitulos = l;
        _controles.MostrarCapitulos(l);
    }

    void PularCapitulo(int sentido)
    {
        if (!Tocando || EhAoVivo()) return;
        if (_capitulos.Count < 2) { _controles.MostrarRecado("Este filme não tem capítulos marcados"); return; }
        if (Capitulos.Vizinho(_capitulos, _convidado is null ? _tempo : Alvo, sentido) is not { } t) { _controles.MostrarRecado("Este é o último capítulo"); return; }
        PularPara(t);
        _controles.MostrarRecado(_capitulos[Math.Max(0, Capitulos.Em(_capitulos, t))].Nome);
    }

    async Task PrepararCenas(int sessao)
    {
        if (_caminho is not { } caminho || _mpv is not { } m) return;
        var hdr = await Task.Run(async () =>
        {
            // O formato da imagem só é conhecido depois do primeiro quadro.
            for (var i = 0; i < 40 && m.Ler("video-params/gamma") is null; i++) await Task.Delay(100);
            return m.Ler("video-params/gamma") is "pq" or "hlg";
        });
        if (sessao != _sessao || !Tocando || _duracao < 1) return;
        _miniaturas = new(caminho, _duracao, hdr);
        _miniaturas.Pronta += b => { if (sessao == _sessao) _controles.MostrarCena(b); };
    }

    void EsquecerCenas()
    {
        _miniaturas?.Dispose();
        _miniaturas = null;
        _capitulos = [];
        _controles?.MostrarCapitulos([]);
        _controles?.EsquecerCena();
    }

    internal Miniaturas? Cenas => _miniaturas;

    // ---------- Foto ----------

    static string PastaDeFotos => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Playnator");

    /// <summary>Guarda a cena do jeito que ela está no filme, sem os botões. Com legenda só se a pessoa pedir.</summary>
    internal async Task<string?> Fotografar(bool comLegenda = false)
    {
        if (!Tocando || _mpv is not { } m) return null;
        var nome = string.Concat(_controles.TituloFilme.Text.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)).Trim();
        var arquivo = "";
        try
        {
            Directory.CreateDirectory(PastaDeFotos);
            var base_ = Path.Combine(PastaDeFotos, $"{nome} {TimeSpan.FromSeconds(_tempo):h\\hmm\\mss\\s}");
            for (var i = 1; File.Exists(arquivo = base_ + (i > 1 ? $" {i}" : "") + ".png"); i++) { }
            await Task.Run(() => m.ComandoJa("screenshot-to-file", arquivo, comLegenda ? "subtitles" : "video"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Escrever("foto: " + e.Message); }
        var ok = File.Exists(arquivo);
        _controles.MostrarRecado(ok ? "Foto guardada em Imagens, Playnator" : "Não consegui guardar a foto", 2.5);
        return ok ? arquivo : null;
    }

    // ---------- Janelinha ----------

    internal bool EmJanelinha { get; private set; }
    Win.Posicao _antesDaJanelinha;
    nint _estiloDaJanela;
    double _proporcao = 16.0 / 9;

    internal void AlternarJanelinha()
    {
        if (!Tocando) return;
        if (EmJanelinha) { SairDaJanelinha(); return; }
        if (_telaCheia) SairTelaCheia();
        _controles.EsconderBarras();
        _antesDaJanelinha = new() { Tam = System.Runtime.InteropServices.Marshal.SizeOf<Win.Posicao>() };
        Win.GetWindowPlacement(Handle, ref _antesDaJanelinha);
        _estiloDaJanela = Win.GetWindowLongPtrW(Handle, -16);
        EmJanelinha = Video.Solta = true;
        (MinWidth, MinHeight) = (0, 0);
        Win.SetWindowLongPtrW(Handle, -16, _estiloDaJanela & ~(nint)(0x00C00000 | 0x00040000 | 0x01000000));
        Win.Cantos(Handle, true);
        if (_mpv?.LerNumero("video-params/aspect") is > 0.4 and < 4 and var p) _proporcao = p;
        var a = Win.AreaUtil(Handle);
        var escala = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var l = (int)Math.Clamp(_config.Janelinha is [var guardada, _, _] ? guardada : 520 * escala, 240 * escala, a.W * 0.8);
        var h = (int)(l / _proporcao);
        var folga = (int)(24 * escala);
        var (x, y) = _config.Janelinha is [_, var x0, var y0] && x0 >= a.L - l / 2 && x0 + l / 2 <= a.R && y0 >= a.T - h / 2 && y0 + h / 2 <= a.B ? (x0, y0) : (a.R - l - folga, a.B - h - folga);
        Win.SetWindowPos(Handle, -1, x, y, l, h, 0x20); // por cima de todas
        Dispatcher.BeginInvoke(() => _controles.Encaixar(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void SairDaJanelinha()
    {
        if (!EmJanelinha) return;
        if (Win.GetWindowRect(Handle, out var r)) _config.Janelinha = [r.W, r.L, r.T];
        _controles.EsconderBarras();
        EmJanelinha = Video.Solta = false;
        (MinWidth, MinHeight) = (820, 520);
        Win.Cantos(Handle, false);
        Win.SetWindowLongPtrW(Handle, -16, _estiloDaJanela);
        Win.SetWindowPos(Handle, -2, 0, 0, 0, 0, 0x20 | 1 | 2); // deixa de ficar por cima
        Win.SetWindowPlacement(Handle, ref _antesDaJanelinha);
        Dispatcher.BeginInvoke(() => _controles.Encaixar(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    internal void ArrastarJanela() { if (EmJanelinha) Win.Arrastar(Handle); }

    nint MensagensDaJanelinha(nint h, int msg, nint w, nint l, ref bool tratado)
    {
        if (!EmJanelinha) return 0;
        switch (msg)
        {
            case 0x84 when Win.Canto(h, l) is > 0 and var c: tratado = true; return c;
            case 0x214: // mudando de tamanho: mantém a proporção do filme
                var r = System.Runtime.InteropServices.Marshal.PtrToStructure<Win.Ret>(l);
                var borda = (int)w; // 1 esquerda, 2 direita, 3 alto, 4 alto-esquerda, 5 alto-direita, 6 baixo, 7 baixo-esquerda, 8 baixo-direita
                var minimo = (int)(200 * VisualTreeHelper.GetDpi(this).DpiScaleX);
                var largura = Math.Max(minimo, borda is 3 or 6 ? (int)(r.H * _proporcao) : r.W);
                if (borda is 1 or 4 or 7) r.L = r.R - largura; else r.R = r.L + largura;
                var altura = (int)(largura / _proporcao);
                if (borda is 3 or 4 or 5) r.T = r.B - altura; else r.B = r.T + altura;
                System.Runtime.InteropServices.Marshal.StructureToPtr(r, l, false);
                tratado = true;
                return 1;
        }
        return 0;
    }

    // ---------- Lugar da janela ----------

    /// <summary>Abre no mesmo lugar e tamanho da última vez, se aquele monitor ainda existir.</summary>
    void Posicionar()
    {
        if (_config.Janela is not [var x, var y, var l, var a, var cheia] || l < MinWidth || a < MinHeight) return;
        var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!v.Contains(new Point(x + l / 2, y + 20))) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (x, y, Math.Min(l, v.Width), Math.Min(a, v.Height));
        if (cheia == 1) WindowState = WindowState.Maximized;
    }

    void GuardarLugar()
    {
        SairDaJanelinha();
        SairTelaCheia();
        if (RestoreBounds is { IsEmpty: false } r) _config.Janela = [r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized ? 1 : 0];
    }
}
