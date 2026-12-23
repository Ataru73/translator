using System.Windows;
using System.Windows.Interop;
using Translator.Services;

namespace Translator;

public partial class OverlayWindow : Window
{
    private const double MinFontSize = 9;
    private bool _excluded;
    private double _fontSize = 24;

    public OverlayWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitText();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.MakeClickThrough(this);
        _excluded = NativeMethods.ExcludeFromCapture(this);
    }

    public void ShowTranslation(string text, ScreenRect region, OverlayPosition position, double fontSize)
    {
        new WindowInteropHelper(this).EnsureHandle();
        // Senza esclusione dalla cattura, coprire l'originale farebbe rileggere la traduzione.
        if (!_excluded && position == OverlayPosition.Cover) position = OverlayPosition.Below;

        var screen = System.Windows.Forms.Screen.FromRectangle(
            new System.Drawing.Rectangle(region.X, region.Y, region.Width, region.Height)).Bounds;
        Text.Text = text;
        _fontSize = fontSize;
        Show();
        NativeMethods.PlaceTopmost(this, Place(region, position, screen.Top, screen.Bottom));
        UpdateLayout();
        FitText();
    }

    /// <summary>Se sotto (o sopra) non c'è spazio sullo schermo, usa il lato opposto.</summary>
    public static ScreenRect Place(ScreenRect r, OverlayPosition position, int screenTop, int screenBottom)
    {
        const int gap = 6;
        var below = r with { Y = r.Y + r.Height + gap };
        var above = r with { Y = r.Y - r.Height - gap };
        var fitsBelow = below.Y + below.Height <= screenBottom;
        var fitsAbove = above.Y >= screenTop;
        return position switch
        {
            OverlayPosition.Below => fitsBelow || !fitsAbove ? below : above,
            OverlayPosition.Above => fitsAbove || !fitsBelow ? above : below,
            _ => r,
        };
    }

    /// <summary>L'italiano è più lungo dell'inglese: riduce il carattere finché il testo entra.</summary>
    private void FitText()
    {
        var width = ActualWidth - Panel.Padding.Left - Panel.Padding.Right;
        var height = ActualHeight - Panel.Padding.Top - Panel.Padding.Bottom;
        if (width <= 0 || height <= 0) return;
        var size = _fontSize;
        while (true)
        {
            Text.FontSize = size;
            Text.Measure(new Size(width, double.PositiveInfinity));
            if (Text.DesiredSize.Height <= height || size <= MinFontSize) break;
            size = Math.Max(MinFontSize, size - 1);
        }
        Text.InvalidateMeasure();
    }
}
