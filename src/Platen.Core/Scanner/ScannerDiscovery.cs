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

        var wiaCandidates = await Task.Run(TryDiscoverFromWia, cancellationToken).ConfigureAwait(false);
        var wiaMatch = wiaCandidates.FirstOrDefault(c =>
            !string.IsNullOrWhiteSpace(configuredHost) &&
            string.Equals(c.Host, NormaliseHost(configuredHost), StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(configuredHost)) {
            AddCandidate(
                configuredHost,
                wiaMatch?.DisplayName ?? "Network Scanner",
                wiaMatch?.ModelNumber ?? string.Empty,
                wiaMatch?.FirmwareVersion ?? string.Empty);
        }

        foreach (var candidate in wiaCandidates) {
            AddCandidate(candidate.Host, candidate.DisplayName, candidate.ModelNumber, candidate.FirmwareVersion);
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

    public static async Task<string?> TryResolveIpv4Async(string hostname, CancellationToken cancellationToken) {
        try {
            var addresses = await Dns.GetHostAddressesAsync(hostname, cancellationToken).ConfigureAwait(false);
            var ipv4 = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            return ipv4?.ToString();
        } catch {
            return null;
        }
    }

    private static List<DiscoveredScanner> TryDiscoverFromWia() {
        var found = new List<DiscoveredScanner>();
        object? manager = null;

        try {
            var wiaType = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (wiaType is null) {
                return found;
            }

            manager = Activator.CreateInstance(wiaType);
            if (manager is null) {
                return found;
            }

            dynamic dm = manager;
            int count = dm.DeviceInfos.Count;

            for (var i = 1; i <= count; i++) {
                dynamic info = dm.DeviceInfos.Item(i);
                var candidate = TryReadWiaDevice(info);

                if (candidate is not null) {
                    found.Add(candidate);
                }
            }
        } catch {
            // WIA unavailable or no network scanner registered.
        } finally {
            if (manager is not null && Marshal.IsComObject(manager)) {
                Marshal.ReleaseComObject(manager);
            }
        }

        return found;
    }

    private static DiscoveredScanner? TryReadWiaDevice(dynamic info) {
        try {
            dynamic device = info.Connect();
            var presentationUrl = string.Empty;
            var modelName = "Network Scanner";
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
