using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Alalmie.Tool;

// Read-only metadata inspection of a user-selected raw disk image. No device access.
internal static class PartitionImageInspector
{
    private static uint U32(ReadOnlySpan<byte> x,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(x[offset..]);
    private static ulong U64(ReadOnlySpan<byte> x,int offset)=>BinaryPrimitives.ReadUInt64LittleEndian(x[offset..]);
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc=0xFFFFFFFF;
        foreach(byte b in bytes)
        {
            crc^=b;
            for(int bit=0;bit<8;bit++) crc=(crc>>1)^((crc&1)!=0?0xEDB88320u:0u);
        }
        return ~crc;
    }
    private static byte[] ReadAt(FileStream file,long offset,int length)
    {
        if(offset<0 || length<0 || offset>file.Length || length>file.Length-offset)
            throw new InvalidDataException("GPT range lies outside the backup image.");
        file.Position=offset;
        var data=new byte[length];
        file.ReadExactly(data);
        return data;
    }
    private static string Clean(string name)=>new string(name.Where(c=>!char.IsControl(c)).ToArray());
    internal static string Inspect(string path,CancellationToken token)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        var errors=new List<string>();
        foreach(int sector in new[]{512,4096})
        {
            token.ThrowIfCancellationRequested();
            if(file.Length<sector*2L) continue;
            var header=ReadAt(file,sector,sector);
            if(!header.AsSpan(0,8).SequenceEqual("EFI PART"u8)) continue;
            try { return Parse(file,path,header,sector,token); }
            catch(InvalidDataException ex) { errors.Add(sector+"-byte sectors: "+ex.Message); }
            catch(OverflowException) { errors.Add(sector+"-byte sectors: numeric overflow in GPT."); }
        }
        throw new InvalidDataException(errors.Count==0?"No primary GPT signature at standard sector offsets. Select a raw disk image, not a single partition or Android sparse image.":string.Join("; ",errors));
    }
    private static string Parse(FileStream file,string path,byte[] header,int sector,CancellationToken token)
    {
        uint size=U32(header,12), storedHeaderCrc=U32(header,16);
        if(size<92 || size>sector || U64(header,24)!=1 || U32(header,8)!=0x00010000)
            throw new InvalidDataException("Unsupported or invalid primary GPT header.");
        var check=header.AsSpan(0,(int)size).ToArray();
        check.AsSpan(16,4).Clear();
        if(Crc32(check)!=storedHeaderCrc) throw new InvalidDataException("GPT header CRC mismatch.");
        ulong first=U64(header,40),last=U64(header,48),table=U64(header,72);
        ulong diskSectors=(ulong)(file.Length/sector);
        if(first>last || last>=diskSectors || table<2 || U64(header,32)>=diskSectors || U64(header,32)<=last)
            throw new InvalidDataException("GPT geometry exceeds the image or is inconsistent.");
        uint count=U32(header,80),entrySize=U32(header,84);
        if(count==0||count>4096||entrySize<128||entrySize>1024||entrySize%128!=0)
            throw new InvalidDataException("Unsupported GPT entry count or size.");
        int bytes=checked((int)(count*entrySize));
        ulong tableSectors=((ulong)bytes+(ulong)sector-1)/(ulong)sector;
        if(table>first || tableSectors>first-table) throw new InvalidDataException("GPT entries overlap usable disk space.");
        var entries=ReadAt(file,checked((long)(table*(ulong)sector)),bytes);
        token.ThrowIfCancellationRequested();
        if(Crc32(entries)!=U32(header,88)) throw new InvalidDataException("GPT partition-array CRC mismatch.");
        var rows=new List<(string Name,ulong Start,ulong End)>();
        for(int i=0;i<(int)count;i++)
        {
            token.ThrowIfCancellationRequested();
            var e=entries.AsSpan(i*(int)entrySize,(int)entrySize);
            bool used=false;
            for(int j=0;j<16;j++) if(e[j]!=0) { used=true; break; }
            if(!used) continue;
            ulong a=U64(e,32),b=U64(e,40);
            if(a<first||b<a||b>last) throw new InvalidDataException("Partition "+i+" has invalid LBA bounds.");
            string name=Clean(Encoding.Unicode.GetString(e.Slice(56,72)).TrimEnd('\0'));
            rows.Add((string.IsNullOrWhiteSpace(name)?"Unnamed "+i:name,a,b));
        }
        var ordered=rows.OrderBy(r=>r.Start).ToArray();
        for(int i=1;i<ordered.Length;i++)
            if(ordered[i].Start<=ordered[i-1].End) throw new InvalidDataException("GPT partition ranges overlap.");
        var report=new StringBuilder();
        report.AppendLine("File: "+Path.GetFileName(path));
        report.AppendLine("Image size: "+file.Length+" bytes");
        report.AppendLine("Logical sector size: "+sector+" bytes");
        report.AppendLine("Primary GPT header CRC: OK");
        report.AppendLine("Partition array CRC: OK");
        report.AppendLine("Partitions: "+rows.Count);
        foreach(var row in rows)
        {
            token.ThrowIfCancellationRequested();
            ulong offset=checked(row.Start*(ulong)sector);
            ulong length=checked((row.End-row.Start+1)*(ulong)sector);
            report.AppendLine(row.Name+" | Offset: 0x"+offset.ToString("X")+" | Size: "+length+" bytes");
        }
        var userData=rows.Where(r=>string.Equals(r.Name,"userdata",StringComparison.OrdinalIgnoreCase)).ToArray();
        report.AppendLine("[Userdata metadata]");
        if(userData.Length==1)
        {
            var row=userData[0];
            ulong userdataBytes=checked((row.End-row.Start+1)*(ulong)sector);
            report.AppendLine("Userdata: Present in local primary GPT");
            report.AppendLine("Userdata size: " +userdataBytes+" bytes ("+(userdataBytes/1073741824d).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" GiB)");
        }
        else report.AppendLine(userData.Length==0?"Userdata: Not found in local GPT":"Userdata: Ambiguous duplicate entries; not verified");
        report.AppendLine("Device identity: Not verified by local image");
        report.AppendLine("Factory reset readiness: Not verified");
        report.AppendLine("Inspection: SUCCESS");
        report.AppendLine("Primary GPT metadata only; backup GPT, phone identity and partition contents not verified. No extraction, write or device access.");
        report.AppendLine("تم تحليل جدول البارتشنات الأساسي من الملف المحلي دون قراءة الهاتف أو تعديل البيانات.");
        return report.ToString();
    }
}
