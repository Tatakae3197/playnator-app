using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Playnator.Core;

namespace Playnator;

enum SomTransmitido { Programa, TudoMenosLigacao, Tudo, Nenhum }

/// <summary>Uma tela ou janela que pode ser transmitida.</summary>
sealed record Alvo(string Nome, string? Tela, nint Janela, int Largura, int Altura, int Hz, bool Hdr, int Processo);

/// <summary>Uma transmissão em andamento. Cada pessoa que assiste recebe a própria captura, na qualidade que a conexão dela aguenta.</summary>
sealed class Transmissor(Alvo alvo, int quadros, int altura, bool hdr, SomTransmitido som)
{
    sealed class Envio { public string Quem = "", Usando = "", Estado = ""; public int Atrasos, Presos; }
    readonly ConcurrentDictionary<int, Envio> _envios = new();
    int _falhas;

    public string Nome => alvo.Janela == 0 ? alvo.Nome.ToLowerInvariant() : alvo.Nome;
    /// <summary>A janela fechou, ou a captura não funciona neste computador.</summary>
    public event Action<string>? Acabou;
    /// <summary>A placa ou o processador não dão conta de mais ninguém além deste número.</summary>
    public event Action<int>? NoLimite;
    static readonly bool Teste = Environment.GetEnvironmentVariable("PLAYNATOR_TRANSMITIR_CPU") is not null;

    void Vigiar(Envio e, string estado)
    {
        // Quando a internet não leva o vídeo embora, a saída fica presa, e tudo atrasa junto. Isso não é a placa.
        var preso = Campo(estado, "preso") > 25;
        e.Presos = preso ? e.Presos + 1 : 0;
        // Da captura à saída, o normal é menos de 50 ms. Se passa muito disso e não volta, a placa está cheia.
        e.Atrasos = Campo(estado, "atraso") > 200 && !preso ? e.Atrasos + 1 : 0;
        if (e.Atrasos >= 3 && !Teste) NoLimite?.Invoke(Math.Max(1, _envios.Count));
    }

    /// <summary>O que está no limite deste lado para esta pessoa. A internet ela mesma percebe.</summary>
    public string? Aperto(string quem) => _envios.Values.Any(e => e.Quem == quem && e.Atrasos >= 3) ? "placa" : null;

    void Escolheu(Envio e)
    {
        if (!e.Usando.Contains(" lib") || Teste) return;
        // Sobrou só o processador: ou não há placa, ou ela chegou ao máximo de envios que o fabricante permite.
        NoLimite?.Invoke(Math.Max(1, _envios.Values.Count(x => x.Usando != "")));
    }

    public Transmissao Dados
    {
        get
        {
            var (l, a) = altura > 0 && alvo.Altura > altura ? (alvo.Largura * altura / Math.Max(1, alvo.Altura), altura) : (alvo.Largura, alvo.Altura);
            return new(quadros, l, a, alvo.Hdr && hdr, Transmissao.Taxa(l, a, quadros));
        }
    }

    public (Stream, IDisposable) Abrir(PedidoVivo p)
    {
        var d = Dados;
        // Quem assiste em H.265 ou H.264 precisa de mais banda para a mesma imagem; o transmissor sabe qual usou e corrige.
        var args = new List<string>
        {
            "--quadros", quadros.ToString(), "--mbps", Math.Min(p.Taxa, d.Teto).ToString("0.#", CultureInfo.InvariantCulture), "--codecs", p.Codecs, "--hdr", p.Hdr && d.Hdr ? "1" : "0",
            "--altura", (p.Altura > 0 ? altura > 0 ? Math.Min(altura, p.Altura) : p.Altura : altura).ToString(), "--som", som == SomTransmitido.Nenhum ? "nao" : p.Som,
        };
        if (alvo.Janela != 0) args.AddRange(["--janela", alvo.Janela.ToString()]); else args.AddRange(["--tela", alvo.Tela!]);
        if (som == SomTransmitido.Programa) args.AddRange(["--som-de", alvo.Processo.ToString()]);
        else if (som == SomTransmitido.TudoMenosLigacao && Telas.Ligacao() is { } l) args.AddRange(["--som-menos", l.Id.ToString()]);
        if (Teste) args.AddRange(["--processador", "1"]);
        Log.Escrever($"ao vivo: pedido de {p.Taxa:0.#} Mbps{(p.Altura > 0 ? $", {p.Altura}p" : "")}, {p.Codecs}, som {p.Som}, abertura {++_aberturas}");
        var proc = Processos.Abrir("transmissor.exe", args, urgente: true);
        var e = _envios[proc.Id] = new Envio { Quem = p.Quem };
        proc.ErrorDataReceived += (_, x) =>
        {
            if (x.Data is not { Length: > 0 } t) return;
            if (t.StartsWith("estado ")) { e.Estado = t[7..]; Vigiar(e, e.Estado); if (Interlocked.Increment(ref _anotados) % 15 == 1) Log.Escrever("ao vivo: " + t); return; }
            Log.Escrever("ao vivo: " + t);
            if (t.StartsWith("usando ")) { e.Usando = t[7..]; _falhas = 0; Escolheu(e); }
            else if (t == "fechou") Acabou?.Invoke("A janela que você transmitia foi fechada.");
            else if (t.StartsWith("erro ") && Interlocked.Increment(ref _falhas) >= 3) Acabou?.Invoke("Não consegui capturar a tela neste computador.");
        };
        proc.BeginErrorReadLine();
        return (proc.StandardOutput.BaseStream, new Fim(() => { _envios.TryRemove(proc.Id, out _); Processos.Matar(proc); proc.Dispose(); }));
    }
    int _anotados, _aberturas;
    sealed class Fim(Action a) : IDisposable { public void Dispose() => a(); }

    static double Campo(string t, string nome) => t.Split(' ').FirstOrDefault(x => x.StartsWith(nome + "=")) is { } x && double.TryParse(x[(nome.Length + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>Uma frase para a janela: o que está saindo agora.</summary>
    public string Resumo()
    {
        var d = Dados;
        var base_ = $"{d.Largura} x {d.Altura}, {quadros} quadros{(d.Hdr ? ", HDR" : "")}.";
        var l = _envios.Values.Where(e => e.Usando != "").Select(e =>
        {
            var p = e.Usando.Split(' ');
            var f = p[0] switch { "av1" => "AV1", "hevc" => "H.265", _ => "H.264" };
            return $"{(e.Quem == "" ? "Enviando" : e.Quem)}: {f}{(p[1].StartsWith("lib") ? " pelo processador" : "")}, {Campo(e.Estado, "quadros"):0} quadros por segundo, {Campo(e.Estado, "mbps"):0} Mbps."
                + (e.Atrasos >= 3 ? " A placa de vídeo daqui está no limite: use menos quadros ou uma resolução menor."
                : e.Presos >= 2 ? " A internet entre vocês não está dando conta, e a qualidade baixa sozinha." : "");
        }).ToList();
        return base_ + (l.Count > 0 ? "\n" + string.Join("\n", l) : "");
    }
    internal IEnumerable<string> Enviando => _envios.Values.Select(e => e.Usando + " | " + e.Estado);
}

/// <summary>Lista telas e janelas do Windows, com miniaturas.</summary>
static class Telas
{
    delegate bool ACada(nint h, nint l);
    [DllImport("user32")] static extern bool EnumWindows(ACada f, nint l);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, StringBuilder s, int n);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint h, out int p);
    [DllImport("user32")] static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32")] static extern bool GetWindowRect(nint h, out Ret r);
    [DllImport("user32")] static extern bool PrintWindow(nint h, nint dc, int f);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h, int a, out int v, int n);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint d);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint d, int w, int h);
    [DllImport("gdi32")] static extern nint SelectObject(nint d, nint o);
    [DllImport("gdi32")] static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] static extern bool DeleteDC(nint d);
    [DllImport("gdi32")] static extern int SetStretchBltMode(nint d, int m);
    [DllImport("gdi32")] static extern bool StretchBlt(nint d, int x, int y, int w, int h, nint o, int ox, int oy, int ow, int oh, int op);
    [StructLayout(LayoutKind.Sequential)] struct Ret { public int L, T, R, B; }

    static string Ler(Func<nint, StringBuilder, int, int> f, nint h) { var s = new StringBuilder(300); f(h, s, 300); return s.ToString(); }

    /// <summary>Telas ligadas agora: quem responde é o transmissor, que fala com a placa de vídeo.</summary>
    public static async Task<List<(Alvo Alvo, int X, int Y)>> Monitores()
    {
        var l = new List<(Alvo, int, int)>();
        try
        {
            using var p = Processos.Abrir("transmissor.exe", ["--consulta", "1"], urgente: true);
            var erro = p.StandardError.ReadToEndAsync();
            var t = await p.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(8));
            await erro;
            foreach (var x in t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.Split('|')).Where(x => x.Length == 7))
                l.Add((new($"Tela {l.Count + 1}", x[0], 0, int.Parse(x[3]), int.Parse(x[4]), int.Parse(x[5]), x[6] == "1", 0), int.Parse(x[1]), int.Parse(x[2])));
        }
        catch (Exception e) when (e is TimeoutException or IOException or FormatException or System.ComponentModel.Win32Exception) { Log.Escrever("telas: " + e.Message); }
        if (l.Count == 1) l[0] = (l[0].Item1 with { Nome = "Tela inteira" }, l[0].Item2, l[0].Item3);
        return l;
    }

    public static List<Alvo> Janelas(List<(Alvo Alvo, int X, int Y)> telas)
    {
        var l = new List<Alvo>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || (GetWindowLongPtrW(h, -20) & 0x80) != 0) return true;
            // Janelas de aplicativos suspensos existem, mas não aparecem.
            if (DwmGetWindowAttribute(h, 14, out var oculta, 4) == 0 && oculta != 0) return true;
            var nome = Ler(GetWindowTextW, h);
            GetWindowThreadProcessId(h, out var pid);
            if (nome == "" || pid == Environment.ProcessId || Ler(GetClassNameW, h) is "Progman" or "WorkerW" or "Shell_TrayWnd") return true;
            GetWindowRect(h, out var r);
            var (w, a) = (r.R - r.L, r.B - r.T);
            if (w < 200 || a < 150) return true;
            var tela = telas.FirstOrDefault(t => (r.L + r.R) / 2 >= t.X && (r.L + r.R) / 2 < t.X + t.Alvo.Largura && (r.T + r.B) / 2 >= t.Y && (r.T + r.B) / 2 < t.Y + t.Alvo.Altura).Alvo ?? telas.FirstOrDefault().Alvo;
            l.Add(new(nome, null, h, w, a, tela?.Hz ?? 60, tela?.Hdr ?? false, pid));
            return true;
        }, 0);
        return l;
    }

    /// <summary>Programa de ligação aberto. O som dele não vai junto, senão a pessoa ouviria a própria voz.</summary>
    public static Process? Ligacao()
    {
        foreach (var n in new[] { "Discord", "Janjanator", "DiscordCanary", "DiscordPTB", "ms-teams", "Zoom", "WhatsApp", "Telegram", "Skype" })
            // O primeiro a abrir é o pai dos outros.
            if (Process.GetProcessesByName(n).OrderBy(p => { try { return p.StartTime; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return DateTime.MaxValue; } }).FirstOrDefault() is { } p) return p;
        return null;
    }

    public static BitmapSource? Miniatura(Alvo a, int x, int y)
    {
        const int W = 320, H = 180;
        nint tela = GetDC(0), grande = 0, dg = 0, dp = CreateCompatibleDC(tela), pequena = CreateCompatibleBitmap(tela, W, H), antes = SelectObject(dp, pequena);
        try
        {
            var e = Math.Min((double)W / a.Largura, (double)H / a.Altura);
            var (w, h) = ((int)(a.Largura * e), (int)(a.Altura * e));
            SetStretchBltMode(dp, 4);
            if (a.Janela == 0) StretchBlt(dp, (W - w) / 2, (H - h) / 2, w, h, tela, x, y, a.Largura, a.Altura, 0xCC0020);
            else
            {
                dg = CreateCompatibleDC(tela); grande = CreateCompatibleBitmap(tela, a.Largura, a.Altura);
                var g = SelectObject(dg, grande);
                PrintWindow(a.Janela, dg, 2);
                StretchBlt(dp, (W - w) / 2, (H - h) / 2, w, h, dg, 0, 0, a.Largura, a.Altura, 0xCC0020);
                SelectObject(dg, g);
            }
            SelectObject(dp, antes);
            // O Windows deixa a transparência zerada; sem ela a imagem some.
            var b = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(pequena, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), System.Windows.Media.PixelFormats.Bgr32, null, 0);
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is COMException or ArgumentException) { return null; }
        finally { DeleteObject(pequena); if (grande != 0) DeleteObject(grande); if (dg != 0) DeleteDC(dg); DeleteDC(dp); ReleaseDC(0, tela); }
    }
}
