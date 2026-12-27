using System.Runtime.InteropServices;
using SkiaSharp;

namespace Platen.Core.Imaging;

public static class SkiaHelpers {
    public static readonly SKSamplingOptions HighQualitySampling = new(SKCubicResampler.Mitchell);
    public static readonly SKSamplingOptions LinearSampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public static SKBitmap LoadAutoOriented(string filePath) {
        using var stream = File.OpenRead(filePath);
        using var codec = SKCodec.Create(stream)
            ?? throw new InvalidOperationException($"Could not decode image '{Path.GetFileName(filePath)}'.");

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());

        if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput) {
            bitmap.Dispose();
            throw new InvalidOperationException($"Image decode failed ({result}).");
        }

        return ApplyExifOrigin(bitmap, codec.EncodedOrigin);
    }

    public static (int Width, int Height) IdentifyOrientedDimensions(string filePath) {
        using var stream = File.OpenRead(filePath);
        using var codec = SKCodec.Create(stream);

        if (codec is null) {
            return (0, 0);
        }

        var w = codec.Info.Width;
        var h = codec.Info.Height;

        var swapsAxes = codec.EncodedOrigin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;

        return swapsAxes ? (h, w) : (w, h);
    }

    public static SKBitmap ResizeTo(SKBitmap source, int width, int height, bool highQuality = true) {
        var targetInfo = new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        var sampling = highQuality ? HighQualitySampling : LinearSampling;
        return source.Resize(targetInfo, sampling)
            ?? throw new InvalidOperationException("Image resize failed.");
    }

    public static SKBitmap ResizeFitMax(SKBitmap source, int maxDimension, bool highQuality = false) {
        var longest = Math.Max(source.Width, source.Height);
        if (maxDimension <= 0 || longest <= maxDimension) {
            return source.Copy();
        }

        var scale = (double)maxDimension / longest;
        var targetW = Math.Max(1, (int)Math.Round(source.Width * scale));
        var targetH = Math.Max(1, (int)Math.Round(source.Height * scale));
        return ResizeTo(source, targetW, targetH, highQuality);
    }

    public static SKBitmap RotateRightAngle(SKBitmap source, int degrees) {
        var norm = ((degrees % 360) + 360) % 360;
        if (norm == 0) {
            return source.Copy();
        }

        var swap = norm is 90 or 270;
        var dst = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);

        using var canvas = new SKCanvas(dst);
        canvas.Clear(SKColors.White);

        if (norm == 90) {
            canvas.Translate(dst.Width, 0);
            canvas.RotateDegrees(90);
        } else if (norm == 180) {
            canvas.Translate(dst.Width, dst.Height);
            canvas.RotateDegrees(180);
        } else if (norm == 270) {
            canvas.Translate(0, dst.Height);
            canvas.RotateDegrees(270);
        }

        canvas.DrawBitmap(source, 0, 0);
        return dst;
    }

    public static SKBitmap RotateSmallAngleWhiteFill(SKBitmap source, float angleDegrees) {
        var dst = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);

        using var canvas = new SKCanvas(dst);
        canvas.Clear(SKColors.White);
        canvas.Translate(source.Width * 0.5f, source.Height * 0.5f);
        canvas.RotateDegrees(angleDegrees);
        canvas.Translate(-source.Width * 0.5f, -source.Height * 0.5f);

        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0, HighQualitySampling);
        return dst;
    }

    public static SKBitmap Crop(SKBitmap source, int x, int y, int width, int height) {
        var rx = Math.Clamp(x, 0, Math.Max(0, source.Width - 1));
        var ry = Math.Clamp(y, 0, Math.Max(0, source.Height - 1));
        var rw = Math.Clamp(width, 1, source.Width - rx);
        var rh = Math.Clamp(height, 1, source.Height - ry);

        var dst = new SKBitmap(rw, rh, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.DrawBitmap(source, new SKRect(rx, ry, rx + rw, ry + rh), new SKRect(0, 0, rw, rh));
        return dst;
    }

    public static SKBitmap GaussianBlur(SKBitmap source, float sigma) {
        var dst = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);

        using var canvas = new SKCanvas(dst);
        using var paint = new SKPaint {
            ImageFilter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp)
        };

        canvas.DrawBitmap(source, 0, 0, paint);
        return dst;
    }

    public static byte[] CopyBgraBytes(SKBitmap bitmap) {
        var total = bitmap.ByteCount;
        var buffer = new byte[total];
        Marshal.Copy(bitmap.GetPixels(), buffer, 0, total);
        return buffer;
    }

    public static void WriteBgraBytes(SKBitmap bitmap, byte[] buffer) {
        Marshal.Copy(buffer, 0, bitmap.GetPixels(), Math.Min(buffer.Length, bitmap.ByteCount));
    }

    public static byte[] EncodeJpeg(SKBitmap source, int quality, bool singleChannelGreyscale) {
        var clampedQ = Math.Clamp(quality, 40, 96);

        if (singleChannelGreyscale) {
            using var grey = ConvertToGray8(source);
            using var greyImg = SKImage.FromBitmap(grey);
            using var greyData = greyImg.Encode(SKEncodedImageFormat.Jpeg, clampedQ);
            return greyData.ToArray();
        }

        using var img = SKImage.FromBitmap(source);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, clampedQ);
        return data.ToArray();
    }

    public static byte[] EncodePng(SKBitmap source) {
        using var img = SKImage.FromBitmap(source);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static SKBitmap ConvertToGray8(SKBitmap source) {
        var w = source.Width;
        var h = source.Height;
        var srcBytes = CopyBgraBytes(source);
        var grey = new SKBitmap(new SKImageInfo(w, h, SKColorType.Gray8, SKAlphaType.Opaque));
        var rowBytes = grey.RowBytes;
        var dstBytes = new byte[rowBytes * h];

        for (var y = 0; y < h; y++) {
            var srcRow = y * source.RowBytes;
            var dstRow = y * rowBytes;

            for (var x = 0; x < w; x++) {
                var idx = srcRow + x * 4;
                var b = srcBytes[idx];
                var g = srcBytes[idx + 1];
                var r = srcBytes[idx + 2];
                dstBytes[dstRow + x] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
            }
        }

        Marshal.Copy(dstBytes, 0, grey.GetPixels(), dstBytes.Length);
        return grey;
    }

    private static SKBitmap ApplyExifOrigin(SKBitmap bitmap, SKEncodedOrigin origin) {
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default) {
            return bitmap;
        }

        var swap = origin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;

        var dst = new SKBitmap(swap ? bitmap.Height : bitmap.Width, swap ? bitmap.Width : bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.Clear(SKColors.White);

        switch (origin) {
            case SKEncodedOrigin.TopRight:
                canvas.Translate(dst.Width, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.Translate(dst.Width, dst.Height);
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Translate(0, dst.Height);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(dst.Width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(dst.Width, dst.Height);
                canvas.RotateDegrees(270);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, dst.Height);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);
        bitmap.Dispose();
        return dst;
    }
}
