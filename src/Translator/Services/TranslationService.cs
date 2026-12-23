namespace Translator.Services;

/// <summary>Aggiunge cache e contesto al motore scelto.</summary>
public sealed class TranslationService(TranslationCache cache)
{
    private const int ContextLines = 4;
    private readonly List<string> _context = [];

    public async Task<string> TranslateAsync(ITranslator translator, string text, CancellationToken ct)
    {
        var result = cache.Get(translator.Id, text);
        if (result is null)
        {
            result = await translator.TranslateAsync(text, _context.ToArray(), ct);
            if (string.IsNullOrWhiteSpace(result)) throw new TranslationException("Il motore ha restituito un testo vuoto.");
            cache.Put(translator.Id, text, result);
        }
        _context.Remove(text);
        _context.Add(text);
        if (_context.Count > ContextLines) _context.RemoveAt(0);
        return result;
    }

    public void ResetContext() => _context.Clear();
}

public enum TextChange { None, Translate, Clear }

/// <summary>
/// Decide quando tradurre in modalità continua: solo se il testo è cambiato ed è rimasto
/// uguale per due letture, così i dialoghi che compaiono lettera per lettera non generano richieste inutili.
/// </summary>
public sealed class TextStabilizer
{
    private string? _pending;
    private string _shown = "";

    public TextChange Observe(string text)
    {
        var key = Normalize(text);
        var stable = key == _pending;
        _pending = key;
        if (!stable || key == _shown) return TextChange.None;
        _shown = key;
        return key.Length == 0 ? TextChange.Clear : TextChange.Translate;
    }

    public void Reset() => (_pending, _shown) = (null, "");

    /// <summary>Ignora spazi, maiuscole e punteggiatura, che l'OCR legge in modo instabile.</summary>
    private static string Normalize(string text) =>
        string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
