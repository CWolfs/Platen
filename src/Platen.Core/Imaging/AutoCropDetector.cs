using SkiaSharp;

namespace Platen.Core.Imaging;

public static class AutoCropDetector {
    private const int AnalysisMaxDimension = 500;
    private const double PaddingFraction = 0.012;
    private const double MinContentCoverage = 0.08;

    public static NormalisedRect Detect(SKBitmap source) {
        using var small = SkiaHelpers.ResizeFitMax(source, AnalysisMaxDimension);
        var w = small.Width;
        var h = small.Height;
        var bytes = SkiaHelpers.CopyBgraBytes(small);
        var stride = small.RowBytes;

        var (bgR, bgG, bgB) = EstimateBorderBackground(bytes, stride, w, h);
        var isDarkBorder = ((bgR * 77 + bgG * 150 + bgB * 29) >> 8) < 85;

        var rowScore = new double[h];
        var colScore = new double[w];

        for (var y = 0; y < h; y++) {
            var rowOffset = y * stride;
            var hits = 0;

            for (var x = 0; x < w; x++) {
                var idx = rowOffset + x * 4;
                var b = bytes[idx];
                var g = bytes[idx + 1];
                var r = bytes[idx + 2];

                var isForeground = isDarkBorder
                    ? ((r * 77 + g * 150 + b * 29) >> 8) > 105
                    : Math.Max(Math.Abs(r - bgR), Math.Max(Math.Abs(g - bgG), Math.Abs(b - bgB))) > 28;

                if (isForeground) {
                    hits++;
                    colScore[x] += 1.0;
                }
            }

            rowScore[y] = (double)hits / w;
        }

        for (var x = 0; x < w; x++) {
            colScore[x] /= h;
        }

        var threshold = isDarkBorder ? 0.15 : 0.015;
        var top = FindFirstIndex(rowScore, threshold);
        var bottom = FindLastIndex(rowScore, threshold);
        var left = FindFirstIndex(colScore, threshold);
        var right = FindLastIndex(colScore, threshold);

        if (top < 0 || bottom <= top || left < 0 || right <= left) {
            return NormalisedRect.Full;
        }

        var rawX = (double)left / w;
        var rawY = (double)top / h;
        var rawW = (double)(right - left + 1) / w;
        var rawH = (double)(bottom - top + 1) / h;

        if (rawW * rawH < MinContentCoverage) {
            return NormalisedRect.Full;
        }

        var x0 = Math.Max(0.0, rawX - PaddingFraction);
        var y0 = Math.Max(0.0, rawY - PaddingFraction);
        var x1 = Math.Min(1.0, rawX + rawW + PaddingFraction);
        var y1 = Math.Min(1.0, rawY + rawH + PaddingFraction);

        var rect = new NormalisedRect(x0, y0, x1 - x0, y1 - y0).Clamp();
        return rect.Width > 0.96 && rect.Height > 0.96 ? NormalisedRect.Full : rect;
    }

    private static (byte R, byte G, byte B) EstimateBorderBackground(byte[] bytes, int stride, int w, int h) {
        var rSamples = new List<byte>();
        var gSamples = new List<byte>();
        var bSamples = new List<byte>();
        var inset = Math.Max(2, Math.Min(w, h) / 40);

        void Sample(int x, int y) {
            var idx = y * stride + x * 4;
            bSamples.Add(bytes[idx]);
            gSamples.Add(bytes[idx + 1]);
            rSamples.Add(bytes[idx + 2]);
        }

        for (var x = inset; x < w - inset; x += 2) {
            Sample(x, inset);
            Sample(x, h - 1 - inset);
        }

        for (var y = inset; y < h - inset; y += 2) {
            Sample(inset, y);
            Sample(w - 1 - inset, y);
        }

        rSamples.Sort();
        gSamples.Sort();
        bSamples.Sort();
        var mid = rSamples.Count / 2;

        return (rSamples[mid], gSamples[mid], bSamples[mid]);
    }

    private static int FindFirstIndex(double[] scores, double threshold) {
        for (var i = 0; i < scores.Length; i++) {
            if (scores[i] >= threshold) {
                return i;
            }
        }

        return -1;
    }

    private static int FindLastIndex(double[] scores, double threshold) {
        for (var i = scores.Length - 1; i >= 0; i--) {
            if (scores[i] >= threshold) {
                return i;
            }
        }

        return -1;
    }
}
