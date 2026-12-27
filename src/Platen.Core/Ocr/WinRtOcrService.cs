using System.Runtime.InteropServices.WindowsRuntime;
using Platen.Core.Imaging;
using SkiaSharp;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Platen.Core.Ocr;

public sealed record OcrWordBox(
    string Text,
    double X,
    double Y,
    double Width,
    double Height,
    int LineIndex = 0);

public sealed record OcrPageResult(
    string FullText,
    int ImageWidth,
    int ImageHeight,
    IReadOnlyList<OcrWordBox> Words,
    double TextAngleDegrees = 0.0);

public sealed class WinRtOcrService {
    private readonly OcrEngine? engine;

    public WinRtOcrService() {
        engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? CreateFirstAvailableEngine();
    }

    public bool IsAvailable => engine is not null;

    public string LanguageName => engine?.RecognizerLanguage.DisplayName ?? "Unavailable";

    public async Task<OcrPageResult> RecogniseAsync(SKBitmap image, CancellationToken cancellationToken) {
        if (engine is null) {
            return new OcrPageResult(string.Empty, image.Width, image.Height, [], 0.0);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var maxDim = (int)OcrEngine.MaxImageDimension;
        SKBitmap? scaled = null;
        var target = image;

        if (maxDim > 0 && Math.Max(image.Width, image.Height) > maxDim) {
            scaled = SkiaHelpers.ResizeFitMax(image, maxDim, highQuality: true);
            target = scaled;
        }

        try {
            var width = target.Width;
            var height = target.Height;
            var bgraBytes = SkiaHelpers.CopyBgraBytes(target);

            using var softwareBitmap = new SoftwareBitmap(
                BitmapPixelFormat.Bgra8,
                width,
                height,
                BitmapAlphaMode.Premultiplied);

            softwareBitmap.CopyFromBuffer(bgraBytes.AsBuffer());

            var result = await engine.RecognizeAsync(softwareBitmap);
            cancellationToken.ThrowIfCancellationRequested();

            var words = new List<OcrWordBox>();
            var lines = new List<string>();
            var lineIdx = 0;

            foreach (var line in result.Lines) {
                if (!string.IsNullOrWhiteSpace(line.Text)) {
                    lines.Add(line.Text.Trim());
                }

                foreach (var word in line.Words) {
                    if (string.IsNullOrWhiteSpace(word.Text)) {
                        continue;
                    }

                    var rect = word.BoundingRect;
                    if (rect.Width <= 0 || rect.Height <= 0) {
                        continue;
                    }

                    words.Add(new OcrWordBox(word.Text, rect.X, rect.Y, rect.Width, rect.Height, lineIdx));
                }

                lineIdx++;
            }

            var angle = result.TextAngle ?? 0.0;
            return new OcrPageResult(string.Join(Environment.NewLine, lines), width, height, words, angle);
        } finally {
            scaled?.Dispose();
        }
    }

    private static OcrEngine? CreateFirstAvailableEngine() {
        var first = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
        return first is not null ? OcrEngine.TryCreateFromLanguage(first) : null;
    }
}
