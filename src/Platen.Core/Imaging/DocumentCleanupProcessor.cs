using SkiaSharp;

namespace Platen.Core.Imaging;

public sealed record RenderedImageResult(
    SKBitmap Image,
    bool IsGreyscale) : IDisposable {

    public void Dispose() {
        Image.Dispose();
    }
}

public static class DocumentCleanupProcessor {
    public static RenderedImageResult Render(string rawImagePath, PageEditState edit) {
        var image = SkiaHelpers.LoadAutoOriented(rawImagePath);

        try {
            image = ApplyGeometry(image, edit);
            var isGreyscale = ApplyCleanupMode(image, edit.CleanupMode);
            ApplyManualTone(image, edit);

            return new RenderedImageResult(image, isGreyscale);
        } catch {
            image.Dispose();
            throw;
        }
    }

    public static byte[] EncodeForPreview(SKBitmap image, int maxDimension, int jpegQuality) {
        using var resized = SkiaHelpers.ResizeFitMax(image, maxDimension, highQuality: true);
        return SkiaHelpers.EncodeJpeg(resized, jpegQuality, singleChannelGreyscale: false);
    }

    public static (byte[] JpegBytes, bool IsGreyscale, int Width, int Height) EncodeForPdf(
        SKBitmap image,
        bool preferGreyscale,
        int jpegQuality,
        int maxPixelDimension) {

        SKBitmap? scaled = null;
        var target = image;

        if (maxPixelDimension > 0 && Math.Max(image.Width, image.Height) > maxPixelDimension) {
            scaled = SkiaHelpers.ResizeFitMax(image, maxPixelDimension, highQuality: true);
            target = scaled;
        }

        try {
            var isGrey = preferGreyscale || DetectPureGreyscale(target);
            var jpegBytes = SkiaHelpers.EncodeJpeg(target, jpegQuality, singleChannelGreyscale: isGrey);
            return (jpegBytes, isGrey, target.Width, target.Height);
        } finally {
            scaled?.Dispose();
        }
    }

    private static SKBitmap ApplyGeometry(SKBitmap source, PageEditState edit) {
        var current = source;
        var normRot = ((edit.RotationDegrees % 360) + 360) % 360;

        if (normRot != 0) {
            var rotated = SkiaHelpers.RotateRightAngle(current, normRot);
            current.Dispose();
            current = rotated;
        }

        if (Math.Abs(edit.DeskewDegrees) >= 0.1) {
            var deskewed = SkiaHelpers.RotateSmallAngleWhiteFill(current, (float)edit.DeskewDegrees);
            current.Dispose();
            current = deskewed;
        }

        var crop = edit.EffectiveCrop;
        if (!crop.IsFull) {
            var rx = (int)Math.Round(crop.X * current.Width);
            var ry = (int)Math.Round(crop.Y * current.Height);
            var rw = (int)Math.Round(crop.Width * current.Width);
            var rh = (int)Math.Round(crop.Height * current.Height);

            var cropped = SkiaHelpers.Crop(current, rx, ry, rw, rh);
            current.Dispose();
            current = cropped;
        }

        return current;
    }

    private static bool ApplyCleanupMode(SKBitmap image, CleanupMode mode) {
        switch (mode) {
            case CleanupMode.MagicDocument:
                MorphologicalBackground.NormalisePaper(image, toGreyscale: false, cleanDarkEdges: true);
                return false;

            case CleanupMode.CrispGreyscale:
                MorphologicalBackground.NormalisePaper(image, toGreyscale: true, cleanDarkEdges: true);
                return true;

            case CleanupMode.HighContrastBw:
                SauvolaBinariser.Apply(image, windowRadius: Math.Clamp(image.Width / 120, 12, 28));
                return true;

            case CleanupMode.PhotoVivid:
                ApplyPhotoVivid(image);
                return false;

            default:
                return false;
        }
    }

    private static void ApplyPhotoVivid(SKBitmap image) {
        var bytes = SkiaHelpers.CopyBgraBytes(image);

        for (var i = 0; i < bytes.Length; i += 4) {
            double b = bytes[i];
            double g = bytes[i + 1];
            double r = bytes[i + 2];

            // Gentle contrast + subtle saturation lift without blowing out highlights.
            r = (r - 128.0) * 1.06 + 128.0;
            g = (g - 128.0) * 1.06 + 128.0;
            b = (b - 128.0) * 1.06 + 128.0;

            var lum = 0.299 * r + 0.587 * g + 0.114 * b;
            r = lum + (r - lum) * 1.12;
            g = lum + (g - lum) * 1.12;
            b = lum + (b - lum) * 1.12;

            bytes[i] = (byte)Math.Clamp((int)Math.Round(b), 0, 255);
            bytes[i + 1] = (byte)Math.Clamp((int)Math.Round(g), 0, 255);
            bytes[i + 2] = (byte)Math.Clamp((int)Math.Round(r), 0, 255);
        }

        SkiaHelpers.WriteBgraBytes(image, bytes);
        ApplyUnsharpMask(image, amount: 0.35);
    }

    private static void ApplyManualTone(SKBitmap image, PageEditState edit) {
        if (edit.Brightness != 0 || edit.Contrast != 0) {
            var bytes = SkiaHelpers.CopyBgraBytes(image);
            var brightDelta = Math.Clamp(edit.Brightness, -50, 50) * 2.2;
            var contrastFactor = 1.0 + Math.Clamp(edit.Contrast, -50, 50) / 70.0;

            for (var i = 0; i < bytes.Length; i += 4) {
                for (var c = 0; c < 3; c++) {
                    var v = (bytes[i + c] - 128.0) * contrastFactor + 128.0 + brightDelta;
                    bytes[i + c] = (byte)Math.Clamp((int)Math.Round(v), 0, 255);
                }
            }

            SkiaHelpers.WriteBgraBytes(image, bytes);
        }

        if (edit.Sharpness > 0) {
            var amount = Math.Clamp(edit.Sharpness, 1, 100) / 55.0;
            ApplyUnsharpMask(image, amount);
        }
    }

    private static void ApplyUnsharpMask(SKBitmap image, double amount) {
        using var blurred = SkiaHelpers.GaussianBlur(image, 1.2f);
        var src = SkiaHelpers.CopyBgraBytes(image);
        var blur = SkiaHelpers.CopyBgraBytes(blurred);

        for (var i = 0; i < src.Length; i += 4) {
            for (var c = 0; c < 3; c++) {
                var detail = src[i + c] - blur[i + c];
                var sharpened = src[i + c] + detail * amount;
                src[i + c] = (byte)Math.Clamp((int)Math.Round(sharpened), 0, 255);
            }
        }

        SkiaHelpers.WriteBgraBytes(image, src);
    }

    private static bool DetectPureGreyscale(SKBitmap image) {
        var bytes = SkiaHelpers.CopyBgraBytes(image);
        var stride = image.RowBytes;
        var stepX = Math.Max(1, image.Width / 96);
        var stepY = Math.Max(1, image.Height / 96);

        for (var y = 0; y < image.Height; y += stepY) {
            var row = y * stride;

            for (var x = 0; x < image.Width; x += stepX) {
                var idx = row + x * 4;
                var b = bytes[idx];
                var g = bytes[idx + 1];
                var r = bytes[idx + 2];
                var spread = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));

                if (spread > 3) {
                    return false;
                }
            }
        }

        return true;
    }
}
