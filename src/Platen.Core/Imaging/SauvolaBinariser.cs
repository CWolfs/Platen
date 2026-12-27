using SkiaSharp;

namespace Platen.Core.Imaging;

public static class SauvolaBinariser {
    private const double DefaultK = 0.20;
    private const double DynamicRangeR = 128.0;
    private const double SoftRampHalfWidth = 10.0;

    public static void Apply(SKBitmap image, int windowRadius = 18) {
        var w = image.Width;
        var h = image.Height;
        var bytes = SkiaHelpers.CopyBgraBytes(image);
        var stride = image.RowBytes;
        var lum = new byte[w * h];

        for (var y = 0; y < h; y++) {
            var srcRow = y * stride;
            var dstRow = y * w;

            for (var x = 0; x < w; x++) {
                var idx = srcRow + x * 4;
                lum[dstRow + x] = (byte)((bytes[idx + 2] * 77 + bytes[idx + 1] * 150 + bytes[idx] * 29) >> 8);
            }
        }

        BuildIntegralImages(lum, w, h, out var integralSum, out var integralSqSum);

        var radius = Math.Clamp(windowRadius, 6, Math.Max(6, Math.Min(w, h) / 6));
        var tableStride = w + 1;

        for (var y = 0; y < h; y++) {
            var y0 = Math.Max(0, y - radius);
            var y1 = Math.Min(h - 1, y + radius);
            var lumRow = y * w;
            var dstRow = y * stride;

            for (var x = 0; x < w; x++) {
                var x0 = Math.Max(0, x - radius);
                var x1 = Math.Min(w - 1, x + radius);

                var count = (double)((x1 - x0 + 1) * (y1 - y0 + 1));
                var sum = QueryIntegral(integralSum, tableStride, x0, y0, x1, y1);
                var sqSum = QueryIntegral(integralSqSum, tableStride, x0, y0, x1, y1);

                var mean = sum / count;
                var variance = Math.Max(0.0, (sqSum / count) - (mean * mean));
                var stdDev = Math.Sqrt(variance);

                var threshold = mean * (1.0 + DefaultK * ((stdDev / DynamicRangeR) - 1.0));
                var output = SoftThreshold(lum[lumRow + x], threshold);

                var idx = dstRow + x * 4;
                bytes[idx] = output;
                bytes[idx + 1] = output;
                bytes[idx + 2] = output;
                bytes[idx + 3] = 255;
            }
        }

        SkiaHelpers.WriteBgraBytes(image, bytes);
    }

    private static void BuildIntegralImages(
        byte[] lum,
        int w,
        int h,
        out long[] sumTable,
        out long[] sqSumTable) {

        var stride = w + 1;
        sumTable = new long[(h + 1) * stride];
        sqSumTable = new long[(h + 1) * stride];

        for (var y = 0; y < h; y++) {
            var rowSum = 0L;
            var rowSqSum = 0L;
            var srcOffset = y * w;
            var dstOffset = (y + 1) * stride;
            var prevOffset = y * stride;

            for (var x = 0; x < w; x++) {
                long v = lum[srcOffset + x];
                rowSum += v;
                rowSqSum += v * v;

                sumTable[dstOffset + x + 1] = sumTable[prevOffset + x + 1] + rowSum;
                sqSumTable[dstOffset + x + 1] = sqSumTable[prevOffset + x + 1] + rowSqSum;
            }
        }
    }

    private static long QueryIntegral(long[] table, int stride, int x0, int y0, int x1, int y1) {
        var bx = x1 + 1;
        var by = y1 + 1;

        return table[by * stride + bx]
             - table[y0 * stride + bx]
             - table[by * stride + x0]
             + table[y0 * stride + x0];
    }

    private static byte SoftThreshold(byte pixel, double threshold) {
        var low = threshold - SoftRampHalfWidth;
        var high = threshold + SoftRampHalfWidth;

        if (pixel <= low) {
            return 0;
        }

        if (pixel >= high) {
            return 255;
        }

        var t = (pixel - low) / (high - low);
        return (byte)Math.Clamp((int)Math.Round(t * 255.0), 0, 255);
    }
}
