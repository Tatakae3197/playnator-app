using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace Playnator;

/// <summary>
/// Cenas para a barra de tempo. Cada pedido abre só um quadro inteiro do arquivo, um por vez, e o mais novo passa na
/// frente. O que já foi visto fica na memória até o filme fechar.
/// </summary>
public sealed class Miniaturas(string arquivo, double duracao, bool hdr) : IDisposable
{
    /// <summary>Do HDR para a cor de uma tela comum, para a figura não sair lavada.</summary>
    public const string CorComum = "zscale=t=linear:npl=203,format=gbrpf32le,zscale=p=bt709,tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,";

    readonly Dictionary<int, BitmapSource?> _prontas = [];
    readonly CancellationTokenSource _parar = new();
    // Trezentas posições na barra bastam para não ver repetição, e o filme fica com o disco livre.
    readonly double _passo = Math.Max(5, duracao / 300);
    int _quer = -1;
    bool _rodando;
    int _falhas;

    /// <summary>Chamado na thread da interface quando a cena pedida por último fica pronta.</summary>
    public event Action<BitmapSource>? Pronta;

    /// <summary>A cena deste ponto, se já estiver na memória. Se não, ela é preparada e avisada depois.</summary>
    public BitmapSource? Pedir(double t)
    {
        var n = (int)(t / _passo);
        _quer = n;
        if (_prontas.TryGetValue(n, out var b)) return b;
        // Arquivo com defeito: cada tentativa leria gigabytes à toa.
        if (!_rodando && _falhas < 2) _ = Rodar();
        // Enquanto isso, a vizinha mais próxima já dá uma ideia.
        return Enumerable.Range(1, 3).SelectMany(d => new[] { n - d, n + d }).Select(x => _prontas.GetValueOrDefault(x)).FirstOrDefault(x => x is not null);
    }

    async Task Rodar()
    {
        _rodando = true;
        try
        {
            while (!_parar.IsCancellationRequested && _falhas < 2 && _quer >= 0 && !_prontas.ContainsKey(_quer))
            {
                var n = _quer;
                var b = await Task.Run(() => Fazer((n + 0.5) * _passo));
                _prontas[n] = b;
                _falhas = b is null ? _falhas + 1 : 0;
                if (n == _quer && b is not null && !_parar.IsCancellationRequested) Pronta?.Invoke(b);
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Escrever("miniatura: " + e.Message); }
        finally { _rodando = false; }
    }

    async Task<BitmapSource?> Fazer(double t)
    {
        // Sem este limite o ffmpeg leria dezenas de megabytes à procura das legendas do disco.
        string[] rapido = Path.GetExtension(arquivo).ToLowerInvariant() is ".mkv" or ".mp4" ? ["-probesize", "1000000", "-analyzeduration", "0"] : [];
        using var p = Processos.Abrir("ffmpeg.exe", ["-nostdin", "-v", "error", "-threads", "2", "-ss", t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), "-skip_frame", "nokey", "-noaccurate_seek", .. rapido, "-i", arquivo,
            "-map", "0:v:0", "-an", "-sn", "-frames:v", "1", "-vf", $"scale=480:-2,{(hdr ? CorComum : "")}format=yuvj420p", "-c:v", "mjpeg", "-q:v", "4", "-f", "image2pipe", "pipe:1"]);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(_parar.Token);
        limite.CancelAfter(4000);
        using var fim = limite.Token.Register(() => Processos.Matar(p));
        var erro = p.StandardError.ReadToEndAsync(CancellationToken.None);
        var m = new MemoryStream();
        await p.StandardOutput.BaseStream.CopyToAsync(m, CancellationToken.None);
        await p.WaitForExitAsync(CancellationToken.None);
        if (m.Length == 0) { if (!_parar.IsCancellationRequested) Log.Escrever("miniatura: " + Log.Curto(await erro)); return null; }
        return Imagens.DosBytes(m.ToArray(), 0);
    }

    public void Dispose() { _quer = -1; _parar.Cancel(); }
}
