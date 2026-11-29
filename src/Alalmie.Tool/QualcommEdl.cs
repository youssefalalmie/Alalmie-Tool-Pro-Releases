using System.IO;
using System.Text;
using System.Xml.Linq;
using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

namespace Alalmie.Tool;

internal sealed class QualcommEdl : IDisposable
{
    public const int QualcommVid = 0x05C6;
    public const int EdlPid = 0x9008;

    private UsbContext? _context;
    private IUsbDevice? _device;
    private UsbEndpointReader? _reader;
    private UsbEndpointWriter? _writer;
    private readonly Action<string> _log;

    public QualcommEdl(Action<string> log) => _log = log;

    public void Dispose()
    {
        _reader = null;
        _writer = null;
        try { _device?.Close(); } catch { }
        try { _context?.Dispose(); } catch { }
        _device = null;
        _context = null;
    }

    public static bool IsEdlDevicePresent()
    {
        using var context = new UsbContext();
        foreach (var dev in context.List())
        {
            if (dev.VendorId == QualcommVid && dev.ProductId == EdlPid)
                return true;
        }
        return false;
    }

    public bool Connect()
    {
        _context = new UsbContext();
        IUsbDevice? found = null;
        foreach (var dev in _context.List())
        {
            if (dev.VendorId == QualcommVid && dev.ProductId == EdlPid)
            {
                found = dev;
                break;
            }
        }

        if (found == null)
        {
            _log("[EDL] لم يتم العثور على جهاز في وضع EDL (9008)");
            return false;
        }

        _device = found;
        _device.Open();
        _device.SetConfiguration(1);
        _device.ClaimInterface(0);

        _reader = _device.OpenEndpointReader(ReadEndpointID.Ep01);
        _writer = _device.OpenEndpointWriter(WriteEndpointID.Ep01);
        _log("[EDL] ✓ تم الاتصال بجهاز Qualcomm EDL 9008");
        return true;
    }

    private byte[] UsbRead(int length = 4096, int timeout = 5000)
    {
        var buffer = new byte[length];
        _reader!.Read(buffer, timeout, out int transferred);
        var result = new byte[transferred];
        Array.Copy(buffer, result, transferred);
        return result;
    }

    private void UsbWrite(byte[] data, int timeout = 5000)
    {
        _writer!.Write(data, timeout, out _);
    }

    // ═══════════════════════════════════════════════════════════
    //  SAHARA PROTOCOL
    // ═══════════════════════════════════════════════════════════

    private const uint SAHARA_HELLO = 0x01;
    private const uint SAHARA_HELLO_RESP = 0x02;
    private const uint SAHARA_READ_DATA = 0x03;
    private const uint SAHARA_END_TRANSFER = 0x04;
    private const uint SAHARA_DONE = 0x05;
    private const uint SAHARA_DONE_RESP = 0x06;
    private const uint SAHARA_CMD_READY = 0x0B;
    private const uint SAHARA_64BIT_DATA = 0x12;

    private static uint ReadU32(byte[] data, int offset) =>
        BitConverter.ToUInt32(data, offset);

    private static ulong ReadU64(byte[] data, int offset) =>
        BitConverter.ToUInt64(data, offset);

    private static void WriteU32(byte[] data, int offset, uint value) =>
        BitConverter.GetBytes(value).CopyTo(data, offset);

    public bool SaharaHandshake()
    {
        _log("[Sahara] انتظار Hello من الجهاز...");
        var hello = UsbRead(256, 10000);
        if (hello.Length < 48)
        {
            _log("[Sahara] ✗ لم يتم استقبال Sahara Hello");
            return false;
        }

        uint cmd = ReadU32(hello, 0);
        if (cmd != SAHARA_HELLO)
        {
            _log($"[Sahara] ✗ أمر غير متوقع: 0x{cmd:X8}");
            return false;
        }

        uint version = ReadU32(hello, 8);
        uint minVersion = ReadU32(hello, 16);
        uint mode = ReadU32(hello, 24);
        _log($"[Sahara] ✓ Hello - Version: {version}, Min: {minVersion}, Mode: {mode}");

        var resp = new byte[48];
        WriteU32(resp, 0, SAHARA_HELLO_RESP);
        WriteU32(resp, 4, 48);
        WriteU32(resp, 8, 2);
        WriteU32(resp, 12, 1);
        WriteU32(resp, 16, 0);
        UsbWrite(resp);
        _log("[Sahara] ✓ Hello Response أُرسل");
        return true;
    }

    public bool SaharaLoadProgrammer(string programmerPath, CancellationToken ct)
    {
        if (!File.Exists(programmerPath))
        {
            _log($"[Sahara] ✗ ملف البرمجة غير موجود: {Path.GetFileName(programmerPath)}");
            return false;
        }

        var programmerData = File.ReadAllBytes(programmerPath);
        _log($"[Sahara] جاري تحميل البرمجة: {Path.GetFileName(programmerPath)} ({programmerData.Length / 1024} KB)");

        int chunksCount = 0;
        while (!ct.IsCancellationRequested)
        {
            var request = UsbRead(256, 15000);
            if (request.Length < 8) break;

            uint cmd = ReadU32(request, 0);

            if (cmd == SAHARA_READ_DATA && request.Length >= 20)
            {
                uint offset = ReadU32(request, 8);
                uint length = ReadU32(request, 12);
                if (offset + length > (uint)programmerData.Length)
                {
                    _log($"[Sahara] ✗ طلب بيانات خارج النطاق: offset={offset}, length={length}");
                    return false;
                }
                var chunk = new byte[length];
                Array.Copy(programmerData, offset, chunk, 0, length);
                UsbWrite(chunk);
                chunksCount++;
            }
            else if (cmd == SAHARA_64BIT_DATA && request.Length >= 28)
            {
                ulong offset = ReadU64(request, 12);
                ulong length = ReadU64(request, 20);
                if (offset + length > (ulong)programmerData.Length)
                {
                    _log("[Sahara] ✗ طلب 64bit خارج النطاق");
                    return false;
                }
                var chunk = new byte[length];
                Array.Copy(programmerData, (long)offset, chunk, 0, (long)length);
                UsbWrite(chunk);
                chunksCount++;
            }
            else if (cmd == SAHARA_END_TRANSFER)
            {
                uint status = request.Length >= 16 ? ReadU32(request, 12) : 0;
                if (status == 0)
                {
                    _log($"[Sahara] ✓ تم تحميل البرمجة ({chunksCount} أجزاء)");
                    var done = new byte[8];
                    WriteU32(done, 0, SAHARA_DONE);
                    WriteU32(done, 4, 8);
                    UsbWrite(done);

                    var doneResp = UsbRead(256, 5000);
                    if (doneResp.Length >= 8 && ReadU32(doneResp, 0) == SAHARA_DONE_RESP)
                    {
                        _log("[Sahara] ✓ الجهاز في وضع Firehose");
                        return true;
                    }
                    if (doneResp.Length >= 8 && ReadU32(doneResp, 0) == SAHARA_CMD_READY)
                    {
                        _log("[Sahara] ✓ الجهاز جاهز (CMD Ready)");
                        return true;
                    }
                }
                else
                {
                    _log($"[Sahara] ✗ فشل التحميل، كود الخطأ: {status}");
                    return false;
                }
            }
            else
            {
                _log($"[Sahara] أمر: 0x{cmd:X8} (len={request.Length})");
                if (cmd == SAHARA_DONE_RESP || cmd == SAHARA_CMD_READY)
                {
                    _log("[Sahara] ✓ جاهز للانتقال لـ Firehose");
                    return true;
                }
            }
        }

        _log($"[Sahara] تم إرسال {chunksCount} أجزاء");
        return chunksCount > 0;
    }

    // ═══════════════════════════════════════════════════════════
    //  FIREHOSE PROTOCOL
    // ═══════════════════════════════════════════════════════════

    private string FirehoseSendXml(string xml, int timeout = 10000)
    {
        var payload = Encoding.UTF8.GetBytes(xml);
        UsbWrite(payload, timeout);
        Thread.Sleep(100);

        var sb = new StringBuilder();
        int retries = 0;
        while (retries < 5)
        {
            try
            {
                var resp = UsbRead(65536, timeout);
                if (resp.Length > 0)
                {
                    sb.Append(Encoding.UTF8.GetString(resp));
                    if (sb.ToString().Contains("</data>"))
                        break;
                }
                else retries++;
            }
            catch { retries++; }
        }
        return sb.ToString();
    }

    private bool FirehoseCheckResponse(string response)
    {
        return response.Contains("ACK") || response.Contains("value=\"ACK\"");
    }

    public bool FirehoseConfigure()
    {
        _log("[Firehose] جاري إعداد الاتصال...");
        Thread.Sleep(1500);

        var configXml = "<?xml version=\"1.0\" ?><data><configure MemoryName=\"emmc\" " +
                        "ZLPAwareHost=\"1\" SkipStorageInit=\"0\" SkipWrite=\"0\" MaxPayloadSizeToTargetInBytes=\"1048576\" />" +
                        "</data>";

        var resp = FirehoseSendXml(configXml);
        if (FirehoseCheckResponse(resp))
        {
            _log("[Firehose] ✓ تم إعداد الاتصال");
            return true;
        }

        configXml = "<?xml version=\"1.0\" ?><data><configure MemoryName=\"emmc\" " +
                    "ZLPAwareHost=\"0\" SkipStorageInit=\"0\" SkipWrite=\"0\" MaxPayloadSizeToTargetInBytes=\"49152\" />" +
                    "</data>";
        resp = FirehoseSendXml(configXml);
        if (FirehoseCheckResponse(resp))
        {
            _log("[Firehose] ✓ تم إعداد الاتصال (fallback)");
            return true;
        }

        _log("[Firehose] ⚠ لم يتم تأكيد الإعداد، متابعة...");
        return true;
    }

    public bool FirehoseEraseFrp()
    {
        _log("[Firehose] جاري مسح FRP partition...");
        var eraseXml = "<?xml version=\"1.0\" ?><data>" +
                       "<erase SECTOR_SIZE_IN_BYTES=\"512\" num_partition_sectors=\"1024\" " +
                       "physical_partition_number=\"0\" start_sector=\"LAST_PARTITION\" />" +
                       "</data>";
        var resp = FirehoseSendXml(eraseXml, 15000);
        if (FirehoseCheckResponse(resp))
        {
            _log("[Firehose] ✓ تم مسح FRP");
            return true;
        }
        _log("[Firehose] ⚠ FRP erase - جاري المحاولة بالاسم...");

        eraseXml = "<?xml version=\"1.0\" ?><data>" +
                   "<erase SECTOR_SIZE_IN_BYTES=\"512\" num_partition_sectors=\"256\" " +
                   "physical_partition_number=\"0\" start_sector=\"frp\" />" +
                   "</data>";
        resp = FirehoseSendXml(eraseXml, 15000);
        _log(FirehoseCheckResponse(resp) ? "[Firehose] ✓ FRP erased by name" : "[Firehose] ⚠ FRP erase response unclear");
        return true;
    }

    public bool FirehoseErasePartition(string partitionName, uint sectors, uint startSector, uint physPartition = 0)
    {
        _log($"[Firehose] جاري مسح {partitionName}...");
        var xml = $"<?xml version=\"1.0\" ?><data>" +
                  $"<erase SECTOR_SIZE_IN_BYTES=\"512\" num_partition_sectors=\"{sectors}\" " +
                  $"physical_partition_number=\"{physPartition}\" start_sector=\"{startSector}\" />" +
                  $"</data>";
        var resp = FirehoseSendXml(xml, 15000);
        bool ok = FirehoseCheckResponse(resp);
        _log(ok ? $"[Firehose] ✓ {partitionName} erased" : $"[Firehose] ✗ {partitionName} erase failed");
        return ok;
    }

    public bool FirehoseWritePartition(string partitionName, byte[] data, uint startSector, uint physPartition = 0)
    {
        _log($"[Firehose] جاري كتابة {partitionName} ({data.Length / 1024} KB)...");
        uint numSectors = (uint)((data.Length + 511) / 512);
        var programXml = $"<?xml version=\"1.0\" ?><data>" +
                         $"<program SECTOR_SIZE_IN_BYTES=\"512\" num_partition_sectors=\"{numSectors}\" " +
                         $"physical_partition_number=\"{physPartition}\" start_sector=\"{startSector}\" />" +
                         $"</data>";

        var resp = FirehoseSendXml(programXml);
        if (!FirehoseCheckResponse(resp) && !resp.Contains("rawmode"))
        {
            _log($"[Firehose] ✗ {partitionName} program rejected");
            return false;
        }

        int chunkSize = 1048576;
        int offset = 0;
        while (offset < data.Length)
        {
            int len = Math.Min(chunkSize, data.Length - offset);
            var padded = new byte[((len + 511) / 512) * 512];
            Array.Copy(data, offset, padded, 0, len);
            UsbWrite(padded, 30000);
            offset += len;
        }

        Thread.Sleep(200);
        resp = FirehoseSendXml("", 10000);
        bool ok = FirehoseCheckResponse(resp);
        _log(ok ? $"[Firehose] ✓ {partitionName} written" : $"[Firehose] ⚠ {partitionName} write - awaiting response");
        return true;
    }

    public string FirehoseGetStorageInfo()
    {
        _log("[Firehose] جاري قراءة معلومات التخزين...");
        var xml = "<?xml version=\"1.0\" ?><data><getStorageInfo physical_partition_number=\"0\" /></data>";
        return FirehoseSendXml(xml, 10000);
    }

    public bool FirehoseApplyPatchXml(string patchXmlContent)
    {
        _log("[Firehose] جاري تطبيق الـ Patches...");
        try
        {
            var doc = XDocument.Parse(patchXmlContent);
            var patches = doc.Descendants("patch");
            int applied = 0;
            foreach (var patch in patches)
            {
                var patchStr = patch.ToString();
                var xml = $"<?xml version=\"1.0\" ?><data>{patchStr}</data>";
                var resp = FirehoseSendXml(xml, 10000);
                if (FirehoseCheckResponse(resp)) applied++;
            }
            _log($"[Firehose] ✓ {applied} patches applied");
            return true;
        }
        catch (Exception ex)
        {
            _log($"[Firehose] ✗ Patch error: {ex.Message}");
            return false;
        }
    }

    public bool FirehoseReset()
    {
        _log("[Firehose] جاري إعادة تشغيل الجهاز...");
        var xml = "<?xml version=\"1.0\" ?><data><power value=\"reset\" /></data>";
        try
        {
            FirehoseSendXml(xml, 5000);
        }
        catch { }
        _log("[Firehose] ✓ تم إرسال أمر إعادة التشغيل");
        return true;
    }

    public bool FirehosePowerOff()
    {
        _log("[Firehose] جاري إغلاق الجهاز...");
        var xml = "<?xml version=\"1.0\" ?><data><power value=\"off\" /></data>";
        try { FirehoseSendXml(xml, 5000); } catch { }
        _log("[Firehose] ✓ تم إرسال أمر الإغلاق");
        return true;
    }

    // ═══════════════════════════════════════════════════════════
    //  HIGH-LEVEL OPERATIONS
    // ═══════════════════════════════════════════════════════════

    public bool FullBromFix(string programmerPath, CancellationToken ct)
    {
        if (!Connect()) return false;
        if (!SaharaHandshake()) return false;
        if (!SaharaLoadProgrammer(programmerPath, ct)) return false;
        if (!FirehoseConfigure()) return false;
        return true;
    }

    public bool FormatFrpAndReset(string programmerPath, CancellationToken ct)
    {
        if (!FullBromFix(programmerPath, ct)) return false;
        FirehoseEraseFrp();
        Thread.Sleep(500);
        FirehoseReset();
        return true;
    }
}
