using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

const string updateMutex = @"Local\Alalmie.Tool.Pro.Update";
const string appMutex = @"Local\Alalmie.Tool.Pro.SingleInstance";

if (args is ["--stop-adb", var legacyTarget])
{
    try { OwnedAdb.Stop(legacyTarget, _ => { }); return 0; }
    catch { return 1; }
}

if (args is not [var parentId, var installedExe, var setup, var build, var commit, var readyName] ||
    !int.TryParse(parentId, out var pid) || !long.TryParse(build, out var buildNumber))
    return 1;

var work = AppContext.BaseDirectory;
var log = Path.Combine(work, "handoff.log");
var setupLog = Path.Combine(work, "setup.log");
var target = Path.GetDirectoryName(installedExe)!;
void Log(string message) => File.AppendAllText(log, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");

using var updateGate = new Mutex(false, updateMutex);
if (!Acquire(updateGate, TimeSpan.Zero)) return 1;
var acknowledged = false;
try
{
    using var parent = Process.GetProcessById(pid);
    // Open the handle before releasing the UI to shut down.
    _ = parent.Handle;
    Log($"Waiting for PID {pid} before installing build {buildNumber} ({commit}) into {target}");
    using var ready = EventWaitHandle.OpenExisting(readyName);
    ready.Set();
    acknowledged = true;
    if (!parent.WaitForExit(30000))
        throw new TimeoutException("The app did not finish closing.");

    using var instanceGate = new Mutex(false, appMutex);
    if (!Acquire(instanceGate, TimeSpan.Zero))
        throw new InvalidOperationException("Another instance is running.");
    try
    {
        OwnedAdb.Stop(target, Log);
        var start = new ProcessStartInfo(setup) { UseShellExecute = false, WorkingDirectory = work };
        foreach (var arg in new[] { "/SP-", "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART",
            "/RESTARTEXITCODE=3010", "/NOCLOSEAPPLICATIONS", "/NORESTARTAPPLICATIONS",
            "/DIR=" + target, "/LOG=" + setupLog })
            start.ArgumentList.Add(arg);

        using var installer = Process.Start(start) ?? throw new InvalidOperationException("Setup did not start.");
        installer.WaitForExit();
        Log($"Setup exit code: {installer.ExitCode}");
        if (installer.ExitCode is 8 or 3010)
            throw new InvalidOperationException("Setup requires a Windows restart. Restart Windows and check the installed build before retrying.");
        if (installer.ExitCode != 0)
            throw new InvalidOperationException($"Setup failed with exit code {installer.ExitCode}.");

        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(target, "build-version.json")));
        var version = manifest.RootElement;
        if (version.GetProperty("run_number").GetInt64() != buildNumber ||
            !string.Equals(version.GetProperty("commit").GetString(), commit, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The installed build does not match the requested update.");

        foreach (var name in new[] { "Alalmie.Tool.exe", "Alalmie.Tool.dll", "platform-tools/adb.exe", "platform-tools/AdbWinApi.dll" })
        {
            using var file = File.OpenRead(Path.Combine(target, name));
            var expected = version.GetProperty("file_hashes").GetProperty(name).GetString();
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(file)), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Installed file verification failed: {name}");
        }

        var restart = new ProcessStartInfo(installedExe) { WorkingDirectory = target, UseShellExecute = false };
        restart.ArgumentList.Add("--update-restart");
        using var relaunched = Process.Start(restart) ?? throw new InvalidOperationException("The updated app did not start.");
        Log($"Verified build {buildNumber}; launched {installedExe} (PID {relaunched.Id}).");
    }
    finally { instanceGate.ReleaseMutex(); }
    return 0;
}
catch (Exception ex)
{
    try { Log(ex.ToString()); } catch (IOException) { }
    if (acknowledged) NativeMessageBox.Show(ex.Message, log, setupLog);
    return 1;
}
finally { updateGate.ReleaseMutex(); }

static bool Acquire(Mutex mutex, TimeSpan timeout)
{
    try { return mutex.WaitOne(timeout); }
    catch (AbandonedMutexException) { return true; }
}

internal static partial class NativeMessageBox
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string message, string title, uint flags);

    internal static void Show(string message, string log, string setupLog) =>
        MessageBoxW(IntPtr.Zero,
            $"Update could not be completed. / تعذر إكمال التحديث.\n\n{message}\n\n{log}\n{setupLog}",
            "Alalmie Tool Pro | Update", 0x10010);
}
