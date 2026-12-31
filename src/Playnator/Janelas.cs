using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Playnator;

static class Win
{
    [StructLayout(LayoutKind.Sequential)] public struct Ret { public int L, T, R, B; public readonly int W => R - L; public readonly int H => B - T; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo { public int cb; public Ret Monitor, Area; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nome; }
    [StructLayout(LayoutKind.Sequential)] public struct Posicao { public int Tam, Flags, Mostrar, MinX, MinY, MaxX, MaxY; public Ret Normal; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Classe { public int cb, style; public nint proc; public int a, b; public nint inst, icon, cursor, brush; public string? menu; public string nome; public nint iconSm; }

    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint h, int f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint m, ref MonitorInfo i);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint z, int x, int y, int w, int a, int f);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint h, out Ret r);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint h, int i, nint v);
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(nint h, ref Posicao p);
    [DllImport("user32.dll")] public static extern bool SetWindowPlacement(nint h, ref Posicao p);
    [DllImport("user32.dll")] public static extern nint SetCursor(nint c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint LoadCursorW(nint i, nint n);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref Classe c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint CreateWindowExW(int ex, string classe, string? nome, int estilo, int x, int y, int w, int h, nint pai, nint menu, nint inst, nint p);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandleW(string? n);
    [DllImport("kernel32.dll")] static extern nint GetProcAddress(nint m, [MarshalAs(UnmanagedType.LPStr)] string n);
    [DllImport("gdi32.dll")] static extern nint GetStockObject(int i);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int t);

    public static readonly nint Seta = LoadCursorW(0, 32512);

    public static (string Dispositivo, Ret Area) Monitor(nint janela)
    {
        var i = new MonitorInfo { cb = Marshal.SizeOf<MonitorInfo>(), Nome = "" };
        GetMonitorInfoW(MonitorFromWindow(janela, 2), ref i);
        return (i.Nome, i.Monitor);
    }

    /// <summary>Barra de título escura e, no Windows 11, da mesma cor do app.</summary>
    public static void BarraEscura(nint h)
    {
        int v = 1, cor = 0x0C0A0A, borda = 0x26201F;
        DwmSetWindowAttribute(h, 20, ref v, 4);
        DwmSetWindowAttribute(h, 35, ref cor, 4);
        DwmSetWindowAttribute(h, 34, ref borda, 4);
    }

    /// <summary>Cantos arredondados na janelinha, que não tem moldura.</summary>
    public static void Cantos(nint h, bool redondos) { var v = redondos ? 2 : 0; DwmSetWindowAttribute(h, 33, ref v, 4); }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint SendMessageW(nint h, int m, nint w, nint l);
    /// <summary>Move a janela junto com o mouse, como se a pessoa segurasse a barra de título.</summary>
    public static void Arrastar(nint h) { ReleaseCapture(); SendMessageW(h, 0x112, 0xF012, 0); }

    /// <summary>Código do Windows para a beirada sob o mouse, ou 0 no meio da janela.</summary>
    public static int Canto(nint h, nint ponto)
    {
        if (!GetWindowRect(h, out var r)) return 0;
        const int b = 9;
        int x = (short)ponto, y = (short)(ponto >> 16);
        bool e = x < r.L + b, d = x >= r.R - b, c = y < r.T + b, f = y >= r.B - b;
        return c ? e ? 13 : d ? 14 : 12 : f ? e ? 16 : d ? 17 : 15 : e ? 10 : d ? 11 : 0;
    }

    /// <summary>Área útil do monitor, sem a barra de tarefas.</summary>
    public static Ret AreaUtil(nint janela)
    {
        var i = new MonitorInfo { cb = Marshal.SizeOf<MonitorInfo>(), Nome = "" };
        GetMonitorInfoW(MonitorFromWindow(janela, 2), ref i);
        return i.Area;
    }


    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint e);
    /// <summary>Segura o computador, e se preciso a tela, acordados. O filme sozinho já faz isso; aqui é para quem transmite.</summary>
    public static void Acordado(bool computador, bool tela) => SetThreadExecutionState(0x80000000 | (computador ? 1u : 0) | (tela ? 2u : 0));

    [StructLayout(LayoutKind.Sequential)] struct Ponto { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Ponto p);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Ponto p);
    [DllImport("user32.dll")] static extern bool IsChild(nint pai, nint h);
    public static nint Mouse() => GetCursorPos(out var p) ? (nint)((long)p.X << 32 | (uint)p.Y) : 0;
    public static bool MouseSobre(nint h) => GetCursorPos(out var p) && WindowFromPoint(p) is var w && (w == h || IsChild(h, w));

    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Ponto p, int f);
    /// <summary>Área útil do monitor onde está o mouse: é para lá que a pessoa está olhando.</summary>
    public static Ret AreaDoMouse()
    {
        GetCursorPos(out var p);
        var i = new MonitorInfo { cb = Marshal.SizeOf<MonitorInfo>(), Nome = "" };
        GetMonitorInfoW(MonitorFromPoint(p, 2), ref i);
        return i.Area;
    }

    /// <summary>A janela aceita clique, mas não toma o teclado do programa em uso nem entra no Alt+Tab.</summary>
    public static void SemTeclado(nint h) => SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80);

    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint h, uint a);
    static readonly bool Testando = Environment.GetCommandLineArgs().Any(a => a.StartsWith("--autoteste"));
    /// <summary>Quem assiste à transmissão da tela não vê esta janela. Só o autoteste precisa fotografá-la.</summary>
    public static void ForaDaCaptura(nint h) { if (!Testando) SetWindowDisplayAffinity(h, 0x11); }

    [StructLayout(LayoutKind.Sequential)] struct Pisca { public int cb; public nint h; public uint Como, Vezes, Ritmo; }
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref Pisca p);
    /// <summary>Pisca o botão na barra de tarefas até a pessoa olhar.</summary>
    public static void Chamar(nint h) { var p = new Pisca { cb = Marshal.SizeOf<Pisca>(), h = h, Como = 2 | 12, Vezes = 5 }; FlashWindowEx(ref p); }

    [DllImport("user32.dll")] static extern nint GetWindow(nint h, uint qual);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    /// <summary>
    /// O Windows põe na frente toda janela que acaba de aparecer. Os botões do filme precisam ficar logo acima dele,
    /// mas atrás das outras janelas do app, senão cobrem o X e os botões delas.
    /// </summary>
    public static void PorAtrasDasIrmas(nint h, nint dona)
    {
        for (var x = GetWindow(dona, 3); x != 0 && x != h; x = GetWindow(x, 3))
            if (GetWindow(x, 4) == dona && IsWindowVisible(x)) { SetWindowPos(h, x, 0, 0, 0, 0, 1 | 2 | 0x10); return; }
    }

    static bool _registrada;
    public static nint CriarJanelaDeVideo(nint pai)
    {
        var inst = GetModuleHandleW(null);
        if (!_registrada)
        {
            var c = new Classe
            {
                cb = Marshal.SizeOf<Classe>(), style = 8 /* aceita duplo clique */, nome = "PlaynatorVideo", inst = inst,
                proc = GetProcAddress(GetModuleHandleW("user32.dll"), "DefWindowProcW"), brush = GetStockObject(4) /* preto */, cursor = Seta,
            };
            RegisterClassExW(ref c);
            _registrada = true;
        }
        // Filha, visível, sem desenhar por cima das filhas.
        return CreateWindowExW(0, "PlaynatorVideo", null, 0x40000000 | 0x10000000 | 0x02000000 | 0x04000000, 0, 0, 1, 1, pai, 0, inst, 0);
    }
}

/// <summary>Janela nativa onde o mpv desenha. É ela que recebe o mouse durante o filme.</summary>
public sealed class JanelaDeVideo : HwndHost
{
    public event Action? Moveu, Clicou, DuploClique, Arrastou;
    public event Action<int>? Rolou;
    public bool EsconderCursor { get; set; }
    /// <summary>Na janelinha, a beirada do vídeo serve para mudar o tamanho, e o resto, para arrastar.</summary>
    public bool Solta { get; set; }
    nint _ultima = -1, _desceu = -1;

    protected override HandleRef BuildWindowCore(HandleRef pai) => new(this, Win.CriarJanelaDeVideo(pai.Handle));
    protected override void DestroyWindowCore(HandleRef h) => Win.DestroyWindow(h.Handle);

    protected override nint WndProc(nint h, int msg, nint w, nint l, ref bool tratado)
    {
        switch (msg)
        {
            // O Windows manda WM_MOUSEMOVE até quando é a janela que muda de lugar, como ao entrar na tela cheia.
            // Só conta quando o mouse anda mesmo, senão os botões apareceriam por cima do filme à toa.
            case 0x200:
                if (Win.Mouse() is var onde && onde != _ultima) { var primeira = _ultima == -1; _ultima = onde; if (!primeira) Moveu?.Invoke(); }
                if (Solta && _desceu != -1 && (w & 1) != 0 && Longe(l, _desceu)) { _desceu = -1; Arrastou?.Invoke(); }
                break;
            case 0x201: _desceu = l; break;
            case 0x202: if (_desceu != -1) { _desceu = -1; Clicou?.Invoke(); } tratado = true; break;
            // Deixa a janela de baixo responder: é ela que sabe mudar de tamanho.
            case 0x84 when Solta && Win.Canto(h, l) != 0: tratado = true; return -1;
            case 0x203: DuploClique?.Invoke(); tratado = true; break;
            case 0x20A: Rolou?.Invoke((short)((long)w >> 16)); tratado = true; break;
            case 0x20: Win.SetCursor(EsconderCursor ? 0 : Win.Seta); tratado = true; return 1;
        }
        return base.WndProc(h, msg, w, l, ref tratado);
    }

    static bool Longe(nint a, nint b) => Math.Abs((short)a - (short)b) + Math.Abs((short)(a >> 16) - (short)(b >> 16)) > 5;
}

/// <summary>O que toda janela do app tem em comum.</summary>
static class Aparencia
{
    static object R(string n) => Application.Current.FindResource(n);
    public static System.Windows.Media.Brush Cor(string n) => (System.Windows.Media.Brush)R(n);
    public static System.Windows.Media.FontFamily Letra(string n) => (System.Windows.Media.FontFamily)R(n);
    public static Style Estilo(string n) => (Style)R(n);

    public static void Vestir(Window w)
    {
        w.Background = Cor("Fundo");
        w.Foreground = Cor("Texto");
        w.FontFamily = Letra("Fonte");
        w.FontSize = 14;
        w.UseLayoutRounding = true;
        w.ShowInTaskbar = false;
        w.SourceInitialized += (_, _) => Win.BarraEscura(new WindowInteropHelper(w).Handle);
    }

    public static bool Anima => SystemParameters.ClientAreaAnimation;

    // Mostrar no meio de um sumiço cancela o sumiço.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, Contagem> Vez = new();
    sealed class Contagem { public int N; }

    /// <summary>Entra clareando. Quem desligou os efeitos no Windows vê na hora.</summary>
    public static void Mostrar(UIElement e, int ms = 180)
    {
        Vez.GetOrCreateValue(e).N++;
        if (e.Visibility == Visibility.Visible && e.Opacity == 1) return;
        e.Visibility = Visibility.Visible;
        e.BeginAnimation(UIElement.OpacityProperty, null);
        if (Anima) e.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
    }

    public static void Esconder(UIElement e, Action? depois = null, int ms = 140)
    {
        var vez = ++Vez.GetOrCreateValue(e).N;
        void Fim() { if (Vez.GetOrCreateValue(e).N != vez) return; e.Visibility = Visibility.Collapsed; e.BeginAnimation(UIElement.OpacityProperty, null); depois?.Invoke(); }
        if (!Anima || e.Visibility != Visibility.Visible) { Fim(); return; }
        var a = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(ms));
        a.Completed += (_, _) => Fim();
        e.BeginAnimation(UIElement.OpacityProperty, a);
    }
}
