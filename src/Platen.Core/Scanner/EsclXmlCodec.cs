using System.Globalization;
using System.Xml.Linq;

namespace Platen.Core.Scanner;

public static class EsclXmlCodec {
    public static readonly XNamespace ScanNs = "http://schemas.hp.com/imaging/escl/2011/05/03";
    public static readonly XNamespace PwgNs = "http://www.pwg.org/schemas/2010/12/sm";

    public const int UnitsPerInch = 300;
    public const int DefaultPlatenMaxWidth = 2550;
    public const int DefaultPlatenMaxHeight = 3508;
    public const int DefaultAdfMaxWidth = 2550;
    public const int DefaultAdfMaxHeight = 4200;

    public static ScannerCapabilities ParseCapabilities(string xml) {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new InvalidOperationException("Capabilities XML has no root element.");

        var version = root.Element(PwgNs + "Version")?.Value.Trim() ?? "2.0";
        var platenCaps = ParseInputCaps(root.Element(ScanNs + "Platen")?.Element(ScanNs + "PlatenInputCaps"));
        var adfElement = root.Element(ScanNs + "Adf");
        var adfCaps = ParseInputCaps(adfElement?.Element(ScanNs + "AdfSimplexInputCaps"));

        var feederCapacity = ParseInt(adfElement?.Element(ScanNs + "FeederCapacity")?.Value, 50);
        var adfOptions = adfElement?.Element(ScanNs + "AdfOptions")?
            .Elements(ScanNs + "AdfOption")
            .Select(e => e.Value.Trim())
            .ToList() ?? [];

        var supportsPaperDetect = adfOptions.Any(o =>
            string.Equals(o, "DetectPaperLoaded", StringComparison.OrdinalIgnoreCase));

        return new ScannerCapabilities(version, platenCaps, adfCaps, feederCapacity, supportsPaperDetect);
    }

    public static ScannerStatus ParseStatus(string xml) {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new InvalidOperationException("Status XML has no root element.");

        var state = root.Element(PwgNs + "State")?.Value.Trim() ?? "Unknown";
        var adfState = root.Element(ScanNs + "AdfState")?.Value.Trim() ?? "ScannerAdfEmpty";

        var jobs = new List<ScanJobInfo>();
        var jobsElement = root.Element(ScanNs + "Jobs");

        if (jobsElement is not null) {
            foreach (var jobEl in jobsElement.Elements(ScanNs + "JobInfo")) {
                var jobUri = jobEl.Element(PwgNs + "JobUri")?.Value.Trim() ?? string.Empty;
                var jobUuid = jobEl.Element(PwgNs + "JobUuid")?.Value.Trim() ?? string.Empty;
                var age = ParseInt(jobEl.Element(ScanNs + "Age")?.Value, 0);
                var completed = ParseInt(jobEl.Element(PwgNs + "ImagesCompleted")?.Value, 0);
                var toTransfer = ParseInt(jobEl.Element(PwgNs + "ImagesToTransfer")?.Value, 0);
                var jobState = jobEl.Element(PwgNs + "JobState")?.Value.Trim() ?? "Unknown";
                var reasons = jobEl.Element(PwgNs + "JobStateReasons")?
                    .Elements(PwgNs + "JobStateReason")
                    .Select(e => e.Value.Trim())
                    .ToList() ?? [];

                jobs.Add(new ScanJobInfo(jobUri, jobUuid, age, completed, toTransfer, jobState, reasons));
            }
        }

        return new ScannerStatus(state, adfState, jobs);
    }

    public static IReadOnlyList<InkLevel> ParseConsumables(string xml) {
        var doc = XDocument.Parse(xml);
        var levels = new List<InkLevel>();

        foreach (var info in doc.Descendants().Where(e => e.Name.LocalName == "ConsumableInfo")) {
            var code = info.Elements().FirstOrDefault(e => e.Name.LocalName == "ConsumableLabelCode")?.Value.Trim();
            var pctText = info.Elements().FirstOrDefault(e => e.Name.LocalName == "ConsumablePercentageLevelRemaining")?.Value.Trim();
            var station = info.Elements().FirstOrDefault(e => e.Name.LocalName == "ConsumableStation")?.Value.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(code) || !int.TryParse(pctText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pct)) {
                continue;
            }

            var displayName = code.ToUpperInvariant() switch {
                "K" => "Black",
                "CMY" => "Colour",
                "C" => "Cyan",
                "M" => "Magenta",
                "Y" => "Yellow",
                _ => code
            };

            levels.Add(new InkLevel(code, displayName, Math.Clamp(pct, 0, 100), station));
        }

        return levels
            .OrderBy(l => l.LabelCode == "K" ? 0 : 1)
            .ThenBy(l => l.LabelCode, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static NetworkSignalInfo? ParseNetworkAdapters(string xml) {
        var doc = XDocument.Parse(xml);

        foreach (var adapter in doc.Descendants().Where(e => e.Name.LocalName == "Adapter")) {
            var config = adapter.Elements().FirstOrDefault(e => e.Name.LocalName == "HardwareConfig");
            if (config is null) {
                continue;
            }

            var isCurrent = string.Equals(
                config.Elements().FirstOrDefault(e => e.Name.LocalName == "IsCurrentRequestInterface")?.Value.Trim(),
                "true",
                StringComparison.OrdinalIgnoreCase);

            if (!isCurrent) {
                continue;
            }

            var portType = config.Elements().FirstOrDefault(e => e.Name.LocalName == "DeviceConnectivityPortType")?.Value.Trim() ?? string.Empty;
            if (portType.Contains("ethernet", StringComparison.OrdinalIgnoreCase)) {
                return new NetworkSignalInfo(IsWired: true, SignalStrength: 5, RssiDbm: 0, Channel: 0);
            }

            var wifiNet = config.Elements().FirstOrDefault(e => e.Name.LocalName == "WifiNetwork");
            var signalInfo = wifiNet?.Elements().FirstOrDefault(e => e.Name.LocalName == "SignalInfo");
            var strength = ParseInt(signalInfo?.Elements().FirstOrDefault(e => e.Name.LocalName == "SignalStrength")?.Value, 0);
            var dbm = ParseInt(signalInfo?.Elements().FirstOrDefault(e => e.Name.LocalName == "dBm")?.Value, 0);
            var channel = ParseInt(wifiNet?.Elements().FirstOrDefault(e => e.Name.LocalName == "Channel")?.Value, 0);

            if (dbm != 0 || strength > 0) {
                return new NetworkSignalInfo(IsWired: false, SignalStrength: strength, RssiDbm: dbm, Channel: channel);
            }
        }

        return null;
    }

    public static string BuildScanSettingsXml(
        ScanRequest request,
        bool useFeeder,
        ScannerCapabilities? capabilities) {

        var caps = useFeeder ? capabilities?.Adf : capabilities?.Platen;
        var maxWidth = caps?.MaxWidth ?? (useFeeder ? DefaultAdfMaxWidth : DefaultPlatenMaxWidth);
        var maxHeight = caps?.MaxHeight ?? (useFeeder ? DefaultAdfMaxHeight : DefaultPlatenMaxHeight);

        var dpi = ClampResolution(request.Dpi, caps, useFeeder);
        var region = ResolveRegion(request.PaperSize, request.CustomRegion, maxWidth, maxHeight);
        var inputSource = useFeeder ? "Feeder" : "Platen";
        var colourMode = request.ColourMode == ScanColourMode.Greyscale ? "Grayscale8" : "RGB24";
        var intent = request.Intent.ToString();

        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(ScanNs + "ScanSettings",
                new XAttribute(XNamespace.Xmlns + "scan", ScanNs),
                new XAttribute(XNamespace.Xmlns + "pwg", PwgNs),
                new XElement(PwgNs + "Version", capabilities?.Version ?? "2.5"),
                new XElement(ScanNs + "Intent", intent),
                new XElement(PwgNs + "ScanRegions",
                    new XElement(PwgNs + "ScanRegion",
                        new XElement(PwgNs + "ContentRegionUnits", "escl:ThreeHundredthsOfInches"),
                        new XElement(PwgNs + "Height", region.Height.ToString(CultureInfo.InvariantCulture)),
                        new XElement(PwgNs + "Width", region.Width.ToString(CultureInfo.InvariantCulture)),
                        new XElement(PwgNs + "XOffset", region.XOffset.ToString(CultureInfo.InvariantCulture)),
                        new XElement(PwgNs + "YOffset", region.YOffset.ToString(CultureInfo.InvariantCulture)))),
                new XElement(PwgNs + "InputSource", inputSource),
                new XElement(ScanNs + "ColorMode", colourMode),
                new XElement(PwgNs + "DocumentFormat", "image/jpeg"),
                new XElement(ScanNs + "DocumentFormatExt", "image/jpeg"),
                new XElement(ScanNs + "XResolution", dpi.ToString(CultureInfo.InvariantCulture)),
                new XElement(ScanNs + "YResolution", dpi.ToString(CultureInfo.InvariantCulture))));

        return doc.Declaration + Environment.NewLine + doc.Root;
    }

    public static ScanRegion ResolveRegion(
        PaperSizeOption paperSize,
        ScanRegion? customRegion,
        int maxWidth,
        int maxHeight) {

        if (paperSize == PaperSizeOption.Custom && customRegion is not null) {
            var x = Math.Clamp(customRegion.XOffset, 0, Math.Max(0, maxWidth - 8));
            var y = Math.Clamp(customRegion.YOffset, 0, Math.Max(0, maxHeight - 8));
            var w = Math.Clamp(customRegion.Width, 8, maxWidth - x);
            var h = Math.Clamp(customRegion.Height, 8, maxHeight - y);

            return new ScanRegion(x, y, w, h);
        }

        var (targetW, targetH) = paperSize switch {
            PaperSizeOption.Letter => (2550, 3300),
            PaperSizeOption.A4 => (2480, 3508),
            PaperSizeOption.Legal => (2550, 4200),
            PaperSizeOption.Photo4x6 => (1200, 1800),
            PaperSizeOption.Photo5x7 => (1500, 2100),
            _ => (maxWidth, maxHeight)
        };

        return new ScanRegion(0, 0, Math.Min(targetW, maxWidth), Math.Min(targetH, maxHeight));
    }

    public static int ClampResolution(int requestedDpi, InputSourceCaps? caps, bool useFeeder) {
        if (caps is not null && caps.Resolutions.Count > 0) {
            return caps.Resolutions
                .OrderBy(r => Math.Abs(r - requestedDpi))
                .ThenBy(r => r)
                .First();
        }

        int[] fallback = useFeeder
            ? [75, 100, 200, 300, 600]
            : [75, 100, 200, 300, 600, 1200];

        return fallback
            .OrderBy(r => Math.Abs(r - requestedDpi))
            .ThenBy(r => r)
            .First();
    }

    private static InputSourceCaps? ParseInputCaps(XElement? element) {
        if (element is null) {
            return null;
        }

        var minW = ParseInt(element.Element(ScanNs + "MinWidth")?.Value, 8);
        var maxW = ParseInt(element.Element(ScanNs + "MaxWidth")?.Value, DefaultPlatenMaxWidth);
        var minH = ParseInt(element.Element(ScanNs + "MinHeight")?.Value, 8);
        var maxH = ParseInt(element.Element(ScanNs + "MaxHeight")?.Value, DefaultPlatenMaxHeight);

        var profile = element.Element(ScanNs + "SettingProfiles")?.Element(ScanNs + "SettingProfile");

        var resolutions = profile?.Element(ScanNs + "SupportedResolutions")?
            .Element(ScanNs + "DiscreteResolutions")?
            .Elements(ScanNs + "DiscreteResolution")
            .Select(r => ParseInt(r.Element(ScanNs + "XResolution")?.Value, 0))
            .Where(r => r > 0)
            .Distinct()
            .OrderBy(r => r)
            .ToList() ?? [];

        var colourModes = profile?.Element(ScanNs + "ColorModes")?
            .Elements(ScanNs + "ColorMode")
            .Select(e => e.Value.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct()
            .ToList() ?? [];

        var formats = profile?.Element(ScanNs + "DocumentFormats")?
            .Elements(PwgNs + "DocumentFormat")
            .Select(e => e.Value.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct()
            .ToList() ?? [];

        return new InputSourceCaps(minW, maxW, minH, maxH, resolutions, colourModes, formats);
    }

    private static int ParseInt(string? text, int fallback) {
        return int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;
    }
}
