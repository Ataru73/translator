using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Translator.Services;

namespace Translator;

public partial class MainWindow : Window
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(350);

    private readonly Settings _settings = Settings.Load();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly OverlayWindow _overlay = new();
    private readonly TextStabilizer _stabilizer = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly bool _loaded;
    private TranslationCache? _cache;
    private TranslationService? _service;
    private OcrReader? _ocr;
    /// <summary>Annulla il lavoro in corso: ce n'è sempre al massimo uno valido.</summary>
    private CancellationTokenSource _work = new();

    public MainWindow()
    {
        InitializeComponent();
        EngineBox.SelectedIndex = (int)_settings.Engine;
        PositionBox.SelectedIndex = (int)_settings.Position;
        FontSlider.Value = _settings.FontSize;
        OllamaUrlBox.Text = _settings.OllamaUrl;
        OllamaModelBox.Text = _settings.OllamaModel;
        DeepLKeyBox.Password = _settings.GetDeepLKey();
        _saveTimer.Tick += (_, _) => SaveSettings();
        _loaded = true;
        UpdateEngineRows();

        try
        {
            _ocr = new OcrReader();
            _cache = new TranslationCache(Path.Combine(Settings.DataFolder, "cache.db"));
            _service = new TranslationService(_cache);
            SetStatus(_settings.Region is null ? "Seleziona l'area dello schermo da tradurre." : "Pronto: uso l'ultima area selezionata.");
        }
        catch (Exception e)
        {
            SetStatus(e.Message);
        }
    }

    // ---- Scorciatoie globali ----

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)!.AddHook(OnMessage);
        const uint vkF9 = 0x78;
        var failed = new List<string>();
        for (var i = 0; i < 4; i++)
            if (!NativeMethods.RegisterHotKey(handle, i, NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT, vkF9 + (uint)i))
                failed.Add($"Ctrl+Shift+F{9 + i}");
        if (failed.Count > 0) SetStatus($"Scorciatoie già usate da un altro programma: {string.Join(", ", failed)}.");
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != NativeMethods.WM_HOTKEY) return IntPtr.Zero;
        handled = true;
        // Fuori dal gestore del messaggio: la selezione apre una finestra modale.
        var id = wParam.ToInt32();
        Dispatcher.BeginInvoke(() =>
        {
            switch (id)
            {
                case 0: SelectRegion(); break;
                case 1: TranslateOnce(); break;
                case 2: ContinuousToggle.IsChecked = ContinuousToggle.IsChecked != true; break;
                case 3: HideTranslation(); break;
            }
        });
        return IntPtr.Zero;
    }

    private void OnSelect(object sender, RoutedEventArgs e) => SelectRegion();
    private void OnTranslate(object sender, RoutedEventArgs e) => TranslateOnce();
    private void OnContinuousOn(object sender, RoutedEventArgs e) => RunContinuous();
    private void OnContinuousOff(object sender, RoutedEventArgs e)
    {
        if (!_continuous) return; // avvio rifiutato: lo stato spiega già il motivo
        _continuous = false;
        _work.Cancel();
        SetStatus("Traduzione continua disattivata.");
    }
    private void OnHide(object sender, RoutedEventArgs e) => HideTranslation();

    // ---- Azioni ----

    private bool _selecting;
    private bool _continuous;

    private void SelectRegion()
    {
        if (_selecting) return;
        _selecting = true;
        StopContinuous();
        _overlay.Hide();
        try
        {
            var selector = new RegionSelector();
            if (selector.ShowDialog() != true) return;
            _settings.Region = selector.Selected;
            _service?.ResetContext();
            SaveSettings();
            SetStatus("Area selezionata. Premi Traduci ora oppure attiva la traduzione continua.");
        }
        finally { _selecting = false; }
    }

    private async void TranslateOnce()
    {
        if (_selecting || !IsReady()) return;
        StopContinuous();
        var ct = NewWork();
        try
        {
            SetStatus("Lettura del testo…");
            var text = await ReadRegionAsync();
            if (ct.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(text))
            {
                _overlay.Hide();
                SetStatus("Nessun testo trovato nell'area selezionata.");
                return;
            }
            await TranslateAndShowAsync(text, ct);
        }
        catch (Exception e) { ReportError(e, ct); }
    }

    private async void RunContinuous()
    {
        if (_selecting || !IsReady())
        {
            ContinuousToggle.IsChecked = false;
            return;
        }

        var ct = NewWork();
        _continuous = true;
        _stabilizer.Reset();
        SetStatus("Traduzione continua attiva: in attesa di testo.");
        var target = IntPtr.Zero;
        var paused = false;
        while (!ct.IsCancellationRequested)
        {
            var delay = PollInterval;
            try
            {
                // Legge solo la finestra di partenza: se nell'area ne compare un'altra, il suo testo
                // non deve finire al servizio di traduzione. Il controllo si ripete dopo la cattura.
                if (target == IntPtr.Zero) target = FindTarget();
                var visible = IsTargetVisible(target);
                var text = visible ? await ReadRegionAsync() : "";
                if (ct.IsCancellationRequested) return;
                if (!visible || !IsTargetVisible(target))
                {
                    if (!paused) SetStatus("In pausa: nell'area c'è un'altra finestra. Riprende quando torna quella iniziale.");
                    paused = true;
                    _overlay.Hide();
                    _stabilizer.Reset();
                    await Task.Delay(PollInterval, ct);
                    continue;
                }
                if (paused) SetStatus("Traduzione continua attiva: in attesa di testo.");
                paused = false;
                switch (_stabilizer.Observe(text))
                {
                    case TextChange.Translate: await TranslateAndShowAsync(text, ct); break;
                    case TextChange.Clear: _overlay.Hide(); break;
                }
            }
            catch (Exception e)
            {
                ReportError(e, ct);
                // Riprova lo stesso testo, ma senza insistere su un servizio in errore.
                _stabilizer.Reset();
                delay = TimeSpan.FromSeconds(5);
            }
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    private IntPtr FindTarget()
    {
        var window = NativeMethods.WindowAtCenter(_settings.Region!.Value);
        return NativeMethods.IsOwnWindow(window) ? IntPtr.Zero : window;
    }

    private bool IsTargetVisible(IntPtr target) =>
        target != IntPtr.Zero && NativeMethods.WindowAtCenter(_settings.Region!.Value) == target;

    private void HideTranslation()
    {
        StopContinuous();
        _overlay.Hide();
        SetStatus("Traduzione nascosta.");
    }

    // ---- Flusso: cattura, OCR, traduzione, overlay ----

    private Task<string> ReadRegionAsync()
    {
        var region = _settings.Region!.Value;
        var ocr = _ocr!;
        return Task.Run(() => ocr.ReadAsync(ScreenCapture.Capture(region, OcrReader.MaxDimension)));
    }

    private async Task TranslateAndShowAsync(string text, CancellationToken ct)
    {
        SourceBox.Text = text;
        SetStatus("Traduzione in corso…");
        var watch = Stopwatch.StartNew();
        var translated = await _service!.TranslateAsync(TranslatorFactory.Create(_settings, _http), text, ct);
        if (ct.IsCancellationRequested) return;
        TargetBox.Text = translated;
        _overlay.ShowTranslation(translated, _settings.Region!.Value, _settings.Position, _settings.FontSize);
        SetStatus($"Tradotto in {watch.ElapsedMilliseconds} ms.");
    }

    private CancellationToken NewWork()
    {
        _work.Cancel();
        _work = new CancellationTokenSource();
        return _work.Token;
    }

    private void StopContinuous()
    {
        _work.Cancel();
        ContinuousToggle.IsChecked = false;
    }

    private bool IsReady()
    {
        if (_ocr is null || _service is null) return false; // lo stato mostra già l'errore di avvio
        if (_settings.Region is { IsUsable: true }) return true;
        SetStatus("Prima seleziona un'area dello schermo.");
        return false;
    }

    private void ReportError(Exception e, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return;
        SetStatus(e switch
        {
            TranslationException => e.Message,
            OperationCanceledException => "Il servizio di traduzione non ha risposto in tempo.",
            HttpRequestException => $"Errore di rete: {e.Message}",
            _ => $"Errore: {e.Message}",
        });
    }

    private void SetStatus(string message) => Status.Text = message;

    // ---- Impostazioni ----

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        _settings.Engine = (TranslationEngine)EngineBox.SelectedIndex;
        _settings.Position = (OverlayPosition)PositionBox.SelectedIndex;
        _settings.FontSize = FontSlider.Value;
        _settings.OllamaUrl = OllamaUrlBox.Text.Trim();
        _settings.OllamaModel = OllamaModelBox.Text.Trim();
        if (ReferenceEquals(sender, DeepLKeyBox)) _settings.SetDeepLKey(DeepLKeyBox.Password);
        UpdateEngineRows();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void UpdateEngineRows()
    {
        static Visibility When(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
        DeepLRow.Visibility = When(_settings.Engine == TranslationEngine.DeepL);
        OllamaRows.Visibility = When(_settings.Engine == TranslationEngine.Ollama);
        PrivacyNote.Visibility = When(_settings.Engine != TranslationEngine.Ollama);
    }

    private void SaveSettings()
    {
        _saveTimer.Stop();
        try { _settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Impossibile salvare le impostazioni: {e.Message}");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _work.Cancel();
        SaveSettings();
        var handle = new WindowInteropHelper(this).Handle;
        for (var i = 0; i < 4; i++) NativeMethods.UnregisterHotKey(handle, i);
        _overlay.Close();
        _cache?.Dispose();
        _http.Dispose();
        base.OnClosed(e);
    }
}
