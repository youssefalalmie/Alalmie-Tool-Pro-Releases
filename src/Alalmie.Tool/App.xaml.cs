using System;
using System.Threading;
using System.Windows;

namespace Alalmie.Tool;

public partial class App : Application
{
    private Mutex? instanceMutex;
    private bool ownsInstanceMutex;
    private const string InstanceMutexName = @"Local\Alalmie.Tool.Pro.SingleInstance";

    protected override void OnStartup(StartupEventArgs e)
    {
        var wait = Array.Exists(e.Args, arg => arg == "--update-restart")
            ? TimeSpan.FromSeconds(15)
            : TimeSpan.Zero;
        using (var updateGate = new Mutex(false, @"Local\Alalmie.Tool.Pro.Update"))
        {
            if (!Acquire(updateGate, wait))
            {
                Shutdown();
                return;
            }

            try
            {
                // Acquire before starting any device monitors.
                instanceMutex = new Mutex(false, InstanceMutexName);
                ownsInstanceMutex = Acquire(instanceMutex, wait);
            }
            finally { updateGate.ReleaseMutex(); }
        }

        if (!ownsInstanceMutex)
        {
            instanceMutex.Dispose();
            instanceMutex = null;
            MessageBox.Show(
                "Alalmie Tool Pro is already running.\nالأداة مفتوحة بالفعل.",
                "Alalmie Tool Pro",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    private static bool Acquire(Mutex mutex, TimeSpan wait)
    {
        try { return mutex.WaitOne(wait); }
        catch (AbandonedMutexException) { return true; }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            base.OnExit(e);
        }
        finally
        {
            if (ownsInstanceMutex)
            {
                instanceMutex?.ReleaseMutex();
                ownsInstanceMutex = false;
            }
            instanceMutex?.Dispose();
            instanceMutex = null;
        }
    }
}
