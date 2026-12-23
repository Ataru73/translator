using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Translator.Services;

public sealed record OcrLineBox(string Text, double Top, double Bottom);

public sealed class OcrReader
{
    private readonly OcrEngine _engine;

    public OcrReader()
    {
        var english = OcrEngine.AvailableRecognizerLanguages
            .FirstOrDefault(l => l.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase));
        _engine = (english is null ? null : OcrEngine.TryCreateFromLanguage(english))
            ?? throw new InvalidOperationException(
                "OCR inglese non installato. Aggiungi la lingua inglese in Impostazioni > Data/ora e lingua > Lingua.");
    }

    public static int MaxDimension => (int)OcrEngine.MaxImageDimension;

    public async Task<string> ReadAsync(CapturedImage image)
    {
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            image.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Ignore);
        var result = await _engine.RecognizeAsync(bitmap);
        return JoinLines(result.Lines.Where(l => l.Words.Count > 0).Select(l => new OcrLineBox(
            l.Text, l.Words.Min(w => w.BoundingRect.Top), l.Words.Max(w => w.BoundingRect.Bottom))));
    }

    /// <summary>
    /// Unisce le righe vicine in un'unica frase (i sottotitoli vanno a capo a metà frase)
    /// e separa in paragrafi quelle distanti (voci di menu, blocchi diversi).
    /// </summary>
    public static string JoinLines(IEnumerable<OcrLineBox> lines)
    {
        var text = new StringBuilder();
        OcrLineBox? previous = null;
        foreach (var line in lines.OrderBy(l => l.Top))
        {
            if (previous is not null)
            {
                var gap = line.Top - previous.Bottom;
                var height = Math.Min(previous.Bottom - previous.Top, line.Bottom - line.Top);
                text.Append(gap > height * 0.9 ? '\n' : ' ');
            }
            text.Append(line.Text.Trim());
            previous = line;
        }
        return text.ToString();
    }
}
