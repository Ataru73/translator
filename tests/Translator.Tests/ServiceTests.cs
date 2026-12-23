using System.Drawing;
using System.Net;
using System.Text;
using Translator;
using Translator.Services;

public class ServiceTests
{
    private sealed class FakeHttp(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];
        public List<Uri> Urls { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!);
            if (request.Content is not null) Bodies.Add(await request.Content.ReadAsStringAsync(ct));
            return new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class CountingTranslator : ITranslator
    {
        public int Calls;
        public List<string[]> Contexts { get; } = [];
        public string Id => "test";
        public Task<string> TranslateAsync(string text, IReadOnlyList<string> context, CancellationToken ct)
        {
            Calls++;
            Contexts.Add([.. context]);
            return Task.FromResult("it:" + text);
        }
    }

    [Fact]
    public async Task Ocr_reads_two_line_subtitle_as_one_sentence()
    {
        using var bitmap = new Bitmap(800, 110);
        using (var g = Graphics.FromImage(bitmap))
        using (var font = new Font("Segoe UI", 20))
        {
            g.Clear(Color.FromArgb(30, 40, 50));
            g.DrawString("The old bridge has collapsed.\nWe must find another way.", font, Brushes.White, 10, 10);
        }
        var text = await new OcrReader().ReadAsync(ScreenCapture.Prepare(bitmap, OcrReader.MaxDimension));
        Assert.Equal("The old bridge has collapsed. We must find another way.", text);
    }

    [Fact]
    public void Distant_lines_become_paragraphs() => Assert.Equal("New Game\nLoad Game now",
        OcrReader.JoinLines([new("New Game", 0, 20), new("Load Game", 60, 80), new("now", 85, 105)]));

    [Fact]
    public void Stabilizer_waits_for_finished_text_and_ignores_punctuation_noise()
    {
        var s = new TextStabilizer();
        Assert.Equal(TextChange.None, s.Observe("Hel"));
        Assert.Equal(TextChange.None, s.Observe("Hello"));
        Assert.Equal(TextChange.Translate, s.Observe("Hello"));
        Assert.Equal(TextChange.None, s.Observe("Hello."));
        Assert.Equal(TextChange.None, s.Observe(""));
        Assert.Equal(TextChange.Clear, s.Observe(""));
        Assert.Equal(TextChange.None, s.Observe("Hello"));
        Assert.Equal(TextChange.Translate, s.Observe("Hello"));
    }

    [Fact]
    public async Task Service_caches_on_disk_and_passes_context()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        try
        {
            var translator = new CountingTranslator();
            for (var run = 0; run < 2; run++)
            {
                using var cache = new TranslationCache(path);
                var service = new TranslationService(cache);
                Assert.Equal("it:One", await service.TranslateAsync(translator, "One", default));
                Assert.Equal("it:Two", await service.TranslateAsync(translator, "Two", default));
            }
            Assert.Equal(2, translator.Calls);
            Assert.Equal(["One"], translator.Contexts[1]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Split_respects_limit_and_prefers_sentence_end()
    {
        Assert.Equal(["One two.", "Three four five"], MyMemoryTranslator.Split("One two. Three four five", 18));
        var longText = string.Join(' ', Enumerable.Repeat("perché", 300));
        var chunks = MyMemoryTranslator.Split(longText, 450).ToList();
        Assert.All(chunks, c => Assert.True(Encoding.UTF8.GetByteCount(c) <= 450));
        Assert.Equal(longText, string.Join(' ', chunks));
    }

    [Fact]
    public async Task MyMemory_reports_quota_instead_of_translating_the_warning()
    {
        var http = new HttpClient(new FakeHttp(HttpStatusCode.OK,
            """{"responseData":{"translatedText":"MYMEMORY WARNING"},"responseStatus":"429","responseDetails":""}"""));
        var e = await Assert.ThrowsAsync<TranslationException>(() => new MyMemoryTranslator(http).TranslateAsync("Hi", [], default));
        Assert.Contains("Quota", e.Message);
    }

    [Theory]
    [InlineData("k:fx", "api-free.deepl.com")]
    [InlineData("k", "api.deepl.com")]
    public async Task DeepL_picks_host_from_key(string key, string host)
    {
        var fake = new FakeHttp(HttpStatusCode.OK, """{"translations":[{"text":"Ciao"}]}""");
        Assert.Equal("Ciao", await new DeepLTranslator(new HttpClient(fake), key).TranslateAsync("Hi", [], default));
        Assert.Equal(host, fake.Urls[0].Host);
    }

    [Fact]
    public async Task Ollama_sends_context_and_reads_reply()
    {
        var fake = new FakeHttp(HttpStatusCode.OK, """{"message":{"content":" Ciao \n"}}""");
        var result = await new OllamaTranslator(new HttpClient(fake), "http://localhost:11434/", "m").TranslateAsync("Hi", ["Earlier"], default);
        Assert.Equal("Ciao", result);
        Assert.Contains("Earlier", fake.Bodies[0]);
        Assert.Equal("/api/chat", fake.Urls[0].AbsolutePath);
    }

    [Fact]
    public void Overlay_flips_when_there_is_no_room()
    {
        var bottom = new ScreenRect(0, 900, 500, 100);
        Assert.Equal(794, OverlayWindow.Place(bottom, OverlayPosition.Below, 0, 1080).Y);
        Assert.Equal(bottom, OverlayWindow.Place(bottom, OverlayPosition.Cover, 0, 1080));
    }

    [Fact]
    public void DeepL_key_is_not_stored_in_clear()
    {
        var s = new Settings();
        s.SetDeepLKey("segreto");
        Assert.DoesNotContain("segreto", s.DeepLKeyProtected);
        Assert.Equal("segreto", s.GetDeepLKey());
    }

    /// <summary>Con OVERLAY_PNG impostata salva anche l'immagine, dato che l'overlay è invisibile alle catture.</summary>
    [Fact]
    public void Overlay_shrinks_long_text_to_fit()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var overlay = new OverlayWindow();
                overlay.ShowTranslation(
                    "Le guardie ti stanno cercando in tutta la città. Raggiungimi al porto prima di mezzanotte, e non farti seguire da nessuno.",
                    new ScreenRect(300, 200, 700, 90), OverlayPosition.Cover, 40);
                var block = (System.Windows.Controls.TextBlock)overlay.FindName("Text");
                overlay.UpdateLayout();
                Assert.InRange(block.FontSize, 9, 39);
                Assert.True(block.ActualHeight <= overlay.ActualHeight - 12);
                if (Environment.GetEnvironmentVariable("OVERLAY_PNG") is { Length: > 0 } path)
                {
                    var image = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        (int)overlay.ActualWidth, (int)overlay.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    image.Render((System.Windows.Media.Visual)overlay.Content);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                    using var file = File.Create(path);
                    encoder.Save(file);
                }
                overlay.Close();
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
