using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnator.Core;

namespace Playnator;

/// <summary>
/// O fundo de uma tela: a imagem do filme e a cor que ela joga na sala, pintadas de uma vez no tamanho exato da janela.
/// Troca de filme clareando, e refaz a pintura quando a janela muda de tamanho.
/// </summary>
public sealed class Fundo : Grid
{
    /// <summary>Marrom de luz acesa, para quando ainda não há filme.</summary>
    public static readonly Color Padrao = Color.FromRgb(0x5A, 0x43, 0x26);

    readonly DispatcherTimer _refazer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    BitmapSource? _foto;
    Color _luz;
    bool _tem;
    int _vez;

    public Receita Receita { get; set; } = Receita.Sala;
    /// <summary>Altura que a imagem ocupa, a partir do alto. Zero é a tela inteira.</summary>
    public double Area { get; set; }

    public Fundo()
    {
        (IsHitTestVisible, ClipToBounds) = (false, true);
        _refazer.Tick += (_, _) => { _refazer.Stop(); _ = Pintar(false); };
        SizeChanged += (_, _) => { if (!_tem) return; _refazer.Stop(); _refazer.Start(); };
    }

    public bool Vazio => !_tem;

    public Task Mostrar(BitmapSource? foto, Color luz)
    {
        (_foto, _luz, _tem) = (foto, luz, true);
        return Pintar(true);
    }

    public void Limpar()
    {
        _vez++;
        (_foto, _tem) = (null, false);
        Children.Clear();
    }

    async Task Pintar(bool clareando)
    {
        var vez = ++_vez;
        // Tela ainda fechada: pinta quando ela ganhar tamanho.
        if (!_tem || ActualWidth < 1 || ActualHeight < 1) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var (l, a) = ((int)Math.Round(ActualWidth * dpi.DpiScaleX), (int)Math.Round(ActualHeight * dpi.DpiScaleY));
        var area = Area > 0 ? (int)Math.Min(a, Area * dpi.DpiScaleY) : a;
        var (foto, luz, receita) = (_foto, _luz, Receita);
        var pronta = await Task.Run(() =>
        {
            byte[]? p = null;
            if (foto is not null)
            {
                var f = new FormatConvertedBitmap(foto, PixelFormats.Bgr32, null, 0);
                p = new byte[f.PixelWidth * f.PixelHeight * 4];
                f.CopyPixels(p, f.PixelWidth * 4, 0);
            }
            var b = BitmapSource.Create(l, a, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Bgr32, null, Pintura.Montar(p, foto?.PixelWidth ?? 0, foto?.PixelHeight ?? 0, l, a, area, (luz.B, luz.G, luz.R), receita), l * 4);
            b.Freeze();
            return b;
        });
        if (vez != _vez) return;
        var i = new Image { Source = pronta, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var antes = Children.Cast<UIElement>().ToList();
        Children.Add(i);
        void Tirar() { foreach (var x in antes) Children.Remove(x); }
        if (!clareando || !Aparencia.Anima) { Tirar(); return; }
        var surge = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { FillBehavior = FillBehavior.Stop };
        surge.Completed += (_, _) => Tirar();
        i.BeginAnimation(OpacityProperty, surge);
    }
}
