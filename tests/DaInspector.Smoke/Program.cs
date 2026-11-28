using System.Buffers.Binary;
using System.IO;
using System.Text;
using Alalmie.Tool;

static void U16(byte[] data, int offset, ushort value) =>
    BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset, 2), value);
static void U32(byte[] data, int offset, uint value) =>
    BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, 4), value);

static byte[] ValidDa()
{
    const int count = 2, stride = 0xDC, tableStart = 0x6C;
    int payloadStart = tableStart + count * stride;
    var bytes = new byte[payloadStart + 128];
    Encoding.ASCII.GetBytes("MTK_DOWNLOAD_AGENT").CopyTo(bytes, 0);
    Encoding.ASCII.GetBytes("MTK_AllInOne_DA_v3.3001").CopyTo(bytes, 0x20);
    U32(bytes, 0x60, 4);
    U32(bytes, 0x64, 0x22668899);
    U32(bytes, 0x68, count);
    for (int i = 0; i < count; i++)
    {
        int p = tableStart + i * stride;
        U16(bytes, p, 0xDADA);
        U16(bytes, p + 2, i == 0 ? (ushort)0x6761 : (ushort)0x6765);
        U16(bytes, p + 4, 0x8A00);
        U16(bytes, p + 6, 0xCA00);
        U16(bytes, p + 12, 4096);
        U16(bytes, p + 18, 1);
        U32(bytes, p + 0x14, (uint)(payloadStart + i * 64));
        U32(bytes, p + 0x18, 64);
        U32(bytes, p + 0x1C, 0x50000000);
        U32(bytes, p + 0x20, 64);
    }
    return bytes;
}
static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAILED: " + name);
    Console.WriteLine("PASS: " + name);
}
static void ExpectInvalid(string path, byte[] bytes, string name)
{
    File.WriteAllBytes(path, bytes);
    try { LocalDaInspector.Parse(path); }
    catch (InvalidDataException) { Console.WriteLine("PASS: " + name); return; }
    throw new Exception("FAILED (accepted invalid DA): " + name);
}

string path = Path.Combine(Path.GetTempPath(), "da-smoke-" + Guid.NewGuid().ToString("N") + ".bin");
try
{
    var bytes = ValidDa();
    File.WriteAllBytes(path, bytes);
    var package = LocalDaInspector.Parse(path);
    Check(package.Entries.Count == 2, "Two chipset entries");
    Check(package.Entries[0].HardwareCode == 0x6761, "MT6761 chipset entry");
    Check(package.Entries[0].Regions[0].FileOffset == 0x6C + 2 * 0xDC, "Region file offset");
    Check(LocalDaInspector.Inspect(path, "MT6761").Contains("Matching chipset-label entries: MT6761"),
        "Profile matching and UI report");

    var corrupt = ValidDa();
    corrupt[0] = (byte)'X';
    ExpectInvalid(path, corrupt, "Wrong DA signature");

    corrupt = ValidDa();
    U32(corrupt, 0x64, 0);
    ExpectInvalid(path, corrupt, "Wrong DA magic");

    corrupt = ValidDa();
    U16(corrupt, 0x6C + 0xDC, 0);
    ExpectInvalid(path, corrupt, "Corrupt entry marker");

    corrupt = ValidDa();
    U32(corrupt, 0x6C + 0x18, uint.MaxValue);
    ExpectInvalid(path, corrupt, "Region outside file bounds");

    corrupt = ValidDa();
    U16(corrupt, 0x6C + 18, 100);
    ExpectInvalid(path, corrupt, "Excessive region count");

    Console.WriteLine("MTK DA container validation smoke tests passed.");
    GptSmoke.Run();
    MtkCliSmoke.Run();
    SamsungFlashSmoke.Run();
}
finally
{
    if (File.Exists(path)) File.Delete(path);
}
