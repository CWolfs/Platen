namespace Platen.Core.Imaging;

public enum CleanupMode {
    Original,
    MagicDocument,
    CrispGreyscale,
    HighContrastBw,
    PhotoVivid
}

public sealed record NormalisedRect(
    double X,
    double Y,
    double Width,
    double Height) {

    public static NormalisedRect Full { get; } = new(0.0, 0.0, 1.0, 1.0);

    public bool IsFull =>
        X <= 0.001 && Y <= 0.001 && Width >= 0.999 && Height >= 0.999;

    public NormalisedRect Clamp() {
        var x = Math.Clamp(X, 0.0, 0.95);
        var y = Math.Clamp(Y, 0.0, 0.95);
        var w = Math.Clamp(Width, 0.05, 1.0 - x);
        var h = Math.Clamp(Height, 0.05, 1.0 - y);
        return new NormalisedRect(x, y, w, h);
    }

    public NormalisedRect RotateClockwise(int deltaDegrees) {
        var turns = (((deltaDegrees % 360) + 360) % 360) / 90;
        var current = this;

        for (var i = 0; i < turns; i++) {
            current = new NormalisedRect(
                1.0 - current.Y - current.Height,
                current.X,
                current.Height,
                current.Width);
        }

        return current.Clamp();
    }
}

public sealed record PageEditState(
    CleanupMode CleanupMode = CleanupMode.Original,
    int RotationDegrees = 0,
    double DeskewDegrees = 0.0,
    bool AutoDeskewApplied = false,
    NormalisedRect? Crop = null,
    int Brightness = 0,
    int Contrast = 0,
    int Sharpness = 0) {

    public static PageEditState Default { get; } = new();

    public NormalisedRect EffectiveCrop => (Crop ?? NormalisedRect.Full).Clamp();

    public bool ProducesGreyscale =>
        CleanupMode is CleanupMode.CrispGreyscale or CleanupMode.HighContrastBw;
}
