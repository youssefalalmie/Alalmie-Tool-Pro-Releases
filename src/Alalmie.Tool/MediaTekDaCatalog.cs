using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Alalmie.Tool;

internal static class MediaTekDaCatalog
{
    internal sealed record Agent(string Brand, string Model, ushort HardwareCode, string FileName,
        long Size, string Sha256, string AuthorizationReference);
    internal sealed record Manifest(int Version, Agent[] ApprovedAgents);

    private static readonly Lazy<Agent[]> Approved = new(() =>
    {
        using var stream = typeof(MediaTekDaCatalog).Assembly.GetManifestResourceStream("Alalmie.MediaTekDaManifest")
            ?? throw new InvalidDataException("DA manifest is missing.");
        return ReadManifest(stream);
    });

    internal static Agent[] ReadManifest(Stream stream)
    {
        var manifest = JsonSerializer.Deserialize<Manifest>(stream, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        if (manifest is not { Version: 1, ApprovedAgents: not null })
            throw new InvalidDataException("Unsupported DA manifest.");
        var keys = new HashSet<(string, string, ushort)>();
        foreach (var entry in manifest.ApprovedAgents)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Brand) || string.IsNullOrWhiteSpace(entry.Model)
                || entry.HardwareCode is 0 or ushort.MaxValue || string.IsNullOrWhiteSpace(entry.AuthorizationReference)
                || string.IsNullOrWhiteSpace(entry.FileName) || entry.FileName is "." or ".."
                || entry.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || entry.FileName.EndsWith('.') || entry.FileName.EndsWith(' ')
                || entry.Size is < 18 or > 128L * 1024 * 1024
                || entry.Sha256?.Length != 64 || !entry.Sha256.All(Uri.IsHexDigit)
                || !keys.Add((entry.Brand.ToUpperInvariant(), entry.Model.ToUpperInvariant(), entry.HardwareCode)))
                throw new InvalidDataException("Invalid or duplicate approved DA entry.");
        }
        return manifest.ApprovedAgents;
    }

    internal static Agent? Find(string brand, string model, ushort hardwareCode) =>
        Match(Approved.Value, brand, model, hardwareCode);

    internal static Agent? Match(IEnumerable<Agent> entries, string brand, string model, ushort hardwareCode) =>
        entries.SingleOrDefault(entry => entry.HardwareCode == hardwareCode
            && entry.Brand.Equals(brand, StringComparison.OrdinalIgnoreCase)
            && entry.Model.Equals(model, StringComparison.OrdinalIgnoreCase));

    internal static string Resolve(Agent entry, string? manualPath, CancellationToken token) =>
        Resolve(entry, manualPath, Path.Combine(AppContext.BaseDirectory, "AuthorizedDA"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Alalmie Tool Pro", "DA Cache"), token);

    internal static string Resolve(Agent entry, string? manualPath, string source, string cache, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string cached = Path.Combine(cache, entry.Sha256.ToUpperInvariant() + ".bin");
        if (manualPath is null && File.Exists(cached) && Valid(cached, entry))
            return cached;
        string input = manualPath ?? Path.Combine(source, entry.FileName);
        if (!File.Exists(input))
            throw new FileNotFoundException("Approved DA file is missing. Browse for an authorized copy.");
        if (!Valid(input, entry))
            throw new InvalidDataException("DA size, header or SHA-256 does not match the approved manifest.");
        Directory.CreateDirectory(cache);
        string temporary = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.Copy(input, temporary);
            if (!Valid(temporary, entry))
                throw new InvalidDataException("DA file changed while being copied.");
            token.ThrowIfCancellationRequested();
            File.Move(temporary, cached, overwrite: true);
            return cached;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static bool Valid(string path, Agent entry)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length != entry.Size) return false;
        Span<byte> header = stackalloc byte[18];
        stream.ReadExactly(header);
        if (!header.SequenceEqual("MTK_DOWNLOAD_AGENT"u8)) return false;
        stream.Position = 0;
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
