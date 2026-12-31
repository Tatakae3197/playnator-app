using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Playnator.Core;

namespace Playnator;

/// <summary>Barra de tempo dividida pelos capítulos. Avisa por onde o mouse passa e para onde a pessoa pulou.</summary>
public sealed class LinhaDoTempo : FrameworkElement
{
    static readonly Brush Fundo = Pincel(0x4D), Guarda_ = Pincel(0x80), Sobre = Pincel(0xB0);
    static Brush Pincel(byte a) { var b = new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)); b.Freeze(); return b; }

    double _duracao = 1, _posicao, _guardado;
    double? _mouse;
    IReadOnlyList<Capitulo> _capitulos = [];

    public LinhaDoTempo() { Height = 24; Cursor = Cursors.Hand; Focusable = false; }

    public bool Arrastando { get; private set; }
    /// <summary>Ponto mostrado: o do filme ou, durante o arrasto, o do mouse.</summary>
    public double Mostrado => Arrastando ? _mouse ?? _posicao : _posicao;
    public event Action<double>? Pulou;
    /// <summary>Segundo do filme sob o mouse e a posição dele na barra, ou null quando o mouse saiu.</summary>
    public event Action<double?, double>? Passou;

    public void Mostrar(double posicao, double duracao, double guardado = 0)
    {
        duracao = Math.Max(duracao, 1);
        if (_posicao == posicao && _duracao == duracao && _guardado == guardado) return;
        (_posicao, _duracao, _guardado) = (posicao, duracao, guardado);
        InvalidateVisual();
    }

    public void Capitulos(IReadOnlyList<Capitulo> l) { _capitulos = l; InvalidateVisual(); }

    double Em(MouseEventArgs e) => Math.Clamp(e.GetPosition(this).X / Math.Max(1, ActualWidth), 0, 1) * _duracao;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _mouse = Em(e);
        Passou?.Invoke(_mouse, _mouse.Value / _duracao * ActualWidth);
        InvalidateVisual();
    }
    protected override void OnMouseLeave(MouseEventArgs e) { if (!Arrastando) Sair(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Arrastando = CaptureMouse(); _mouse = Em(e); InvalidateVisual(); e.Handled = true; }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!Arrastando) return;
        var t = Em(e);
        Arrastando = false;
        ReleaseMouseCapture();
        // Fica no lugar novo até o filme chegar lá, sem dar um pulinho para trás.
        _posicao = t;
        if (!IsMouseOver) Sair();
        InvalidateVisual();
        Pulou?.Invoke(t);
        e.Handled = true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) { if (Arrastando) { Arrastando = false; Sair(); } }
    void Sair() { _mouse = null; Passou?.Invoke(null, 0); InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0) return;
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // a faixa inteira aceita o mouse
        var ate = Mostrado / _duracao * w;
        var guardado = _guardado / _duracao * w;
        var cortes = _capitulos.Where(c => c.Inicio > 0 && c.Inicio < _duracao).Select(c => c.Inicio / _duracao * w).Prepend(0).Append(w).ToList();
        var luz = (Brush)FindResource("Luz");
        for (var i = 0; i + 1 < cortes.Count; i++)
        {
            double a = cortes[i] + (i > 0 ? 1.5 : 0), b = Math.Max(a + 0.5, cortes[i + 1] - (i + 2 < cortes.Count ? 1.5 : 0));
            // O capítulo sob o mouse engrossa.
            var aqui = _mouse / _duracao * w is { } m && m >= cortes[i] && m <= cortes[i + 1];
            var alto = aqui ? 8.0 : 4.5;
            void Trecho(Brush cor, double x) { if (x > a) d.DrawRoundedRectangle(cor, null, new Rect(a, (h - alto) / 2, Math.Min(b, x) - a, alto), 2, 2); }
            Trecho(Fundo, b);
            Trecho(Guarda_, guardado);
            if (aqui && !Arrastando) Trecho(Sobre, _mouse!.Value / _duracao * w);
            Trecho(luz, ate);
        }
        d.DrawEllipse((Brush)FindResource("Texto"), null, new Point(Math.Clamp(ate, 7, Math.Max(7, w - 7)), h / 2), _mouse is null ? 6.5 : 8, _mouse is null ? 6.5 : 8);
    }
}
