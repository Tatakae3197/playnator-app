using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Playnator;

/// <summary>Confere com o mouse de verdade: em janela ele nunca some, e os botões do filme nunca cobrem as outras janelas do app.</summary>
sealed partial class Autoteste
{
    [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern nint GetCursor();
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Pt p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint h, uint qual);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, nint e);

    // O cursor que o app escolheu. GetCursorInfo não serve: numa máquina sem mouse ele responde sempre que não há cursor.
    static bool CursorSumido() => GetCursor() == 0;

    async Task Mouse(string filme)
    {
        var falhas = new List<string>();
        Win.SetCursor(0);
        var some = CursorSumido();
        Win.SetCursor(Win.Seta);
        if (!some || CursorSumido()) throw new InvalidOperationException("Não dá para medir o cursor nesta máquina.");
        Win.GetWindowRect(j.Video.Handle, out var v);
        int cx = v.L + v.W / 2, cy = v.T + v.H / 2;
        async Task Andar(int x, int y) { for (var i = 6; i >= 0; i--) { SetCursorPos(x + i * 7, y + i * 5); await Task.Delay(40); } }

        await Andar(cx, cy);
        _r["mouseAoAndar"] = CursorSumido() ? "sumido" : "visível";
        if (CursorSumido()) falhas.Add("o mouse some ao andar sobre o filme");
        await Task.Delay(4500);
        _r["mouseParadoNaJanela"] = CursorSumido() ? "sumido" : "visível";
        if (CursorSumido()) falhas.Add("o mouse parado some com o filme em janela");

        // Abrir um filme com o mouse andando em cima dele.
        j.Abrir(filme);
        var (vezes, sumidas) = (0, 0);
        for (var i = 0; i < 70; i++)
        {
            SetCursorPos(cx + i % 2 * 9, cy + i % 3 * 9);
            await Task.Delay(50);
            if (!j.Tocando || !j.Sobreposicao.BarrasVisiveis) continue;
            vezes++;
            if (CursorSumido()) sumidas++;
        }
        _r["mouseAoAbrir"] = $"sumido em {sumidas} de {vezes}, com os botões na tela";
        if (sumidas > 0) falhas.Add("o mouse some ao abrir o filme");

        // A janela do assistir junto fica na frente dos botões, mesmo quando eles voltam.
        await Esperar(() => j.Tocando && j.Motor!.LerNumero("time-pos") > 0.5, "o filme abrir de novo");
        j.MostrarJunto();
        await Task.Delay(500);
        var w = j.OwnedWindows.OfType<JanelaJunto>().Single();
        var h = new WindowInteropHelper(w).Handle;
        j.Sobreposicao.EsconderBarras();
        await Task.Delay(300);
        await Andar(v.L + 60, cy);
        Win.GetWindowRect(h, out var r);
        var cobertos = 0;
        for (var y = r.T + 12; y < r.B - 12; y += 12)
            for (var x = r.L + 12; x < r.R - 12; x += 12)
                if (GetAncestor(WindowFromPoint(new() { X = x, Y = y }), 2) != h) cobertos++;
        _r["pontosCobertos"] = cobertos;
        await Foto("32-junto-na-frente");
        if (!j.Sobreposicao.BarrasVisiveis) falhas.Add("os botões não voltaram com o mouse");
        if (cobertos > 0) falhas.Add($"os botões do filme cobrem a janela em {cobertos} pontos");

        // Fechar no X, como a pessoa faz.
        await Andar(r.R - 28, r.T + 10);
        if (CursorSumido()) falhas.Add("o mouse some em cima do X");
        // De fora da linha da tela: com o X apertado, o Windows só devolve a vez ao app quando o botão sobe.
        await Task.Run(() => { mouse_event(2, 0, 0, 0, 0); Thread.Sleep(60); mouse_event(4, 0, 0, 0, 0); });
        await Task.Delay(700);
        _r["fechouNoX"] = !j.OwnedWindows.OfType<JanelaJunto>().Any();
        if (j.OwnedWindows.OfType<JanelaJunto>().Any()) falhas.Add("o X não fechou a janela");

        // Na tela cheia, parado, ele some junto com os botões, e volta ao andar.
        j.Motor!.Comando("seek", "1", "absolute");
        Tecla(System.Windows.Input.Key.F);
        await Esperar(() => j.EmTelaCheia, "a tela cheia do teste do mouse");
        await Task.Delay(500);
        await Andar(cx, cy);
        if (CursorSumido()) falhas.Add("o mouse não volta ao andar na tela cheia");
        await Task.Delay(5000);
        _r["mouseParadoNaTelaCheia"] = CursorSumido() ? "sumido" : "visível";
        if (!CursorSumido()) falhas.Add("o mouse parado não some na tela cheia");
        Tecla(System.Windows.Input.Key.F);
        await Esperar(() => !j.EmTelaCheia, "sair da tela cheia no teste do mouse");
        if (CursorSumido()) falhas.Add("o mouse não volta ao sair da tela cheia");
        SetCursorPos(2, 2);
        j.Motor!.Comando("seek", "1", "absolute");
        await Task.Delay(800);
        _r["mouse"] = falhas.ToArray();
        if (falhas.Count > 0) throw new InvalidOperationException("Mouse: " + string.Join("; ", falhas));
    }
}
