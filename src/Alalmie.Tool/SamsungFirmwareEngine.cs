using System.IO;
using System.Text.RegularExpressions;

namespace Alalmie.Tool;

internal static class SamsungFirmwareEngine
{
    internal static readonly string[] Slots = ["BL", "AP", "CP", "CSC", "USERDATA"];

    /// <summary>Checks the selected package names against the model and bootloader bit the phone reported.</summary>
    internal static void ValidateSelection(IReadOnlyDictionary<string, string> files, string deviceInfo)
    {
        var model = Regex.Match(deviceInfo, @"(?m)^Model\s*:\s*SM-([A-Z0-9]+)[ \t]*\r?$");
        var bit = Regex.Match(deviceInfo, @"(?m)^Bit[ \t]*:[ \t]*([0-9A-Z])[ \t]*\r?$");
        if (!model.Success || !bit.Success)
            throw new InvalidDataException("Samsung did not report a supported model and bootloader bit.");
        if (!files.TryGetValue("AP", out var ap))
            throw new InvalidDataException("Select the stock AP package first.");
        var apName = Path.GetFileName(ap);
        var apBuild = Regex.Match(apName, @"^AP_" + Regex.Escape(model.Groups[1].Value) + @"[A-Z0-9]{2}[US]([0-9A-Z])[A-Z0-9]{4}(?:_|\.)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!apBuild.Success || char.ToUpperInvariant(apBuild.Groups[1].Value[0]) < bit.Groups[1].Value[0])
            throw new InvalidDataException("AP filename does not match the connected Samsung model and bootloader bit.");

        foreach (var slot in Slots)
        {
            if (!files.TryGetValue(slot, out var input)) continue;
            string path = Path.GetFullPath(input);
            string name = Path.GetFileName(path);
            if (!File.Exists(path)
                || !(name.EndsWith(".tar.md5", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
                || !(name.StartsWith(slot + "_", StringComparison.OrdinalIgnoreCase)
                    || slot == "CSC" && name.StartsWith("HOME_CSC_", StringComparison.OrdinalIgnoreCase))
                || !name.Contains(model.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{slot}: choose the matching stock .tar.md5 package for this phone.");
        }
    }

    /// <summary>Verifies every selected package and lists the files to send, in Odin's BL, AP, CP, CSC, USERDATA order.</summary>
    internal static IReadOnlyList<SamsungFirmwarePackage.Entry> Prepare(IReadOnlyDictionary<string, string> files,
        CancellationToken token, IProgress<string> log)
    {
        var entries = new List<SamsungFirmwarePackage.Entry>();
        foreach (var slot in Slots)
        {
            if (!files.TryGetValue(slot, out var input)) continue;
            string path = Path.GetFullPath(input);
            long tarLength = SamsungFirmwarePackage.VerifyMd5(path, token, log);
            var flashable = SamsungOdinFlasher.SelectFlashable(SamsungFirmwarePackage.ReadEntries(slot, path, tarLength, token), log);
            if (flashable.Count == 0) throw new InvalidDataException($"{slot}: the package has no files to flash.");
            log.Report($"  {slot}: {flashable.Count} file(s) · {string.Join(", ", flashable.Select(entry => entry.FlashName))}");
            entries.AddRange(flashable);
        }
        return entries;
    }
}
