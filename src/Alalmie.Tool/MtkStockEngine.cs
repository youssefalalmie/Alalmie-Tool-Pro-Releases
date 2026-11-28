using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Alalmie.Tool;

// Adapter for a SEPARATELY INSTALLED MTKClient (GPLv3) Python service engine.
// Only documented stock read-only commands ("gpt" and "r") are callable.
// No exploit/payload/auth-bypass/erase/flash options are exposed or bundled.
internal static class MtkStockEngine
{
    internal sealed record Settings(string ScriptPath, string DaPath, string? PreloaderPath, string ChipsetProfile);
    internal sealed record GptResult(MtkDeviceGpt.Map Map, string CapturePath);
    private const long MaximumLogCharacters = 512 * 1024;

    internal static void Validate(Settings settings)
    {
        if (!File.Exists(settings.ScriptPath) ||
            !Path.GetFileName(settings.ScriptPath).Equals("mtk.py", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select the original mtk.py script from a separately installed MTKClient folder.");
        if (!File.Exists(settings.DaPath))
            throw new FileNotFoundException("Selected DA file was not found.", settings.DaPath);
        if (settings.PreloaderPath is not null && !File.Exists(settings.PreloaderPath))
            throw new FileNotFoundException("Selected preloader file was not found.", settings.PreloaderPath);
        var package = LocalDaInspector.Parse(settings.DaPath);
        var profiles = settings.ChipsetProfile.Split('/')
            .Select(x => x.Trim()).Where(x => x.StartsWith("MT", StringComparison.OrdinalIgnoreCase) && x.Length == 6)
            .ToArray();
        if (profiles.Length > 0 && !package.Entries.Any(e => profiles.Any(p =>
            p.Equals("MT" + e.HardwareCode.ToString("X4"), StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Selected DA has no exact chipset-label entry for " + settings.ChipsetProfile +
                ". The file is not verified for this chipset.");
    }

    internal static async Task<GptResult> ReadGptAsync(Settings settings, IProgress<string> log, CancellationToken token)
    {
        Validate(settings);
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AlalmieTool", "MtkGpt", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        log.Report("[MTK] Starting external stock DA service engine. GPT is read from the connected device.");
        log.Report("[MTK] No exploits or authentication bypass; protected devices may reject DA.");
        await ExecuteAsync(settings, "gpt", new[] { folder }, log, token);
        token.ThrowIfCancellationRequested();
        string captured = Path.Combine(folder, "gpt.bin");
        if (!File.Exists(captured))
            throw new InvalidDataException("The engine did not produce gpt.bin. DA or GPT access was not verified.");
        var map = await Task.Run(() => MtkDeviceGpt.Read(captured), token);
        log.Report("[MTK] " + map.Summary);
        log.Report("[MTK] GPT SHA-256: " + map.Sha256);
        log.Report("[MTK] GPT capture: " + captured);
        return new GptResult(map, captured);
    }

    internal static async Task<string> ReadPartitionAsync(Settings settings, MtkDeviceGpt.Partition partition,
        string outputFile, IProgress<string> log, IProgress<(long Done, long Total)> progress, CancellationToken token)
    {
        Validate(settings);
        if (partition.LengthBytes == 0 || partition.LengthBytes > long.MaxValue)
            throw new InvalidDataException("Unsupported partition size.");
        if (partition.Name.Length is < 1 or > 64 ||
            !System.Text.RegularExpressions.Regex.IsMatch(partition.Name, @"\A[A-Za-z0-9_.-]{1,64}\z") ||
            partition.Name is "." or ".." or "gpt")
            throw new InvalidDataException("Invalid partition selection.");
        string full = Path.GetFullPath(outputFile);
        if (!full.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) || full.Contains(','))
            throw new InvalidDataException("Output must be a .bin path without commas.");
        if (File.Exists(full))
            throw new IOException("The destination file already exists. Choose a new filename.");
        string partial = full + ".partial";
        if (File.Exists(partial))
            throw new IOException("A previous partial readback exists. Choose another filename.");
        var drive = new DriveInfo(Path.GetPathRoot(full)!);
        if (drive.IsReady && drive.AvailableFreeSpace < checked((long)partition.LengthBytes) + 64L * 1024 * 1024)
            throw new IOException("Insufficient free space for this partition backup.");

        var finished = new CancellationTokenSource();
        Task tracker = TrackFileAsync(partial, checked((long)partition.LengthBytes), progress, finished.Token);
        try
        {
            log.Report("[MTK] Read-only partition: " + partition.Name + " (" + partition.SizeLabel + ")");
            log.Report("[MTK] Stock DA mode, no erase/write, output staged as .partial.");
            await ExecuteAsync(settings, "r", new[] { partition.Name, partial }, log, token);
            token.ThrowIfCancellationRequested();
            if (!File.Exists(partial) || new FileInfo(partial).Length != checked((long)partition.LengthBytes))
                throw new InvalidDataException("Read Back was incomplete or size differs from the verified GPT partition length. Partial output will be deleted.");
            File.Move(partial, full);
            progress.Report((checked((long)partition.LengthBytes), checked((long)partition.LengthBytes)));
            log.Report("[MTK] Read Back verified size and saved: " + full);
            return full;
        }
        finally
        {
            finished.Cancel();
            try { await tracker; } catch (OperationCanceledException) { }
            finished.Dispose();
            if (File.Exists(partial))
            {
                try { File.Delete(partial); }
                catch (IOException) { log.Report("[MTK] WARNING: partial output remains at " + partial); }
                catch (UnauthorizedAccessException) { log.Report("[MTK] WARNING: cannot remove partial output at " + partial); }
            }
        }
    }

    private static async Task TrackFileAsync(string partial, long expected,
        IProgress<(long Done, long Total)> progress, CancellationToken token)
    {
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (File.Exists(partial))
                {
                    try { progress.Report((Math.Min(expected, new FileInfo(partial).Length), expected)); }
                    catch (IOException) { /* file may not exist yet during process startup */ }
                }
                await Task.Delay(300, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // This whitelist is separately smoke-tested to ensure user input cannot request writes/erases.
    internal static string[] BuildReadOnlyArguments(Settings settings, string verb, string[] arguments)
    {
        if (verb is not ("gpt" or "r"))
            throw new InvalidOperationException("Only stock GPT read and partition Read Back are permitted.");
        if ((verb == "gpt" && arguments.Length != 1) || (verb == "r" && arguments.Length != 2))
            throw new ArgumentException("Invalid read-only command arguments.");
        if (arguments.Any(arg => string.IsNullOrWhiteSpace(arg) || arg.Contains('\0') ||
            arg.StartsWith("--", StringComparison.Ordinal)))
            throw new ArgumentException("Invalid MTK service argument.");
        var result = new List<string> { settings.ScriptPath, verb };
        result.AddRange(arguments);
        // Argparse registers common flags both on root and command parsers.
        // Options MUST follow the subcommand so its defaults cannot override stock mode.
        result.Add("--stock");
        result.Add("--loader");
        result.Add(settings.DaPath);
        if (settings.PreloaderPath is { Length: > 0 })
        {
            result.Add("--preloader");
            result.Add(settings.PreloaderPath);
        }
        return result.ToArray();
    }

    // MTKClient ships its Python dependencies (pyusb, pycryptodome, pyserial) in its own
    // virtual environment. Prefer that interpreter so the engine runs with the right packages;
    // fall back to a system "python" on PATH. This resolves only the interpreter, never any flags.
    private static string ResolvePythonExecutable(string scriptPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        if (dir is not null)
        {
            string[] candidates =
            {
                Path.Combine(dir, ".venv", "Scripts", "python.exe"),
                Path.Combine(dir, "venv", "Scripts", "python.exe"),
                Path.Combine(dir, "env", "Scripts", "python.exe"),
            };
            foreach (var candidate in candidates)
                if (File.Exists(candidate)) return candidate;
        }
        return "python";
    }

    private static async Task ExecuteAsync(Settings settings, string verb, string[] arguments,
        IProgress<string> log, CancellationToken token)
    {
        string[] approvedArguments = BuildReadOnlyArguments(settings, verb, arguments);

        string interpreter = ResolvePythonExecutable(settings.ScriptPath);
        log.Report("[MTK] Python interpreter: " + interpreter);
        var psi = new ProcessStartInfo(interpreter)
        {
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(settings.ScriptPath))!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUNBUFFERED"] = "1";
        psi.Environment["NO_COLOR"] = "1";
        foreach (string arg in approvedArguments) psi.ArgumentList.Add(arg);

        token.ThrowIfCancellationRequested();
        using var process = Process.Start(psi) ??
            throw new InvalidOperationException("Could not start Python. Install Python and MTKClient first.");
        process.StandardInput.Close();
        long recorded = 0;
        var tail = new Queue<string>();
        var logLock = new object();
        async Task Pump(StreamReader reader)
        {
            string? line;
            while ((line = await reader.ReadLineAsync(token)) is not null)
            {
                bool report;
                lock (logLock)
                {
                    report = recorded < MaximumLogCharacters && line.Length <= 3000;
                    recorded += line.Length;
                    tail.Enqueue(line.Length <= 400 ? line : line[..400]);
                    while (tail.Count > 12) tail.Dequeue();
                }
                if (report) log.Report("[MTK] " + line);
            }
        }
        var output = Task.WhenAll(Pump(process.StandardOutput), Pump(process.StandardError));
        try
        {
            await process.WaitForExitAsync(token);
            await output;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            try { await process.WaitForExitAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            throw;
        }
        if (process.ExitCode != 0)
            throw new IOException("External stock MTK service failed (exit " + process.ExitCode + "). " +
                string.Join(" | ", tail.TakeLast(4)));
    }
}
