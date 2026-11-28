using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
namespace Alalmie.Tool;
public static class FirmwareInspector
{
    public static async Task<string> InspectAsync(string path)
    {
        await using var stream=File.OpenRead(path);
        var hash=Convert.ToHexString(await SHA256.HashDataAsync(stream));
        var report=new StringBuilder($"File: {Path.GetFileName(path)}\nBytes: {stream.Length}\nSHA-256: {hash}\nCompare with a trusted manufacturer checksum before use. Compatibility not verified.");
        if(!Path.GetExtension(path).Equals(".zip",StringComparison.OrdinalIgnoreCase)) return report.ToString();
        stream.Position=0;
        report.AppendLine().AppendLine("ZIP package inventory (read-only):");
        using var archive=new ZipArchive(stream,ZipArchiveMode.Read,leaveOpen:true);
        report.AppendLine($"Archive entries: {archive.Entries.Count}");
        var files=archive.Entries.Where(e=>!string.IsNullOrEmpty(e.Name)).ToList();
        var candidates=files.Where(e=>e.Name.EndsWith(".img",StringComparison.OrdinalIgnoreCase)
            || e.Name.Equals("payload.bin",StringComparison.OrdinalIgnoreCase)
            || e.Name.Equals("android-info.txt",StringComparison.OrdinalIgnoreCase)
            || e.Name.Equals("metadata",StringComparison.OrdinalIgnoreCase)
            || e.Name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)).ToList();
        static string SafeName(string name)=>new string(name.Take(300).Select(c=>char.IsControl(c)?'?':c).ToArray());
        report.AppendLine($"Image, metadata and nested ZIP candidates: {candidates.Count}");
        foreach(var entry in candidates.Take(100))
            report.AppendLine($"  {SafeName(entry.FullName)} | {entry.Length} bytes (declared)");
        if(candidates.Count>100) report.AppendLine("Inventory display limited to 100 candidates.");
        if(candidates.Count==0) report.AppendLine("No recognized image or metadata names found.");
        if(candidates.Any(e=>e.Name.Equals("payload.bin",StringComparison.OrdinalIgnoreCase)))
            report.AppendLine("OTA payload detected by name; payload partitions are not parsed.");
        foreach(var entry in candidates.Where(e=>e.Name.Equals("android-info.txt",StringComparison.OrdinalIgnoreCase)).Take(3))
        {
            if(entry.Length<0 || entry.Length>16384) { report.AppendLine("Metadata exceeds read limit; skipped."); continue; }
            using var metadata=entry.Open();
            var bytes=new byte[16385];
            int read=0;
            while(read<bytes.Length)
            {
                int n=await metadata.ReadAsync(bytes.AsMemory(read,bytes.Length-read));
                if(n==0) break;
                read+=n;
            }
            if(read>16384) { report.AppendLine("Metadata exceeds read limit; skipped."); continue; }
            report.AppendLine("Unverified android-info.txt requirements:");
            foreach(var line in Encoding.UTF8.GetString(bytes,0,read).Split('\n').Take(100))
                report.AppendLine("  "+SafeName(line.Trim()));
        }
        report.AppendLine("No archive entries extracted or written to a device. Nested packages, image signatures and compatibility are not verified.");
        return report.ToString();
    }
}