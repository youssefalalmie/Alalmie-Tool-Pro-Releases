using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Collections.Generic;

namespace Alalmie.Tool;

public sealed record LoaderEntry(string Family, string Model, string Version, string Source, string License, string FileName, string Sha256);

public static class LoaderCatalog
{
    public static LoaderEntry Inspect(string family, string model, string version, string source, string license, string path)
    {
        if (family is not ("Qualcomm" or "MediaTek" or "Unisoc" or "Samsung"))
            throw new ArgumentException("Unknown family");
        foreach (var field in new[] { model, version, source, license })
            if (string.IsNullOrWhiteSpace(field)) throw new ArgumentException("Metadata is required");
        using var stream = File.OpenRead(path);
        return new LoaderEntry(family, model, version, source, license, Path.GetFileName(path), Convert.ToHexString(SHA256.HashData(stream)));
    }

    public static bool Verify(LoaderEntry entry, string path)
    {
        using var stream = File.OpenRead(path);
        return string.Equals(entry.Sha256, Convert.ToHexString(SHA256.HashData(stream)), StringComparison.OrdinalIgnoreCase);
    }

    public static void Save(string path, List<LoaderEntry> entries) =>
        File.WriteAllText(path, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));

    public static List<LoaderEntry> Load(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<List<LoaderEntry>>(File.ReadAllText(path)) ?? new List<LoaderEntry>() : new List<LoaderEntry>();
}
