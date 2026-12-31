using System.IO;
using Windows.Media;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Playnator;

/// <summary>Teclas de mídia do teclado e do fone, e o painel do Windows com a capa e o nome do filme.</summary>
sealed class Midia : IDisposable
{
    readonly SystemMediaTransportControls _c;
    public event Action<SystemMediaTransportControlsButton>? Apertou;
    public event Action<double>? Pulou;
    DateTime _contado;

    Midia(nint janela)
    {
        _c = SystemMediaTransportControlsInterop.GetForWindow(janela);
        _c.IsPlayEnabled = _c.IsPauseEnabled = _c.IsStopEnabled = _c.IsRewindEnabled = _c.IsFastForwardEnabled = true;
        _c.ButtonPressed += (_, e) => Apertou?.Invoke(e.Button);
        _c.PlaybackPositionChangeRequested += (_, e) => Pulou?.Invoke(e.RequestedPlaybackPosition.TotalSeconds);
        _c.IsEnabled = false;
    }

    /// <summary>Null em Windows sem esse painel. O filme não depende dele.</summary>
    public static Midia? Criar(nint janela)
    {
        try { return new(janela); }
        catch (Exception e) { Log.Escrever("teclas de mídia: " + e.Message); return null; }
    }

    public async Task Mostrar(string titulo, string detalhe, string? capa, bool capitulos)
    {
        try
        {
            _c.IsEnabled = true;
            _c.IsNextEnabled = _c.IsPreviousEnabled = capitulos;
            var d = _c.DisplayUpdater;
            d.ClearAll();
            d.Type = MediaPlaybackType.Video;
            d.VideoProperties.Title = titulo;
            d.VideoProperties.Subtitle = detalhe;
            if (capa is not null && File.Exists(Path.Combine(Imagens.Pasta, capa)))
                d.Thumbnail = RandomAccessStreamReference.CreateFromFile(await StorageFile.GetFileFromPathAsync(Path.Combine(Imagens.Pasta, capa)));
            d.Update();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException) { Log.Escrever("teclas de mídia: " + e.Message); }
    }

    public void Andamento(bool pausado, double posicao, double duracao, bool agora)
    {
        if (!agora && (DateTime.UtcNow - _contado).TotalSeconds < 5) return;
        _contado = DateTime.UtcNow;
        try
        {
            _c.PlaybackStatus = pausado ? MediaPlaybackStatus.Paused : MediaPlaybackStatus.Playing;
            if (duracao > 0) _c.UpdateTimelineProperties(new() { StartTime = TimeSpan.Zero, MinSeekTime = TimeSpan.Zero, Position = TimeSpan.FromSeconds(Math.Clamp(posicao, 0, duracao)), MaxSeekTime = TimeSpan.FromSeconds(duracao), EndTime = TimeSpan.FromSeconds(duracao) });
        }
        catch (System.Runtime.InteropServices.COMException e) { Log.Escrever("teclas de mídia: " + e.Message); }
    }

    public void Fechar()
    {
        try { _c.PlaybackStatus = MediaPlaybackStatus.Closed; _c.DisplayUpdater.ClearAll(); _c.DisplayUpdater.Update(); _c.IsEnabled = false; }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    public void Dispose() => Fechar();
}
