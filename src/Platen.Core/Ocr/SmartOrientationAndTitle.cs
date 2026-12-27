using System.Text.RegularExpressions;
using Platen.Core.Imaging;
using SkiaSharp;

namespace Platen.Core.Ocr;

public static partial class SmartOrientationAndTitle {
    private const int OrientMaxDimension = 900;

    public static async Task<int> DetectUprightRotationDeltaAsync(
        WinRtOcrService ocrService,
        SKBitmap image,
        CancellationToken cancellationToken) {

        if (!ocrService.IsAvailable) {
            return 0;
        }

        using var baseSmall = SkiaHelpers.ResizeFitMax(image, OrientMaxDimension);

        var bestDelta = 0;
        var bestScore = -1;

        int[] candidates = [0, 90, 180, 270];

        foreach (var delta in candidates) {
            cancellationToken.ThrowIfCancellationRequested();
            using var candidate = SkiaHelpers.RotateRightAngle(baseSmall, delta);
            var ocr = await ocrService.RecogniseAsync(candidate, cancellationToken).ConfigureAwait(false);
            var score = ScoreOcrReadability(ocr);

            if (score > bestScore) {
                bestScore = score;
                bestDelta = delta;
            }
        }

        return bestScore >= 12 ? bestDelta : 0;
    }

    public static string SuggestTitleFromOcr(OcrPageResult ocr) {
        if (string.IsNullOrWhiteSpace(ocr.FullText)) {
            return string.Empty;
        }

        var lines = ocr.FullText
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length >= 3)
            .Take(12)
            .ToList();

        foreach (var line in lines) {
            var cleaned = NonTitleCharsRegex().Replace(line, " ").Trim();
            cleaned = MultiSpaceRegex().Replace(cleaned, " ");

            if (cleaned.Length < 4) {
                continue;
            }

            var letterCount = cleaned.Count(char.IsLetter);
            if (letterCount < 4 || (double)letterCount / cleaned.Length < 0.45) {
                continue;
            }

            var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) {
                continue;
            }

            var shortTitle = string.Join(" ", words.Take(5));
            if (shortTitle.Length > 42) {
                shortTitle = shortTitle[..42].Trim();
            }

            return shortTitle;
        }

        return string.Empty;
    }

    private static int ScoreOcrReadability(OcrPageResult ocr) {
        var score = 0;

        foreach (var word in ocr.Words) {
            var letters = word.Text.Count(char.IsLetter);
            if (letters >= 3) {
                score += letters;
            }
        }

        return score;
    }

    [GeneratedRegex(@"[^A-Za-z0-9\s\-&]")]
    private static partial Regex NonTitleCharsRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();
}
