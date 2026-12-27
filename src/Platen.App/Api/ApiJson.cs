using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platen.App.Api;

internal static class ApiJson {
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' blob:; object-src 'none'; frame-src 'none'; frame-ancestors 'none'; base-uri 'none'";

    public static readonly JsonSerializerOptions Options = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static void ApplySecurityHeaders(HttpListenerResponse res, bool isHtml) {
        res.Headers["Cache-Control"] = "no-store";
        res.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        res.Headers["X-Content-Type-Options"] = "nosniff";

        if (isHtml) {
            res.Headers["Content-Security-Policy"] = ContentSecurityPolicy;
        }
    }

    public static async Task<T> ReadAsync<T>(HttpListenerRequest req, CancellationToken ct) {
        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(text, Options)
            ?? throw new InvalidOperationException("Request body could not be read.");
    }

    public static async Task WriteAsync(HttpListenerResponse res, int statusCode, object payload, CancellationToken ct) {
        var json = JsonSerializer.Serialize(payload, Options);
        var bytes = Encoding.UTF8.GetBytes(json);

        res.StatusCode = statusCode;
        res.ContentType = "application/json; charset=utf-8";
        ApplySecurityHeaders(res, isHtml: false);
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    public static async Task TryWriteErrorAsync(HttpListenerResponse res, int statusCode, string message, CancellationToken ct) {
        try {
            await WriteAsync(res, statusCode, new { error = message }, ct).ConfigureAwait(false);
        } catch {
            // Response may already be closed.
        }
    }
}
