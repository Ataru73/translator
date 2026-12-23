using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Translator;

public partial class RegionSelector : Window
{
    private NativeMethods.POINT? _start;

    public ScreenRect? Selected { get; private set; }

    public RegionSelector() => InitializeComponent();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var all = System.Windows.Forms.SystemInformation.VirtualScreen;
        NativeMethods.PlaceTopmost(this, new ScreenRect(all.X, all.Y, all.Width, all.Height));
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Activate();
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) DialogResult = false;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        NativeMethods.GetCursorPos(out var point);
        _start = point;
        CaptureMouse();
        UpdateMarquee(Between(point, point));
        Marquee.Visibility = Visibility.Visible;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_start is not { } start) return;
        NativeMethods.GetCursorPos(out var point);
        UpdateMarquee(Between(start, point));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_start is not { } start) return;
        _start = null;
        ReleaseMouseCapture();
        NativeMethods.GetCursorPos(out var point);
        var rect = Between(start, point);
        if (!rect.IsUsable)
        {
            Marquee.Visibility = Visibility.Collapsed;
            return;
        }
        Selected = rect;
        DialogResult = true;
    }

    private static ScreenRect Between(NativeMethods.POINT a, NativeMethods.POINT b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void UpdateMarquee(ScreenRect r)
    {
        var topLeft = PointFromScreen(new Point(r.X, r.Y));
        var bottomRight = PointFromScreen(new Point(r.X + r.Width, r.Y + r.Height));
        Canvas.SetLeft(Marquee, topLeft.X);
        Canvas.SetTop(Marquee, topLeft.Y);
        Marquee.Width = bottomRight.X - topLeft.X;
        Marquee.Height = bottomRight.Y - topLeft.Y;
    }
}
