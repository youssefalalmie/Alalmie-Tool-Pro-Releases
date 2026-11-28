using System.Diagnostics;
using System.IO;
namespace Alalmie.Tool;
public static class DeviceDiagnostics
{
    private static async Task<string> RunAsync(string serial, string[] command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(serial)) throw new ArgumentException("Select an authorized device.");
        var local = Path.Combine(AppContext.BaseDirectory, "platform-tools", "adb.exe");
        var info = new ProcessStartInfo(File.Exists(local) ? local : "adb.exe") {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-s", serial, "shell" }.Concat(command)) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("ADB failed to start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
        if (process.ExitCode != 0) throw new InvalidOperationException(await errors);
        return await output;
    }
    public static async Task<string> ReadAsync(string serial, CancellationToken cancellationToken = default)
    {
        var output = await RunAsync(serial, new[] {"getprop"}, cancellationToken);
        var properties = new Dictionary<string,string>();
        foreach (var line in output.Split('\n'))
        {
            var match = System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^\[(.*?)\]: \[(.*?)\]$");
            if (match.Success) properties[match.Groups[1].Value] = match.Groups[2].Value;
        }
        var fields = new (string Label,string Key)[] {
            ("Manufacturer","ro.product.manufacturer"), ("Model","ro.product.model"),
            ("Android","ro.build.version.release"), ("Security patch","ro.build.version.security_patch"),
            ("Hardware","ro.hardware"), ("Chipset","ro.soc.model"), ("Build","ro.build.display.id"),
            ("Bootloader","ro.bootloader"), ("Verified boot","ro.boot.verifiedbootstate") };
        var report = new System.Text.StringBuilder(string.Join(Environment.NewLine, fields.Select(f => f.Label + ": " + properties.GetValueOrDefault(f.Key, "Unavailable"))));
        foreach (var section in new[] { (Title: "Battery (temperature in tenths of Celsius; voltage in mV)", Command: new[] {"dumpsys","battery"}), (Title: "Storage /data (KiB)", Command: new[] {"df","-k","/data"}), (Title: "Memory (kB)", Command: new[] {"cat","/proc/meminfo"}) })
        {
            report.AppendLine().AppendLine(section.Title);
            try { report.AppendLine(await RunAsync(serial, section.Command, cancellationToken)); }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested) { report.AppendLine("Unavailable: " + ex.Message); }
        }
        return report.ToString();
    }

    // Read-only profiles. Vendor properties are optional and vary by firmware.
    public static async Task<string> ReadProfileAsync(string serial, string profile, CancellationToken cancellationToken = default)
    {
        var output = await RunAsync(serial, new[] {"getprop"}, cancellationToken);
        var properties = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var line in output.Split('\n'))
        {
            var match = System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^\[(.*?)\]: \[(.*?)\]$");
            if (match.Success) properties[match.Groups[1].Value] = match.Groups[2].Value;
        }
        string Get(string key) => properties.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : "Unavailable";
        string[] aliases = profile switch
        {
            "Samsung" => new[] {"samsung"},
            "Xiaomi" => new[] {"xiaomi","redmi","poco"},
            "OPPO" => new[] {"oppo"},
            "Realme" => new[] {"realme"},
            "Vivo" => new[] {"vivo","iqoo"},
            "Huawei" => new[] {"huawei"},
            "Honor" => new[] {"honor"},
            "Google Pixel" => new[] {"google"},
            "Motorola" => new[] {"motorola"},
            "Tecno" => new[] {"tecno"},
            "Infinix" => new[] {"infinix"},
            "itel" => new[] {"itel"},
            "Nokia / HMD" => new[] {"nokia","hmd","hmd global"},
            "MediaTek" or "Qualcomm" or "Unisoc" => Array.Empty<string>(),
            _ => throw new ArgumentException("Unknown profile.")
        };
        var manufacturer = Get("ro.product.manufacturer");
        var brand = Get("ro.product.brand");
        var report = new System.Text.StringBuilder();
        report.AppendLine(profile + " | ADB read-only diagnostics");
        report.AppendLine("Selected device: " + serial);
        if (aliases.Length > 0)
        {
            bool match = aliases.Any(a => string.Equals(a, manufacturer, StringComparison.OrdinalIgnoreCase) || string.Equals(a, brand, StringComparison.OrdinalIgnoreCase));
            report.AppendLine(match ? "Reported brand/manufacturer matches profile (not proof of authenticity)." : "WARNING: Reported brand/manufacturer does not match profile; check selected device.");
        }
        else report.AppendLine("Chipset identity is reported by Android; hardware family is not independently verified.");
        if (profile == "Infinix")
        {
            string FirstReported(params string[] keys)
            {
                foreach (var key in keys)
                {
                    if (properties.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                        && !string.Equals(value, "unknown", StringComparison.OrdinalIgnoreCase))
                        return value;
                }
                return "Unavailable";
            }
            void Field(string label, params string[] keys) => report.AppendLine(label + ": " + FirstReported(keys));
            report.AppendLine("[Device]");
            Field("Manufacturer", "ro.product.manufacturer");
            Field("Brand", "ro.product.brand");
            Field("Model", "ro.product.model");
            Field("Vendor model", "ro.product.vendor.model");
            Field("Device codename", "ro.product.device");
            Field("Device serial", "ro.serialno", "ro.boot.serialno");
            var chipset = FirstReported("ro.soc.model", "ro.mediatek.platform", "ro.vendor.mediatek.platform", "ro.board.platform");
            report.AppendLine("Chipset: " + (chipset.Equals("MT6761", StringComparison.OrdinalIgnoreCase)
                ? "MediaTek MT6761 (Helio A22)" : chipset));
            Field("Board platform", "ro.board.platform", "ro.hardware");
            report.AppendLine("[Software]");
            Field("Android version", "ro.build.version.release");
            Field("XOS version (reported)", "ro.build.version.xos", "ro.xos.version", "ro.build.version.xos.version", "ro.xos.version.name");
            Field("Security patch", "ro.build.version.security_patch");
            Field("Firmware build", "ro.build.display.id", "ro.build.id");
            Field("Build incremental", "ro.build.version.incremental");
            Field("Build fingerprint", "ro.build.fingerprint");
            Field("Baseband", "gsm.version.baseband", "ro.baseband.version");
            report.AppendLine("[Boot and security]");
            var bootloader=FirstReported("ro.bootloader","ro.boot.bootloader");
            report.AppendLine("Bootloader version: "+(bootloader=="Unavailable"?"Not reported by device":bootloader));
            Field("Verified boot state", "ro.boot.verifiedbootstate");
            Field("Bootloader lock (reported)", "ro.boot.flash.locked");
            Field("Verified boot device state", "ro.boot.vbmeta.device_state");
            report.AppendLine("IMEI: Unavailable via standard ADB diagnostics; use authorized device settings.");
            report.AppendLine("FRP status: Not reliably exposed via standard ADB.");
            report.AppendLine("Reported properties vary by firmware; unavailable values are not inferred. Read-only; no device data written.");
            return report.ToString();
        }
        string[] extra = profile switch
        {
            "Samsung" => new[] {"ro.build.version.oneui","ro.build.PDA","ro.csc.sales_code","ro.bootloader"},
            "Xiaomi" => new[] {"ro.miui.ui.version.name","ro.mi.os.version.name","ro.product.mod_device","ro.boot.hwc"},
            "OPPO" or "Realme" => new[] {"ro.build.version.opporom","ro.build.version.oplusrom","ro.build.version.realmeui","ro.product.vendor.model"},
            "Vivo" => new[] {"ro.vivo.os.version","ro.vivo.product.version","ro.vivo.product.model"},
            "Huawei" or "Honor" => new[] {"ro.build.version.emui","ro.build.version.magic","ro.product.vendor.model"},
            "Google Pixel" => new[] {"ro.boot.slot_suffix","ro.boot.hardware.sku","ro.build.version.incremental","ro.boot.bootloader"},
            "Motorola" => new[] {"ro.boot.hardware.sku","ro.carrier","ro.build.version.incremental"},
            "Tecno" or "Infinix" or "itel" => new[] {"ro.product.vendor.model","ro.build.display.id","ro.board.platform"},
            "Nokia / HMD" => new[] {"ro.boot.hardware.sku","ro.product.vendor.model","ro.build.version.incremental"},
            "MediaTek" => new[] {"ro.mediatek.platform","ro.vendor.mediatek.platform","ro.board.platform"},
            "Qualcomm" => new[] {"ro.board.platform","ro.soc.manufacturer","ro.soc.model","ro.boot.hardware"},
            "Unisoc" => new[] {"ro.board.platform","ro.hardware","ro.soc.manufacturer","ro.soc.model"},
            _ => Array.Empty<string>()
        };
        foreach (var key in new[] {"ro.product.manufacturer","ro.product.brand","ro.product.model","ro.product.device","ro.build.fingerprint","ro.build.version.release","ro.build.version.security_patch","ro.soc.model","ro.boot.verifiedbootstate"}.Concat(extra).Distinct())
            report.AppendLine(key + ": " + Get(key));
        report.AppendLine("Optional properties may be absent. No compatibility or signature verification. No device data written.");
        return report.ToString();
    }

    public static async Task<string> ReadHealthAsync(string serial, string test, CancellationToken cancellationToken = default)
    {
        var checks = test switch
        {
            "battery" => new[] { (Label: "Battery status (temperature in tenths of Celsius; voltage in mV)", Args: new[] {"dumpsys","battery"}) },
            "storage" => new[] { (Label: "Data partition usage (KiB)", Args: new[] {"df","-k","/data"}), (Label: "Memory (kB)", Args: new[] {"cat","/proc/meminfo"}) },
            "radio" => new[] { (Label: "Baseband version", Args: new[] {"getprop","gsm.version.baseband"}), (Label: "SIM state", Args: new[] {"getprop","gsm.sim.state"}), (Label: "Network type", Args: new[] {"getprop","gsm.network.type"}) },
            _ => throw new ArgumentException("Unknown diagnostic test.", nameof(test))
        };
        var report = new System.Text.StringBuilder();
        report.AppendLine("Read-only " + test + " diagnostics | " + serial);
        foreach (var check in checks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            report.AppendLine(check.Label);
            try
            {
                var value = (await RunAsync(serial, check.Args, cancellationToken)).Trim();
                report.AppendLine(string.IsNullOrWhiteSpace(value) ? "Unavailable" : value);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                report.AppendLine("Unavailable: " + ex.Message);
            }
        }
        report.AppendLine("Reported values are not a hardware pass/fail test. No device data written.");
        return report.ToString();
    }
}
