using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Platen.Core.Scanner;

public sealed record DiscoveredScanner(
    string Host,
    string DisplayName,
    string ModelNumber,
    string FirmwareVersion);

public sealed class ScannerDiscovery {
    private const string DefaultHostname = "HP1F1DF2";

    public async Task<IReadOnlyList<DiscoveredScanner>> DiscoverCandidatesAsync(
        string? configuredHost,
        CancellationToken cancellationToken) {

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<DiscoveredScanner>();

        void AddCandidate(string? host, string name, string model, string firmware) {
            if (string.IsNullOrWhiteSpace(host)) {
                return;
            }

            var cleaned = NormaliseHost(host);
            if (!string.IsNullOrWhiteSpace(cleaned) && seen.Add(cleaned)) {
                results.Add(new DiscoveredScanner(cleaned, name, model, firmware));
            }
        }

        AddCandidate(configuredHost, "HP ENVY 7640", "E4W47A", string.Empty);

        var wiaCandidate = await Task.Run(TryDiscoverFromWia, cancellationToken).ConfigureAwait(false);
        if (wiaCandidate is not null) {
            AddCandidate(wiaCandidate.Host, wiaCandidate.DisplayName, wiaCandidate.ModelNumber, wiaCandidate.FirmwareVersion);
        }

        foreach (var hostname in new[] { DefaultHostname, DefaultHostname + ".local" }) {
            var resolved = await TryResolveIpv4Async(hostname, cancellationToken).ConfigureAwait(false);
            if (resolved is not null) {
                AddCandidate(resolved, "HP ENVY 7640", "E4W47A", string.Empty);
            }
        }

        return results;
    }

    public static string NormaliseHost(string rawHost) {
        var trimmed = rawHost.Trim();

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host)) {
            return uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        }

        return trimmed.TrimEnd('/');
    }

    private static async Task<string?> TryResolveIpv4Async(string hostname, CancellationToken cancellationToken) {
        try {
            var addresses = await Dns.GetHostAddressesAsync(hostname, cancellationToken).ConfigureAwait(false);
            var ipv4 = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            return ipv4?.ToString();
        } catch {
            return null;
        }
    }

    private static DiscoveredScanner? TryDiscoverFromWia() {
        object? manager = null;

        try {
            var wiaType = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (wiaType is null) {
                return null;
            }

            manager = Activator.CreateInstance(wiaType);
            if (manager is null) {
                return null;
            }

            dynamic dm = manager;
            int count = dm.DeviceInfos.Count;

            for (var i = 1; i <= count; i++) {
                dynamic info = dm.DeviceInfos.Item(i);
                var candidate = TryReadWiaDevice(info);

                if (candidate is not null) {
                    return candidate;
                }
            }
        } catch {
            return null;
        } finally {
            if (manager is not null && Marshal.IsComObject(manager)) {
                Marshal.ReleaseComObject(manager);
            }
        }

        return null;
    }

    private static DiscoveredScanner? TryReadWiaDevice(dynamic info) {
        try {
            dynamic device = info.Connect();
            var presentationUrl = string.Empty;
            var modelName = "HP ENVY 7640";
            var modelNumber = string.Empty;
            var firmware = string.Empty;

            foreach (dynamic prop in device.Properties) {
                int id = prop.PropertyID;
                var val = Convert.ToString(prop.Value) ?? string.Empty;

                if (id == 38919) {
                    presentationUrl = val;
                } else if (id == 38916 && !string.IsNullOrWhiteSpace(val)) {
                    modelName = val;
                } else if (id == 38917) {
                    modelNumber = val;
                } else if (id == 1026) {
                    firmware = val;
                }
            }

            if (string.IsNullOrWhiteSpace(presentationUrl)) {
                return null;
            }

            return new DiscoveredScanner(NormaliseHost(presentationUrl), modelName, modelNumber, firmware);
        } catch {
            return null;
        }
    }
}
