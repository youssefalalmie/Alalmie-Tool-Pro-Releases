using System.Diagnostics;
using System.Text.Json;
namespace Alalmie.Tool;
public static class UsbDiagnostics
{
    public static async Task<string> ScanAsync(string? vendor = null)
    {
        var info = new ProcessStartInfo("powershell.exe") { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
        foreach(var arg in new[] {"-NoProfile","-NonInteractive","-Command","Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'USB*' -or $_.Class -eq 'Ports' } | Select-Object FriendlyName,Class,Status,InstanceId | ConvertTo-Json -Compress"}) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("PowerShell unavailable.");
        var output=process.StandardOutput.ReadToEndAsync();
        var errors=process.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch(OperationCanceledException) { if(!process.HasExited) process.Kill(true); throw; }
        if(process.ExitCode!=0) throw new InvalidOperationException(await errors);
        var raw=await output;
        if(string.IsNullOrWhiteSpace(raw)) return "No USB or COM devices found.";
        using var doc=JsonDocument.Parse(raw);
        var entries=doc.RootElement.ValueKind==JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : new[]{doc.RootElement};
        var report=new System.Text.StringBuilder();
        foreach(var entry in entries)
        {
            string Get(string key)=>entry.TryGetProperty(key,out var v)?v.ToString():"";
            var id=Get("InstanceId").ToUpperInvariant();
            var match = vendor switch { "mtk" => id.Contains("VID_0E8D"), "qualcomm" => id.Contains("VID_05C6"), "samsung" => id.Contains("VID_04E8"), "unisoc" => id.Contains("VID_1782"), _ => true };
            if (!match) continue;
            var hint=id.Contains("VID_05C6&PID_9008")?"Possible Qualcomm EDL 9008":id.Contains("VID_0E8D")?"Possible MediaTek USB":id.Contains("VID_1782")?"Possible Unisoc USB":id.Contains("VID_04E8")?"Samsung USB (mode unverified)":"Unclassified";
            report.AppendLine($"{Get("FriendlyName")} | {Get("Class")} | {Get("Status")} | {hint}").AppendLine(id);
        }
        return report.Length == 0 ? "No matching USB devices detected." : report.ToString();
    }
}