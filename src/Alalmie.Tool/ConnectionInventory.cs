using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Alalmie.Tool;

internal static class ConnectionInventory
{
    internal sealed record Entry(string Label, bool Ready, string? AdbSerial=null, string? AdbState=null);
    internal sealed record Snapshot(Entry[] Usb, Entry[] Com, string? UsbError, string? ComError);

    private static async Task<string> ReadAsync(string executable,string[] arguments,CancellationToken token)
    {
        var start=new ProcessStartInfo(executable) {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
        foreach(var arg in arguments) start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new InvalidOperationException("Cannot start "+executable);
        var output=process.StandardOutput.ReadToEndAsync();
        var error=process.StandardError.ReadToEndAsync();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch(OperationCanceledException) { try { if(!process.HasExited) process.Kill(true); } catch { } throw; }
        var result=await output; await error;
        if(process.ExitCode!=0) throw new InvalidOperationException("Device query failed.");
        return result;
    }
    private static string Tool(string name)
    {
        var local=Path.Combine(AppContext.BaseDirectory,"platform-tools",name+".exe");
        return File.Exists(local)?local:name+".exe";
    }
    private static async Task<(Entry[] Entries,string? Error)> QueryAsync(Func<Task<Entry[]>> query,string name,CancellationToken token)
    {
        try { return (await query(),null); }
        catch when(!token.IsCancellationRequested) { return (Array.Empty<Entry>(),name+" scan unavailable"); }
    }
    internal static async Task<Snapshot> ScanAsync(CancellationToken token)
    {
        var adb=QueryAsync(async () =>
        {
            var output=await ReadAsync(Tool("adb"),new[]{"devices","-l"},token);
            var entries=new List<Entry>();
            foreach(var line in output.Split('\n'))
            {
                var parts=line.Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length<2||parts[0]=="List"||parts[0].StartsWith("*")) continue;
                var state=parts[1];
                if(state is not ("device" or "unauthorized" or "offline" or "recovery" or "sideload" or "bootloader")) continue;
                var model=parts.FirstOrDefault(p=>p.StartsWith("model:",StringComparison.Ordinal))?[6..].Replace('_',' ');
                var mode=state switch { "device"=>"ADB online","unauthorized"=>"ADB unauthorized","offline"=>"ADB offline","recovery"=>"ADB recovery","sideload"=>"ADB sideload",_=>"ADB "+state };
                entries.Add(new(mode+" | "+(string.IsNullOrWhiteSpace(model)?"":model+" | ")+parts[0],state=="device",parts[0],state));
            }
            return entries.ToArray();
        },"ADB",token);
        var fb=QueryAsync(async () =>
        {
            var output=await ReadAsync(Tool("fastboot"),new[]{"devices"},token);
            return output.Split('\n').Select(l=>l.Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries))
                .Where(p=>p.Length>=2&&p[1]=="fastboot").Select(p=>new Entry("Fastboot | "+p[0],true)).ToArray();
        },"Fastboot",token);
        var samsung=QueryAsync(async () =>
        {
            var devices=await Task.Run(NativeComInventory.ScanSamsungUsb,token);
            // Preserve ADB authorization semantics; PnP detection alone is not a ready service transport.
            return devices.Select(d=>new Entry(d.Label+(d.DriverReady?" | Driver detected":""),false)).ToArray();
        },"Samsung USB",token);
        await Task.WhenAll(adb,fb,samsung);
        var a=await adb;var f=await fb;var sam=await samsung;
        var errors=new[]{a.Error,f.Error}.Where(e=>e!=null).ToArray();
        var samsungEntries=sam.Error==null?sam.Entries:new[]{new Entry(sam.Error,false)};
        return new(a.Entries.Concat(f.Entries).Concat(samsungEntries).Distinct().ToArray(),Array.Empty<Entry>(),errors.Length==0?null:string.Join("; ",errors),null);
    }
}
