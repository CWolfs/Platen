using System.Collections.Concurrent;
using Platen.Core.Imaging;
using Platen.Core.Ocr;
using SkiaSharp;

namespace Platen.Core.Session;

public sealed class SessionPage {
    public required string Id { get; init; }
    public required string RawPath { get; init; }
    public required string SourceLabel { get; init; }
    public required int Dpi { get; init; }
    public required DateTimeOffset AddedAt { get; init; }
    public PageEditState Edit { get; set; } = PageEditState.Default;
    public int Version { get; set; } = 1;
    public int RenderedWidth { get; set; }
    public int RenderedHeight { get; set; }
    public bool IsBlank { get; set; }
}

public sealed record PageSnapshot(
    string Id,
    string RawPath,
    int Dpi,
    PageEditState Edit,
    int Version);

public sealed record SessionPageSummary(
    string Id,
    int Index,
    string SourceLabel,
    int Dpi,
    int Width,
    int Height,
    int Version,
    bool IsBlank,
    PageEditState Edit);

public sealed class DocumentSession : IDisposable {
    private readonly string sessionRoot;
    private readonly string rawDir;
    private readonly WinRtOcrService ocrService;
    private readonly object syncLock = new();
    private readonly List<SessionPage> pages = [];
    private readonly ConcurrentDictionary<string, byte[]> previewCache = new();
    private readonly ConcurrentDictionary<string, byte[]> thumbCache = new();
    private readonly ConcurrentDictionary<string, OcrPageResult> ocrCache = new();
    private int documentRevision;
    private int exportedRevision;

    public bool HasUnsavedChanges {
        get {
            lock (syncLock) {
                return pages.Count > 0 && documentRevision != exportedRevision;
            }
        }
    }

    public int PageCount {
        get {
            lock (syncLock) {
                return pages.Count;
            }
        }
    }

    public void MarkExported(IReadOnlyList<PageSnapshot> exportedSnapshots) {
        lock (syncLock) {
            if (pages.Count != exportedSnapshots.Count) {
                return;
            }

            for (var i = 0; i < pages.Count; i++) {
                if (pages[i].Id != exportedSnapshots[i].Id || pages[i].Version != exportedSnapshots[i].Version) {
                    return;
                }
            }

            exportedRevision = documentRevision;
        }
    }

    public DocumentSession(WinRtOcrService ocrService, string? customRoot = null) {
        this.ocrService = ocrService;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        sessionRoot = customRoot ?? Path.Combine(localAppData, "Platen", "Sessions", Guid.NewGuid().ToString("N")[..12]);
        rawDir = Path.Combine(sessionRoot, "raw");
        Directory.CreateDirectory(rawDir);
    }

    public SessionPage AddPageFromBytes(
        byte[] imageBytes,
        string extension,
        string sourceLabel,
        int dpi,
        CleanupMode cleanupMode,
        bool autoCrop,
        bool autoDeskew) {

        var id = Guid.NewGuid().ToString("N")[..10];
        var ext = extension.StartsWith('.') ? extension : "." + extension;
        var rawPath = Path.Combine(rawDir, id + ext);
        File.WriteAllBytes(rawPath, imageBytes);

        var (edit, isBlank) = AnalyseInitialPage(rawPath, cleanupMode, autoCrop, autoDeskew);
        var (w, h) = MeasureRenderedDimensions(rawPath, edit);

        var page = new SessionPage {
            Id = id,
            RawPath = rawPath,
            SourceLabel = sourceLabel,
            Dpi = Math.Max(72, dpi),
            AddedAt = DateTimeOffset.Now,
            Edit = edit,
            Version = 1,
            RenderedWidth = w,
            RenderedHeight = h,
            IsBlank = isBlank
        };

        lock (syncLock) {
            pages.Add(page);
            documentRevision++;
        }

        return page;
    }

    public SessionPage AddPageFromFile(string sourceFilePath, CleanupMode cleanupMode) {
        var bytes = File.ReadAllBytes(sourceFilePath);
        var ext = Path.GetExtension(sourceFilePath);

        if (string.IsNullOrWhiteSpace(ext)) {
            ext = ".jpg";
        }

        return AddPageFromBytes(bytes, ext, "File", 300, cleanupMode, autoCrop: false, autoDeskew: false);
    }

    public IReadOnlyList<SessionPage> GetPages() {
        lock (syncLock) {
            return pages.ToList();
        }
    }

    public IReadOnlyList<PageSnapshot> CaptureSnapshots() {
        lock (syncLock) {
            return pages.Select(p => new PageSnapshot(p.Id, p.RawPath, p.Dpi, p.Edit, p.Version)).ToList();
        }
    }

    public IReadOnlyList<SessionPageSummary> GetSummaries() {
        lock (syncLock) {
            return pages.Select((p, idx) => new SessionPageSummary(
                p.Id,
                idx,
                p.SourceLabel,
                p.Dpi,
                p.RenderedWidth,
                p.RenderedHeight,
                p.Version,
                p.IsBlank,
                p.Edit)).ToList();
        }
    }

    public SessionPage? GetPage(string pageId) {
        lock (syncLock) {
            return pages.FirstOrDefault(p => p.Id == pageId);
        }
    }

    public SessionPage UpdateEdit(string pageId, PageEditState newEdit) {
        var page = RequirePage(pageId);
        var previous = page.Edit;
        var effectiveEdit = newEdit;

        // If rotation changed while keeping the exact same crop rectangle, transform the crop to preserve content.
        var deltaRot = (((newEdit.RotationDegrees - previous.RotationDegrees) % 360) + 360) % 360;
        if (deltaRot != 0 && previous.Crop is not null && Equals(newEdit.Crop, previous.Crop)) {
            effectiveEdit = newEdit with { Crop = previous.Crop.RotateClockwise(deltaRot) };
        }

        var (w, h) = MeasureRenderedDimensions(page.RawPath, effectiveEdit);

        lock (syncLock) {
            page.Edit = effectiveEdit;
            page.Version++;
            page.RenderedWidth = w;
            page.RenderedHeight = h;
            documentRevision++;
        }

        InvalidatePageCaches(pageId);
        return page;
    }

    public SessionPage AutoCropPage(string pageId) {
        var page = RequirePage(pageId);
        var rotOnly = page.Edit with { Crop = null, CleanupMode = CleanupMode.Original, Brightness = 0, Contrast = 0, Sharpness = 0 };

        using var oriented = DocumentCleanupProcessor.Render(page.RawPath, rotOnly);
        var detected = AutoCropDetector.Detect(oriented.Image);

        return UpdateEdit(pageId, page.Edit with { Crop = detected });
    }

    public SessionPage AutoDeskewPage(string pageId) {
        var page = RequirePage(pageId);
        var rotOnly = page.Edit with { DeskewDegrees = 0.0, Crop = null, CleanupMode = CleanupMode.Original };

        using var oriented = DocumentCleanupProcessor.Render(page.RawPath, rotOnly);
        var angle = DeskewEstimator.EstimateAngleDegrees(oriented.Image);

        return UpdateEdit(pageId, page.Edit with { DeskewDegrees = angle, AutoDeskewApplied = true });
    }

    public async Task<SessionPage> AutoOrientPageAsync(string pageId, CancellationToken cancellationToken) {
        var page = RequirePage(pageId);
        using var rendered = DocumentCleanupProcessor.Render(page.RawPath, page.Edit);
        var delta = await SmartOrientationAndTitle.DetectUprightRotationDeltaAsync(ocrService, rendered.Image, cancellationToken).ConfigureAwait(false);

        if (delta == 0) {
            return page;
        }

        var nextRot = (page.Edit.RotationDegrees + delta) % 360;
        return UpdateEdit(pageId, page.Edit with { RotationDegrees = nextRot });
    }

    public IReadOnlyList<SessionPage> SplitPageIntoItems(string pageId) {
        var page = RequirePage(pageId);
        var rotOnly = page.Edit with { Crop = null, CleanupMode = CleanupMode.Original, Brightness = 0, Contrast = 0, Sharpness = 0 };

        using var oriented = DocumentCleanupProcessor.Render(page.RawPath, rotOnly);
        var regions = MultiItemSplitter.DetectItems(oriented.Image);

        return ApplySplitRegions(page, regions);
    }

    public IReadOnlyList<SessionPage> SplitBookSpread(string pageId) {
        var page = RequirePage(pageId);
        var regions = MultiItemSplitter.BuildBookSpreadRegions();

        return ApplySplitRegions(page, regions);
    }

    public int InterleaveDuplexBacks(IReadOnlyList<string> frontPageIds, IReadOnlyList<string> backPageIds, bool reverseBacks) {
        if (frontPageIds.Count == 0 || backPageIds.Count == 0) {
            return 0;
        }

        lock (syncLock) {
            var byId = pages.ToDictionary(p => p.Id);
            var fronts = frontPageIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            var backs = backPageIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();

            if (reverseBacks) {
                backs.Reverse();
            }

            var used = new HashSet<string>(fronts.Select(p => p.Id).Concat(backs.Select(p => p.Id)));
            var firstFrontIndex = pages.FindIndex(p => fronts.Count > 0 && p.Id == fronts[0].Id);
            if (firstFrontIndex < 0) {
                firstFrontIndex = 0;
            }

            var interleaved = new List<SessionPage>(fronts.Count + backs.Count);
            var maxCount = Math.Max(fronts.Count, backs.Count);

            for (var i = 0; i < maxCount; i++) {
                if (i < fronts.Count) {
                    interleaved.Add(fronts[i]);
                }

                if (i < backs.Count) {
                    interleaved.Add(backs[i]);
                }
            }

            var prefix = pages.Take(firstFrontIndex).Where(p => !used.Contains(p.Id)).ToList();
            var suffix = pages.Skip(firstFrontIndex).Where(p => !used.Contains(p.Id)).ToList();

            pages.Clear();
            pages.AddRange(prefix);
            pages.AddRange(interleaved);
            pages.AddRange(suffix);

            return interleaved.Count;
        }
    }

    public int RemoveBlankPages() {
        lock (syncLock) {
            var blankIds = pages.Where(p => p.IsBlank).Select(p => p.Id).ToList();

            foreach (var id in blankIds) {
                InvalidatePageCaches(id);
            }

            return pages.RemoveAll(p => p.IsBlank);
        }
    }

    public void ApplyCleanupToAll(string sourcePageId) {
        var source = RequirePage(sourcePageId);
        var targets = GetPages();

        foreach (var target in targets) {
            if (target.Id == sourcePageId) {
                continue;
            }

            var updated = target.Edit with {
                CleanupMode = source.Edit.CleanupMode,
                Brightness = source.Edit.Brightness,
                Contrast = source.Edit.Contrast,
                Sharpness = source.Edit.Sharpness
            };

            UpdateEdit(target.Id, updated);
        }
    }

    public void Reorder(IReadOnlyList<string> orderedIds) {
        lock (syncLock) {
            var byId = pages.ToDictionary(p => p.Id);
            var next = new List<SessionPage>(pages.Count);

            foreach (var id in orderedIds) {
                if (byId.Remove(id, out var found)) {
                    next.Add(found);
                }
            }

            next.AddRange(byId.Values);
            pages.Clear();
            pages.AddRange(next);
        }
    }

    public void ReverseOrder() {
        lock (syncLock) {
            pages.Reverse();
        }
    }

    public bool DeletePage(string pageId) {
        lock (syncLock) {
            var removed = pages.RemoveAll(p => p.Id == pageId) > 0;
            if (removed) {
                InvalidatePageCaches(pageId);
            }

            return removed;
        }
    }

    public void ClearAll() {
        lock (syncLock) {
            pages.Clear();
            previewCache.Clear();
            thumbCache.Clear();
            ocrCache.Clear();
        }
    }

    public RenderedImageResult RenderFullPage(string pageId) {
        var page = RequirePage(pageId);
        return DocumentCleanupProcessor.Render(page.RawPath, page.Edit);
    }

    public byte[] GetPreviewBytes(string pageId, bool original, int maxDimension) {
        var page = RequirePage(pageId);

        if (original) {
            var origKey = $"{pageId}:orig:{page.Edit.RotationDegrees}:{page.Edit.DeskewDegrees:0.##}:{maxDimension}";
            return previewCache.GetOrAdd(origKey, _ => {
                var rawEdit = new PageEditState(
                    RotationDegrees: page.Edit.RotationDegrees,
                    DeskewDegrees: page.Edit.DeskewDegrees);
                using var rendered = DocumentCleanupProcessor.Render(page.RawPath, rawEdit);
                return DocumentCleanupProcessor.EncodeForPreview(rendered.Image, maxDimension, 86);
            });
        }

        var cacheKey = $"{pageId}:v{page.Version}:{maxDimension}";
        var cache = maxDimension <= 360 ? thumbCache : previewCache;

        return cache.GetOrAdd(cacheKey, _ => {
            using var rendered = DocumentCleanupProcessor.Render(page.RawPath, page.Edit);
            return DocumentCleanupProcessor.EncodeForPreview(rendered.Image, maxDimension, maxDimension <= 360 ? 78 : 88);
        });
    }

    public async Task<OcrPageResult> GetOrRunOcrForSnapshotAsync(
        PageSnapshot snapshot,
        SKBitmap? preRendered,
        CancellationToken cancellationToken) {

        var key = $"{snapshot.Id}:v{snapshot.Version}:{ocrService.LanguageName}";

        if (ocrCache.TryGetValue(key, out var cached)) {
            return cached;
        }

        if (preRendered is not null) {
            var recognised = await ocrService.RecogniseAsync(preRendered, cancellationToken).ConfigureAwait(false);
            ocrCache[key] = recognised;
            return recognised;
        }

        using var rendered = DocumentCleanupProcessor.Render(snapshot.RawPath, snapshot.Edit);
        var result = await ocrService.RecogniseAsync(rendered.Image, cancellationToken).ConfigureAwait(false);
        ocrCache[key] = result;
        return result;
    }

    public Task<OcrPageResult> GetOrRunOcrAsync(
        string pageId,
        SKBitmap? preRendered,
        CancellationToken cancellationToken) {

        var page = RequirePage(pageId);
        var snap = new PageSnapshot(page.Id, page.RawPath, page.Dpi, page.Edit, page.Version);
        return GetOrRunOcrForSnapshotAsync(snap, preRendered, cancellationToken);
    }

    public async Task<string> SuggestTitleAsync(string pageId, CancellationToken cancellationToken) {
        var ocr = await GetOrRunOcrAsync(pageId, null, cancellationToken).ConfigureAwait(false);
        return SmartOrientationAndTitle.SuggestTitleFromOcr(ocr);
    }

    public void Dispose() {
        try {
            if (Directory.Exists(sessionRoot)) {
                Directory.Delete(sessionRoot, recursive: true);
            }
        } catch {
            // Best-effort cleanup of disposable session folder.
        }
    }

    private IReadOnlyList<SessionPage> ApplySplitRegions(SessionPage sourcePage, IReadOnlyList<NormalisedRect> regions) {
        if (regions.Count <= 1) {
            if (regions.Count == 1 && !regions[0].IsFull) {
                UpdateEdit(sourcePage.Id, sourcePage.Edit with { Crop = regions[0] });
            }

            return [sourcePage];
        }

        var created = new List<SessionPage>(regions.Count);
        var firstEdit = sourcePage.Edit with { Crop = regions[0] };
        UpdateEdit(sourcePage.Id, firstEdit);
        created.Add(sourcePage);

        lock (syncLock) {
            var insertIndex = pages.FindIndex(p => p.Id == sourcePage.Id) + 1;

            for (var i = 1; i < regions.Count; i++) {
                var newId = Guid.NewGuid().ToString("N")[..10];
                var splitEdit = sourcePage.Edit with { Crop = regions[i] };
                var (w, h) = MeasureRenderedDimensions(sourcePage.RawPath, splitEdit);

                var clone = new SessionPage {
                    Id = newId,
                    RawPath = sourcePage.RawPath,
                    SourceLabel = sourcePage.SourceLabel,
                    Dpi = sourcePage.Dpi,
                    AddedAt = DateTimeOffset.Now,
                    Edit = splitEdit,
                    Version = 1,
                    RenderedWidth = w,
                    RenderedHeight = h,
                    IsBlank = false
                };

                pages.Insert(insertIndex++, clone);
                created.Add(clone);
            }
        }

        return created;
    }

    private SessionPage RequirePage(string pageId) {
        return GetPage(pageId) ?? throw new KeyNotFoundException($"Page '{pageId}' not found.");
    }

    private static (PageEditState Edit, bool IsBlank) AnalyseInitialPage(
        string rawPath,
        CleanupMode cleanupMode,
        bool autoCrop,
        bool autoDeskew) {

        var edit = new PageEditState(CleanupMode: cleanupMode);
        using var raw = SkiaHelpers.LoadAutoOriented(rawPath);

        var isBlank = BlankPageDetector.IsLikelyBlank(raw);

        if (!isBlank && autoDeskew) {
            var angle = DeskewEstimator.EstimateAngleDegrees(raw);
            edit = edit with { DeskewDegrees = angle, AutoDeskewApplied = true };
        }

        if (!isBlank && autoCrop) {
            using var cropSource = Math.Abs(edit.DeskewDegrees) >= 0.1
                ? SkiaHelpers.RotateSmallAngleWhiteFill(raw, (float)edit.DeskewDegrees)
                : raw.Copy();

            var crop = AutoCropDetector.Detect(cropSource);
            edit = edit with { Crop = crop };
        }

        return (edit, isBlank);
    }

    private static (int Width, int Height) MeasureRenderedDimensions(string rawPath, PageEditState edit) {
        var (w, h) = SkiaHelpers.IdentifyOrientedDimensions(rawPath);
        if (w == 0 || h == 0) {
            return (0, 0);
        }

        var rot = ((edit.RotationDegrees % 360) + 360) % 360;

        if (rot is 90 or 270) {
            (w, h) = (h, w);
        }

        var crop = edit.EffectiveCrop;
        return (
            Math.Max(1, (int)Math.Round(w * crop.Width)),
            Math.Max(1, (int)Math.Round(h * crop.Height)));
    }

    private void InvalidatePageCaches(string pageId) {
        var prefix = pageId + ":";

        foreach (var key in previewCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))) {
            previewCache.TryRemove(key, out _);
        }

        foreach (var key in thumbCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))) {
            thumbCache.TryRemove(key, out _);
        }

        foreach (var key in ocrCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))) {
            ocrCache.TryRemove(key, out _);
        }
    }
}
