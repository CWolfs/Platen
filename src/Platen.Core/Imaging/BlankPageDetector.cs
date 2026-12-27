using SkiaSharp;

namespace Platen.Core.Imaging;

public static class BlankPageDetector {
    private const int AnalysisMaxDimension = 300;
    private const double SafeMarginFraction = 0.045;
    private const double MaxBlankStdDev = 7.5;
    private const double MaxBlankInkRatio = 0.0025;

    public static bool IsLikelyBlank(SKBitmap source) {
        using var small = SkiaHelpers.ResizeFitMax(source, AnalysisMaxDimension);
        var w = small.Width;
        var h = small.Height;
        var bytes = SkiaHelpers.CopyBgraBytes(small);
        var stride = small.RowBytes;

        var mx = Math.Max(2, (int)(w * SafeMarginFraction));
        var my = Math.Max(2, (int)(h * SafeMarginFraction));
        var sum = 0.0;
        var sqSum = 0.0;
        var count = 0;

        for (var y = my; y < h - my; y++) {
            var rowOffset = y * stride;

            for (var x = mx; x < w - mx; x++) {
                var idx = rowOffset + x * 4;
                var lum = (bytes[idx + 2] * 77 + bytes[idx + 1] * 150 + bytes[idx] * 29) >> 8;
                sum += lum;
                sqSum += lum * lum;
                count++;
            }
        }

        if (count == 0) {
            return true;
        }

        var mean = sum / count;
        var variance = Math.Max(0.0, (sqSum / count) - (mean * mean));
        var stdDev = Math.Sqrt(variance);

        if (stdDev > MaxBlankStdDev * 2.2) {
            return false;
        }

        var inkThreshold = mean - 26.0;
        var inkPixels = 0;

        for (var y = my; y < h - my; y++) {
            var rowOffset = y * stride;

            for (var x = mx; x < w - mx; x++) {
                var idx = rowOffset + x * 4;
                var lum = (bytes[idx + 2] * 77 + bytes[idx + 1] * 150 + bytes[idx] * 29) >> 8;

                if (lum < inkThreshold) {
                    inkPixels++;
                }
            }
        }

        var inkRatio = (double)inkPixels / count;
        return stdDev <= MaxBlankStdDev && inkRatio <= MaxBlankInkRatio;
    }
}
