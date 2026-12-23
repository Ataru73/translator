using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Translator.Services;

public enum TranslationEngine { MyMemory, DeepL, Ollama }
public enum OverlayPosition { Cover, Below, Above }

public sealed class Settings
{
    public ScreenRect? Region { get; set; }
    public TranslationEngine Engine { get; set; } = TranslationEngine.MyMemory;
    public OverlayPosition Position { get; set; } = OverlayPosition.Cover;
    public double FontSize { get; set; } = 24;
    public string OllamaUrl { get; set; } = "http://localhost:11434";
    public string OllamaModel { get; set; } = "gemma3:4b";
    /// <summary>Chiave DeepL cifrata con DPAPI per l'utente Windows corrente.</summary>
    public string? DeepLKeyProtected { get; set; }

    /// <summary>TRANSLATOR_DATA permette di usare un'altra cartella (utile per le prove).</summary>
    public static string DataFolder { get; } =
        Environment.GetEnvironmentVariable("TRANSLATOR_DATA") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenTranslator");

    private static string FilePath => Path.Combine(DataFolder, "settings.json");

    public string GetDeepLKey()
    {
        if (string.IsNullOrEmpty(DeepLKeyProtected)) return "";
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(DeepLKeyProtected), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }

    public void SetDeepLKey(string key) => DeepLKeyProtected = string.IsNullOrWhiteSpace(key)
        ? null
        : Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
