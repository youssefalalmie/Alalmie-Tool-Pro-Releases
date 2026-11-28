using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Alalmie.Tool;

internal static class NativeComInventory
{
    internal sealed record Entry(string Label,bool Ready,bool MediaTek,string Port,string HardwareIds);
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public uint Size;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid,IntPtr enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint index,ref DeviceInfo info);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set,ref DeviceInfo info,uint property,out uint type,byte[] buffer,uint size,out uint required);
    [DllImport("setupapi.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_DevNode_Status(out uint status,out uint problem,uint instance,uint flags);

    private static string Property(IntPtr set,ref DeviceInfo info,uint property)
    {
        byte[] buffer=new byte[4096];
        if(!SetupDiGetDeviceRegistryProperty(set,ref info,property,out _,buffer,(uint)buffer.Length,out uint size)) return "";
        return Encoding.Unicode.GetString(buffer,0,(int)Math.Min(size,(uint)buffer.Length)).TrimEnd('\0');
    }
    internal sealed record SamsungUsb(string Label,bool DriverReady);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SetupDiGetClassDevsW")]
    private static extern IntPtr SetupDiGetAllUsbDevices(IntPtr classGuid,string enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]
    private static extern IntPtr SetupDiOpenDevRegKey(IntPtr set,ref DeviceInfo info,uint scope,uint profile,uint keyType,uint access);
    private static string ReadPortName(IntPtr set,ref DeviceInfo info)
    {
        foreach(uint keyType in new uint[]{1,2})
        {
            var handle=SetupDiOpenDevRegKey(set,ref info,1,0,keyType,0x20019);
            if(handle==new IntPtr(-1)||handle==IntPtr.Zero) continue;
            using var safe=new Microsoft.Win32.SafeHandles.SafeRegistryHandle(handle,true);
            using var key=Microsoft.Win32.RegistryKey.FromHandle(safe);
            foreach(string value in new[]{"PortName","AttachedTo"})
            {
                var port=key.GetValue(value) as string;
                if(port!=null&&Regex.IsMatch(port,@"^COM\d+$",RegexOptions.IgnoreCase)) return port.ToUpperInvariant();
            }
        }
        return "";
    }

    // USB descriptors and PnP driver state are identification hints, not an Odin handshake.
    internal static SamsungUsb[] ScanSamsungUsb()
    {
        var set=SetupDiGetAllUsbDevices(IntPtr.Zero,"USB",IntPtr.Zero,6); // PRESENT | ALLCLASSES
        if(set==new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var entries=new List<SamsungUsb>();
            for(uint i=0;;i++)
            {
                var info=new DeviceInfo { Size=(uint)Marshal.SizeOf<DeviceInfo>() };
                if(!SetupDiEnumDeviceInfo(set,i,ref info))
                {
                    int error=Marshal.GetLastWin32Error();
                    if(error==259) break;
                    throw new Win32Exception(error);
                }
                var ids=Property(set,ref info,1);
                if(!ids.Contains("VID_04E8",StringComparison.OrdinalIgnoreCase)) continue;
                var name=Property(set,ref info,12);
                if(name.Length==0) name=Property(set,ref info,0);
                var pid=Regex.Match(ids,@"PID_([0-9A-F]{4})",RegexOptions.IgnoreCase).Groups[1].Value.ToUpperInvariant();
                bool ready=CM_Get_DevNode_Status(out uint status,out _,info.DevInst,0)==0&&(status&0x8)!=0&&(status&0x400)==0;
                string mode=pid=="685D"?"Download Mode (USB ID)":pid=="6860"?"Normal / MTP (USB ID)":
                    name.Contains("ADB",StringComparison.OrdinalIgnoreCase)?"ADB interface (authorization unknown)":
                    name.Contains("MTP",StringComparison.OrdinalIgnoreCase)?"MTP interface (driver label)":"USB (mode unknown)";
                entries.Add(new("Samsung | "+mode+" | "+(name.Length==0?"USB device":name)+(ready?"":" | Driver not ready"),ready));
            }
            return entries.Distinct().OrderBy(x=>x.Label).ToArray();
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    internal static Entry[] Scan() => ScanClass(new Guid("4d36e978-e325-11ce-bfc1-08002be10318"),false)
        .Concat(ScanClass(new Guid("4d36e96d-e325-11ce-bfc1-08002be10318"),true))
        .DistinctBy(e=>e.Port).OrderByDescending(e=>e.MediaTek).ThenBy(e=>e.Label).ToArray();

    private static Entry[] ScanClass(Guid ports,bool samsungModemsOnly)
    {
        var set=SetupDiGetClassDevs(ref ports,IntPtr.Zero,IntPtr.Zero,2); // DIGCF_PRESENT
        if(set==new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var entries=new List<Entry>();
            for(uint i=0;;i++)
            {
                var info=new DeviceInfo { Size=(uint)Marshal.SizeOf<DeviceInfo>() };
                if(!SetupDiEnumDeviceInfo(set,i,ref info))
                {
                    int error=Marshal.GetLastWin32Error();
                    if(error==259) break;
                    throw new Win32Exception(error);
                }
                var name=Property(set,ref info,12); // SPDRP_FRIENDLYNAME
                if(name.Length==0) name=Property(set,ref info,0);
                var ids=Property(set,ref info,1);
                bool samsung=ids.Contains("VID_04E8",StringComparison.OrdinalIgnoreCase);
                if(samsungModemsOnly&&!samsung) continue;
                var match=Regex.Match(name,@"\bCOM\d+\b",RegexOptions.IgnoreCase);
                var port=match.Success?match.Value.ToUpperInvariant():samsung?ReadPortName(set,ref info):"";
                if(port.Length==0) continue;
                bool mtk=ids.Contains("VID_0E8D",StringComparison.OrdinalIgnoreCase)||name.Contains("MediaTek",StringComparison.OrdinalIgnoreCase);
                bool ready=CM_Get_DevNode_Status(out uint status,out _,info.DevInst,0)==0&&(status&0x8)!=0&&(status&0x400)==0;
                string family=samsung?(name.Length>0?name:"Samsung"):mtk?"MediaTek":ids.Contains("VID_05C6",StringComparison.OrdinalIgnoreCase)?"Qualcomm":ids.Contains("VID_1782",StringComparison.OrdinalIgnoreCase)?"Unisoc":"Serial";
                string mode=samsung?(ids.Contains("PID_685D",StringComparison.OrdinalIgnoreCase)?"Download Mode (USB ID)":ids.Contains("PID_6860",StringComparison.OrdinalIgnoreCase)?"Normal / MTP (USB ID)":"Mode unverified"):name.Contains("PreLoader",StringComparison.OrdinalIgnoreCase)?"PreLoader (driver label)":name.Contains("META",StringComparison.OrdinalIgnoreCase)?"META (driver label)":name.Contains("BROM",StringComparison.OrdinalIgnoreCase)||name.Contains("BootROM",StringComparison.OrdinalIgnoreCase)?"BROM (driver label)":"USB / mode unverified";
                string label=family+" | "+port+" | "+mode+(ready?"":" | Driver status unverified");
                entries.Add(new(label,ready,mtk,port,ids));
            }
            return entries.Distinct().OrderByDescending(e=>e.MediaTek).ThenBy(e=>e.Label).ToArray();
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
