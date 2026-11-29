using System.IO;

namespace Alalmie.Tool;

internal sealed class EdlProgrammerManager
{
    private readonly string _programmersDir;
    private readonly Action<string> _log;

    private static readonly Dictionary<string, string> KnownProgrammers = new(StringComparer.OrdinalIgnoreCase)
    {
        // Samsung Qualcomm tablets
        ["SM-T225"] = "prog_firehose_ddr_t225.mbn",
        ["SM-T220"] = "prog_firehose_ddr_t220.mbn",
        ["SM-T500"] = "prog_firehose_ddr_t500.mbn",
        ["SM-T505"] = "prog_firehose_ddr_t505.mbn",
        ["SM-T510"] = "prog_firehose_ddr_t510.mbn",
        ["SM-T515"] = "prog_firehose_ddr_t515.mbn",
        ["SM-T290"] = "prog_firehose_ddr_t290.mbn",
        ["SM-T295"] = "prog_firehose_ddr_t295.mbn",
        ["SM-T387"] = "prog_firehose_ddr_t387.mbn",
        ["SM-T590"] = "prog_firehose_ddr_t590.mbn",
        ["SM-T595"] = "prog_firehose_ddr_t595.mbn",
        ["SM-T727"] = "prog_firehose_ddr_t727.mbn",
        ["SM-T307U"] = "prog_firehose_ddr_t307u.mbn",
        ["SM-T500N"] = "prog_firehose_ddr_t500.mbn",
        ["SM-T505N"] = "prog_firehose_ddr_t505.mbn",
        // Samsung Qualcomm phones
        ["SM-A127F"] = "prog_firehose_ddr_a127f.mbn",
        ["SM-A125F"] = "prog_firehose_ddr_a125f.mbn",
        ["SM-A032F"] = "prog_firehose_ddr_a032f.mbn",
        ["SM-A035F"] = "prog_firehose_ddr_a035f.mbn",
        ["SM-A045F"] = "prog_firehose_ddr_a045f.mbn",
        ["SM-A055F"] = "prog_firehose_ddr_a055f.mbn",
        ["SM-A135F"] = "prog_firehose_ddr_a135f.mbn",
        ["SM-A145F"] = "prog_firehose_ddr_a145f.mbn",
        ["SM-A146B"] = "prog_firehose_ddr_a146b.mbn",
        ["SM-A155F"] = "prog_firehose_ddr_a155f.mbn",
        ["SM-A156B"] = "prog_firehose_ddr_a156b.mbn",
        ["SM-A235F"] = "prog_firehose_ddr_a235f.mbn",
        ["SM-A245F"] = "prog_firehose_ddr_a245f.mbn",
        ["SM-A346B"] = "prog_firehose_ddr_a346b.mbn",
        // Generic Qualcomm chipset programmers
        ["QCN9074"] = "prog_firehose_ddr_qcn9074.mbn",
        ["SDM450"] = "prog_firehose_ddr_sdm450.mbn",
        ["SDM660"] = "prog_firehose_ddr_sdm660.mbn",
        ["SDM845"] = "prog_firehose_ddr_sdm845.mbn",
        ["SM6115"] = "prog_firehose_ddr_sm6115.mbn",
        ["SM6125"] = "prog_firehose_ddr_sm6125.mbn",
        ["SM6225"] = "prog_firehose_ddr_sm6225.mbn",
        ["SM6375"] = "prog_firehose_ddr_sm6375.mbn",
        ["SM8250"] = "prog_firehose_ddr_sm8250.mbn",
    };

    public EdlProgrammerManager(string programmersDir, Action<string> log)
    {
        _programmersDir = programmersDir;
        _log = log;
        if (!Directory.Exists(_programmersDir))
            Directory.CreateDirectory(_programmersDir);
    }

    public string? GetProgrammerPath(string model)
    {
        model = model.Trim().ToUpperInvariant();

        if (KnownProgrammers.TryGetValue(model, out var filename))
        {
            var path = Path.Combine(_programmersDir, filename);
            if (File.Exists(path))
            {
                _log($"[EDL] ✓ تم العثور على برمجة: {filename}");
                return path;
            }
            _log($"[EDL] ⚠ برمجة معروفة لكن الملف مفقود: {filename}");
        }

        // search by model substring in filenames
        if (Directory.Exists(_programmersDir))
        {
            var modelClean = model.Replace("SM-", "").Replace("-", "");
            foreach (var file in Directory.GetFiles(_programmersDir, "*.mbn"))
            {
                var name = Path.GetFileNameWithoutExtension(file).ToUpperInvariant();
                if (name.Contains(modelClean) || name.Contains(model.Replace("-", "")))
                {
                    _log($"[EDL] ✓ برمجة مطابقة: {Path.GetFileName(file)}");
                    return file;
                }
            }
        }

        _log($"[EDL] ✗ لم يتم العثور على برمجة للموديل: {model}");
        return null;
    }

    public string? FindAnyProgrammer()
    {
        if (!Directory.Exists(_programmersDir)) return null;
        var files = Directory.GetFiles(_programmersDir, "*.mbn");
        if (files.Length > 0)
        {
            _log($"[EDL] استخدام برمجة عامة: {Path.GetFileName(files[0])}");
            return files[0];
        }
        return null;
    }

    public List<string> ListAvailableProgrammers()
    {
        if (!Directory.Exists(_programmersDir))
            return new List<string>();
        return Directory.GetFiles(_programmersDir, "*.mbn")
            .Select(Path.GetFileName)
            .Where(f => f != null)
            .Select(f => f!)
            .OrderBy(f => f)
            .ToList();
    }

    public List<string> ListSupportedModels() =>
        KnownProgrammers.Keys.OrderBy(k => k).ToList();

    public bool HasProgrammerFor(string model)
    {
        model = model.Trim().ToUpperInvariant();
        if (!KnownProgrammers.TryGetValue(model, out var filename))
            return false;
        return File.Exists(Path.Combine(_programmersDir, filename));
    }

    public string ProgrammersDirectory => _programmersDir;
}
