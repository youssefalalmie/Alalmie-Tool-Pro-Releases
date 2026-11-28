using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Text;

namespace Alalmie.Tool;

// Read-only identification, no DA, memory access, authentication bypass or reset.
// Protocol fields cross-checked with public MediaTek protocol implementations:
// https://github.com/bkerler/mtkclient/blob/main/mtkclient/Library/mtk_preloader.py
internal static class MediaTekReadInfo
{
    private static bool Eligible(NativeComInventory.Entry e) => e.MediaTek&&
        (e.HardwareIds.Contains("VID_0E8D&PID_0003",StringComparison.OrdinalIgnoreCase)||
         e.HardwareIds.Contains("VID_0E8D&PID_2000",StringComparison.OrdinalIgnoreCase));

    internal sealed record Identification(ushort HardwareCode, string Report, bool ProfileMismatch, bool RevisionRead);

    internal static Identification Read(CancellationToken token,IProgress<string> progress,ushort? expectedHardwareCode=null,IProgress<int>? waiting=null)
    {
        string? previousStatus=null;
        void Report(string message)
        {
            if(message==previousStatus) return;
            previousStatus=message;
            progress.Report(message);
        }
        var watch=Stopwatch.StartNew();
        var observed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool sawMultiple=false;
        int lastSecond=0;
        while(watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            token.ThrowIfCancellationRequested();
            int second=Math.Min(9,(int)watch.Elapsed.TotalSeconds);
            if(second!=lastSecond)
            {
                lastSecond=second;
                waiting?.Report(second);
            }
            var inventory=NativeComInventory.Scan();
            foreach(var candidate in inventory.Where(e=>e.MediaTek))
            {
                if(!Eligible(candidate))
                {
                    var detail=candidate.Port+" | "+candidate.Label+" | USB IDs: "+candidate.HardwareIds.Replace('\0',' ');
                    if(observed.Add(detail))
                        progress.Report("MediaTek port detected but boot-mode USB ID not supported: "+detail+"\nتم اكتشاف منفذ MediaTek لكن معرّف وضع الاتصال غير مدعوم.");
                }
            }
            var ports=inventory.Where(Eligible).GroupBy(e=>e.Port).Select(g=>g.First()).ToArray();
            if(ports.Length>1) sawMultiple=true;
            if(ports.Length>1) Report("Multiple compatible ports detected. Disconnect other phones.\nتم اكتشاف عدة منافذ متوافقة؛ افصل الأجهزة الأخرى.");
            if(ports.Length==1)
            {
                var entry=ports[0];
                Report("Device detected: "+entry.Port+" / تم اكتشاف الجهاز");
                try { return Query(entry,token,expectedHardwareCode,progress); }
                catch(Exception ex) when(ex is IOException or TimeoutException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
                {
                    token.ThrowIfCancellationRequested();
                    var hint=ex is UnauthorizedAccessException || ex.InnerException is UnauthorizedAccessException
                        ? "Possible cause: COM port access denied or another application is using it."
                        : ex.InnerException is TimeoutException || ex is TimeoutException
                            ? "Possible cause: device response timed out; verify USB connection and device mode."
                            : "Check the failure detail above; the exact physical cause is not yet confirmed.";
                    // End the failed operation. The UI finally block restores all controls.
                    throw new IOException("Connection failed on "+entry.Port+".\n[MediaTek] Failure detail: "+
                        ex.GetType().Name+": "+ex.Message+"\n[MediaTek] "+hint+
                        "\n[MediaTek] Operation stopped automatically. Press Read Info to retry.",ex);
                }
            }
            if(token.WaitHandle.WaitOne(50)) token.ThrowIfCancellationRequested();
        }
        token.ThrowIfCancellationRequested();
        waiting?.Report(10);
        throw new TimeoutException(sawMultiple
            ? "Connection timed out after 10 seconds: multiple eligible MediaTek ports detected; disconnect other phones.\nانتهت المهلة: تم اكتشاف عدة منافذ متوافقة؛ افصل الأجهزة الأخرى."
            : observed.Count>0
                ? "Connection timed out after 10 seconds: MediaTek COM detected, but no supported BROM/Preloader USB ID. Check the reported USB IDs and mode.\nانتهت المهلة: تم اكتشاف منفذ MediaTek لكن معرّف BROM أو Preloader غير مدعوم."
                : "Connection timed out after 10 seconds: no supported MediaTek BROM/Preloader COM port detected. Check the data cable, Windows driver and device mode.\nانتهت المهلة دون اكتشاف منفذ BROM أو Preloader متوافق؛ تحقق من الكابل والتعريفات ووضع الجهاز.");
    }

    private static Identification Query(NativeComInventory.Entry entry,CancellationToken token,ushort? expectedHardwareCode,IProgress<string> progress)
    {
        var elapsed=Stopwatch.StartNew();
        using var serial=new SerialPort(entry.Port,115200,Parity.None,8,StopBits.One)
        { ReadTimeout=250,WriteTimeout=500,Handshake=Handshake.None,DtrEnable=false,RtsEnable=false };
        token.ThrowIfCancellationRequested();
        try { serial.Open(); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { throw new IOException("Open COM port failed: "+ex.Message,ex); }
        token.ThrowIfCancellationRequested();
        serial.DiscardInBuffer();
        void Send(byte b) { token.ThrowIfCancellationRequested(); serial.Write(new[]{b},0,1); }
        byte Receive() { token.ThrowIfCancellationRequested(); return (byte)serial.ReadByte(); }
        byte[] Command(byte command,int count)
        {
            Send(command);
            if(Receive()!=command) throw new IOException("Identification command echo mismatch.");
            var data=new byte[count];
            for(int i=0;i<count;i++) data[i]=Receive();
            return data;
        }
        byte[] sync={0xA0,0x0A,0x50,0x05};
        bool connected=false;
        for(int attempt=0;attempt<3&&!connected;attempt++)
        {
            serial.DiscardInBuffer();
            try
            {
                foreach(byte b in sync)
                {
                    Send(b);
                    if(Receive()!=(byte)(b^0xFF)) throw new IOException("Handshake response mismatch.");
                }
                connected=true;
            }
            catch(Exception ex) when(ex is IOException or TimeoutException)
            { if(attempt==2) throw new IOException("MediaTek handshake failed: "+ex.Message,ex); }
        }
        if(!connected) throw new IOException("Handshake not confirmed.");
        byte[] id;
        try { id=Command(0xFD,4); }
        catch(Exception ex) when(ex is IOException or TimeoutException)
        { throw new IOException("Hardware identification query failed: "+ex.Message,ex); }
        ushort code=BinaryPrimitives.ReadUInt16BigEndian(id);
        if(code==0||code==0xFFFF) throw new IOException("Invalid hardware identifier.");
        var log=new StringBuilder();
        log.AppendLine("Handshake: confirmed");
        log.AppendLine(code==0x0717?"Chipset family: MediaTek MT6761 / MT6762 and related variants":"Chipset: MediaTek (exact family unknown)");
        log.AppendLine($"Hardware code: 0x{code:X4}");
        if(expectedHardwareCode.HasValue && code!=expectedHardwareCode.Value)
        {
            log.AppendLine($"Selected profile chipset mismatch: expected 0x{expectedHardwareCode.Value:X4}.");
            return new Identification(code,log.ToString(),true,false);
        }
        bool revisionRead=false;
        try
        {
            var rev=Command(0xFC,8);
            ushort status=BinaryPrimitives.ReadUInt16BigEndian(rev.AsSpan(6));
            if(status!=0) log.AppendLine($"Revision query unavailable (status 0x{status:X4}).");
            else
            {
                revisionRead=true;
                log.AppendLine($"Hardware subcode: 0x{BinaryPrimitives.ReadUInt16BigEndian(rev):X4}");
                log.AppendLine($"Hardware version: 0x{BinaryPrimitives.ReadUInt16BigEndian(rev.AsSpan(2)):X4}");
                log.AppendLine($"Boot protocol software version: 0x{BinaryPrimitives.ReadUInt16BigEndian(rev.AsSpan(4)):X4}");
            }
        }
        catch(Exception ex) when(ex is IOException or TimeoutException or InvalidOperationException)
        { log.AppendLine("Revision query unavailable: "+ex.Message); }
        token.ThrowIfCancellationRequested();
        log.AppendLine($"Read elapsed: {elapsed.Elapsed.TotalSeconds:F2} s");
        return new Identification(code,log.ToString(),false,revisionRead);
    }
}
