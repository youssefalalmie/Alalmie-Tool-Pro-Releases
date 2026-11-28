using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private FrameworkElement CreateSamsungFirmwareSlots()
    {
        var panel = new StackPanel();
        var card = new Border
        {
            Child = panel, Padding = new Thickness(10), Margin = new Thickness(0, 4, 0, 8),
            CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1),
            Background = HuaweiBrush("#17263D"), BorderBrush = HuaweiBrush("#395578")
        };
        panel.Children.Add(new TextBlock
        {
            Text = "Firmware packages", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6)
        });

        var footer = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var inspect = new Button { Content = "Inspect selected files", Padding = new Thickness(8, 4, 8, 4), IsEnabled = false };
        var clear = new Button { Content = "Clear selection", Padding = inspect.Padding, Margin = new Thickness(6, 0, 0, 0), IsEnabled = false };
        var flash = new Button { Content = "Flash", Padding = inspect.Padding, Margin = new Thickness(6, 0, 0, 0), IsEnabled = false };
        var paths = new Dictionary<string, string>();
        var fields = new List<TextBox>();
        void Refresh()
        {
            inspect.IsEnabled = clear.IsEnabled = paths.Count > 0;
            flash.IsEnabled = paths.ContainsKey("AP");
        }

        foreach (string slot in SamsungFirmwareEngine.Slots)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
            var label = new TextBlock
            {
                Text = slot, Width = 74, FontWeight = FontWeights.SemiBold,
                Foreground = HuaweiBrush("#FBBF24"), VerticalAlignment = VerticalAlignment.Center
            };
            var open = new Button { Content = "Browse…", Padding = inspect.Padding, Margin = new Thickness(5, 0, 0, 0) };
            AutomationProperties.SetName(open, "Browse " + slot + " firmware");
            var field = new TextBox
            {
                IsReadOnly = true, Padding = new Thickness(5), MinHeight = 28,
                Background = HuaweiBrush("#101827"), Foreground = HuaweiBrush("#E2E8F0"),
                BorderBrush = HuaweiBrush("#395578")
            };
            AutomationProperties.SetName(field, slot + " firmware file");
            fields.Add(field);
            open.Click += (_, _) =>
            {
                if (serviceBusy || !AdbButton.IsEnabled) return;
                var picker = new OpenFileDialog
                {
                    Title = "Select " + slot + " firmware", CheckFileExists = true,
                    Filter = "Samsung firmware (*.tar;*.tar.md5)|*.tar;*.tar.md5"
                };
                if (picker.ShowDialog(this) != true) return;
                paths[slot] = picker.FileName;
                field.Text = Path.GetFileName(picker.FileName);
                field.ToolTip = picker.FileName;
                Refresh();
            };
            DockPanel.SetDock(label, Dock.Left);
            DockPanel.SetDock(open, Dock.Right);
            row.Children.Add(label);
            row.Children.Add(open);
            row.Children.Add(field);
            panel.Children.Add(row);
        }

        clear.Click += (_, _) =>
        {
            if (serviceBusy || !AdbButton.IsEnabled) return;
            paths.Clear();
            foreach (var field in fields)
            {
                field.Clear();
                field.ToolTip = null;
            }
            Refresh();
        };
        inspect.Click += async (_, _) =>
        {
            if (serviceBusy || !AdbButton.IsEnabled || paths.Count == 0) return;
            ResetOperationLog();
            panel.IsEnabled = false;
            serviceBusy = true;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
            try
            {
                foreach (var (slot, path) in paths)
                {
                    Log.AppendText($"[{slot}]{Environment.NewLine}");
                    try { Log.AppendText(await FirmwareInspector.InspectAsync(path) + Environment.NewLine); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { Log.AppendText("Inspection failed: " + ex.Message + Environment.NewLine); }
                }
            }
            finally
            {
                serviceBusy = false;
                panel.IsEnabled = true;
                AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
                Log.ScrollToEnd();
            }
        };
        flash.Click += async (_, _) =>
        {
            if (serviceBusy || !AdbButton.IsEnabled || !paths.ContainsKey("AP")) return;
            ResetOperationLog();
            var selected = new Dictionary<string, string>(paths);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
            bool completed = false, writing = false;
            panel.IsEnabled = false;
            serviceBusy = true;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
            BeginCancellableOperation(cancel, "Samsung Flash");
            var log = new Progress<string>(message =>
            {
                Log.AppendText("[Samsung] " + message + Environment.NewLine);
                Log.ScrollToEnd();
            });
            try
            {
                string info = await Task.Run(() => SamsungDownloadReader.ReadDeviceInfo(cancel.Token, log), cancel.Token);
                Log.AppendText(info);
                SamsungFirmwareEngine.ValidateSelection(selected, info);
                var entries = await Task.Run(() => SamsungFirmwareEngine.Prepare(selected, cancel.Token, log), cancel.Token);
                long total = entries.Sum(entry => entry.FlashLength);
                var selection = string.Join(Environment.NewLine, SamsungFirmwareEngine.Slots
                    .Where(selected.ContainsKey).Select(slot => slot + " · " + Path.GetFileName(selected[slot])));
                string wipe = selected.ContainsKey("USERDATA") || selected.TryGetValue("CSC", out var csc)
                    && !Path.GetFileName(csc).StartsWith("HOME_CSC_", StringComparison.OrdinalIgnoreCase)
                    ? "CSC / USERDATA will ERASE all data on the phone." : "HOME_CSC keeps user data, but back up first.";
                if (MessageBox.Show(this, "Flash these firmware files to the connected Samsung phone?" + Environment.NewLine
                    + wipe + Environment.NewLine + Environment.NewLine + selection + Environment.NewLine + Environment.NewLine
                    + $"{entries.Count} files · {total / 1048576.0:N0} MB. Do not disconnect the cable until the phone restarts.",
                    "Confirm Samsung Flash", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    Log.AppendText("Flash cancelled. Nothing was written to the phone." + Environment.NewLine);
                    return;
                }
                var ports = NativeComInventory.Scan().Where(x => x.Ready && x.HardwareIds.Contains("VID_04E8&PID_685D", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (ports.Length != 1 || !info.StartsWith("Samsung Download Mode | " + ports[0].Port + Environment.NewLine, StringComparison.Ordinal))
                    throw new IOException("Samsung Download Mode connection changed. Press Flash again.");

                GlobalActivity.IsIndeterminate = OverallActivity.IsIndeterminate = false;
                var percent = new Progress<double>(value =>
                {
                    GlobalActivity.Value = OverallActivity.Value = value;
                    OverallProgressLabel.Text = $"Overall: {value:0}%";
                });
                writing = true;
                string port = await Task.Run(() => SamsungDownloadReader.FlashFirmware(entries, cancel.Token, log, percent), cancel.Token);
                Log.AppendText($"PASS · Samsung flash complete on {port}. The phone is restarting; the first boot can take several minutes."
                    + Environment.NewLine);
                completed = true;
            }
            catch (OperationCanceledException)
            {
                Log.AppendText((writing ? "Flash stopped while writing. Restart the phone into Download Mode and flash again."
                    : "Flash stopped. Nothing was written to the phone.") + Environment.NewLine);
            }
            catch (Exception ex)
            {
                Log.AppendText("Flash failed: " + ex.Message + Environment.NewLine);
                if (writing) Log.AppendText("Keep the phone in Download Mode (restart it with Volume Down + Power if needed) and flash again." + Environment.NewLine);
            }
            finally
            {
                EndCancellableOperation(cancel, completed);
                serviceBusy = false;
                panel.IsEnabled = true;
                AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
                Log.ScrollToEnd();
            }
        };
        footer.Children.Add(flash);
        footer.Children.Add(inspect);
        footer.Children.Add(clear);
        panel.Children.Add(footer);
        return card;
    }
}
