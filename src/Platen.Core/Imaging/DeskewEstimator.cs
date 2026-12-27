using SkiaSharp;

namespace Platen.Core.Imaging;

public static class DeskewEstimator {
    private const int AnalysisWidth = 560;
    private const double MaxAngleDegrees = 10.0;
    private const double CoarseStepDegrees = 1.0;
    private const double FineStepDegrees = 0.25;
    private const double MinConfidenceGain = 1.04;

    public static double EstimateAngleDegrees(SKBitmap source) {
        using var small = SkiaHelpers.ResizeFitMax(source, AnalysisWidth);
        var w = small.Width;
        var h = small.Height;
        var binary = BuildEdgeTextMask(small, out var activePixels);

        if (activePixels < (w * h) * 0.004 || activePixels > (w * h) * 0.65) {
            return 0.0;
        }

        var zeroScore = ScoreAngle(binary, w, h, 0.0);
        var bestAngle = 0.0;
        var bestScore = zeroScore;

        for (var angle = -MaxAngleDegrees; angle <= MaxAngleDegrees + 0.001; angle += CoarseStepDegrees) {
            var score = ScoreAngle(binary, w, h, angle);

            if (score > bestScore) {
                bestScore = score;
                bestAngle = angle;
            }
        }

        var fineStart = Math.Max(-MaxAngleDegrees, bestAngle - CoarseStepDegrees);
        var fineEnd = Math.Min(MaxAngleDegrees, bestAngle + CoarseStepDegrees);

        for (var angle = fineStart; angle <= fineEnd + 0.001; angle += FineStepDegrees) {
            var score = ScoreAngle(binary, w, h, angle);

            if (score > bestScore) {
                bestScore = score;
                bestAngle = angle;
            }
        }

        if (Math.Abs(bestAngle) < 0.25 || zeroScore <= 0.0 || bestScore < zeroScore * MinConfidenceGain) {
            return 0.0;
        }

        // Skia RotateDegrees(+theta) rotates clockwise: y' = x*sin(theta) + y*cos(theta),
        // matching ScoreAngle directly so returning bestAngle straightens the text lines.
        return Math.Round(bestAngle, 2);
    }

    private static byte[] BuildEdgeTextMask(SKBitmap small, out int activeCount) {
        var w = small.Width;
        var h = small.Height;
        var bytes = SkiaHelpers.CopyBgraBytes(small);
        var stride = small.RowBytes;
        var lum = new byte[w * h];
        var sum = 0L;

        for (var y = 0; y < h; y++) {
            var srcRow = y * stride;
            var dstRow = y * w;

            for (var x = 0; x < w; x++) {
                var idx = srcRow + x * 4;
                var l = (byte)((bytes[idx + 2] * 77 + bytes[idx + 1] * 150 + bytes[idx] * 29) >> 8);
                lum[dstRow + x] = l;
                sum += l;
            }
        }

        var mean = (int)(sum / Math.Max(1, w * h));
        var threshold = Math.Clamp(mean - 28, 40, 210);
        var mask = new byte[w * h];
        var marginX = w / 20;
        var marginY = h / 20;
        var count = 0;

        for (var y = marginY; y < h - marginY; y++) {
            var offset = y * w;

            for (var x = marginX; x < w - marginX; x++) {
                var idx = offset + x;
                var isDark = lum[idx] < threshold;
                var strongVertEdge = Math.Abs(lum[idx] - lum[idx - w]) > 20;

                if (isDark && strongVertEdge) {
                    mask[idx] = 1;
                    count++;
                }
            }
        }

        activeCount = count;
        return mask;
    }

    private static double ScoreAngle(byte[] mask, int w, int h, double angleDegrees) {
        var radians = angleDegrees * Math.PI / 180.0;
        var sin = Math.Sin(radians);
        var cos = Math.Cos(radians);
        var cx = w * 0.5;
        var cy = h * 0.5;
        var bins = new int[h + 2];

        for (var y = 0; y < h; y++) {
            var offset = y * w;
            var dy = y - cy;

            for (var x = 0; x < w; x += 2) {
                if (mask[offset + x] == 0) {
                    continue;
                }

                var rx = x - cx;
                var projectedY = (int)Math.Round(rx * sin + dy * cos + cy);

                if (projectedY >= 0 && projectedY < bins.Length) {
                    bins[projectedY]++;
                }
            }
        }

        var energy = 0.0;

        for (var i = 1; i < bins.Length; i++) {
            var diff = bins[i] - bins[i - 1];
            energy += (double)diff * diff;
        }

        return energy;
    }
}
