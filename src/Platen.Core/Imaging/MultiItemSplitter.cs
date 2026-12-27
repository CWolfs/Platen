using SkiaSharp;

namespace Platen.Core.Imaging;

public static class MultiItemSplitter {
    private const int AnalysisMaxDimension = 420;
    private const int DilateGapPixels = 6;
    private const double MinItemAreaFraction = 0.035;
    private const double MarginPadFraction = 0.014;

    public static IReadOnlyList<NormalisedRect> DetectItems(SKBitmap source) {
        using var small = SkiaHelpers.ResizeFitMax(source, AnalysisMaxDimension);
        var w = small.Width;
        var h = small.Height;
        var mask = BuildForegroundMask(small, w, h);
        var dilated = DilateMask(mask, w, h, DilateGapPixels);
        var boxes = ExtractComponents(dilated, w, h);

        if (boxes.Count <= 1) {
            return boxes.Count == 1 ? boxes : [NormalisedRect.Full];
        }

        return boxes
            .OrderBy(r => Math.Round(r.Y * 4.0))
            .ThenBy(r => r.X)
            .ToList();
    }

    public static IReadOnlyList<NormalisedRect> BuildBookSpreadRegions() {
        return [
            new NormalisedRect(0.0, 0.0, 0.5, 1.0),
            new NormalisedRect(0.5, 0.0, 0.5, 1.0)
        ];
    }

    private static byte[] BuildForegroundMask(SKBitmap small, int w, int h) {
        var bytes = SkiaHelpers.CopyBgraBytes(small);
        var stride = small.RowBytes;
        var (bgR, bgG, bgB) = EstimateMedianBorderColour(bytes, stride, w, h);
        var mask = new byte[w * h];
        var margin = Math.Max(2, Math.Min(w, h) / 60);

        for (var y = margin; y < h - margin; y++) {
            var srcRow = y * stride;
            var maskRow = y * w;

            for (var x = margin; x < w - margin; x++) {
                var idx = srcRow + x * 4;
                var diff = Math.Max(
                    Math.Abs(bytes[idx + 2] - bgR),
                    Math.Max(Math.Abs(bytes[idx + 1] - bgG), Math.Abs(bytes[idx] - bgB)));

                if (diff > 26) {
                    mask[maskRow + x] = 1;
                }
            }
        }

        return mask;
    }

    private static byte[] DilateMask(byte[] mask, int w, int h, int radius) {
        var horiz = new byte[w * h];
        var result = new byte[w * h];

        for (var y = 0; y < h; y++) {
            var offset = y * w;

            for (var x = 0; x < w; x++) {
                if (mask[offset + x] == 0) {
                    continue;
                }

                var x0 = Math.Max(0, x - radius);
                var x1 = Math.Min(w - 1, x + radius);

                for (var kx = x0; kx <= x1; kx++) {
                    horiz[offset + kx] = 1;
                }
            }
        }

        for (var y = 0; y < h; y++) {
            var offset = y * w;

            for (var x = 0; x < w; x++) {
                if (horiz[offset + x] == 0) {
                    continue;
                }

                var y0 = Math.Max(0, y - radius);
                var y1 = Math.Min(h - 1, y + radius);

                for (var ky = y0; ky <= y1; ky++) {
                    result[ky * w + x] = 1;
                }
            }
        }

        return result;
    }

    private static List<NormalisedRect> ExtractComponents(byte[] mask, int w, int h) {
        var visited = new bool[w * h];
        var queue = new Queue<int>();
        var results = new List<NormalisedRect>();
        var totalPixels = (double)(w * h);

        for (var i = 0; i < mask.Length; i++) {
            if (mask[i] == 0 || visited[i]) {
                continue;
            }

            visited[i] = true;
            queue.Enqueue(i);

            var minX = w;
            var minY = h;
            var maxX = 0;
            var maxY = 0;
            var count = 0;

            while (queue.Count > 0) {
                var idx = queue.Dequeue();
                var x = idx % w;
                var y = idx / w;
                count++;

                if (x < minX) {
                    minX = x;
                }

                if (x > maxX) {
                    maxX = x;
                }

                if (y < minY) {
                    minY = y;
                }

                if (y > maxY) {
                    maxY = y;
                }

                EnqueueNeighbour(x - 1, y);
                EnqueueNeighbour(x + 1, y);
                EnqueueNeighbour(x, y - 1);
                EnqueueNeighbour(x, y + 1);
            }

            void EnqueueNeighbour(int nx, int ny) {
                if (nx < 0 || nx >= w || ny < 0 || ny >= h) {
                    return;
                }

                var nIdx = ny * w + nx;
                if (mask[nIdx] != 0 && !visited[nIdx]) {
                    visited[nIdx] = true;
                    queue.Enqueue(nIdx);
                }
            }

            var boxArea = (double)((maxX - minX + 1) * (maxY - minY + 1));
            if (boxArea / totalPixels < MinItemAreaFraction || count < 60) {
                continue;
            }

            var x0 = Math.Max(0.0, (double)minX / w - MarginPadFraction);
            var y0 = Math.Max(0.0, (double)minY / h - MarginPadFraction);
            var x1 = Math.Min(1.0, (double)(maxX + 1) / w + MarginPadFraction);
            var y1 = Math.Min(1.0, (double)(maxY + 1) / h + MarginPadFraction);

            results.Add(new NormalisedRect(x0, y0, x1 - x0, y1 - y0).Clamp());
        }

        return results;
    }

    private static (byte R, byte G, byte B) EstimateMedianBorderColour(byte[] bytes, int stride, int w, int h) {
        var rList = new List<byte>();
        var gList = new List<byte>();
        var bList = new List<byte>();
        var inset = Math.Max(2, Math.Min(w, h) / 40);

        void Collect(int x, int y) {
            var idx = y * stride + x * 4;
            bList.Add(bytes[idx]);
            gList.Add(bytes[idx + 1]);
            rList.Add(bytes[idx + 2]);
        }

        for (var x = inset; x < w - inset; x += 2) {
            Collect(x, inset);
            Collect(x, h - 1 - inset);
        }

        for (var y = inset; y < h - inset; y += 2) {
            Collect(inset, y);
            Collect(w - 1 - inset, y);
        }

        rList.Sort();
        gList.Sort();
        bList.Sort();
        var mid = rList.Count / 2;

        return (rList[mid], gList[mid], bList[mid]);
    }
}
