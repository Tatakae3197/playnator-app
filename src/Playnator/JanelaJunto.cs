using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Playnator.Core;

namespace Playnator;

/// <summary>Janela para convidar, ver quem entrou ou entrar com um link.</summary>
sealed class JanelaJunto : Window
{
    readonly MainWindow _j;
    readonly StackPanel _p = new() { Margin = new Thickness(32, 26, 32, 30) };
    string? _erro, _copiado;
    bool _ocupado, _naPorta, _qr;
    string? _internet;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    TextBlock? _estado;
    readonly System.Windows.Threading.DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(2) };

    public JanelaJunto(MainWindow j)
    {
        _j = j;
        Title = "Assistir junto";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Aparencia.Vestir(this);
        FontSize = 15;
        // Com o QR code a janela cresce: em tela pequena ela rola, e nunca passa da borda de baixo.
        MaxHeight = SystemParameters.WorkArea.Height - 16;
        Content = new ScrollViewer { Content = _p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        SizeChanged += (_, _) => Caber();
        _relogio.Tick += (_, _) => { if (_j.Transmitindo is { } t && _estado is not null) _estado.Text = t.Resumo(); };
        _relogio.Start();
        // Fechar a janela enquanto espera na porta é desistir.
        Closed += (_, _) => { _relogio.Stop(); if (_naPorta) _j.PararJunto(); };
        Atualizar();
    }

    void Caber()
    {
        var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (h == 0 || !Win.GetWindowRect(h, out var r)) return;
        var a = Win.AreaUtil(h);
        if (r.B > a.B) Win.SetWindowPos(h, 0, r.L, Math.Max(a.T, a.B - r.H), 0, 0, 1 | 4 | 0x10);
    }

    TextBlock Texto(string t, bool apagado = false, double tamanho = 15) =>
        Por(tamanho > 20 ? new TextBlock { Text = t, Style = Aparencia.Estilo("TituloGrande"), Margin = new Thickness(0, 0, 0, 12) }
            : new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = tamanho, LineHeight = tamanho * 1.45, Margin = new Thickness(0, 0, 0, 14), Foreground = Aparencia.Cor(apagado ? "Apagado" : "Texto") });
    T Por<T>(T e) where T : UIElement { _p.Children.Add(e); return e; }
    TextBox Campo(string valor, string nome, bool soLer = false)
    {
        var c = Por(new TextBox { Text = valor, IsReadOnly = soLer, Margin = new Thickness(0, 0, 0, 14) });
        System.Windows.Automation.AutomationProperties.SetName(c, nome);
        return c;
    }
    WrapPanel Botoes(params (string Texto, bool Cheio, Action Acao)[] l)
    {
        var w = Por(new WrapPanel());
        foreach (var (t, cheio, acao) in l)
        {
            var b = new Button { Content = t, Style = Aparencia.Estilo(cheio ? "Cheio" : "Leve"), Margin = new Thickness(0, 4, 10, 4), IsEnabled = !_ocupado };
            b.Click += (_, _) => acao();
            w.Children.Add(b);
        }
        return w;
    }

    static string DaAreaDeTransferencia()
    {
        try { var t = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : ""; return t.Length < 700 && (Convite.Ler(t) is not null || t.Contains(".trycloudflare.com/")) ? t : ""; }
        catch (System.Runtime.InteropServices.ExternalException) { return ""; }
    }

    internal void Copiar(string t)
    {
        try { Clipboard.SetDataObject(t, true); _copiado = t; }
        catch (System.Runtime.InteropServices.ExternalException) { _erro = "Não consegui copiar. Selecione o link e copie."; }
    }

    public void Atualizar()
    {
        if (_ocupado) return;
        _p.Children.Clear();
        if (_j.Convidado is { Sessao: not null }) { Entrou(); return; }
        if (_j.Anfitriao is { } a) Convidando(a);
        else Escolher();
        if (_erro is not null) { Texto(_erro).Foreground = Aparencia.Cor("Luz"); _erro = null; }
    }

    void Escolher()
    {
        Texto("Assistir junto", tamanho: 26);
        Texto("Seu nome", true).Margin = new Thickness(0, 0, 0, 5);
        var nome = Campo(_j.Preferencias.Nome, "Seu nome");
        nome.MaxLength = 30;
        void Nome() { if (nome.Text.Trim() != "") { _j.Preferencias.Nome = nome.Text.Trim(); _j.Preferencias.Salvar(); } }
        Botoes(("Convidar alguém", true, () => { Nome(); Convidar(); }));
        Texto("O arquivo do filme vai direto do seu computador para o da outra pessoa, na qualidade original.", true, 13.5).Margin = new Thickness(0, 6, 0, 22);
        Botoes(("Transmitir a tela", false, () => { Nome(); _j.EscolherTransmissao(); }));
        Texto("Para ver algo ao vivo com alguém: YouTube, jogo ou qualquer programa.", true, 13.5).Margin = new Thickness(0, 6, 0, 22);
        Texto("Recebeu um link?", true).Margin = new Thickness(0, 0, 0, 5);
        var link = Campo(DaAreaDeTransferencia(), "Link do convite");
        Botoes(("Entrar", false, () => { Nome(); Entrar(link.Text); }));
    }

    async void Convidar()
    {
        try
        {
            var t = _j.Convidar();
            Atualizar();
            await t;
            if (_j.Anfitriao is { } a && (a.Link ?? a.LinkDoApp) is { } l) Copiar(l);
            Atualizar();
        }
        catch (AvisoException e) { _erro = e.Message; Atualizar(); }
    }

    void Convidando(JuntoAnfitriao a)
    {
        var t = _j.Transmitindo;
        Texto(t is null ? "Convidar para assistir" : "Transmitindo " + t.Nome, tamanho: 26);
        if (t is not null) _estado = Texto(t.Resumo(), true);
        if (!a.Pronto || (a.Link ?? a.LinkDoApp) is not { } l) Texto("Criando o link. Leva uns 15 segundos.", true);
        else
        {
            var c = Campo(l, "Link do convite", true);
            c.GotKeyboardFocus += (_, _) => c.SelectAll();
            if (a.Link is not null && _copiado is not null && _copiado != l) Texto("O link para navegador saiu. Clique em Copiar. O anterior continua valendo no Playnator.");
            else Texto(a.Link is not null ? "Link copiado. No Mac, é só abrir no navegador. No Windows, a pessoa cola no Playnator dela."
                : a.Atrasado ? "Link copiado, para quem usa o Playnator. O link para navegador e celular está demorando a sair, às vezes leva alguns minutos. Ele aparece aqui sozinho."
                : "Link copiado, mas ele só abre no Playnator. O endereço para navegador não saiu; encerre e tente de novo se precisar dele.", true);
            if (_qr && a.Link is { } web) MostrarQr(web);
            foreach (var v in a.Portaria.Esperando)
            {
                Texto(v.Nome + " quer entrar.").Margin = new Thickness(0, 0, 0, 2);
                Botoes(("Deixar entrar", true, () => a.Portaria.Responder(v.Passe, true)), ("Recusar", false, () => a.Portaria.Responder(v.Passe, false))).Margin = new Thickness(0, 0, 0, 14);
            }
            var gente = a.Pessoas.ToList();
            Texto(gente.Count == 0 ? "Ninguém entrou ainda." : "Junto com você: " + string.Join(", ", gente));
            if (a.Servidor.Lugares < ServidorJunto.MaximoDeEnvios)
                Texto((a.Servidor.Lugares == 1 ? "Cabe só mais uma pessoa" : $"Cabem até {a.Servidor.Lugares} pessoas") + (t is null ? ", porque o disco deste filme não aguenta mais que isso sem engasgar." : ", porque este computador já está no limite."), true);
            if (!_j.Tocando && t is null) Texto("Escolha um filme na estante. Ele abre para todos.", true);
        }
        if (_internet is not null) Texto(_internet, true);
        Botoes([.. a.Pronto && (a.Link ?? a.LinkDoApp) is { } x ? new (string, bool, Action)[] { (_copiado == x ? "Copiar de novo" : "Copiar", true, () => { Copiar(x); Atualizar(); }) } : [],
            .. a.Pronto && a.Link is not null ? new (string, bool, Action)[] { (_qr ? "Esconder QR code" : "QR code", false, () => { _qr = !_qr; Atualizar(); }) } : [],
            .. a.Pronto ? new (string, bool, Action)[] { ("Testar a minha internet", false, () => _ = TestarInternet(a)) } : [], .. t is null ? [("Transmitir a tela", false, () => _j.EscolherTransmissao())] : new (string, bool, Action)[] { ("Trocar o que aparece", false, () => _j.EscolherTransmissao()) },
            (t is null ? "Encerrar" : "Parar de transmitir", false, () => { _j.PararJunto(); Atualizar(); })]);
        if (a.Pronto) Texto(a.Portaria.Fechada ? "Você recusou três pedidos, então ninguém novo pode pedir para entrar. Para chamar mais alguém, encerre e mande um link novo."
            : "Quem abre o link só entra depois que você deixar. O próximo convite terá outro link.", true, 13).Margin = new Thickness(0, 12, 0, 0);
    }

    bool _testando;
    /// <summary>Quanto a internet daqui envia, e para quantas pessoas isso dá.</summary>
    async Task TestarInternet(JuntoAnfitriao a)
    {
        if (_testando) return;
        _testando = true;
        _internet = "Testando a sua internet. Leva uns 5 segundos.";
        Atualizar();
        var (antes, t) = (a.Servidor.Enviados, System.Diagnostics.Stopwatch.StartNew());
        var v = await Internet.Enviar(Http, default);
        // O que já está indo para quem assiste também ocupa a internet.
        if (v > 0) v += (a.Servidor.Enviados - antes) * 8 / t.Elapsed.TotalSeconds / 1e6;
        Log.Escrever($"internet daqui envia {v:0.#} Mbps, o vídeo pede {_j.Precisa:0.#}");
        _internet = Motivo.Envio(v, _j.Precisa);
        _testando = false;
        if (_j.Anfitriao == a) Atualizar();
    }

    internal void ComQr() { _qr = true; Atualizar(); }

    /// <summary>O link para a câmera do celular.</summary>
    internal void MostrarQr(string link)
    {
        var q = CodigoQr.Criar(link);
        var n = q.GetLength(0);
        var pretos = new System.Windows.Media.StreamGeometry();
        using (var g = pretos.Open())
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    if (!q[y, x]) continue;
                    var ate = x;
                    while (ate < n && q[y, ate]) ate++;
                    g.BeginFigure(new Point(x + 4, y + 4), true, true);
                    g.PolyLineTo([new(ate + 4, y + 4), new(ate + 4, y + 5), new(x + 4, y + 5)], false, false);
                    x = ate;
                }
        var d = new System.Windows.Media.DrawingGroup();
        d.Children.Add(new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.White, null, new System.Windows.Media.RectangleGeometry(new Rect(0, 0, n + 8, n + 8))));
        d.Children.Add(new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.Black, null, pretos));
        var i = new Image { Source = new System.Windows.Media.DrawingImage(d), Width = (n + 8) * 4, Height = (n + 8) * 4, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
        System.Windows.Media.RenderOptions.SetEdgeMode(i, System.Windows.Media.EdgeMode.Aliased);
        System.Windows.Automation.AutomationProperties.SetName(i, "QR code do convite");
        Por(i);
        Texto("Aponte a câmera do celular. O convite abre no navegador.", true);
    }

    /// <summary>O link veio de fora, e qualquer página pode abrir um. Só entra se a pessoa confirmar.</summary>
    internal void Perguntar(string link)
    {
        if (_ocupado) return;
        _p.Children.Clear();
        Texto("Entrar nesta sessão?", tamanho: 26);
        Texto("Só entre se você conhece quem mandou o link. Quem convidou vai ver o seu nome, e os dois computadores se ligam direto um ao outro.", true);
        Texto("Seu nome", true).Margin = new Thickness(0, 0, 0, 5);
        var nome = Campo(_j.Preferencias.Nome, "Seu nome");
        nome.MaxLength = 30;
        Botoes(("Entrar", true, () =>
        {
            if (nome.Text.Trim() is { Length: > 0 } n) { _j.Preferencias.Nome = n; _j.Preferencias.Salvar(); }
            Entrar(link);
        }), ("Agora não", false, Atualizar));
    }

    internal async void Entrar(string link)
    {
        _p.Children.Clear();
        Texto("Assistir junto", tamanho: 26);
        var estado = Texto("Ligando os dois computadores.", true);
        var desistiu = false;
        Botoes(("Cancelar", false, () => { desistiu = true; _j.PararJunto(); }));
        _ocupado = _naPorta = true;
        try
        {
            var c = await _j.Entrar(link, () => estado.Text = "Tudo certo. Falta só quem convidou deixar você entrar.");
            _naPorta = false;
            if (c.Medida is null or { Velha: true }) await Medir(c, estado);
        }
        catch (Exception e) when (e is AvisoException or HttpRequestException or OperationCanceledException or IOException)
        {
            Log.Escrever("junto: " + e.Message);
            _j.PararJunto();
            _erro = desistiu ? null : e is AvisoException ? e.Message : "A conexão caiu. Tente de novo.";
        }
        _ocupado = _naPorta = false;
        Atualizar();
    }

    static Task Medir(JuntoConvidado c, TextBlock estado)
    {
        estado.Text = "Medindo a velocidade entre os dois computadores.";
        return c.Medir(v => estado.Dispatcher.BeginInvoke(() => estado.Text = $"Medindo a velocidade entre os dois computadores: {v:0} Mbps"));
    }

    void Entrou()
    {
        var c = _j.Convidado!;
        var s = c.Sessao!;
        Texto(s.Titulo, tamanho: 26);
        Texto($"{s.Nome} te convidou.");
        if (s.Vivo is { } v)
        {
            Texto($"Ao vivo, até {v.Altura}p, {v.Quadros:0} quadros por segundo{(v.Hdr ? ", HDR" : "")}. " + (c.Medida is { } w ? $"Conexão de {w.Velocidade:0} Mbps: vai em {c.Sugerida.Nome}." : ""), true);
            BotoesDeEntrada(c, Texto("", true, 13));
            return;
        }
        var estado = Texto((c.Medida is { } m ? $"Conexão de {m.Velocidade:0} Mbps, medida em {m.Dia}. O filme usa {s.Media:0} Mbps em média. " : "")
            + (c.Sugerida.EhOriginal ? "Vai no original, sem compressão." : $"Para não travar, vai comprimido em {c.Sugerida.Nome}."), true);
        BotoesDeEntrada(c, estado);
    }

    /// <summary>Cada um ajusta o seu som antes de começar, para ninguém levar um susto no fone.</summary>
    void Volume()
    {
        var d = Por(new DockPanel { Margin = new Thickness(0, 0, 0, 16) });
        var valor = new TextBlock { Width = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(valor, Dock.Right);
        var nome = new TextBlock { Text = "Seu volume", Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        var barra = new Slider { Maximum = 100, Value = _j.Preferencias.Volume, SmallChange = 1, LargeChange = 5, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(barra, "Seu volume");
        void Mostrar() => valor.Text = $"{barra.Value:0}%";
        barra.ValueChanged += (_, _) => { _j.DefinirVolume(Math.Round(barra.Value), false); Mostrar(); };
        Mostrar();
        d.Children.Add(valor); d.Children.Add(nome); d.Children.Add(barra);
        Texto("Só muda para você. Durante, use a barra embaixo do vídeo, as setas para cima e para baixo ou a roda do mouse.", true, 13);
    }

    void BotoesDeEntrada(JuntoConvidado c, TextBlock estado)
    {
        Volume();
        Botoes(("Assistir", true, () => { Close(); _j.AssistirConvidado(); }),
            ("Testar a conexão de novo", false, async () =>
            {
                _ocupado = true;
                try { await Medir(c, estado); }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { _erro = "O teste não terminou."; }
                _ocupado = false;
                Atualizar();
            }),
            ("Sair", false, () => { _j.PararJunto(); Atualizar(); }));
    }
}
