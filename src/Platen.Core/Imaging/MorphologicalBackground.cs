using SkiaSharp;

namespace Platen.Core.Imaging;

public static class MorphologicalBackground {
    private const int EstimateMaxDimension = 260;
    private const int DilationRadius = 11;

    public static void NormalisePaper(SKBitmap image, bool toGreyscale, bool cleanDarkEdges) {
        var w = image.Width;
        var h = image.Height;
        var srcBytes = SkiaHelpers.CopyBgraBytes(image);
        var stride = image.RowBytes;

        using var bgSurface = EstimateRollingBallSurface(image, w, h);
        var bgBytes = SkiaHelpers.CopyBgraBytes(bgSurface);
        var bgStride = bgSurface.RowBytes;

        for (var y = 0; y < h; y++) {
            var srcRow = y * stride;
            var bgRow = y * bgStride;

            for (var x = 0; x < w; x++) {
                var sIdx = srcRow + x * 4;
                var bIdx = bgRow + x * 4;

                var nb = DivideChannel(srcBytes[sIdx], bgBytes[bIdx]);
                var ng = DivideChannel(srcBytes[sIdx + 1], bgBytes[bIdx + 1]);
                var nr = DivideChannel(srcBytes[sIdx + 2], bgBytes[bIdx + 2]);

                if (toGreyscale) {
                    var l = (byte)((nr * 77 + ng * 150 + nb * 29) >> 8);
                    var stretched = SuppressBleedAndStretch(l);
                    srcBytes[sIdx] = stretched;
                    srcBytes[sIdx + 1] = stretched;
                    srcBytes[sIdx + 2] = stretched;
                    srcBytes[sIdx + 3] = 255;
                } else {
                    srcBytes[sIdx] = SuppressBleedAndStretch(nb);
                    srcBytes[sIdx + 1] = SuppressBleedAndStretch(ng);
                    srcBytes[sIdx + 2] = SuppressBleedAndStretch(nr);
                    srcBytes[sIdx + 3] = 255;
                }
            }
        }

        if (cleanDarkEdges) {
            CleanDarkLidBorders(srcBytes, stride, w, h);
        }

        SkiaHelpers.WriteBgraBytes(image, srcBytes);
    }

    private static SKBitmap EstimateRollingBallSurface(SKBitmap source, int fullW, int fullH) {
        using var small = SkiaHelpers.ResizeFitMax(source, EstimateMaxDimension);
        var sw = small.Width;
        var sh = small.Height;
        var stride = small.RowBytes;
        var bytes = SkiaHelpers.CopyBgraBytes(small);

        var horiz = SeparableMaxHorizontal(bytes, stride, sw, sh, DilationRadius);
        var dilated = SeparableMaxVertical(horiz, stride, sw, sh, DilationRadius);

        using var dilatedBmp = new SKBitmap(sw, sh, SKColorType.Bgra8888, SKAlphaType.Premul);
        SkiaHelpers.WriteBgraBytes(dilatedBmp, dilated);

        using var blurred = SkiaHelpers.GaussianBlur(dilatedBmp, 4.0f);
        return SkiaHelpers.ResizeTo(blurred, fullW, fullH, highQuality: false);
    }

    private static byte[] SeparableMaxHorizontal(byte[] src, int stride, int w, int h, int radius) {
        var dst = new byte[src.Length];

        for (var y = 0; y < h; y++) {
            var row = y * stride;

            for (var x = 0; x < w; x++) {
                var x0 = Math.Max(0, x - radius);
                var x1 = Math.Min(w - 1, x + radius);
                byte maxB = 0, maxG = 0, maxR = 0;

                for (var kx = x0; kx <= x1; kx++) {
                    var idx = row + kx * 4;
                    if (src[idx] > maxB) {
                        maxB = src[idx];
                    }

                    if (src[idx + 1] > maxG) {
                        maxG = src[idx + 1];
                    }

                    if (src[idx + 2] > maxR) {
                        maxR = src[idx + 2];
                    }
                }

                var dstIdx = row + x * 4;
                dst[dstIdx] = maxB;
                dst[dstIdx + 1] = maxG;
                dst[dstIdx + 2] = maxR;
                dst[dstIdx + 3] = 255;
            }
        }

        return dst;
    }

    private static byte[] SeparableMaxVertical(byte[] src, int stride, int w, int h, int radius) {
        var dst = new byte[src.Length];

        for (var y = 0; y < h; y++) {
            var y0 = Math.Max(0, y - radius);
            var y1 = Math.Min(h - 1, y + radius);
            var dstRow = y * stride;

            for (var x = 0; x < w; x++) {
                byte maxB = 0, maxG = 0, maxR = 0;
                var xOff = x * 4;

                for (var ky = y0; ky <= y1; ky++) {
                    var idx = ky * stride + xOff;
                    if (src[idx] > maxB) {
                        maxB = src[idx];
                    }

                    if (src[idx + 1] > maxG) {
                        maxG = src[idx + 1];
                    }

                    if (src[idx + 2] > maxR) {
                        maxR = src[idx + 2];
                    }
                }

                var dstIdx = dstRow + xOff;
                dst[dstIdx] = maxB;
                dst[dstIdx + 1] = maxG;
                dst[dstIdx + 2] = maxR;
                dst[dstIdx + 3] = 255;
            }
        }

        return dst;
    }

    private static void CleanDarkLidBorders(byte[] bytes, int stride, int w, int h) {
        var borderX = Math.Max(2, (int)(w * 0.009));
        var borderY = Math.Max(2, (int)(h * 0.009));

        for (var y = 0; y < h; y++) {
            var isEdgeY = y < borderY || y >= h - borderY;
            var row = y * stride;

            for (var x = 0; x < w; x++) {
                if (!isEdgeY && x >= borderX && x < w - borderX) {
                    continue;
                }

                var idx = row + x * 4;
                var lum = (bytes[idx + 2] * 77 + bytes[idx + 1] * 150 + bytes[idx] * 29) >> 8;

                if (lum < 38) {
                    bytes[idx] = 255;
                    bytes[idx + 1] = 255;
                    bytes[idx + 2] = 255;
                    bytes[idx + 3] = 255;
                }
            }
        }
    }

    private static byte DivideChannel(byte value, byte background) {
        var safeBg = Math.Max(background, (byte)80);
        var scaled = (value * 255) / safeBg;
        return (byte)Math.Clamp(scaled, 0, 255);
    }

    private static byte SuppressBleedAndStretch(byte value) {
        if (value >= 228) {
            return 255;
        }

        if (value <= 22) {
            return 0;
        }

        var stretched = ((value - 22) * 255) / (228 - 22);
        return (byte)Math.Clamp(stretched, 0, 255);
    }
}
