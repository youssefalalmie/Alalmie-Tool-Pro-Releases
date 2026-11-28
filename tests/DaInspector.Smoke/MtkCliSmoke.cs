using Alalmie.Tool;

internal static class MtkCliSmoke
{
    public static void Run()
    {
        var settings = new MtkStockEngine.Settings(
            @"C:\tools\mtkclient\mtk.py", @"C:\da\MT6761.bin", null, "MT6761");
        var gpt = MtkStockEngine.BuildReadOnlyArguments(settings, "gpt", new[] { @"C:\GptDump" });
        Check(gpt.Contains("gpt") && gpt.Contains("--stock") &&
              Array.IndexOf(gpt, "--stock") > Array.IndexOf(gpt, "gpt"), "Stock flag after GPT verb");
        Check(gpt.Contains("--loader") && gpt.Contains(settings.DaPath), "Selected DA forwarded");
        Check(!gpt.Contains("--auth") && !gpt.Contains("--ptype") && !gpt.Contains("--crash"),
              "No bypass options forwarded");
        var backup = MtkStockEngine.BuildReadOnlyArguments(settings, "r",
            new[] { "boot", @"C:\backup\boot.bin.partial" });
        Check(backup[1] == "r" && backup[2] == "boot" && backup.Contains("--stock"),
            "Only named readback in stock mode");
        foreach (string forbidden in new[] { "w", "e", "es", "rf", "payload", "da" })
        {
            try { MtkStockEngine.BuildReadOnlyArguments(settings, forbidden, Array.Empty<string>()); }
            catch (InvalidOperationException) { continue; }
            throw new Exception("FAILED: accepted forbidden command " + forbidden);
        }
        Console.WriteLine("PASS: write/erase/exploit commands refused");
        try { MtkStockEngine.BuildReadOnlyArguments(settings, "r", new[] { "boot", "--erase" }); }
        catch (ArgumentException)
        {
            Console.WriteLine("PASS: option-looking readback filename refused");
            return;
        }
        throw new Exception("FAILED: accepted unsafe positional argument");
    }

    private static void Check(bool condition, string title)
    {
        if (!condition) throw new Exception("FAILED: " + title);
        Console.WriteLine("PASS: " + title);
    }
}
