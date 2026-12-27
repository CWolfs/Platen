using Platen.Core.Imaging;
using Platen.Core.Ocr;
using Platen.Core.Presets;
using Platen.Core.Session;

namespace Platen.Core.Export;

public enum ExportFormat {
    Pdf,
    Jpeg,
    Png
}

public enum ExportQualityTier {
    Compact,
    Balanced,
    High,
    Maximum
}

public sealed record ExportOptions(
    ExportFormat Format,
    ExportQualityTier Quality,
    bool SearchableOcr,
    string OutputPath,
    bool AllowOverwrite = false);

public sealed record ExportResult(
    IReadOnlyList<string> WrittenFiles,
    long TotalBytes,
    int PageCount,
    bool OcrApplied);

public sealed class ExportService {
    public async Task<ExportResult> ExportAsync(
        DocumentSession session,
        ExportOptions options,
        Action<string>? onProgress,
        CancellationToken cancellationToken) {

        var snapshots = session.CaptureSnapshots();
        if (snapshots.Count == 0) {
            throw new InvalidOperationException("No pages to save. Scan or import a page first.");
        }

        var directory = Path.GetDirectoryName(options.OutputPath);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory);
        }

        return options.Format switch {
            ExportFormat.Pdf => await ExportPdfAsync(session, snapshots, options, onProgress, cancellationToken).ConfigureAwait(false),
            ExportFormat.Jpeg => await ExportImagesAsync(session, snapshots, options, isPng: false, onProgress, cancellationToken).ConfigureAwait(false),
            ExportFormat.Png => await ExportImagesAsync(session, snapshots, options, isPng: true, onProgress, cancellationToken).ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(options))
        };
    }

    public static (int JpegQuality, int MaxDpi) ResolveQualityParameters(ExportQualityTier tier) {
        return tier switch {
            ExportQualityTier.Compact => (64, 150),
            ExportQualityTier.Balanced => (78, 220),
            ExportQualityTier.High => (88, 300),
            ExportQualityTier.Maximum => (95, 0),
            _ => (78, 220)
        };
    }

    private static async Task<ExportResult> ExportPdfAsync(
        DocumentSession session,
        IReadOnlyList<PageSnapshot> snapshots,
        ExportOptions options,
        Action<string>? onProgress,
        CancellationToken cancellationToken) {

        var (jpegQuality, maxDpi) = ResolveQualityParameters(options.Quality);
        var payloads = new List<PdfPagePayload>(snapshots.Count);
        var ocrApplied = false;

        for (var i = 0; i < snapshots.Count; i++) {
            cancellationToken.ThrowIfCancellationRequested();
            var snap = snapshots[i];
            onProgress?.Invoke($"Preparing page {i + 1} of {snapshots.Count}");

            using var rendered = DocumentCleanupProcessor.Render(snap.RawPath, snap.Edit);
            var sourceDpi = Math.Max(72, snap.Dpi);
            var maxPixels = maxDpi > 0 && sourceDpi > maxDpi
                ? (int)Math.Round(Math.Max(rendered.Image.Width, rendered.Image.Height) * ((double)maxDpi / sourceDpi))
                : 0;

            var (jpegBytes, isGrey, outW, outH) = DocumentCleanupProcessor.EncodeForPdf(
                rendered.Image,
                rendered.IsGreyscale,
                jpegQuality,
                maxPixels);

            OcrPageResult? ocr = null;
            if (options.SearchableOcr) {
                onProgress?.Invoke($"Reading text on page {i + 1} of {snapshots.Count}");
                ocr = await session.GetOrRunOcrForSnapshotAsync(snap, rendered.Image, cancellationToken).ConfigureAwait(false);
                if (ocr.Words.Count > 0) {
                    ocrApplied = true;
                }
            }

            var widthPoints = (rendered.Image.Width / (double)sourceDpi) * 72.0;
            var heightPoints = (rendered.Image.Height / (double)sourceDpi) * 72.0;

            payloads.Add(new PdfPagePayload(
                jpegBytes,
                outW,
                outH,
                Math.Max(18.0, widthPoints),
                Math.Max(18.0, heightPoints),
                isGrey,
                ocr));
        }

        var dir = Path.GetDirectoryName(options.OutputPath) ?? Environment.CurrentDirectory;
        var tempPath = Path.Combine(dir, $".platen-{Guid.NewGuid():N}.tmp");

        try {
            await using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                CompactPdfWriter.Write(fs, payloads);
            }

            var finalPath = PublishFileSafely(tempPath, options.OutputPath, options.AllowOverwrite, ExportFormat.Pdf, snapshots.Count);
            var fileInfo = new FileInfo(finalPath);
            session.MarkExported(snapshots);
            return new ExportResult([finalPath], fileInfo.Length, snapshots.Count, ocrApplied);
        } finally {
            TryDeleteFile(tempPath);
        }
    }

    private static Task<ExportResult> ExportImagesAsync(
        DocumentSession session,
        IReadOnlyList<PageSnapshot> snapshots,
        ExportOptions options,
        bool isPng,
        Action<string>? onProgress,
        CancellationToken cancellationToken) {

        var (jpegQuality, maxDpi) = ResolveQualityParameters(options.Quality);
        var ext = isPng ? ".png" : ".jpg";
        var dir = Path.GetDirectoryName(options.OutputPath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(options.OutputPath);
        var format = isPng ? ExportFormat.Png : ExportFormat.Jpeg;
        var written = new List<string>(snapshots.Count);
        var totalBytes = 0L;

        for (var i = 0; i < snapshots.Count; i++) {
            cancellationToken.ThrowIfCancellationRequested();
            onProgress?.Invoke($"Saving image {i + 1} of {snapshots.Count}");

            var desiredPath = snapshots.Count == 1
                ? Path.Combine(dir, baseName + ext)
                : Path.Combine(dir, $"{baseName}_{i + 1:D2}{ext}");

            // Only allow overwrite when the exact path matches what Save As confirmed.
            var canOverwriteThisFile = options.AllowOverwrite &&
                snapshots.Count == 1 &&
                string.Equals(Path.GetFullPath(desiredPath), Path.GetFullPath(options.OutputPath), StringComparison.OrdinalIgnoreCase);

            var tempPath = Path.Combine(dir, $".platen-{Guid.NewGuid():N}.tmp");

            try {
                using var rendered = DocumentCleanupProcessor.Render(snapshots[i].RawPath, snapshots[i].Edit);
                var sourceDpi = Math.Max(72, snapshots[i].Dpi);
                var maxPixels = !isPng && maxDpi > 0 && sourceDpi > maxDpi
                    ? (int)Math.Round(Math.Max(rendered.Image.Width, rendered.Image.Height) * ((double)maxDpi / sourceDpi))
                    : 0;

                var bytes = isPng
                    ? SkiaHelpers.EncodePng(rendered.Image)
                    : DocumentCleanupProcessor.EncodeForPdf(rendered.Image, rendered.IsGreyscale, jpegQuality, maxPixels).JpegBytes;

                using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    fs.Write(bytes, 0, bytes.Length);
                }

                var finalPath = PublishFileSafely(tempPath, desiredPath, canOverwriteThisFile, format, 1);
                written.Add(finalPath);
                totalBytes += new FileInfo(finalPath).Length;
            } finally {
                TryDeleteFile(tempPath);
            }
        }

        session.MarkExported(snapshots);
        return Task.FromResult(new ExportResult(written, totalBytes, snapshots.Count, false));
    }

    private static string PublishFileSafely(
        string tempPath,
        string desiredPath,
        bool allowOverwrite,
        ExportFormat format,
        int pageCount) {

        if (allowOverwrite) {
            File.Move(tempPath, desiredPath, overwrite: true);
            return desiredPath;
        }

        var dir = Path.GetDirectoryName(desiredPath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(desiredPath);

        for (var attempt = 0; attempt < 16; attempt++) {
            var candidate = attempt == 0
                ? desiredPath
                : FilenameResolver.ResolveCollisionSafePath(dir, baseName, format, pageCount);

            try {
                File.Move(tempPath, candidate, overwrite: false);
                return candidate;
            } catch (IOException) when (File.Exists(candidate)) {
                // Destination appeared concurrently; retry with the next collision-safe suffix.
            }
        }

        var fallback = Path.Combine(dir, $"{baseName}_{Guid.NewGuid().ToString("N")[..6]}{Path.GetExtension(desiredPath)}");
        File.Move(tempPath, fallback, overwrite: false);
        return fallback;
    }

    private static void TryDeleteFile(string path) {
        try {
            if (File.Exists(path)) {
                File.Delete(path);
            }
        } catch {
            // Best-effort temp cleanup.
        }
    }
}
