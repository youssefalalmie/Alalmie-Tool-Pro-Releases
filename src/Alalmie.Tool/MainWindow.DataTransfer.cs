using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private readonly Dictionary<string, CheckBox> transferChecks = new();
    private TextBlock? transferStatus;
    private Button? transferStartBtn;
    private ProgressBar? transferProgress;
    private TextBlock? sourceDeviceLabel;
    private TextBlock? targetDeviceLabel;
    private Border? sourceDeviceBox;
    private Border? targetDeviceBox;

    private record DetectedDevice(string Type, string Id, string Name);
    private DetectedDevice? transferSource;
    private DetectedDevice? transferTarget;

    private Panel BuildDataTransferPanel()
    {
        transferChecks.Clear();
        var root = new StackPanel();

        // Header
        var header = new Border
        {
            Background = HuaweiBrush("#1D2D43"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10)
        };
        header.Child = new TextBlock
        {
            Text = "\u0646\u0642\u0644 \u0627\u0644\u0628\u064a\u0627\u0646\u0627\u062a / Data Transfer",
            Foreground = HuaweiBrush("#E2E8F0"), FontWeight = FontWeights.SemiBold,
            FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center
        };
        root.Children.Add(header);

        // Connection instructions
        var instrBox = new Border
        {
            Background = HuaweiBrush("#17263D"), CornerRadius = new CornerRadius(6),
            BorderBrush = HuaweiBrush("#315A86"), BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10)
        };
        var instrStack = new StackPanel();
        instrStack.Children.Add(new TextBlock
        {
            Text = "\u0637\u0631\u064a\u0642\u0629 \u0627\u0644\u062a\u0648\u0635\u064a\u0644 / Connection Setup",
            Foreground = HuaweiBrush("#60A5FA"), FontWeight = FontWeights.SemiBold,
            FontSize = 13, Margin = new Thickness(0, 0, 0, 8)
        });

        var instrGrid = new Grid();
        instrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        instrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // iPhone instructions
        var iphoneInstr = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 4, 0)
        };
        var iphoneStack = new StackPanel();
        iphoneStack.Children.Add(new TextBlock
        {
            Text = "iPhone / iPad", Foreground = HuaweiBrush("#FFFFFF"),
            FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 0, 4)
        });
        iphoneStack.Children.Add(InstrStep("1. \u0648\u0635\u0651\u0644 \u0627\u0644\u0627\u064a\u0641\u0648\u0646 \u0628\u0643\u0627\u0628\u0644 USB"));
        iphoneStack.Children.Add(InstrStep("2. \u0627\u0636\u063a\u0637 '\u0648\u062b\u0648\u0642 / Trust' \u0639\u0644\u0649 \u0627\u0644\u0627\u064a\u0641\u0648\u0646"));
        iphoneStack.Children.Add(InstrStep("3. \u0627\u062f\u062e\u0644 \u0631\u0645\u0632 \u0627\u0644\u0642\u0641\u0644 \u0644\u0648 \u0637\u0644\u0628"));
        iphoneInstr.Child = iphoneStack;
        Grid.SetColumn(iphoneInstr, 0);
        instrGrid.Children.Add(iphoneInstr);

        // Android instructions
        var androidInstr = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(4, 0, 0, 0)
        };
        var androidStack = new StackPanel();
        androidStack.Children.Add(new TextBlock
        {
            Text = "Android", Foreground = HuaweiBrush("#FFFFFF"),
            FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 0, 4)
        });
        androidStack.Children.Add(InstrStep("1. \u0641\u0639\u0651\u0644 \u062a\u0635\u062d\u064a\u062d USB / USB Debugging"));
        androidStack.Children.Add(InstrStep("2. \u0627\u0644\u0625\u0639\u062f\u0627\u062f\u0627\u062a > \u062d\u0648\u0644 \u0627\u0644\u0647\u0627\u062a\u0641 > 7 \u0636\u063a\u0637\u0627\u062a"));
        androidStack.Children.Add(InstrStep("3. \u062e\u064a\u0627\u0631\u0627\u062a \u0627\u0644\u0645\u0637\u0648\u0631 > \u062a\u0635\u062d\u064a\u062d USB"));
        androidStack.Children.Add(InstrStep("4. \u0648\u0635\u0651\u0644 \u0648\u0627\u0636\u063a\u0637 '\u0627\u0644\u0633\u0645\u0627\u062d / Allow'"));
        androidInstr.Child = androidStack;
        Grid.SetColumn(androidInstr, 1);
        instrGrid.Children.Add(androidInstr);

        instrStack.Children.Add(instrGrid);
        instrBox.Child = instrStack;
        root.Children.Add(instrBox);

        // Source / Swap / Target device boxes
        var deviceRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        deviceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        deviceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50, GridUnitType.Pixel) });
        deviceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Source box
        sourceDeviceBox = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            BorderBrush = HuaweiBrush("#315A86"), BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var srcStack = new StackPanel();
        srcStack.Children.Add(new TextBlock
        {
            Text = "\u0627\u0644\u0645\u0635\u062f\u0631 / Source",
            Foreground = HuaweiBrush("#60A5FA"), FontWeight = FontWeights.SemiBold,
            FontSize = 12, Margin = new Thickness(0, 0, 0, 6)
        });
        sourceDeviceLabel = new TextBlock
        {
            Text = "\u062c\u0627\u0631\u064a \u0627\u0644\u0628\u062d\u062b... / Detecting...",
            Foreground = HuaweiBrush("#94A3B8"), FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        };
        srcStack.Children.Add(sourceDeviceLabel);
        sourceDeviceBox.Child = srcStack;
        Grid.SetColumn(sourceDeviceBox, 0);
        deviceRow.Children.Add(sourceDeviceBox);

        // Swap button
        var swapBtn = new Button
        {
            Content = "\u21C4",
            Width = 40, Height = 40, FontSize = 20, FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "\u0639\u0643\u0633 / Swap"
        };
        swapBtn.Click += SwapDevices_Click;
        Grid.SetColumn(swapBtn, 1);
        deviceRow.Children.Add(swapBtn);

        // Target box
        targetDeviceBox = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            BorderBrush = HuaweiBrush("#315A86"), BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var tgtStack = new StackPanel();
        tgtStack.Children.Add(new TextBlock
        {
            Text = "\u0627\u0644\u0647\u062f\u0641 / Target",
            Foreground = HuaweiBrush("#FbbF24"), FontWeight = FontWeights.SemiBold,
            FontSize = 12, Margin = new Thickness(0, 0, 0, 6)
        });
        targetDeviceLabel = new TextBlock
        {
            Text = "\u062c\u0627\u0631\u064a \u0627\u0644\u0628\u062d\u062b... / Detecting...",
            Foreground = HuaweiBrush("#94A3B8"), FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        };
        tgtStack.Children.Add(targetDeviceLabel);
        targetDeviceBox.Child = tgtStack;
        Grid.SetColumn(targetDeviceBox, 2);
        deviceRow.Children.Add(targetDeviceBox);

        root.Children.Add(deviceRow);

        // Refresh devices button
        var refreshBtn = new Button
        {
            Content = "\u0625\u0639\u0627\u062f\u0629 \u0641\u062d\u0635 \u0627\u0644\u0623\u062c\u0647\u0632\u0629 / Refresh Devices",
            Padding = new Thickness(14, 6, 14, 6), FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        };
        refreshBtn.Click += async (_, _) => await DetectTransferDevices();
        root.Children.Add(refreshBtn);

        // Data type checkboxes
        var dataBox = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10)
        };
        var dataStack = new StackPanel();
        dataStack.Children.Add(new TextBlock
        {
            Text = "\u0627\u062e\u062a\u0631 \u0627\u0644\u0628\u064a\u0627\u0646\u0627\u062a \u0644\u0644\u0646\u0642\u0644 / Select Data to Transfer",
            Foreground = HuaweiBrush("#60A5FA"), FontWeight = FontWeights.SemiBold,
            FontSize = 13, Margin = new Thickness(0, 0, 0, 8)
        });

        var checkGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        checkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        checkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int row = 0;

        void AddCheck(string key, string label, string desc, int col)
        {
            if (col == 0)
                checkGrid.RowDefinitions.Add(new RowDefinition());

            var panel = new StackPanel { Margin = new Thickness(0, 4, 8, 4) };
            var check = new CheckBox
            {
                IsChecked = true, Foreground = HuaweiBrush("#E2E8F0"),
                FontSize = 13, FontWeight = FontWeights.SemiBold,
                Content = label, Margin = new Thickness(0, 0, 0, 2)
            };
            panel.Children.Add(check);
            panel.Children.Add(new TextBlock
            {
                Text = desc, Foreground = HuaweiBrush("#94A3B8"),
                FontSize = 11, Margin = new Thickness(20, 0, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            Grid.SetRow(panel, row);
            Grid.SetColumn(panel, col);
            checkGrid.Children.Add(panel);
            transferChecks[key] = check;

            if (col == 1) row++;
        }

        AddCheck("photos", "\u0627\u0644\u0635\u0648\u0631 / Photos", "JPG, PNG, HEIC", 0);
        AddCheck("videos", "\u0627\u0644\u0641\u064a\u062f\u064a\u0648\u0647\u0627\u062a / Videos", "MP4, MOV", 1);
        row++;
        AddCheck("contacts", "\u062c\u0647\u0627\u062a \u0627\u0644\u0627\u062a\u0635\u0627\u0644 / Contacts", "vCard (.vcf)", 0);
        AddCheck("whatsapp", "\u0648\u0627\u062a\u0633\u0627\u0628 / WhatsApp", "Chat backups + media", 1);
        row++;
        AddCheck("music", "\u0627\u0644\u0645\u0648\u0633\u064a\u0642\u0649 / Music", "MP3, M4A", 0);
        AddCheck("documents", "\u0627\u0644\u0645\u0633\u062a\u0646\u062f\u0627\u062a / Documents", "PDF, DOC, etc.", 1);

        dataStack.Children.Add(checkGrid);
        dataBox.Child = dataStack;
        root.Children.Add(dataBox);

        // Status + progress
        transferStatus = new TextBlock
        {
            Text = "\u0648\u0635\u0651\u0644 \u0627\u0644\u062c\u0647\u0627\u0632\u064a\u0646 \u0648\u0627\u062e\u062a\u0631 \u0627\u0644\u0628\u064a\u0627\u0646\u0627\u062a \u062b\u0645 \u0627\u0636\u063a\u0637 '\u0628\u062f\u0621 \u0627\u0644\u0646\u0642\u0644'.",
            Foreground = HuaweiBrush("#94A3B8"), FontSize = 12,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        };
        root.Children.Add(transferStatus);

        transferProgress = new ProgressBar
        {
            Height = 6, Minimum = 0, Maximum = 100, Value = 0,
            Margin = new Thickness(0, 0, 0, 10),
            Background = HuaweiBrush("#304158"),
            Foreground = HuaweiBrush("#60A5FA"),
            Visibility = Visibility.Collapsed
        };
        root.Children.Add(transferProgress);

        // Start button
        transferStartBtn = new Button
        {
            Content = "\u0628\u062f\u0621 \u0627\u0644\u0646\u0642\u0644 / Start Transfer",
            Padding = new Thickness(20, 10, 20, 10),
            FontSize = 14, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        };
        transferStartBtn.Click += TransferStart_Click;
        root.Children.Add(transferStartBtn);

        // Auto-detect devices when panel loads
        _ = DetectTransferDevices();

        return root;
    }

    private static TextBlock InstrStep(string text)
    {
        return new TextBlock
        {
            Text = text, Foreground = System.Windows.Media.Brushes.LightGray,
            FontSize = 11.5, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap
        };
    }

    private async Task DetectTransferDevices()
    {
        var devices = new List<DetectedDevice>();

        // Detect iPhones
        var ideviceinfo = FindIdeviceTool("ideviceinfo");
        if (ideviceinfo != null)
        {
            var ideviceId = FindIdeviceTool("idevice_id");
            if (ideviceId != null)
            {
                var list = await RunToolOutput(ideviceId, "-l");
                foreach (var udid in list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (udid.Length < 10) continue;
                    var name = await RunToolOutput(ideviceinfo, "-u", udid, "-k", "DeviceName");
                    var model = await RunToolOutput(ideviceinfo, "-u", udid, "-k", "ProductType");
                    var label = string.IsNullOrWhiteSpace(name) ? $"iPhone ({udid[..8]}...)" : name.Trim();
                    if (!string.IsNullOrWhiteSpace(model)) label += $" [{model.Trim()}]";
                    devices.Add(new DetectedDevice("iPhone", udid.Trim(), label));
                }
            }
            else
            {
                var udid = await RunToolOutput(ideviceinfo, "-k", "UniqueDeviceID");
                if (!string.IsNullOrWhiteSpace(udid))
                {
                    var name = await RunToolOutput(ideviceinfo, "-k", "DeviceName");
                    var model = await RunToolOutput(ideviceinfo, "-k", "ProductType");
                    var label = string.IsNullOrWhiteSpace(name) ? $"iPhone ({udid.Trim()[..8]}...)" : name.Trim();
                    if (!string.IsNullOrWhiteSpace(model)) label += $" [{model.Trim()}]";
                    devices.Add(new DetectedDevice("iPhone", udid.Trim(), label));
                }
            }
        }

        // Detect Androids
        var adbDevices = await RunAdbOutput("devices", "-l");
        foreach (var line in adbDevices.Split('\n'))
        {
            if (!line.Contains("device") || line.StartsWith("List") || line.Contains("offline") || line.Contains("unauthorized"))
                continue;
            var parts = line.Split('\t', ' ');
            var serial = parts[0].Trim();
            if (serial.Length < 3) continue;

            var modelStr = await RunAdbOutput("-s", serial, "shell", "getprop", "ro.product.model");
            var brandStr = await RunAdbOutput("-s", serial, "shell", "getprop", "ro.product.brand");
            var label = !string.IsNullOrWhiteSpace(brandStr) && !string.IsNullOrWhiteSpace(modelStr)
                ? $"{brandStr.Trim()} {modelStr.Trim()}"
                : $"Android ({serial})";
            devices.Add(new DetectedDevice("Android", serial, label));
        }

        // Assign source and target
        if (devices.Count >= 2)
        {
            transferSource = devices[0];
            transferTarget = devices[1];
        }
        else if (devices.Count == 1)
        {
            transferSource = devices[0];
            transferTarget = null;
        }
        else
        {
            transferSource = null;
            transferTarget = null;
        }

        UpdateDeviceLabels();
    }

    private void UpdateDeviceLabels()
    {
        if (sourceDeviceLabel != null)
        {
            if (transferSource != null)
            {
                sourceDeviceLabel.Text = $"\u25CF {transferSource.Name}";
                sourceDeviceLabel.Foreground = HuaweiBrush(transferSource.Type == "iPhone" ? "#86EFAC" : "#60A5FA");
            }
            else
            {
                sourceDeviceLabel.Text = "\u0644\u0627 \u064a\u0648\u062c\u062f \u062c\u0647\u0627\u0632 / No device";
                sourceDeviceLabel.Foreground = HuaweiBrush("#F87171");
            }
        }

        if (targetDeviceLabel != null)
        {
            if (transferTarget != null)
            {
                targetDeviceLabel.Text = $"\u25CF {transferTarget.Name}";
                targetDeviceLabel.Foreground = HuaweiBrush(transferTarget.Type == "iPhone" ? "#86EFAC" : "#60A5FA");
            }
            else
            {
                targetDeviceLabel.Text = "\u0644\u0627 \u064a\u0648\u062c\u062f \u062c\u0647\u0627\u0632 / No device";
                targetDeviceLabel.Foreground = HuaweiBrush("#F87171");
            }
        }

        if (sourceDeviceBox != null)
            sourceDeviceBox.BorderBrush = HuaweiBrush(transferSource != null ? "#315A86" : "#7F1D1D");
        if (targetDeviceBox != null)
            targetDeviceBox.BorderBrush = HuaweiBrush(transferTarget != null ? "#315A86" : "#7F1D1D");
    }

    private void SwapDevices_Click(object sender, RoutedEventArgs e)
    {
        (transferSource, transferTarget) = (transferTarget, transferSource);
        UpdateDeviceLabels();
    }

    private async void TransferStart_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        if (transferSource == null || transferTarget == null)
        {
            MessageBox.Show(this,
                "\u0648\u0635\u0651\u0644 \u0627\u0644\u062c\u0647\u0627\u0632\u064a\u0646 \u0623\u0648\u0644\u0627\u064b \u062b\u0645 \u0627\u0636\u063a\u0637 '\u0625\u0639\u0627\u062f\u0629 \u0641\u062d\u0635'.\nConnect both devices first, then press Refresh.",
                "Data Transfer", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var selected = transferChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "\u0627\u062e\u062a\u0631 \u0646\u0648\u0639 \u0628\u064a\u0627\u0646\u0627\u062a \u0648\u0627\u062d\u062f \u0639\u0644\u0649 \u0627\u0644\u0623\u0642\u0644.\nSelect at least one data type.",
                "Data Transfer", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dirLabel = $"{transferSource.Name} \u2192 {transferTarget.Name}";
        if (MessageBox.Show(this,
            $"\u0646\u0642\u0644 {selected.Count} \u0623\u0646\u0648\u0627\u0639 \u0628\u064a\u0627\u0646\u0627\u062a:\n{dirLabel}\n\nTransfer {selected.Count} data type(s):\n{dirLabel}",
            "Data Transfer", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        ResetOperationLog();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed = false;
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        transferStartBtn!.IsEnabled = false;
        transferProgress!.Visibility = Visibility.Visible;
        transferProgress.Value = 0;
        BeginCancellableOperation(cancel, "Data Transfer");

        try
        {
            var src = transferSource;
            var tgt = transferTarget;

            if (src.Type == "iPhone" && tgt.Type == "iPhone")
                completed = await TransferIPhoneToIPhone(src, tgt, selected, cancel.Token);
            else if (src.Type == "iPhone" && tgt.Type == "Android")
                completed = await TransferIPhoneToAndroid(src, tgt, selected, cancel.Token);
            else if (src.Type == "Android" && tgt.Type == "iPhone")
                completed = await TransferAndroidToIPhone(src, tgt, selected, cancel.Token);
            else if (src.Type == "Android" && tgt.Type == "Android")
                completed = await TransferAndroidToAndroid(src, tgt, selected, cancel.Token);
        }
        catch (OperationCanceledException) { Log.AppendText("[Transfer] Cancelled.\n"); }
        catch (Exception ex) { Log.AppendText($"[Transfer] Error: {ex.Message}\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            transferStartBtn.IsEnabled = true;
            transferProgress.Visibility = Visibility.Collapsed;
            Log.ScrollToEnd();
            if (transferStatus != null)
                transferStatus.Text = completed
                    ? "\u0627\u0644\u0646\u0642\u0644 \u062a\u0645 \u0628\u0646\u062c\u0627\u062d! / Transfer complete!"
                    : "\u0641\u0634\u0644 \u0627\u0644\u0646\u0642\u0644 \u0623\u0648 \u062a\u0645 \u0625\u0644\u063a\u0627\u0624\u0647.";
        }
    }

    private async Task<bool> TransferIPhoneToAndroid(DetectedDevice src, DetectedDevice tgt, List<string> types, CancellationToken ct)
    {
        Log.AppendText($"[Transfer] {src.Name} \u2192 {tgt.Name}\n");
        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(tempDir);

        int totalSteps = types.Count * 2;
        int currentStep = 0;

        try
        {
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                Directory.CreateDirectory(typeDir);

                SetTransferStatus($"\u062c\u0627\u0631\u064a \u0627\u0633\u062a\u062e\u0631\u0627\u062c {type} \u0645\u0646 iPhone...");
                Log.AppendText($"[Transfer] Extracting {type} from iPhone...\n");

                switch (type)
                {
                    case "photos": case "videos": case "music": case "documents":
                        await ExtractIPhoneMedia(typeDir, type, ct);
                        break;
                    case "contacts":
                        await ExtractIPhoneContacts(typeDir, ct);
                        break;
                    case "whatsapp":
                        await ExtractIPhoneWhatsApp(typeDir, ct);
                        break;
                }

                var fileCount = Directory.Exists(typeDir) ? Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length : 0;
                Log.AppendText($"[Transfer] Extracted {fileCount} {type} files.\n");
            }

            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                if (!Directory.Exists(typeDir) || Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length == 0)
                    continue;

                await PushToAndroid(tgt.Id, typeDir, type, ct);
            }

            SetTransferStatus("\u0627\u0644\u0646\u0642\u0644 \u062a\u0645 \u0628\u0646\u062c\u0627\u062d! / Transfer complete!");
            return true;
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private async Task<bool> TransferAndroidToIPhone(DetectedDevice src, DetectedDevice tgt, List<string> types, CancellationToken ct)
    {
        Log.AppendText($"[Transfer] {src.Name} \u2192 {tgt.Name}\n");
        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(tempDir);

        int totalSteps = types.Count * 2;
        int currentStep = 0;

        try
        {
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                Directory.CreateDirectory(typeDir);

                SetTransferStatus($"\u062c\u0627\u0631\u064a \u0633\u062d\u0628 {type} \u0645\u0646 Android...");
                await PullFromAndroid(src.Id, typeDir, type, ct);
            }

            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                if (!Directory.Exists(typeDir) || Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length == 0)
                    continue;

                SetTransferStatus($"\u062c\u0627\u0631\u064a \u0646\u0642\u0644 {type} \u0644\u0644\u0627\u064a\u0641\u0648\u0646...");
                await PushToIPhone(typeDir, type, ct);
            }

            SetTransferStatus("\u0627\u0644\u0646\u0642\u0644 \u062a\u0645! / Transfer complete!");
            return true;
        }
        finally { }
    }

    private async Task<bool> TransferAndroidToAndroid(DetectedDevice src, DetectedDevice tgt, List<string> types, CancellationToken ct)
    {
        Log.AppendText($"[Transfer] {src.Name} \u2192 {tgt.Name}\n");
        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(tempDir);

        int totalSteps = types.Count * 2;
        int currentStep = 0;

        try
        {
            // Pull from source Android
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                Directory.CreateDirectory(typeDir);

                SetTransferStatus($"\u062c\u0627\u0631\u064a \u0633\u062d\u0628 {type} \u0645\u0646 {src.Name}...");
                await PullFromAndroid(src.Id, typeDir, type, ct);
            }

            // Push to target Android
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                if (!Directory.Exists(typeDir) || Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length == 0)
                    continue;

                await PushToAndroid(tgt.Id, typeDir, type, ct);
            }

            SetTransferStatus("\u0627\u0644\u0646\u0642\u0644 \u062a\u0645 \u0628\u0646\u062c\u0627\u062d! / Transfer complete!");
            return true;
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private async Task<bool> TransferIPhoneToIPhone(DetectedDevice src, DetectedDevice tgt, List<string> types, CancellationToken ct)
    {
        Log.AppendText($"[Transfer] {src.Name} \u2192 {tgt.Name}\n");

        var backupTool = FindIdeviceTool("idevicebackup2");
        if (backupTool == null)
        {
            Log.AppendText("[Transfer] idevicebackup2 not found.\n");
            SetTransferStatus("idevicebackup2 \u063a\u064a\u0631 \u0645\u0648\u062c\u0648\u062f.");
            return false;
        }

        var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_i2i_backup_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(backupDir);

        // Backup source
        SetTransferStatus($"\u062c\u0627\u0631\u064a \u0639\u0645\u0644 \u0646\u0633\u062e\u0629 \u0627\u062d\u062a\u064a\u0627\u0637\u064a\u0629 \u0645\u0646 {src.Name}...");
        Log.AppendText("[Transfer] Creating full backup...\n");
        UpdateTransferProgress(1, 3);

        var bInfo = new ProcessStartInfo(backupTool)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        bInfo.ArgumentList.Add("-u");
        bInfo.ArgumentList.Add(src.Id);
        bInfo.ArgumentList.Add("backup");
        bInfo.ArgumentList.Add("--full");
        bInfo.ArgumentList.Add(backupDir);

        using (var bp = Process.Start(bInfo))
        {
            if (bp != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
                try { await bp.WaitForExitAsync(linked.Token); }
                catch { try { bp.Kill(); } catch { } }
                if (bp.ExitCode != 0)
                {
                    var err = await bp.StandardError.ReadToEndAsync();
                    Log.AppendText($"[Transfer] Backup failed: {err}\n");
                    return false;
                }
            }
        }

        Log.AppendText("[Transfer] Backup complete. Restoring...\n");
        UpdateTransferProgress(2, 3);
        SetTransferStatus($"\u062c\u0627\u0631\u064a \u0627\u0633\u062a\u0639\u0627\u062f\u0629 \u0627\u0644\u0628\u064a\u0627\u0646\u0627\u062a \u0639\u0644\u0649 {tgt.Name}...");

        var rInfo = new ProcessStartInfo(backupTool)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        rInfo.ArgumentList.Add("-u");
        rInfo.ArgumentList.Add(tgt.Id);
        rInfo.ArgumentList.Add("restore");
        rInfo.ArgumentList.Add("--system");
        rInfo.ArgumentList.Add("--reboot");
        rInfo.ArgumentList.Add(backupDir);

        using (var rp = Process.Start(rInfo))
        {
            if (rp != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
                try { await rp.WaitForExitAsync(linked.Token); }
                catch { try { rp.Kill(); } catch { } }
                if (rp.ExitCode != 0)
                {
                    Log.AppendText("[Transfer] Restore failed.\n");
                    return false;
                }
            }
        }

        UpdateTransferProgress(3, 3);
        Log.AppendText("[Transfer] iPhone \u2192 iPhone complete! Target will reboot.\n");
        SetTransferStatus("\u062a\u0645 \u0627\u0644\u0646\u0642\u0644 \u0628\u0646\u062c\u0627\u062d! / Transfer complete!");
        return true;
    }

    // Shared: pull data from an Android device to local temp folder
    private async Task PullFromAndroid(string serial, string typeDir, string type, CancellationToken ct)
    {
        Log.AppendText($"[Transfer] Pulling {type} from Android ({serial})...\n");

        if (type == "contacts")
        {
            // Export contacts as vCard via storage
            await RunAdbOutput("-s", serial, "shell",
                "content", "query", "--uri", "content://com.android.contacts/contacts",
                "--projection", "display_name");
            var vcfPath = System.IO.Path.Combine(typeDir, "contacts.vcf");
            await RunAdbOutput("-s", serial, "pull", "/sdcard/Download/contacts_export.vcf", vcfPath);
        }
        else
        {
            string[] paths = type switch
            {
                "photos" => ["/sdcard/DCIM/Camera/"],
                "videos" => ["/sdcard/DCIM/Camera/"],
                "whatsapp" => ["/sdcard/Android/media/com.whatsapp/WhatsApp/", "/sdcard/WhatsApp/"],
                "music" => ["/sdcard/Music/"],
                "documents" => ["/sdcard/Documents/", "/sdcard/Download/"],
                _ => []
            };

            foreach (var path in paths)
                await RunAdbOutput("-s", serial, "pull", path, typeDir);
        }

        var count = Directory.Exists(typeDir) ? Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length : 0;
        Log.AppendText($"[Transfer] Pulled {count} {type} files.\n");
    }

    // Shared: push data to an Android device with auto-install
    private async Task PushToAndroid(string serial, string typeDir, string type, CancellationToken ct)
    {
        string dest = type switch
        {
            "photos" => "/sdcard/DCIM/Transfer/",
            "videos" => "/sdcard/DCIM/Transfer/",
            "contacts" => "/sdcard/Download/",
            "whatsapp" => "/sdcard/Download/WhatsApp_Backup/",
            "music" => "/sdcard/Music/Transfer/",
            "documents" => "/sdcard/Download/Transfer/",
            _ => "/sdcard/Download/"
        };

        SetTransferStatus($"\u062c\u0627\u0631\u064a \u0646\u0642\u0644 {type} \u0644\u0644\u0627\u0646\u062f\u0631\u0648\u064a\u062f...");
        Log.AppendText($"[Transfer] Pushing {type} to Android ({dest})...\n");

        await RunAdbOutput("-s", serial, "shell", "mkdir", "-p", dest);

        foreach (var file in Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            await RunAdbOutput("-s", serial, "push", file, dest + System.IO.Path.GetFileName(file));
        }

        // Auto-install: media scan for gallery
        if (type is "photos" or "videos" or "music")
        {
            await RunAdbOutput("-s", serial, "shell",
                "am", "broadcast", "-a", "android.intent.action.MEDIA_SCANNER_SCAN_FILE",
                "-d", $"file://{dest}");
            await RunAdbOutput("-s", serial, "shell",
                "am", "broadcast", "-a", "android.intent.action.MEDIA_MOUNTED",
                "--ez", "read-only", "false", "-d", "file:///sdcard");
        }

        // Auto-install: import contacts
        if (type == "contacts")
        {
            foreach (var vcf in Directory.GetFiles(typeDir, "*.vcf"))
            {
                var destVcf = dest + System.IO.Path.GetFileName(vcf);
                await RunAdbOutput("-s", serial, "shell",
                    "am", "start", "-a", "android.intent.action.VIEW",
                    "-d", $"file://{destVcf}", "-t", "text/x-vcard");
            }
        }

        Log.AppendText($"[Transfer] {type} \u062a\u0645 \u0646\u0642\u0644\u0647 \u0648\u062a\u062b\u0628\u064a\u062a\u0647.\n");
    }

    // Shared: push to iPhone via AFC
    private async Task PushToIPhone(string typeDir, string type, CancellationToken ct)
    {
        Log.AppendText($"[Transfer] Pushing {type} to iPhone...\n");

        var ifuse = FindIdeviceTool("ifuse");
        if (ifuse != null && type is "photos" or "videos" or "music" or "documents")
        {
            var mountPoint = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_iphone_mount");
            Directory.CreateDirectory(mountPoint);
            var mountInfo = new ProcessStartInfo(ifuse)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            mountInfo.ArgumentList.Add("--documents");
            mountInfo.ArgumentList.Add(mountPoint);
            using var mp = Process.Start(mountInfo);
            if (mp != null)
            {
                await mp.WaitForExitAsync(ct);
                if (mp.ExitCode == 0)
                {
                    foreach (var file in Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories))
                    {
                        var dest = System.IO.Path.Combine(mountPoint, System.IO.Path.GetFileName(file));
                        File.Copy(file, dest, true);
                    }
                    Log.AppendText($"[Transfer] {type} copied to iPhone via AFC.\n");
                    return;
                }
            }
        }

        Log.AppendText($"[Transfer] {type} files saved locally. Import via iTunes/Finder.\n");
    }

    private async Task ExtractIPhoneMedia(string destDir, string type, CancellationToken ct)
    {
        var ifuse = FindIdeviceTool("ifuse");
        if (ifuse != null)
        {
            var mountPoint = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_iphone_media");
            Directory.CreateDirectory(mountPoint);
            var info = new ProcessStartInfo(ifuse)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.ArgumentList.Add(mountPoint);
            using var p = Process.Start(info);
            if (p != null)
            {
                await p.WaitForExitAsync(ct);
                if (p.ExitCode == 0)
                {
                    string searchDir = type switch
                    {
                        "photos" => System.IO.Path.Combine(mountPoint, "DCIM"),
                        "videos" => System.IO.Path.Combine(mountPoint, "DCIM"),
                        "music" => System.IO.Path.Combine(mountPoint, "iTunes_Control", "Music"),
                        "documents" => mountPoint,
                        _ => mountPoint
                    };

                    if (Directory.Exists(searchDir))
                    {
                        string[] extensions = type switch
                        {
                            "photos" => ["*.jpg", "*.jpeg", "*.png", "*.heic"],
                            "videos" => ["*.mp4", "*.mov", "*.m4v"],
                            "music" => ["*.mp3", "*.m4a", "*.aac"],
                            "documents" => ["*.pdf", "*.doc", "*.docx", "*.txt"],
                            _ => ["*.*"]
                        };

                        foreach (var ext in extensions)
                            foreach (var file in Directory.GetFiles(searchDir, ext, SearchOption.AllDirectories).Take(500))
                            {
                                ct.ThrowIfCancellationRequested();
                                File.Copy(file, System.IO.Path.Combine(destDir, System.IO.Path.GetFileName(file)), true);
                            }
                    }
                    return;
                }
            }
        }

        var backupTool = FindIdeviceTool("idevicebackup2");
        if (backupTool == null) return;

        Log.AppendText($"[Transfer] Using backup for {type}...\n");
        var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_backup");
        Directory.CreateDirectory(backupDir);
        var bInfo = new ProcessStartInfo(backupTool)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        bInfo.ArgumentList.Add("backup");
        bInfo.ArgumentList.Add("--full");
        bInfo.ArgumentList.Add(backupDir);
        using var bp = Process.Start(bInfo);
        if (bp != null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
            try { await bp.WaitForExitAsync(linked.Token); }
            catch { try { bp.Kill(); } catch { } }
        }
    }

    private async Task ExtractIPhoneContacts(string destDir, CancellationToken ct)
    {
        var backupTool = FindIdeviceTool("idevicebackup2");
        if (backupTool == null) return;

        var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_backup");
        if (!Directory.Exists(backupDir))
        {
            Directory.CreateDirectory(backupDir);
            var info = new ProcessStartInfo(backupTool)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.ArgumentList.Add("backup");
            info.ArgumentList.Add("--full");
            info.ArgumentList.Add(backupDir);
            using var p = Process.Start(info);
            if (p != null)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(10));
                try { await p.WaitForExitAsync(timeout.Token); }
                catch { try { p.Kill(); } catch { } }
            }
        }

        var deviceDir = Directory.GetDirectories(backupDir).FirstOrDefault();
        if (deviceDir == null) return;

        var contacts = ReadContactsFromBackup(deviceDir);
        if (contacts.Count > 0)
        {
            var vcfPath = System.IO.Path.Combine(destDir, "contacts.vcf");
            using var writer = new StreamWriter(vcfPath);
            foreach (var c in contacts)
            {
                writer.WriteLine("BEGIN:VCARD");
                writer.WriteLine("VERSION:3.0");
                writer.WriteLine($"FN:{c.GetValueOrDefault("name", "Unknown")}");
                if (c.TryGetValue("phone", out var phone) && !string.IsNullOrEmpty(phone))
                    writer.WriteLine($"TEL:{phone}");
                if (c.TryGetValue("email", out var email) && !string.IsNullOrEmpty(email))
                    writer.WriteLine($"EMAIL:{email}");
                writer.WriteLine("END:VCARD");
            }
            Log.AppendText($"[Transfer] Exported {contacts.Count} contacts.\n");
        }
    }

    private async Task ExtractIPhoneWhatsApp(string destDir, CancellationToken ct)
    {
        var backupTool = FindIdeviceTool("idevicebackup2");
        if (backupTool == null) return;

        var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_backup");
        if (!Directory.Exists(backupDir))
        {
            Directory.CreateDirectory(backupDir);
            var info = new ProcessStartInfo(backupTool)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.ArgumentList.Add("backup");
            info.ArgumentList.Add("--full");
            info.ArgumentList.Add(backupDir);
            using var p = Process.Start(info);
            if (p != null)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(10));
                try { await p.WaitForExitAsync(timeout.Token); }
                catch { try { p.Kill(); } catch { } }
            }
        }

        var deviceDir = Directory.GetDirectories(backupDir).FirstOrDefault();
        if (deviceDir != null)
        {
            var waHash = "7c7fba66680ef796b916b067077cc246adacf01d";
            var waPath = System.IO.Path.Combine(deviceDir, waHash[..2], waHash);
            if (File.Exists(waPath))
            {
                File.Copy(waPath, System.IO.Path.Combine(destDir, "ChatStorage.sqlite"), true);
                Log.AppendText("[Transfer] WhatsApp database extracted.\n");
            }
        }
    }

    private async Task<string> RunAdbOutput(params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo("adb")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            if (process == null) return "";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(timeout.Token);
            return (await process.StandardOutput.ReadToEndAsync()).Trim();
        }
        catch { return ""; }
    }

    private void SetTransferStatus(string text)
    {
        if (transferStatus != null)
            transferStatus.Text = text;
    }

    private void UpdateTransferProgress(int current, int total)
    {
        if (transferProgress != null)
            transferProgress.Value = (double)current / total * 100;
    }
}
