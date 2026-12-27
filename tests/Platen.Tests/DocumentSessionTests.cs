using Platen.Core.Imaging;
using Platen.Core.Ocr;
using Platen.Core.Session;
using SkiaSharp;
using Xunit;

namespace Platen.Tests;

public sealed class DocumentSessionTests {
    private static byte[] CreateSampleJpeg(SKColor fill, bool addLines = true) {
        using var img = new SKBitmap(240, 320, SKColorType.Bgra8888, SKAlphaType.Premul);

        using (var canvas = new SKCanvas(img)) {
            canvas.Clear(fill);

            if (addLines) {
                using var paint = new SKPaint { Color = new SKColor(20, 20, 20), StrokeWidth = 2 };
                for (var y = 40; y < 240; y += 24) {
                    canvas.DrawLine(30, y, 210, y, paint);
                }
            }
        }

        return SkiaHelpers.EncodeJpeg(img, 85, singleChannelGreyscale: false);
    }

    [Fact]
    public void RawScanRemainsImmutableAcrossNonDestructiveEdits() {
        var root = Path.Combine(Path.GetTempPath(), "platen-sess-" + Guid.NewGuid().ToString("N")[..8]);
        var ocr = new WinRtOcrService();

        using var session = new DocumentSession(ocr, root);
        var bytes = CreateSampleJpeg(new SKColor(235, 235, 235));
        var page = session.AddPageFromBytes(bytes, ".jpg", "Bed", 300, CleanupMode.Original, false, false);
        var rawBefore = File.ReadAllBytes(page.RawPath);

        session.UpdateEdit(page.Id, page.Edit with {
            CleanupMode = CleanupMode.HighContrastBw,
            RotationDegrees = 90,
            Crop = new NormalisedRect(0.1, 0.1, 0.8, 0.8)
        });

        var rawAfter = File.ReadAllBytes(page.RawPath);
        Assert.Equal(rawBefore, rawAfter);
        Assert.Equal(2, session.GetPage(page.Id)!.Version);
    }

    [Fact]
    public void DuplexInterleaveReversesBacksAndOrdersCorrectly() {
        var root = Path.Combine(Path.GetTempPath(), "platen-dup-" + Guid.NewGuid().ToString("N")[..8]);
        var ocr = new WinRtOcrService();

        using var session = new DocumentSession(ocr, root);
        var sample = CreateSampleJpeg(new SKColor(245, 245, 245));

        var f1 = session.AddPageFromBytes(sample, ".jpg", "ADF", 200, CleanupMode.Original, false, false);
        var f2 = session.AddPageFromBytes(sample, ".jpg", "ADF", 200, CleanupMode.Original, false, false);
        var f3 = session.AddPageFromBytes(sample, ".jpg", "ADF", 200, CleanupMode.Original, false, false);

        var b3 = session.AddPageFromBytes(sample, ".jpg", "ADF", 200, CleanupMode.Original, false, false);
        var b2 = session.AddPageFromBytes(sample, ".jpg", "ADF", 200, CleanupMode.Original, false, false);
        var b1 = session.AddPageFromBytes(sample, ".jpg", "ADF", 200, CleanupMode.Original, false, false);

        session.InterleaveDuplexBacks([f1.Id, f2.Id, f3.Id], [b3.Id, b2.Id, b1.Id], reverseBacks: true);

        var ordered = session.GetPages().Select(p => p.Id).ToList();
        Assert.Equal([f1.Id, b1.Id, f2.Id, b2.Id, f3.Id, b3.Id], ordered);
    }

    [Fact]
    public void SplitBookSpreadCreatesLeftAndRightPages() {
        var root = Path.Combine(Path.GetTempPath(), "platen-spread-" + Guid.NewGuid().ToString("N")[..8]);
        var ocr = new WinRtOcrService();

        using var session = new DocumentSession(ocr, root);
        var sample = CreateSampleJpeg(new SKColor(248, 248, 248));
        var page = session.AddPageFromBytes(sample, ".jpg", "Bed", 300, CleanupMode.Original, false, false);

        var split = session.SplitBookSpread(page.Id);

        Assert.Equal(2, split.Count);
        Assert.Equal(2, session.GetPages().Count);
        Assert.Equal(0.0, split[0].Edit.EffectiveCrop.X, 3);
        Assert.Equal(0.5, split[1].Edit.EffectiveCrop.X, 3);
    }

    [Fact]
    public void RemoveBlankPagesRemovesOnlyDetectedBlankSheets() {
        var root = Path.Combine(Path.GetTempPath(), "platen-blank-" + Guid.NewGuid().ToString("N")[..8]);
        var ocr = new WinRtOcrService();

        using var session = new DocumentSession(ocr, root);
        var filled = CreateSampleJpeg(new SKColor(250, 250, 250), addLines: true);
        var blank = CreateSampleJpeg(new SKColor(252, 252, 252), addLines: false);

        var p1 = session.AddPageFromBytes(filled, ".jpg", "ADF", 200, CleanupMode.Original, false, false);
        var p2 = session.AddPageFromBytes(blank, ".jpg", "ADF", 200, CleanupMode.Original, false, false);

        Assert.False(p1.IsBlank);
        Assert.True(p2.IsBlank);

        var removed = session.RemoveBlankPages();
        Assert.Equal(1, removed);
        Assert.Single(session.GetPages());
        Assert.Equal(p1.Id, session.GetPages()[0].Id);
    }
}
