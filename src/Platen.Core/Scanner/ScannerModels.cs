namespace Platen.Core.Scanner;

public enum ScanSourceMode {
    Auto,
    Platen,
    Feeder
}

public enum ScanColourMode {
    Colour,
    Greyscale
}

public enum ScanIntent {
    Document,
    Photo,
    Preview,
    TextAndGraphic
}

public enum PaperSizeOption {
    Auto,
    Letter,
    A4,
    Legal,
    Photo4x6,
    Photo5x7,
    Custom
}

public sealed record ScanRegion(
    int XOffset,
    int YOffset,
    int Width,
    int Height);

public sealed record InputSourceCaps(
    int MinWidth,
    int MaxWidth,
    int MinHeight,
    int MaxHeight,
    IReadOnlyList<int> Resolutions,
    IReadOnlyList<string> ColourModes,
    IReadOnlyList<string> DocumentFormats);

public sealed record ScannerCapabilities(
    string Version,
    InputSourceCaps? Platen,
    InputSourceCaps? Adf,
    int FeederCapacity,
    bool SupportsAdfPaperDetect);

public sealed record ScanJobInfo(
    string JobUri,
    string JobUuid,
    int RawAge,
    int ImagesCompleted,
    int ImagesToTransfer,
    string JobState,
    IReadOnlyList<string> Reasons);

public sealed record NetworkSignalInfo(
    bool IsWired,
    int SignalStrength,
    int RssiDbm,
    int Channel);

public sealed record ScannerStatus(
    string State,
    string AdfState,
    IReadOnlyList<ScanJobInfo> Jobs) {

    public bool IsAdfLoaded => string.Equals(AdfState, "ScannerAdfLoaded", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<ScanJobInfo> ActiveJobs =>
        Jobs.Where(j =>
            string.Equals(j.JobState, "Processing", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(j.JobState, "Pending", StringComparison.OrdinalIgnoreCase)).ToList();
}

public sealed record InkLevel(
    string LabelCode,
    string DisplayName,
    int PercentageRemaining,
    string Station);

public sealed record ScannerSnapshot(
    bool Connected,
    string Host,
    string DisplayName,
    string ModelNumber,
    string FirmwareVersion,
    ScannerStatus? Status,
    ScannerCapabilities? Capabilities,
    IReadOnlyList<InkLevel> InkLevels,
    NetworkSignalInfo? NetworkSignal,
    string? ErrorMessage);

public sealed record ScanRequest(
    ScanSourceMode Source,
    int Dpi,
    ScanColourMode ColourMode,
    ScanIntent Intent,
    PaperSizeOption PaperSize,
    ScanRegion? CustomRegion = null);

public sealed record ScannedSheet(
    byte[] ImageBytes,
    string ContentType,
    int Dpi,
    string SourceLabel,
    int SheetIndex);
