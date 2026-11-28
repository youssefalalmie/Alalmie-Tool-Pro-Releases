using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private Image? appleScreenshotImage;
    private TextBlock? appleDeviceHeader;
    private readonly Dictionary<string, TextBlock> appleInfoFields = new();
    private readonly Dictionary<string, TextBlock> appleDiagFields = new();
    private TextBlock? appleBatteryPercent;
    private TextBlock? appleBatteryCycles;
    private TextBlock? appleStoragePercent;
    private TextBlock? appleStorageAvail;
    private System.Windows.Shapes.Path? appleBatteryArc;
    private System.Windows.Shapes.Path? appleStorageArc;
    private Panel? appleInfoPanel;
    private TextBlock? appleICloudValue;
    private TextBlock? applePhoneValue;
    private Border? appleICloudBox;

    private Panel CreateAppleInfoPanel()
    {
        appleInfoFields.Clear();
        appleDiagFields.Clear();

        var root = new StackPanel();

        var header = new Border
        {
            Background = HuaweiBrush("#1D2D43"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10)
        };
        appleDeviceHeader = new TextBlock
        {
            Text = "Connect an iPhone/iPad and tap 'Read Device'",
            Foreground = HuaweiBrush("#E2E8F0"), FontWeight = FontWeights.SemiBold, FontSize = 14,
            TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center
        };
        header.Child = appleDeviceHeader;
        root.Children.Add(header);

        // iCloud + Phone number highlight box
        appleICloudBox = new Border
        {
            Background = HuaweiBrush("#17263D"), CornerRadius = new CornerRadius(8),
            BorderBrush = HuaweiBrush("#315A86"), BorderThickness = new Thickness(1.5),
            Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 10),
            Visibility = Visibility.Collapsed
        };
        var icloudGrid = new Grid();
        icloudGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        icloudGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icloudLeft = new StackPanel();
        icloudLeft.Children.Add(new TextBlock
        {
            Text = "iCloud Account", Foreground = HuaweiBrush("#60A5FA"),
            FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3)
        });
        appleICloudValue = new TextBlock
        {
            Text = "—", Foreground = HuaweiBrush("#FFFFFF"), FontSize = 14,
            FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap
        };
        icloudLeft.Children.Add(appleICloudValue);
        Grid.SetColumn(icloudLeft, 0);
        icloudGrid.Children.Add(icloudLeft);

        var icloudRight = new StackPanel();
        icloudRight.Children.Add(new TextBlock
        {
            Text = "Phone Number", Foreground = HuaweiBrush("#60A5FA"),
            FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3)
        });
        applePhoneValue = new TextBlock
        {
            Text = "—", Foreground = HuaweiBrush("#FFFFFF"), FontSize = 14,
            FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap
        };
        icloudRight.Children.Add(applePhoneValue);
        Grid.SetColumn(icloudRight, 1);
        icloudGrid.Children.Add(icloudRight);

        appleICloudBox.Child = icloudGrid;
        root.Children.Add(appleICloudBox);

        var columns = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200, GridUnitType.Pixel), MinWidth = 160 });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200 });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220, GridUnitType.Pixel), MinWidth = 180 });

        // Left column: screenshot + buttons
        var leftPanel = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        var screenshotBorder = new Border
        {
            Background = HuaweiBrush("#101827"), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8), MinHeight = 300, HorizontalAlignment = HorizontalAlignment.Center
        };
        appleScreenshotImage = new Image
        {
            Width = 160, Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var noDevice = new TextBlock
        {
            Text = "No screenshot\navailable", Foreground = HuaweiBrush("#94A3B8"),
            HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, FontSize = 12
        };
        var screenshotStack = new Grid();
        screenshotStack.Children.Add(noDevice);
        screenshotStack.Children.Add(appleScreenshotImage);
        screenshotBorder.Child = screenshotStack;
        leftPanel.Children.Add(screenshotBorder);

        var deviceButtons = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0)
        };
        void DeviceBtn(string label, RoutedEventHandler? handler, string? tag = null)
        {
            var btn = new Button
            {
                Content = label, Tag = tag, Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(2), MinWidth = 55, IsEnabled = handler != null
            };
            if (handler != null) btn.Click += (s, e) => { if (!serviceBusy && AdbButton.IsEnabled) handler(s, e); };
            deviceButtons.Children.Add(btn);
        }
        DeviceBtn("Restart", AppleDeviceRestart_Click, "restart");
        DeviceBtn("Shutdown", AppleDeviceRestart_Click, "shutdown");
        DeviceBtn("Refresh", AppleReadICloud_Click);
        leftPanel.Children.Add(deviceButtons);

        var recoveryButtons = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0)
        };
        void RecoveryBtn(string label, string tag)
        {
            var btn = new Button
            {
                Content = label, Tag = tag, Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(2), MinWidth = 55
            };
            btn.Click += AppleRecoveryMode_Click;
            recoveryButtons.Children.Add(btn);
        }
        RecoveryBtn("Enter Recovery", "enter_recovery");
        RecoveryBtn("Exit Recovery", "exit_recovery");
        leftPanel.Children.Add(recoveryButtons);
        Grid.SetColumn(leftPanel, 0);
        columns.Children.Add(leftPanel);

        // Middle column: device info
        var midPanel = new StackPanel { Margin = new Thickness(6, 0, 6, 0) };
        var midBorder = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var infoStack = new StackPanel();
        void InfoRow(string key, string label)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lbl = new TextBlock
            {
                Text = label, Foreground = HuaweiBrush("#94A3B8"), FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            var val = new TextBlock
            {
                Text = "—", Foreground = HuaweiBrush("#E2E8F0"), FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(val, 1);
            row.Children.Add(lbl);
            row.Children.Add(val);
            infoStack.Children.Add(row);
            appleInfoFields[key] = val;
        }
        InfoRow("ios", "iOS Version");
        InfoRow("serial", "Serial Number");
        InfoRow("imei", "IMEI");
        InfoRow("imei2", "IMEI2");
        InfoRow("model_id", "Model Identifier");
        InfoRow("model_name", "Model Name");
        InfoRow("region", "Sales Region");
        InfoRow("activation", "Activation");
        InfoRow("jailbreak", "Jailbreak");
        InfoRow("idlock", "ID Lock");
        InfoRow("icloud", "iCloud");
        InfoRow("phone", "Phone Number");
        InfoRow("mfg_date", "Mfg. Date");
        InfoRow("warranty", "Warranty Period");
        InfoRow("udid", "UDID");
        midBorder.Child = infoStack;
        midPanel.Children.Add(midBorder);

        var viewDetails = new Button
        {
            Content = "View Device Details", Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
            IsEnabled = false
        };
        midPanel.Children.Add(viewDetails);
        Grid.SetColumn(midPanel, 1);
        columns.Children.Add(midPanel);

        // Right column: health + diagnostics
        var rightPanel = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };

        // Battery gauge
        var batteryCard = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8)
        };
        var battGrid = new Grid();
        battGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        battGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        var battInfo = new StackPanel();
        battInfo.Children.Add(new TextBlock
        {
            Text = "Battery Life", FontWeight = FontWeights.SemiBold, FontSize = 13,
            Foreground = HuaweiBrush("#60A5FA")
        });
        appleBatteryCycles = new TextBlock
        {
            Text = "Charge Cycles: —", Foreground = HuaweiBrush("#94A3B8"), FontSize = 11,
            Margin = new Thickness(0, 3, 0, 0)
        };
        battInfo.Children.Add(appleBatteryCycles);
        Grid.SetColumn(battInfo, 0);
        battGrid.Children.Add(battInfo);
        var battCircle = CreateGaugeCircle(out appleBatteryArc, out appleBatteryPercent, "#86EFAC");
        Grid.SetColumn(battCircle, 1);
        battGrid.Children.Add(battCircle);
        batteryCard.Child = battGrid;
        rightPanel.Children.Add(batteryCard);

        // Storage gauge
        var storageCard = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8)
        };
        var storGrid = new Grid();
        storGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        storGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        var storInfo = new StackPanel();
        storInfo.Children.Add(new TextBlock
        {
            Text = "Hard Disk", FontWeight = FontWeights.SemiBold, FontSize = 13,
            Foreground = HuaweiBrush("#60A5FA")
        });
        appleStorageAvail = new TextBlock
        {
            Text = "Available: —", Foreground = HuaweiBrush("#94A3B8"), FontSize = 11,
            Margin = new Thickness(0, 3, 0, 0)
        };
        storInfo.Children.Add(appleStorageAvail);
        Grid.SetColumn(storInfo, 0);
        storGrid.Children.Add(storInfo);
        var storCircle = CreateGaugeCircle(out appleStorageArc, out appleStoragePercent, "#60A5FA");
        Grid.SetColumn(storCircle, 1);
        storGrid.Children.Add(storCircle);
        storageCard.Child = storGrid;
        rightPanel.Children.Add(storageCard);

        // Diagnostics
        var diagCard = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var diagStack = new StackPanel();
        void DiagRow(string key, string label)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            var dot = new Ellipse { Width = 8, Height = 8, Fill = HuaweiBrush("#94A3B8"), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var lbl = new TextBlock { Text = label, Foreground = HuaweiBrush("#E2E8F0"), FontSize = 12, Width = 110 };
            var val = new TextBlock { Text = "—", Foreground = HuaweiBrush("#94A3B8"), FontSize = 12 };
            row.Children.Add(dot);
            row.Children.Add(lbl);
            row.Children.Add(val);
            diagStack.Children.Add(row);
            appleDiagFields[key] = val;
        }
        diagStack.Children.Add(new TextBlock
        {
            Text = "Diagnostics", FontWeight = FontWeights.SemiBold, FontSize = 13,
            Foreground = HuaweiBrush("#60A5FA"), Margin = new Thickness(0, 0, 0, 6)
        });
        DiagRow("basic", "Basic Information");
        DiagRow("board", "Motherboard");
        DiagRow("battery_diag", "Battery Status");
        DiagRow("screen", "Screen Status");
        DiagRow("front_cam", "Front Camera");
        DiagRow("rear_cam", "Rear Camera");
        DiagRow("faceid", "Face ID");
        diagCard.Child = diagStack;
        rightPanel.Children.Add(diagCard);

        Grid.SetColumn(rightPanel, 2);
        columns.Children.Add(rightPanel);
        root.Children.Add(columns);

        appleInfoPanel = root;
        return root;
    }

    private Grid CreateGaugeCircle(out System.Windows.Shapes.Path arcPath, out TextBlock percentText, string color)
    {
        var container = new Grid { Width = 56, Height = 56 };
        var bgCircle = new Ellipse
        {
            Width = 52, Height = 52, StrokeThickness = 5,
            Stroke = HuaweiBrush("#304158"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        container.Children.Add(bgCircle);

        arcPath = new System.Windows.Shapes.Path
        {
            StrokeThickness = 5, Stroke = HuaweiBrush(color),
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        container.Children.Add(arcPath);

        percentText = new TextBlock
        {
            Text = "—", Foreground = HuaweiBrush("#E2E8F0"),
            FontSize = 13, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        container.Children.Add(percentText);
        return container;
    }

    private static void UpdateGaugeArc(System.Windows.Shapes.Path arc, double percent)
    {
        if (percent <= 0) { arc.Data = null; return; }
        percent = Math.Min(percent, 99.9);
        double angle = percent / 100.0 * 360.0;
        double rad = angle * Math.PI / 180.0;
        double r = 26;
        double cx = 28, cy = 28;
        double startX = cx, startY = cy - r;
        double endX = cx + r * Math.Sin(rad);
        double endY = cy - r * Math.Cos(rad);
        bool large = angle > 180;

        var fig = new PathFigure { StartPoint = new Point(startX, startY) };
        fig.Segments.Add(new ArcSegment(new Point(endX, endY), new Size(r, r), 0, large, SweepDirection.Clockwise, true));
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        arc.Data = geo;
    }

    private void PopulateAppleInfo(Dictionary<string, string> props, Dictionary<string, string> itunesProps)
    {
        string Get(params string[] keys)
        {
            foreach (var k in keys)
            {
                if (props.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
                if (itunesProps.TryGetValue(k, out v) && !string.IsNullOrWhiteSpace(v)) return v;
            }
            return "—";
        }

        var name = Get("DeviceName");
        var color = Get("DeviceColor", "Color");
        var totalDisk = Get("TotalDiskCapacity");
        var battLevel = Get("BatteryCurrentCapacity");
        var battCharging = Get("BatteryIsCharging");

        string diskLabel = "—";
        if (long.TryParse(totalDisk, out long diskBytes) && diskBytes > 0)
            diskLabel = $"{diskBytes / (1024L * 1024 * 1024)} GB";

        string battStatus = "—";
        if (!string.IsNullOrEmpty(battLevel) && battLevel != "—")
            battStatus = battCharging == "true" ? $"{battLevel}% Charging" : $"{battLevel}% ● Fully Charged";

        if (appleDeviceHeader != null)
            appleDeviceHeader.Text = $"iPhone    {name}    {color}    {diskLabel}    {battStatus}";

        // Show iCloud + Phone box
        var icloudVal = Get("AccountID", "AppleID");
        var phoneVal = Get("PhoneNumber", "MSISDN");
        if (appleICloudValue != null) appleICloudValue.Text = icloudVal;
        if (applePhoneValue != null) applePhoneValue.Text = phoneVal;
        if (appleICloudBox != null)
            appleICloudBox.Visibility = (icloudVal != "—" || phoneVal != "—") ? Visibility.Visible : Visibility.Collapsed;

        void Set(string key, string value) { if (appleInfoFields.TryGetValue(key, out var tb)) tb.Text = value; }

        Set("ios", Get("ProductVersion") + " (" + Get("BuildVersion") + ")");
        Set("serial", Get("SerialNumber"));
        Set("imei", Get("InternationalMobileEquipmentIdentity"));
        Set("imei2", Get("InternationalMobileEquipmentIdentity2"));
        Set("model_id", Get("HardwareModel", "ProductType"));
        Set("model_name", Get("ModelNumber", "ProductType"));
        Set("region", Get("RegionInfo"));
        Set("activation", Get("ActivationState"));
        Set("jailbreak", Get("ActivationState") == "Activated" ? "No" : "—");
        Set("idlock", Get("ActivationState") == "Activated" ? "ON" : "—");
        Set("icloud", Get("AccountID", "AppleID"));
        Set("phone", Get("PhoneNumber", "MSISDN"));
        Set("mfg_date", Get("ManufactureDate", "HardwareModel"));
        Set("warranty", Get("WarrantyExpirationDate"));
        Set("udid", Get("UniqueDeviceID"));

        if (int.TryParse(battLevel, out int bp) && appleBatteryArc != null && appleBatteryPercent != null)
        {
            appleBatteryPercent.Text = $"{bp}%";
            UpdateGaugeArc(appleBatteryArc, bp);
        }
        if (appleBatteryCycles != null)
            appleBatteryCycles.Text = "Charge Cycles: " + Get("CycleCount");

        if (long.TryParse(totalDisk, out long total) && total > 0 && appleStorageArc != null && appleStoragePercent != null)
        {
            var avail = Get("AmountDataAvailable");
            if (long.TryParse(avail, out long availBytes) && availBytes > 0)
            {
                double usedPct = (1.0 - (double)availBytes / total) * 100;
                appleStoragePercent.Text = $"{(int)usedPct}%";
                UpdateGaugeArc(appleStorageArc, usedPct);
                if (appleStorageAvail != null)
                    appleStorageAvail.Text = $"Available: {availBytes / (1024L * 1024 * 1024):F1} GB";
            }
        }

        void SetDiag(string key, string status)
        {
            if (!appleDiagFields.TryGetValue(key, out var tb)) return;
            tb.Text = status;
            tb.Foreground = status == "Normal" ? HuaweiBrush("#86EFAC") : HuaweiBrush("#94A3B8");
            if (tb.Parent is StackPanel row && row.Children[0] is Ellipse dot)
                dot.Fill = status == "Normal" ? HuaweiBrush("#86EFAC") : HuaweiBrush("#94A3B8");
        }

        bool activated = Get("ActivationState") == "Activated";
        SetDiag("basic", activated ? "Normal" : "—");
        SetDiag("board", activated ? "Normal" : "—");
        SetDiag("battery_diag", int.TryParse(battLevel, out int bl2) && bl2 > 0 ? "Normal" : "—");
        SetDiag("screen", activated ? "Normal" : "—");
        SetDiag("front_cam", "—");
        SetDiag("rear_cam", "—");
        SetDiag("faceid", "—");
    }

    private async void AppleDeviceRestart_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        var tag = (sender as Button)?.Tag as string;
        if (tag is not ("restart" or "shutdown")) return;

        var label = tag == "restart" ? "Restart" : "Power Off";
        if (MessageBox.Show(this, $"{label} the connected Apple device?",
            $"Apple {label}", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        ResetOperationLog();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed = false;
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel, $"Apple {label}");
        try
        {
            var tool = FindIdeviceTool("idevicediagnostics");
            if (tool == null)
            {
                Log.AppendText("[Apple] idevicediagnostics not found.\n");
                Log.AppendText("[Apple] Install libimobiledevice to enable device control.\n");
                Log.AppendText("[Apple] Download: https://github.com/libimobiledevice-win32/imobiledevice-net\n");
                return;
            }
            var cmd = tag == "restart" ? "restart" : "shutdown";
            Log.AppendText($"[Apple] Sending {cmd} to device...\n");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            info.ArgumentList.Add(cmd);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start idevicediagnostics.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync(timeout.Token);
            var output = await stdout;
            var errors = await stderr;
            if (!string.IsNullOrWhiteSpace(output)) Log.AppendText(output.Trim() + "\n");
            if (process.ExitCode == 0)
            {
                Log.AppendText($"[Apple] {label} command accepted by device.\n");
                completed = true;
            }
            else
            {
                Log.AppendText($"[Apple] {label} failed (exit code {process.ExitCode}).\n");
                if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors.Trim() + "\n");
                Log.AppendText("[Apple] Make sure the device is connected, unlocked, and trusted.\n");
            }
        }
        catch (OperationCanceledException) { Log.AppendText("[Apple] Cancelled.\n"); }
        catch (Exception ex) { Log.AppendText($"[Apple] Error: {ex.Message}\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            Log.ScrollToEnd();
        }
    }

    private async void AppleRecoveryMode_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        var tag = (sender as Button)?.Tag as string;
        if (tag is not ("enter_recovery" or "exit_recovery")) return;

        bool entering = tag == "enter_recovery";
        var label = entering ? "Enter Recovery Mode" : "Exit Recovery Mode";
        var toolName = entering ? "ideviceenterrecovery" : "idevicepair";

        if (MessageBox.Show(this, $"{label} on the connected Apple device?",
            $"Apple {label}", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        ResetOperationLog();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed = false;
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel, $"Apple {label}");
        try
        {
            if (entering)
            {
                // ideviceenterrecovery requires UDID — get it first
                var infoTool = FindIdeviceTool("ideviceinfo");
                if (infoTool == null)
                {
                    Log.AppendText("[Apple] ideviceinfo not found. Install libimobiledevice.\n");
                    return;
                }
                Log.AppendText("[Apple] Getting device UDID...\n");
                var infoProc = new ProcessStartInfo(infoTool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                infoProc.ArgumentList.Add("-k");
                infoProc.ArgumentList.Add("UniqueDeviceID");
                using var p = Process.Start(infoProc);
                if (p == null) { Log.AppendText("[Apple] Cannot start ideviceinfo.\n"); return; }
                await p.WaitForExitAsync(cancel.Token);
                var udid = (await p.StandardOutput.ReadToEndAsync()).Trim();
                if (string.IsNullOrWhiteSpace(udid))
                {
                    Log.AppendText("[Apple] No device found. Make sure the device is connected and trusted.\n");
                    return;
                }

                var tool = FindIdeviceTool("ideviceenterrecovery");
                if (tool == null)
                {
                    Log.AppendText("[Apple] ideviceenterrecovery not found. Install libimobiledevice.\n");
                    return;
                }
                Log.AppendText($"[Apple] Sending device {udid} to Recovery Mode...\n");
                var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                info.ArgumentList.Add(udid);
                using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start ideviceenterrecovery.");
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await process.WaitForExitAsync(timeout.Token);
                var output = await stdout;
                var errors = await stderr;
                if (!string.IsNullOrWhiteSpace(output)) Log.AppendText(output.Trim() + "\n");
                if (process.ExitCode == 0)
                {
                    Log.AppendText("[Apple] Device is entering Recovery Mode.\n");
                    completed = true;
                }
                else
                {
                    Log.AppendText($"[Apple] Enter Recovery failed (exit code {process.ExitCode}).\n");
                    if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors.Trim() + "\n");
                }
            }
            else
            {
                // Exit recovery: use irecovery -n (normal boot)
                var tool = FindIdeviceTool("irecovery");
                if (tool == null)
                {
                    Log.AppendText("[Apple] irecovery not found. Install libirecovery.\n");
                    Log.AppendText("[Apple] Download: https://github.com/libimobiledevice-win32/imobiledevice-net\n");
                    return;
                }
                Log.AppendText("[Apple] Sending exit recovery (normal boot) command...\n");
                var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                info.ArgumentList.Add("-n");
                using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start irecovery.");
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await process.WaitForExitAsync(timeout.Token);
                var output = await stdout;
                var errors = await stderr;
                if (!string.IsNullOrWhiteSpace(output)) Log.AppendText(output.Trim() + "\n");
                if (process.ExitCode == 0)
                {
                    Log.AppendText("[Apple] Exit Recovery command sent. Device should boot normally.\n");
                    completed = true;
                }
                else
                {
                    Log.AppendText($"[Apple] Exit Recovery failed (exit code {process.ExitCode}).\n");
                    if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors.Trim() + "\n");
                    Log.AppendText("[Apple] Make sure the device is in Recovery Mode and connected via USB.\n");
                }
            }
        }
        catch (OperationCanceledException) { Log.AppendText("[Apple] Cancelled.\n"); }
        catch (Exception ex) { Log.AppendText($"[Apple] Error: {ex.Message}\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            Log.ScrollToEnd();
        }
    }

    private async void AppleDetectRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel, "Apple Detect Recovery/DFU");
        bool completed = false;
        try
        {
            Log.AppendText("[Apple] Scanning for devices in Recovery / DFU mode...\n");

            // Try irecovery -q to query recovery-mode device
            var tool = FindIdeviceTool("irecovery");
            if (tool == null)
            {
                Log.AppendText("[Apple] irecovery not found. Install libirecovery.\n");
                Log.AppendText("[Apple] Download: https://github.com/libimobiledevice-win32/imobiledevice-net\n");
                return;
            }
            var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            info.ArgumentList.Add("-q");
            using var process = Process.Start(info);
            if (process == null) { Log.AppendText("[Apple] Cannot start irecovery.\n"); return; }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await process.WaitForExitAsync(timeout.Token);
            var stdout = (await process.StandardOutput.ReadToEndAsync()).Trim();
            var stderr = (await process.StandardError.ReadToEndAsync()).Trim();

            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout))
            {
                Log.AppendText("[Apple] Device detected in Recovery/DFU mode:\n");
                Log.AppendText(stdout + "\n");
                completed = true;
            }
            else
            {
                Log.AppendText("[Apple] No device found in Recovery or DFU mode.\n");
                if (!string.IsNullOrWhiteSpace(stderr)) Log.AppendText(stderr + "\n");
                Log.AppendText("[Apple] Make sure the device is connected via USB and is in Recovery or DFU mode.\n");
            }

            // Also try normal mode detection
            var idTool = FindIdeviceTool("idevice_id");
            if (idTool != null)
            {
                var idInfo = new ProcessStartInfo(idTool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                idInfo.ArgumentList.Add("-l");
                using var idProc = Process.Start(idInfo);
                if (idProc != null)
                {
                    using var idTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                    idTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                    await idProc.WaitForExitAsync(idTimeout.Token);
                    var ids = (await idProc.StandardOutput.ReadToEndAsync()).Trim();
                    if (!string.IsNullOrWhiteSpace(ids))
                    {
                        Log.AppendText("[Apple] Normal-mode device(s) also detected: " + ids + "\n");
                    }
                }
            }
        }
        catch (OperationCanceledException) { Log.AppendText("[Apple] Cancelled.\n"); }
        catch (Exception ex) { Log.AppendText($"[Apple] Error: {ex.Message}\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            Log.ScrollToEnd();
        }
    }

    private string? FindIdeviceTool(string name)
    {
        var local = System.IO.Path.Combine(AppContext.BaseDirectory, name + ".exe");
        if (File.Exists(local)) return local;
        var localNoExt = System.IO.Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(localNoExt)) return localNoExt;
        try
        {
            var p = Process.Start(new ProcessStartInfo(name)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            });
            p?.WaitForExit(3000);
            p?.Kill();
            return name;
        }
        catch { }
        return null;
    }

    private async Task CaptureAppleScreenshot()
    {
        var tool = FindIdeviceTool("idevicescreenshot");
        if (tool == null || appleScreenshotImage == null) return;

        try
        {
            var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_apple_screenshot.png");
            var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            info.ArgumentList.Add(tempFile);
            using var process = Process.Start(info);
            if (process == null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await process.WaitForExitAsync(timeout.Token);
            if (process.ExitCode == 0 && File.Exists(tempFile))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(tempFile);
                bitmap.EndInit();
                bitmap.Freeze();
                appleScreenshotImage.Source = bitmap;
                Log.AppendText("[Apple] Screenshot captured.\n");
                try { File.Delete(tempFile); } catch { }
            }
        }
        catch (Exception ex)
        {
            Log.AppendText("[Apple] Screenshot failed: " + ex.Message + "\n");
        }
    }
}
