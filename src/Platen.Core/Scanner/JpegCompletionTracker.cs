namespace Platen.Core.Scanner;

public sealed class JpegCompletionTracker {
    private enum ParserState {
        ExpectSoiFirst,
        ExpectSoiSecond,
        MarkerPrefix,
        MarkerCode,
        SegmentLengthHigh,
        SegmentLengthLow,
        SkipSegmentPayload,
        EntropyData,
        EntropyAfterFf,
        Complete,
        Invalid
    }

    private ParserState state = ParserState.ExpectSoiFirst;
    private byte pendingMarker;
    private int pendingLengthHigh;
    private int bytesToSkip;
    private bool sawStartOfScan;

    public bool IsComplete => state == ParserState.Complete;
    public bool IsInvalid => state == ParserState.Invalid;
    public bool SawStartOfScan => sawStartOfScan;

    public void Feed(ReadOnlySpan<byte> chunk) {
        for (var i = 0; i < chunk.Length; i++) {
            if (state is ParserState.Complete or ParserState.Invalid) {
                return;
            }

            Advance(chunk[i]);
        }
    }

    private void Advance(byte b) {
        switch (state) {
            case ParserState.ExpectSoiFirst:
                state = b == 0xFF ? ParserState.ExpectSoiSecond : ParserState.Invalid;
                break;

            case ParserState.ExpectSoiSecond:
                state = b == 0xD8 ? ParserState.MarkerPrefix : ParserState.Invalid;
                break;

            case ParserState.MarkerPrefix:
                if (b == 0xFF) {
                    state = ParserState.MarkerCode;
                } else {
                    state = ParserState.Invalid;
                }

                break;

            case ParserState.MarkerCode:
                HandleMarkerCode(b);
                break;

            case ParserState.SegmentLengthHigh:
                pendingLengthHigh = b;
                state = ParserState.SegmentLengthLow;
                break;

            case ParserState.SegmentLengthLow:
                var segLength = (pendingLengthHigh << 8) | b;
                if (segLength < 2) {
                    state = ParserState.Invalid;
                } else {
                    bytesToSkip = segLength - 2;
                    state = bytesToSkip > 0
                        ? ParserState.SkipSegmentPayload
                        : (pendingMarker == 0xDA ? ParserState.EntropyData : ParserState.MarkerPrefix);
                }

                break;

            case ParserState.SkipSegmentPayload:
                bytesToSkip--;
                if (bytesToSkip == 0) {
                    state = pendingMarker == 0xDA ? ParserState.EntropyData : ParserState.MarkerPrefix;
                }

                break;

            case ParserState.EntropyData:
                if (b == 0xFF) {
                    state = ParserState.EntropyAfterFf;
                }

                break;

            case ParserState.EntropyAfterFf:
                HandleEntropyMarker(b);
                break;
        }
    }

    private void HandleMarkerCode(byte code) {
        if (code == 0xFF) {
            return;
        }

        if (code == 0x00) {
            state = ParserState.Invalid;
            return;
        }

        if (code == 0xD9) {
            state = sawStartOfScan ? ParserState.Complete : ParserState.Invalid;
            return;
        }

        if (code is 0x01 or >= 0xD0 and <= 0xD8) {
            state = ParserState.MarkerPrefix;
            return;
        }

        pendingMarker = code;
        if (code == 0xDA) {
            sawStartOfScan = true;
        }

        state = ParserState.SegmentLengthHigh;
    }

    private void HandleEntropyMarker(byte code) {
        if (code == 0xFF) {
            return;
        }

        if (code == 0x00 || (code >= 0xD0 && code <= 0xD7)) {
            state = ParserState.EntropyData;
            return;
        }

        if (code == 0xD9) {
            state = ParserState.Complete;
            return;
        }

        // Another segment inside a progressive or multi-scan JPEG (e.g. DHT/SOS/DRI).
        pendingMarker = code;
        if (code == 0xDA) {
            sawStartOfScan = true;
        }

        state = ParserState.SegmentLengthHigh;
    }
}
