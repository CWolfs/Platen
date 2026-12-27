using System.Text;
using Platen.Core.Export;
using Platen.Core.Imaging;
using Platen.Core.Ocr;
using Platen.Core.Presets;
using Platen.Core.Session;
using SkiaSharp;
using Xunit;

namespace Platen.Tests;

public sealed class ImagingAndExportTests {
    private static SKBitmap CreateBitmap(int w, int h, SKColor fill) {
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(fill);
        return bmp;
    }

    [Fact]
    public void BlankPageDetectorFlagsCleanWhiteSheetAndAcceptsTextSheet() {
        using var blank = CreateBitmap(400, 520, new SKColor(250, 250, 250));
        Assert.True(BlankPageDetector.IsLikelyBlank(blank));

        using var withText = CreateBitmap(400, 520, new SKColor(250, 250, 250));
        using (var canvas = new SKCanvas(withText))
        using (var paint = new SKPaint { Color = new SKColor(25, 25, 25), StrokeWidth = 2 }) {
            for (var y = 80; y < 380; y += 22) {
                canvas.DrawLine(50, y, 340, y, paint);
            }
        }

        Assert.False(BlankPageDetector.IsLikelyBlank(withText));
    }

    [Fact]
    public void SauvolaAndRollingBallProduceCleanDocumentOutput() {
        using var receipt = new SKBitmap(320, 400, SKColorType.Bgra8888, SKAlphaType.Premul);

        for (var y = 0; y < receipt.Height; y++) {
            var shade = (byte)(170 + (y * 65) / receipt.Height);

            for (var x = 0; x < receipt.Width; x++) {
                var isText = (y % 28 is >= 10 and <= 14) && (x >= 40 && x <= 260) && ((x / 6) % 2 == 0);
                var v = isText ? (byte)Math.Max(20, shade - 110) : shade;
                receipt.SetPixel(x, y, new SKColor(v, v, v));
            }
        }

        using var forMagic = receipt.Copy();
        MorphologicalBackground.NormalisePaper(forMagic, toGreyscale: true, cleanDarkEdges: true);
        Assert.True(forMagic.GetPixel(10, 10).Red >= 240);

        using var forSauvola = receipt.Copy();
        SauvolaBinariser.Apply(forSauvola, 14);
        Assert.Equal(255, forSauvola.GetPixel(10, 10).Red);
        // x=48 has (48/6)%2 == 0, which is an ink pixel on the text row y=12.
        Assert.True(forSauvola.GetPixel(48, 12).Red < 60);
    }

    [Fact]
    public void DeskewEstimatorStraightensTiltedTextLinesEndToEnd() {
        using var upright = CreateBitmap(500, 640, SKColors.White);
        using (var canvas = new SKCanvas(upright))
        using (var paint = new SKPaint { Color = new SKColor(20, 20, 20), StrokeWidth = 3 }) {
            for (var y = 80; y < 560; y += 26) {
                canvas.DrawLine(60, y, 440, y, paint);
            }
        }

        // Tilt the page by +4 degrees clockwise.
        using var skewed = SkiaHelpers.RotateSmallAngleWhiteFill(upright, 4.0f);
        var estimated = DeskewEstimator.EstimateAngleDegrees(skewed);

        Assert.InRange(estimated, -5.0, -3.0);

        using var corrected = SkiaHelpers.RotateSmallAngleWhiteFill(skewed, (float)estimated);
        var residual = DeskewEstimator.EstimateAngleDegrees(corrected);
        Assert.InRange(Math.Abs(residual), 0.0, 0.75);
    }

    [Fact]
    public void MultiItemSplitterFindsTwoSeparateItemsOnFlatbed() {
        using var bed = CreateBitmap(400, 500, new SKColor(248, 248, 248));
        using (var canvas = new SKCanvas(bed)) {
            using var p1 = new SKPaint { Color = new SKColor(45, 70, 110) };
            using var p2 = new SKPaint { Color = new SKColor(120, 60, 50) };
            canvas.DrawRect(40, 40, 140, 140, p1);
            canvas.DrawRect(200, 260, 160, 180, p2);
        }

        var items = MultiItemSplitter.DetectItems(bed);
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void CompactPdfWriterUsesSingleChannelJpegBinaryHeaderAndWinAnsiHex() {
        using var img = CreateBitmap(200, 260, SKColors.White);
        var (jpeg, isGrey, w, h) = DocumentCleanupProcessor.EncodeForPdf(img, preferGreyscale: true, jpegQuality: 80, maxPixelDimension: 0);

        Assert.True(isGrey);
        Assert.Equal(1, CompactPdfWriter.ReadJpegComponentCount(jpeg));

        var ocr = new OcrPageResult(
            "Invoice £42.50 €10",
            w,
            h,
            [
                new OcrWordBox("Invoice", 20, 30, 80, 18, 0),
                new OcrWordBox("£42.50", 108, 30, 60, 18, 0),
                new OcrWordBox("€10", 172, 30, 24, 18, 0)
            ]);

        using var ms = new MemoryStream();
        CompactPdfWriter.Write(ms, [new PdfPagePayload(jpeg, w, h, 595.28, 841.89, isGrey, ocr)]);

        var pdfBytes = ms.ToArray();
        Assert.Equal(0xE2, pdfBytes[10]);
        Assert.Equal(0xE3, pdfBytes[11]);
        Assert.Equal(0xCF, pdfBytes[12]);
        Assert.Equal(0xD3, pdfBytes[13]);

        var ascii = Encoding.ASCII.GetString(pdfBytes);
        Assert.StartsWith("%PDF-1.4\n", ascii);
        Assert.Contains("/ColorSpace /DeviceGray", ascii);
        Assert.Contains("3 Tr", ascii);
        // '£' is 0xA3 and '€' is 0x80 in Windows-1252.
        Assert.Contains("A334322E3530", ascii);
        Assert.Contains("803130", ascii);
        Assert.Contains("%%EOF\n", ascii);
    }

    [Fact]
    public void EncodeForPdfPreservesColourForPageWithSmallRedStamp() {
        using var img = CreateBitmap(400, 500, SKColors.White);
        using (var canvas = new SKCanvas(img))
        using (var redPaint = new SKPaint { Color = new SKColor(210, 20, 20) }) {
            canvas.DrawRect(280, 380, 28, 28, redPaint);
        }

        var (jpeg, isGrey, _, _) = DocumentCleanupProcessor.EncodeForPdf(img, preferGreyscale: false, jpegQuality: 80, maxPixelDimension: 0);

        Assert.False(isGrey);
        Assert.Equal(3, CompactPdfWriter.ReadJpegComponentCount(jpeg));
    }

    [Fact]
    public async Task ExportServiceQuickSaveNeverOverwritesExistingFile() {
        var dir = Path.Combine(Path.GetTempPath(), "platen-exp-test-" + Guid.NewGuid().ToString("N")[..8]);
        var sessDir = Path.Combine(dir, "sess");
        Directory.CreateDirectory(dir);

        try {
            var existingPath = Path.Combine(dir, "Invoice.pdf");
            await File.WriteAllTextAsync(existingPath, "original-user-pdf");

            var ocr = new WinRtOcrService();
            using var session = new DocumentSession(ocr, sessDir);
            using var sample = CreateBitmap(200, 260, SKColors.White);
            var jpg = SkiaHelpers.EncodeJpeg(sample, 80, singleChannelGreyscale: true);
            session.AddPageFromBytes(jpg, ".jpg", "Flatbed", 200, CleanupMode.Original, false, false);

            var exporter = new ExportService();
            var result = await exporter.ExportAsync(
                session,
                new ExportOptions(ExportFormat.Pdf, ExportQualityTier.Compact, false, existingPath, AllowOverwrite: false),
                null,
                CancellationToken.None);

            Assert.Equal("original-user-pdf", await File.ReadAllTextAsync(existingPath));
            Assert.NotEqual(existingPath, result.WrittenFiles[0]);
            Assert.True(File.Exists(result.WrittenFiles[0]));
        } finally {
            if (Directory.Exists(dir)) {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    public async Task MultiPageSaveAsNeverOverwritesUnapprovedNumberedImages() {
        var dir = Path.Combine(Path.GetTempPath(), "platen-mp-test-" + Guid.NewGuid().ToString("N")[..8]);
        var sessDir = Path.Combine(dir, "sess");
        Directory.CreateDirectory(dir);

        try {
            var existing01 = Path.Combine(dir, "Invoice_01.jpg");
            var existing02 = Path.Combine(dir, "Invoice_02.jpg");
            await File.WriteAllTextAsync(existing01, "keep-01");
            await File.WriteAllTextAsync(existing02, "keep-02");

            var ocr = new WinRtOcrService();
            using var session = new DocumentSession(ocr, sessDir);
            using var sample = CreateBitmap(200, 260, SKColors.White);
            var jpg = SkiaHelpers.EncodeJpeg(sample, 80, singleChannelGreyscale: true);
            session.AddPageFromBytes(jpg, ".jpg", "Flatbed", 200, CleanupMode.Original, false, false);
            session.AddPageFromBytes(jpg, ".jpg", "Flatbed", 200, CleanupMode.Original, false, false);

            var exporter = new ExportService();
            var result = await exporter.ExportAsync(
                session,
                new ExportOptions(ExportFormat.Jpeg, ExportQualityTier.Balanced, false, Path.Combine(dir, "Invoice.jpg"), AllowOverwrite: true),
                null,
                CancellationToken.None);

            Assert.Equal("keep-01", await File.ReadAllTextAsync(existing01));
            Assert.Equal("keep-02", await File.ReadAllTextAsync(existing02));
            Assert.Equal(2, result.WrittenFiles.Count);
            Assert.DoesNotContain(existing01, result.WrittenFiles);
            Assert.DoesNotContain(existing02, result.WrittenFiles);
        } finally {
            if (Directory.Exists(dir)) {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    public void RotatingSplitPageTransformsCropToPreserveSelectedHalf() {
        var root = Path.Combine(Path.GetTempPath(), "platen-rotcrop-" + Guid.NewGuid().ToString("N")[..8]);
        var ocr = new WinRtOcrService();

        using var session = new DocumentSession(ocr, root);
        using var spread = new SKBitmap(200, 100, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(spread)) {
            canvas.Clear(SKColors.White);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(100, 0, 100, 100, red);
        }

        var jpg = SkiaHelpers.EncodeJpeg(spread, 92, singleChannelGreyscale: false);
        var page = session.AddPageFromBytes(jpg, ".jpg", "Flatbed", 200, CleanupMode.Original, false, false);
        var split = session.SplitBookSpread(page.Id);

        // Rotate the white left-half page 90 degrees clockwise.
        session.UpdateEdit(split[0].Id, split[0].Edit with { RotationDegrees = 90 });

        using var rendered = session.RenderFullPage(split[0].Id);
        Assert.Equal(100, rendered.Image.Width);
        Assert.Equal(100, rendered.Image.Height);
        // Every sampled pixel must stay white, not leak red from the right half.
        var px = rendered.Image.GetPixel(50, 50);
        Assert.True(px.Red > 240 && px.Green > 240 && px.Blue > 240);
    }

    [Fact]
    public void AllBuiltInPresetsUseSupportedEnvyResolutions() {
        int[] supported = [75, 100, 200, 300, 600, 1200];

        foreach (var preset in BuiltInPresets.CreateDefaults()) {
            Assert.Contains(preset.Dpi, supported);
        }
    }

    [Fact]
    public void FilenameResolverBuildsCollisionSafePaths() {
        var dir = Path.Combine(Path.GetTempPath(), "platen-name-test-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);

        try {
            var now = new DateTimeOffset(2026, 12, 27, 19, 15, 0, TimeSpan.Zero);
            var baseName = FilenameResolver.BuildBaseName("Gas Bill / Dec", "{date}_{title}", "Document PDF", now);
            Assert.Equal("2026-12-27_Gas_Bill___Dec", baseName);

            var first = FilenameResolver.ResolveCollisionSafePath(dir, "Report", ExportFormat.Pdf, 1);
            File.WriteAllText(first, "stub");

            var second = FilenameResolver.ResolveCollisionSafePath(dir, "Report", ExportFormat.Pdf, 1);
            Assert.EndsWith("Report_2.pdf", second);
        } finally {
            if (Directory.Exists(dir)) {
                Directory.Delete(dir, true);
            }
        }
    }
}
