using System.Net;
using Platen.App.Host;
using Platen.Core.Imaging;
using Platen.Core.Ocr;
using Platen.Core.Session;

namespace Platen.App.Api;

internal sealed class SessionApiRoutes {
    private readonly DocumentSession documentSession;
    private readonly Func<Form?> ownerFormProvider;

    public SessionApiRoutes(DocumentSession documentSession, Func<Form?> ownerFormProvider) {
        this.documentSession = documentSession;
        this.ownerFormProvider = ownerFormProvider;
    }

    public async Task HandleAsync(
        string method,
        string path,
        HttpListenerRequest req,
        HttpListenerResponse res,
        CancellationToken ct) {

        if (method == "GET" && path == "/api/pages") {
            await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/pages/reorder") {
            var body = await ApiJson.ReadAsync<ReorderBody>(req, ct).ConfigureAwait(false);
            documentSession.Reorder(body.OrderedIds);
            await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/pages/reverse") {
            documentSession.ReverseOrder();
            await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/pages/remove-blanks") {
            var removed = documentSession.RemoveBlankPages();
            await ApiJson.WriteAsync(res, 200, new { removed, pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/pages/clear") {
            documentSession.ClearAll();
            await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/pages/import") {
            var owner = ownerFormProvider() ?? throw new InvalidOperationException("Window is not ready.");
            var files = NativeWindowHelper.PickImportFiles(owner);
            var added = 0;

            foreach (var file in files) {
                documentSession.AddPageFromFile(file, CleanupMode.Original);
                added++;
            }

            await ApiJson.WriteAsync(res, 200, new { added, pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        await HandleSinglePageAsync(method, path, req, res, ct).ConfigureAwait(false);
    }

    private async Task HandleSinglePageAsync(
        string method,
        string path,
        HttpListenerRequest req,
        HttpListenerResponse res,
        CancellationToken ct) {

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) {
            await ApiJson.WriteAsync(res, 404, new { error = "Unknown page endpoint." }, ct).ConfigureAwait(false);
            return;
        }

        var pageId = parts[2];
        var action = parts.Length >= 4 ? parts[3].ToLowerInvariant() : string.Empty;

        if (method == "GET" && (action == "image" || action == "thumb")) {
            var original = req.QueryString["orig"] == "1";
            var maxDim = action == "thumb" ? 320 : 2000;
            var bytes = documentSession.GetPreviewBytes(pageId, original, maxDim);

            res.StatusCode = 200;
            res.ContentType = "image/jpeg";
            ApiJson.ApplySecurityHeaders(res, isHtml: false);
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
            return;
        }

        if (method == "PUT" && action == "edit") {
            var edit = await ApiJson.ReadAsync<PageEditState>(req, ct).ConfigureAwait(false);
            documentSession.UpdateEdit(pageId, edit);
            await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "DELETE" && string.IsNullOrEmpty(action)) {
            documentSession.DeletePage(pageId);
            await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST") {
            await HandlePageActionPostAsync(pageId, action, res, ct).ConfigureAwait(false);
            return;
        }

        await ApiJson.WriteAsync(res, 404, new { error = "Unknown page endpoint." }, ct).ConfigureAwait(false);
    }

    private async Task HandlePageActionPostAsync(
        string pageId,
        string action,
        HttpListenerResponse res,
        CancellationToken ct) {

        switch (action) {
            case "auto-crop":
                documentSession.AutoCropPage(pageId);
                await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
                return;

            case "auto-deskew":
                documentSession.AutoDeskewPage(pageId);
                await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
                return;

            case "auto-orient":
                await documentSession.AutoOrientPageAsync(pageId, ct).ConfigureAwait(false);
                await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
                return;

            case "split-items":
                var items = documentSession.SplitPageIntoItems(pageId);
                await ApiJson.WriteAsync(res, 200, new { count = items.Count, pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
                return;

            case "split-spread":
                var spread = documentSession.SplitBookSpread(pageId);
                await ApiJson.WriteAsync(res, 200, new { count = spread.Count, pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
                return;

            case "apply-all":
                documentSession.ApplyCleanupToAll(pageId);
                await ApiJson.WriteAsync(res, 200, new { pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
                return;

            case "ocr":
                var ocr = await documentSession.GetOrRunOcrAsync(pageId, null, ct).ConfigureAwait(false);
                var suggested = SmartOrientationAndTitle.SuggestTitleFromOcr(ocr);
                await ApiJson.WriteAsync(res, 200, new { text = ocr.FullText, wordCount = ocr.Words.Count, suggestedTitle = suggested }, ct).ConfigureAwait(false);
                return;

            case "copy-image":
                var owner = ownerFormProvider() ?? throw new InvalidOperationException("Window is not ready.");
                using (var rendered = documentSession.RenderFullPage(pageId)) {
                    NativeWindowHelper.CopyImageToClipboard(owner, rendered.Image);
                }

                await ApiJson.WriteAsync(res, 200, new { copied = true }, ct).ConfigureAwait(false);
                return;

            case "copy-text":
                var ownerForText = ownerFormProvider() ?? throw new InvalidOperationException("Window is not ready.");
                var ocrForCopy = await documentSession.GetOrRunOcrAsync(pageId, null, ct).ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(ocrForCopy.FullText)) {
                    NativeWindowHelper.CopyTextToClipboard(ownerForText, ocrForCopy.FullText);
                }

                await ApiJson.WriteAsync(res, 200, new { copied = !string.IsNullOrWhiteSpace(ocrForCopy.FullText), wordCount = ocrForCopy.Words.Count }, ct).ConfigureAwait(false);
                return;

            default:
                await ApiJson.WriteAsync(res, 404, new { error = "Unknown page action." }, ct).ConfigureAwait(false);
                return;
        }
    }
}
