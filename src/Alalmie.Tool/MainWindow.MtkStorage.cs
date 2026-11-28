using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private sealed record MtkCache(MtkStockEngine.Settings Settings, MtkStockEngine.GptResult Result);
    private readonly Dictionary<string, MtkCache> mtkDeviceGpt = new(StringComparer.OrdinalIgnoreCase);

    private MtkStockEngine.Settings? MtkReadOnlySettings(string model, string chipset)
    {
        string Get(string key) => mtkLocalPaths.TryGetValue(model + "|" + key, out var path) ? path : "";
        string engine = Get("engine"), da = Get("da"), preloader = Get("emi");
        if (engine.Length == 0 || da.Length == 0)
        {
            MessageBox.Show(this,
                "Choose both Local DA and the mtk.py file from an installed MTKClient folder.\n" +
                "This is an optional, separately installed GPLv3 service engine; it is NOT bundled with Alalmie Tool Pro.\n" +
                "اختر ملف DA وملف mtk.py من نسخة MTKClient مثبتة منفصلة.",
                "MTK stock service engine", MessageBoxButton.OK, MessageBoxImage.Information);
            return null;
        }
        var settings = new MtkStockEngine.Settings(engine, da, preloader.Length == 0 ? null : preloader, chipset);
        try { MtkStockEngine.Validate(settings); return settings; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this, ex.Message, "MTK service setup", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    private void MtkServiceStart(CancellationTokenSource cancel, string operation)
    {
        ResetOperationLog();
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        InfinixModelList.IsEnabled = InfinixModelSearch.IsEnabled = false;
        BeginCancellableOperation(cancel, operation);
        Log.AppendText("[MTK] " + operation + "\n");
        Log.AppendText("[MTK] External MTKClient in STOCK mode: only gpt/read commands, no security bypass.\n");
        Log.AppendText("[MTK] Connect only one supported phone. Do not disconnect during readback.\n");
    }

    private void MtkServiceEnd(CancellationTokenSource cancel, bool completed)
    {
        EndCancellableOperation(cancel, completed);
        serviceBusy = false;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
        InfinixModelList.IsEnabled = InfinixModelSearch.IsEnabled = true;
        Log.ScrollToEnd();
    }

    private async Task MtkConnectAndReadGptAsync(string model, string chipset, bool connectTestOnly)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        var settings = MtkReadOnlySettings(model, chipset);
        if (settings is null) return;
        if (MessageBox.Show(this,
                "This runs an independently installed MTKClient engine to connect and upload an authorized stock DA, then read the DEVICE GPT.\n\n" +
                "The DA must be accepted by the phone. A locally matching DA header is not proof of authorization.\n" +
                "No FRP removal, erase, factory reset or firmware write is performed.\n\nContinue?",
                "MTK device read (stock)", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        MtkServiceStart(cancel, connectTestOnly ? "DA connection / on-device GPT verification" : "Read GPT from device");
        bool completed = false;
        try
        {
            var logger = new Progress<string>(s => { Log.AppendText(s + "\n"); Log.ScrollToEnd(); });
            var result = await MtkStockEngine.ReadGptAsync(settings, logger, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            mtkDeviceGpt[model] = new MtkCache(settings, result);
            Log.AppendText("\n[MTK] Verified DEVICE GPT (" + result.Map.Partitions.Count + " partitions)\n");
            foreach (var p in result.Map.Partitions)
                Log.AppendText("  " + p.Name + " | Offset: 0x" + p.StartBytes.ToString("X") +
                    " | Size: " + p.SizeLabel + "\n");
            Log.AppendText("[MTK] SUCCESS: stock DA storage access and device GPT CRC verified.\n");
            Log.AppendText("[MTK] For Read Back, reconnect the SAME phone if the external engine has closed its session.\n");
            completed = true;
        }
        catch (OperationCanceledException)
        {
            Log.AppendText("[MTK] Operation stopped. No device write was requested.\n");
        }
        catch (Exception ex)
        {
            Log.AppendText("[MTK] FAILED: " + ex.Message + "\n");
            Log.AppendText("[MTK] If the phone rejects DA or requires authorization, this tool will not bypass it.\n");
        }
        finally { MtkServiceEnd(cancel, completed); }
    }

    private MtkDeviceGpt.Partition? SelectMtkPartition(MtkDeviceGpt.Map map)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = "Choose a partition from the verified DEVICE GPT. Reads are read-only and raw; encrypted userdata remains encrypted.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,10)
        });
        var list = new ListBox
        {
            ItemsSource = map.Partitions, MinHeight = 190, MaxHeight = 390,
            SelectedIndex = map.Partitions.ToList().FindIndex(p => p.Name.Equals("boot", StringComparison.OrdinalIgnoreCase))
        };
        if (list.SelectedIndex < 0) list.SelectedIndex = 0;
        panel.Children.Add(list);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", MinWidth = 80, Margin = new Thickness(4), Padding = new Thickness(10,5,10,5) };
        var proceed = new Button { Content = "Read Back", MinWidth = 95, Margin = new Thickness(4), Padding = new Thickness(10,5,10,5) };
        buttons.Children.Add(cancel); buttons.Children.Add(proceed); panel.Children.Add(buttons);
        var dialog = new Window
        {
            Owner = this, Title = "MTK Read Back — select device partition",
            Width = 540, Height = 510, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.CanResize, Content = panel
        };
        cancel.Click += (_, _) => dialog.DialogResult = false;
        proceed.Click += (_, _) => dialog.DialogResult = list.SelectedItem is MtkDeviceGpt.Partition;
        return dialog.ShowDialog() == true ? list.SelectedItem as MtkDeviceGpt.Partition : null;
    }

    private async Task MtkReadBackAsync(string model, string chipset)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        var settings = MtkReadOnlySettings(model, chipset);
        if (settings is null) return;
        if (!mtkDeviceGpt.TryGetValue(model, out var cache) || cache.Settings != settings)
        {
            MessageBox.Show(this,
                "Run Read GPT (device) successfully first, using this DA and engine. Then select the partition for Read Back.\n" +
                "اقرأ GPT من الجهاز الأول بنفس DA ومحرك الخدمة.",
                "MTK Read Back", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var partition = SelectMtkPartition(cache.Result.Map);
        if (partition is null) return;
        if (partition.LengthBytes > long.MaxValue)
        {
            MessageBox.Show(this, "Partition too large for this version.", "Read Back");
            return;
        }
        var save = new SaveFileDialog
        {
            Title = "Save raw partition backup (.bin)", Filter = "Raw partition image (*.bin)|*.bin",
            FileName = partition.Name + ".bin", AddExtension = true, DefaultExt = ".bin",
            OverwritePrompt = false
        };
        if (save.ShowDialog(this) != true) return;
        if (MessageBox.Show(this,
                "Partition: " + partition.Name + "\nExpected: " + partition.SizeLabel +
                "\nDevice GPT checksum: " + cache.Result.Map.Sha256[..16] + "…\n\n" +
                "Make sure this is the SAME device used for GPT. The external engine reconnects and may upload the authorized DA again.\n" +
                "The raw backup will not decrypt userdata. No erase or writes.\n\nStart Read Back?",
                "Confirm device read", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        MtkServiceStart(cancel, "Read Back: " + partition.Name);
        bool completed = false;
        try
        {
            var logger = new Progress<string>(line => { Log.AppendText(line + "\n"); Log.ScrollToEnd(); });
            var progress = new Progress<(long Done, long Total)>(item =>
            {
                if (item.Total <= 0) return;
                double percent = Math.Clamp(100d * item.Done / item.Total, 0, 100);
                GlobalActivity.IsIndeterminate = false;
                OverallActivity.IsIndeterminate = false;
                GlobalActivity.Value = percent;
                OverallActivity.Value = percent;
                OverallProgressLabel.Text = "Read Back: " + percent.ToString("F1") + "% (" +
                    item.Done / 1048576d + " / " + item.Total / 1048576d + " MiB)";
            });
            var output = await MtkStockEngine.ReadPartitionAsync(settings, partition, save.FileName, logger, progress, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            Log.AppendText("[MTK] SUCCESS: " + output + "\n");
            completed = true;
        }
        catch (OperationCanceledException) { Log.AppendText("[MTK] Cancelled. Incomplete .partial file cleanup attempted.\n"); }
        catch (Exception ex) { Log.AppendText("[MTK] FAILED: " + ex.Message + "\n"); }
        finally { MtkServiceEnd(cancel, completed); }
    }
}
