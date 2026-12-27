using System.Globalization;
using System.Text;
using Platen.Core.Ocr;

namespace Platen.Core.Export;

public sealed record PdfPagePayload(
    byte[] JpegBytes,
    int PixelWidth,
    int PixelHeight,
    double WidthPoints,
    double HeightPoints,
    bool IsGreyscale,
    OcrPageResult? Ocr);

public static class CompactPdfWriter {
    private static readonly byte[] PdfHeaderBytes = [
        (byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'4', (byte)'\n',
        (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'
    ];

    // Standard Helvetica widths in 1/1000 em for ASCII 32..126.
    private static readonly int[] HelveticaAsciiWidths = [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
    ];

    private const double HelveticaAscent = 718.0;
    private const double HelveticaDescent = -207.0;

    private static readonly Encoding WinAnsi = CreateWinAnsiEncoding();

    public static void Write(Stream output, IReadOnlyList<PdfPagePayload> pages) {
        if (pages.Count == 0) {
            throw new InvalidOperationException("Cannot export a PDF with no pages.");
        }

        var offsets = new List<long> { 0 };

        void WriteAscii(string text) {
            var bytes = Encoding.ASCII.GetBytes(text);
            output.Write(bytes, 0, bytes.Length);
        }

        void BeginObject(int objId) {
            while (offsets.Count <= objId) {
                offsets.Add(0);
            }

            offsets[objId] = output.Position;
            WriteAscii($"{objId} 0 obj\n");
        }

        output.Write(PdfHeaderBytes, 0, PdfHeaderBytes.Length);

        var pageObjectIds = new List<int>(pages.Count);
        var nextId = 4;

        for (var i = 0; i < pages.Count; i++) {
            pageObjectIds.Add(nextId);
            nextId += 3;
        }

        BeginObject(1);
        WriteAscii("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        BeginObject(2);
        var kids = string.Join(" ", pageObjectIds.Select(id => $"{id} 0 R"));
        WriteAscii($"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>\nendobj\n");

        BeginObject(3);
        WriteAscii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");

        for (var i = 0; i < pages.Count; i++) {
            var page = pages[i];
            var pageObjId = pageObjectIds[i];
            var imageObjId = pageObjId + 1;
            var contentObjId = pageObjId + 2;

            var wStr = FormatPdfNumber(page.WidthPoints);
            var hStr = FormatPdfNumber(page.HeightPoints);

            BeginObject(pageObjId);
            WriteAscii(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {wStr} {hStr}] " +
                $"/Resources << /XObject << /Im0 {imageObjId} 0 R >> /Font << /F1 3 0 R >> >> " +
                $"/Contents {contentObjId} 0 R >>\nendobj\n");

            var actualComponents = ReadJpegComponentCount(page.JpegBytes);
            var colourSpace = actualComponents == 1 ? "/DeviceGray" : "/DeviceRGB";

            BeginObject(imageObjId);
            WriteAscii(
                $"<< /Type /XObject /Subtype /Image /Width {page.PixelWidth} /Height {page.PixelHeight} " +
                $"/ColorSpace {colourSpace} /BitsPerComponent 8 /Filter /DCTDecode /Length {page.JpegBytes.Length} >>\nstream\n");
            output.Write(page.JpegBytes, 0, page.JpegBytes.Length);
            WriteAscii("\nendstream\nendobj\n");

            var contentBytes = BuildContentStream(page);
            BeginObject(contentObjId);
            WriteAscii($"<< /Length {contentBytes.Length} >>\nstream\n");
            output.Write(contentBytes, 0, contentBytes.Length);
            WriteAscii("\nendstream\nendobj\n");
        }

        var xrefOffset = output.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n");
        WriteAscii("0000000000 65535 f \n");

        for (var id = 1; id < offsets.Count; id++) {
            WriteAscii($"{offsets[id]:D10} 00000 n \n");
        }

        WriteAscii(
            $"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\n" +
            $"startxref\n{xrefOffset}\n%%EOF\n");
    }

    public static int ReadJpegComponentCount(byte[] jpegBytes) {
        if (jpegBytes.Length < 4 || jpegBytes[0] != 0xFF || jpegBytes[1] != 0xD8) {
            return 3;
        }

        var pos = 2;

        while (pos + 4 < jpegBytes.Length) {
            if (jpegBytes[pos] != 0xFF) {
                pos++;
                continue;
            }

            while (pos < jpegBytes.Length && jpegBytes[pos] == 0xFF) {
                pos++;
            }

            if (pos >= jpegBytes.Length) {
                break;
            }

            var marker = jpegBytes[pos++];

            if (marker is 0xD8 or 0xD9 or 0x01 || (marker >= 0xD0 && marker <= 0xD7)) {
                continue;
            }

            if (pos + 2 > jpegBytes.Length) {
                break;
            }

            var length = (jpegBytes[pos] << 8) | jpegBytes[pos + 1];
            if (length < 2 || pos + length > jpegBytes.Length) {
                break;
            }

            if (marker is 0xC0 or 0xC1 or 0xC2 && pos + 7 < jpegBytes.Length) {
                return jpegBytes[pos + 7];
            }

            pos += length;
        }

        return 3;
    }

    private static byte[] BuildContentStream(PdfPagePayload page) {
        var wStr = FormatPdfNumber(page.WidthPoints);
        var hStr = FormatPdfNumber(page.HeightPoints);

        var sb = new StringBuilder();
        sb.Append("q\n");
        sb.Append($"{wStr} 0 0 {hStr} 0 0 cm\n");
        sb.Append("/Im0 Do\n");
        sb.Append("Q\n");

        if (page.Ocr is not null && page.Ocr.Words.Count > 0 && page.Ocr.ImageWidth > 0 && page.Ocr.ImageHeight > 0) {
            AppendInvisibleOcrLayer(sb, page);
        }

        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static void AppendInvisibleOcrLayer(StringBuilder sb, PdfPagePayload page) {
        var ocr = page.Ocr!;
        var scaleX = page.WidthPoints / ocr.ImageWidth;
        var scaleY = page.HeightPoints / ocr.ImageHeight;
        var hasAngle = Math.Abs(ocr.TextAngleDegrees) >= 0.25;
        var radians = ocr.TextAngleDegrees * Math.PI / 180.0;
        var cosA = Math.Cos(radians);
        var sinA = Math.Sin(radians);
        var cx = ocr.ImageWidth * 0.5;
        var cy = ocr.ImageHeight * 0.5;

        sb.Append("BT\n");
        sb.Append("3 Tr\n");

        for (var i = 0; i < ocr.Words.Count; i++) {
            var word = ocr.Words[i];
            var text = NormaliseForWinAnsi(word.Text);
            if (string.IsNullOrEmpty(text)) {
                continue;
            }

            var isLineEnd = i == ocr.Words.Count - 1 || ocr.Words[i + 1].LineIndex != word.LineIndex;
            var emitText = isLineEnd ? text : text + " ";
            var encodedBytes = WinAnsi.GetBytes(emitText);

            var imgX = word.X;
            var imgBaselineY = word.Y + word.Height * (HelveticaAscent / (HelveticaAscent - HelveticaDescent));

            if (hasAngle) {
                var dx = imgX - cx;
                var dy = imgBaselineY - cy;
                imgX = cx + dx * cosA - dy * sinA;
                imgBaselineY = cy + dx * sinA + dy * cosA;
            }

            var pdfX = imgX * scaleX;
            var pdfY = page.HeightPoints - (imgBaselineY * scaleY);
            var boxW = Math.Max(1.0, word.Width * scaleX);
            var boxH = Math.Max(2.0, word.Height * scaleY);

            var fontSize = (1000.0 * boxH) / (HelveticaAscent - HelveticaDescent);
            var naturalWidth = Math.Max(0.5, fontSize * MeasureHelveticaEmWidth(text));
            var tz = Math.Clamp((boxW / naturalWidth) * 100.0, 20.0, 400.0);

            sb.Append($"/F1 {FormatPdfNumber(fontSize)} Tf\n");
            sb.Append($"{FormatPdfNumber(tz)} Tz\n");

            if (hasAngle) {
                var pdfCos = FormatPdfNumber(cosA);
                var pdfSinNeg = FormatPdfNumber(-sinA);
                var pdfSinPos = FormatPdfNumber(sinA);
                sb.Append($"{pdfCos} {pdfSinNeg} {pdfSinPos} {pdfCos} {FormatPdfNumber(pdfX)} {FormatPdfNumber(pdfY)} Tm\n");
            } else {
                sb.Append($"1 0 0 1 {FormatPdfNumber(pdfX)} {FormatPdfNumber(pdfY)} Tm\n");
            }

            sb.Append('<');
            foreach (var b in encodedBytes) {
                sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            sb.Append("> Tj\n");
        }

        sb.Append("ET\n");
    }

    private static double MeasureHelveticaEmWidth(string text) {
        var total = 0;

        foreach (var ch in text) {
            if (ch >= 32 && ch <= 126) {
                total += HelveticaAsciiWidths[ch - 32];
            } else {
                total += 556;
            }
        }

        return total / 1000.0;
    }

    private static string NormaliseForWinAnsi(string text) {
        var sb = new StringBuilder(text.Length);

        foreach (var ch in text) {
            var mapped = ch switch {
                '\u2018' or '\u2019' => '\'',
                '\u201C' or '\u201D' => '"',
                '\u2013' or '\u2014' => '-',
                '\u00A0' => ' ',
                _ => ch
            };

            if (mapped == '\u20AC' || (mapped >= 0x20 && mapped <= 0xFF)) {
                sb.Append(mapped);
            }
        }

        return sb.ToString();
    }

    private static Encoding CreateWinAnsiEncoding() {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
    }

    private static string FormatPdfNumber(double value) {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
