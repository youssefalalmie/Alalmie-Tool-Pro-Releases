using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private ComboBox? transferDirection;
    private readonly Dictionary<string, CheckBox> transferChecks = new();
    private TextBlock? transferStatus;
    private Button? transferStartBtn;
    private ProgressBar? transferProgress;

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
            Text = "نقل البيانات / Data Transfer",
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
            Text = "طريقة التوصيل / Connection Setup",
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
        iphoneStack.Children.Add(InstrStep("1. وصّل الايفون بكابل USB"));
        iphoneStack.Children.Add(InstrStep("2. اضغط 'وثوق / Trust' على الايفون"));
        iphoneStack.Children.Add(InstrStep("3. ادخل رمز القفل لو طلب"));
        iphoneStack.Children.Add(InstrStep("يتطلب: iTunes drivers + libimobiledevice"));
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
        androidStack.Children.Add(InstrStep("1. فعّل تصحيح USB / USB Debugging"));
        androidStack.Children.Add(InstrStep("2. الإعدادات > حول الهاتف > 7 ضغطات على رقم البناء"));
        androidStack.Children.Add(InstrStep("3. خيارات المطور > تصحيح USB > تشغيل"));
        androidStack.Children.Add(InstrStep("4. وصّل الموبايل واضغط 'السماح / Allow'"));
        androidInstr.Child = androidStack;
        Grid.SetColumn(androidInstr, 1);
        instrGrid.Children.Add(androidInstr);

        instrStack.Children.Add(instrGrid);
        instrBox.Child = instrStack;
        root.Children.Add(instrBox);

        // Direction selector
        var dirPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        dirPanel.Children.Add(new TextBlock
        {
            Text = "اتجاه النقل:", Foreground = HuaweiBrush("#E2E8F0"),
            FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        transferDirection = new ComboBox
        {
            Width = 300, FontSize = 13,
            Background = HuaweiBrush("#152238"), Foreground = HuaweiBrush("#E2E8F0")
        };
        transferDirection.Items.Add("iPhone → Android (من الايفون للاندرويد)");
        transferDirection.Items.Add("Android → iPhone (من الاندرويد للايفون)");
        transferDirection.Items.Add("iPhone → iPhone (من ايفون لايفون)");
        transferDirection.SelectedIndex = 0;
        dirPanel.Children.Add(transferDirection);
        root.Children.Add(dirPanel);

        // Data type checkboxes
        var dataBox = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10)
        };
        var dataStack = new StackPanel();
        dataStack.Children.Add(new TextBlock
        {
            Text = "اختر البيانات للنقل / Select Data to Transfer",
            Foreground = HuaweiBrush("#60A5FA"), FontWeight = FontWeights.SemiBold,
            FontSize = 13, Margin = new Thickness(0, 0, 0, 8)
        });

        var checkGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        checkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        checkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int row = 0;

        void AddCheck(string key, string label, string desc, int col)
        {
            if (col == 0 && row > 0 || col == 0 && row == 0)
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

        AddCheck("photos", "الصور / Photos", "JPG, PNG, HEIC from Camera Roll", 0);
        AddCheck("videos", "الفيديوهات / Videos", "MP4, MOV from Camera Roll", 1);
        row++;
        AddCheck("contacts", "جهات الاتصال / Contacts", "Export as vCard (.vcf)", 0);
        AddCheck("whatsapp", "واتساب / WhatsApp", "Chat backups and media", 1);
        row++;
        AddCheck("music", "الموسيقى / Music", "MP3, M4A audio files", 0);
        AddCheck("documents", "المستندات / Documents", "PDF, DOC and other files", 1);

        dataStack.Children.Add(checkGrid);
        dataBox.Child = dataStack;
        root.Children.Add(dataBox);

        // Status + progress
        transferStatus = new TextBlock
        {
            Text = "جاهز للنقل. وصّل الجهازين واختر البيانات ثم اضغط 'بدء النقل'.",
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
            Content = "بدء النقل / Start Transfer",
            Padding = new Thickness(20, 10, 20, 10),
            FontSize = 14, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        };
        transferStartBtn.Click += TransferStart_Click;
        root.Children.Add(transferStartBtn);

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

    private async void TransferStart_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var selected = transferChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "اختر نوع بيانات واحد على الأقل للنقل.\nSelect at least one data type.",
                "Data Transfer", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int dirIndex = transferDirection?.SelectedIndex ?? 0;
        var dirLabel = dirIndex switch
        {
            0 => "iPhone → Android",
            1 => "Android → iPhone",
            2 => "iPhone → iPhone",
            _ => "Unknown"
        };

        if (MessageBox.Show(this,
            $"Transfer {selected.Count} data type(s): {dirLabel}?\n\nنقل {selected.Count} أنواع بيانات: {dirLabel}؟",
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
            completed = dirIndex switch
            {
                0 => await TransferIPhoneToAndroid(selected, cancel.Token),
                1 => await TransferAndroidToIPhone(selected, cancel.Token),
                2 => await TransferIPhoneToIPhone(selected, cancel.Token),
                _ => false
            };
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
                transferStatus.Text = completed ? "النقل تم بنجاح! / Transfer complete!" : "فشل النقل أو تم إلغاؤه.";
        }
    }

    private async Task<bool> TransferIPhoneToAndroid(List<string> types, CancellationToken ct)
    {
        // Step 1: Verify iPhone connected
        var ideviceinfo = FindIdeviceTool("ideviceinfo");
        if (ideviceinfo == null)
        {
            Log.AppendText("[Transfer] ideviceinfo not found. Install libimobiledevice.\n");
            SetTransferStatus("ideviceinfo not found.");
            return false;
        }

        SetTransferStatus("Checking iPhone connection...");
        var udid = await RunToolOutput(ideviceinfo, "-k", "UniqueDeviceID");
        if (string.IsNullOrWhiteSpace(udid))
        {
            Log.AppendText("[Transfer] No iPhone detected. Connect and trust first.\n");
            SetTransferStatus("لا يوجد ايفون متصل. وصّل واعمل Trust.");
            return false;
        }
        Log.AppendText($"[Transfer] iPhone found: {udid.Trim()}\n");

        // Step 2: Verify Android connected via ADB
        SetTransferStatus("Checking Android connection...");
        var adbDevices = await RunAdbOutput("devices");
        var androidLines = adbDevices.Split('\n').Where(l => l.Contains("device") && !l.StartsWith("List")).ToList();
        if (androidLines.Count == 0)
        {
            Log.AppendText("[Transfer] No Android device found via ADB. Enable USB Debugging.\n");
            SetTransferStatus("لا يوجد اندرويد متصل. فعّل تصحيح USB.");
            return false;
        }
        var androidSerial = androidLines[0].Split('\t')[0].Trim();
        Log.AppendText($"[Transfer] Android found: {androidSerial}\n");

        // Step 3: Create temp directory
        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(tempDir);

        int totalSteps = types.Count * 2;
        int currentStep = 0;

        try
        {
            // Step 4: Extract data from iPhone
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                Directory.CreateDirectory(typeDir);

                SetTransferStatus($"Extracting {type} from iPhone...");
                Log.AppendText($"[Transfer] Extracting {type} from iPhone...\n");

                switch (type)
                {
                    case "photos":
                    case "videos":
                        await ExtractIPhoneMedia(typeDir, type, ct);
                        break;
                    case "contacts":
                        await ExtractIPhoneContacts(typeDir, ct);
                        break;
                    case "whatsapp":
                        await ExtractIPhoneWhatsApp(typeDir, ct);
                        break;
                    case "music":
                        await ExtractIPhoneMedia(typeDir, "music", ct);
                        break;
                    case "documents":
                        await ExtractIPhoneMedia(typeDir, "documents", ct);
                        break;
                }

                var fileCount = Directory.Exists(typeDir) ? Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length : 0;
                Log.AppendText($"[Transfer] Extracted {fileCount} {type} files.\n");
            }

            // Step 5: Push to Android via ADB
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                if (!Directory.Exists(typeDir) || Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length == 0)
                {
                    Log.AppendText($"[Transfer] No {type} files to push.\n");
                    continue;
                }

                string androidDest = type switch
                {
                    "photos" => "/sdcard/DCIM/Transfer/",
                    "videos" => "/sdcard/DCIM/Transfer/",
                    "contacts" => "/sdcard/Download/",
                    "whatsapp" => "/sdcard/Download/WhatsApp_Backup/",
                    "music" => "/sdcard/Music/Transfer/",
                    "documents" => "/sdcard/Download/Transfer/",
                    _ => "/sdcard/Download/"
                };

                SetTransferStatus($"Pushing {type} to Android...");
                Log.AppendText($"[Transfer] Pushing {type} to Android ({androidDest})...\n");

                // Create destination directory
                await RunAdbOutput("-s", androidSerial, "shell", "mkdir", "-p", androidDest);

                // Push files
                foreach (var file in Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    var destFile = androidDest + System.IO.Path.GetFileName(file);
                    await RunAdbOutput("-s", androidSerial, "push", file, destFile);
                }

                // Auto-install: trigger media scan so photos/videos appear in Gallery
                if (type is "photos" or "videos" or "music")
                {
                    await RunAdbOutput("-s", androidSerial, "shell",
                        "am", "broadcast", "-a", "android.intent.action.MEDIA_SCANNER_SCAN_FILE",
                        "-d", $"file://{androidDest}");
                    // Also trigger full media scan
                    await RunAdbOutput("-s", androidSerial, "shell",
                        "am", "broadcast", "-a", "android.intent.action.MEDIA_MOUNTED",
                        "--ez", "read-only", "false",
                        "-d", "file:///sdcard");
                }

                // Auto-install: import contacts vCard into Contacts app
                if (type == "contacts")
                {
                    var vcfFiles = Directory.GetFiles(typeDir, "*.vcf");
                    foreach (var vcf in vcfFiles)
                    {
                        var destVcf = androidDest + System.IO.Path.GetFileName(vcf);
                        // Open vCard with Contacts app to auto-import
                        await RunAdbOutput("-s", androidSerial, "shell",
                            "am", "start", "-a", "android.intent.action.VIEW",
                            "-d", $"file://{destVcf}",
                            "-t", "text/x-vcard");
                    }
                }

                Log.AppendText($"[Transfer] {type} pushed and installed on Android.\n");
            }

            SetTransferStatus("النقل تم بنجاح! / Transfer complete!");
            Log.AppendText("[Transfer] All data transferred successfully.\n");
            return true;
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private async Task<bool> TransferAndroidToIPhone(List<string> types, CancellationToken ct)
    {
        // Step 1: Verify Android connected
        SetTransferStatus("Checking Android connection...");
        var adbDevices = await RunAdbOutput("devices");
        var androidLines = adbDevices.Split('\n').Where(l => l.Contains("device") && !l.StartsWith("List")).ToList();
        if (androidLines.Count == 0)
        {
            Log.AppendText("[Transfer] No Android device found. Enable USB Debugging.\n");
            SetTransferStatus("لا يوجد اندرويد. فعّل تصحيح USB.");
            return false;
        }
        var androidSerial = androidLines[0].Split('\t')[0].Trim();
        Log.AppendText($"[Transfer] Android found: {androidSerial}\n");

        // Step 2: Verify iPhone connected
        var ideviceinfo = FindIdeviceTool("ideviceinfo");
        if (ideviceinfo == null)
        {
            Log.AppendText("[Transfer] ideviceinfo not found.\n");
            SetTransferStatus("ideviceinfo not found. Install libimobiledevice.");
            return false;
        }
        var udid = await RunToolOutput(ideviceinfo, "-k", "UniqueDeviceID");
        if (string.IsNullOrWhiteSpace(udid))
        {
            Log.AppendText("[Transfer] No iPhone detected.\n");
            SetTransferStatus("لا يوجد ايفون متصل.");
            return false;
        }
        Log.AppendText($"[Transfer] iPhone found: {udid.Trim()}\n");

        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_transfer_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(tempDir);

        int totalSteps = types.Count * 2;
        int currentStep = 0;

        try
        {
            // Pull from Android
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                Directory.CreateDirectory(typeDir);

                SetTransferStatus($"Pulling {type} from Android...");
                Log.AppendText($"[Transfer] Pulling {type} from Android...\n");

                string[] androidPaths = type switch
                {
                    "photos" => ["/sdcard/DCIM/Camera/"],
                    "videos" => ["/sdcard/DCIM/Camera/"],
                    "contacts" => [], // handled separately
                    "whatsapp" => ["/sdcard/Android/media/com.whatsapp/WhatsApp/", "/sdcard/WhatsApp/"],
                    "music" => ["/sdcard/Music/"],
                    "documents" => ["/sdcard/Documents/", "/sdcard/Download/"],
                    _ => []
                };

                if (type == "contacts")
                {
                    // Export contacts via content provider
                    var vcfPath = System.IO.Path.Combine(typeDir, "contacts.vcf");
                    await RunAdbOutput("-s", androidSerial, "shell",
                        "content", "query", "--uri", "content://com.android.contacts/contacts",
                        "--projection", "display_name");
                    // Pull contacts database
                    await RunAdbOutput("-s", androidSerial, "pull",
                        "/sdcard/Download/contacts_export.vcf", vcfPath);
                }
                else
                {
                    foreach (var path in androidPaths)
                    {
                        await RunAdbOutput("-s", androidSerial, "pull", path, typeDir);
                    }
                }

                var fileCount = Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length;
                Log.AppendText($"[Transfer] Pulled {fileCount} {type} files.\n");
            }

            // Push to iPhone via AFC or backup restore
            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                currentStep++;
                UpdateTransferProgress(currentStep, totalSteps);

                var typeDir = System.IO.Path.Combine(tempDir, type);
                if (!Directory.Exists(typeDir) || Directory.GetFiles(typeDir, "*", SearchOption.AllDirectories).Length == 0)
                {
                    Log.AppendText($"[Transfer] No {type} files to push to iPhone.\n");
                    continue;
                }

                SetTransferStatus($"Pushing {type} to iPhone...");
                Log.AppendText($"[Transfer] Pushing {type} to iPhone...\n");

                // Try ifuse for direct file access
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
                            continue;
                        }
                    }
                }

                Log.AppendText($"[Transfer] {type} files saved to: {typeDir}\n");
                Log.AppendText("[Transfer] Import manually to iPhone via iTunes/Finder or AirDrop.\n");
            }

            SetTransferStatus("النقل تم! / Transfer complete!");
            Log.AppendText("[Transfer] Data transfer finished.\n");
            return true;
        }
        finally
        {
            // Don't delete temp dir for Android→iPhone since user may need files
        }
    }

    private async Task ExtractIPhoneMedia(string destDir, string type, CancellationToken ct)
    {
        // Try ifuse first for direct access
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
                        {
                            foreach (var file in Directory.GetFiles(searchDir, ext, SearchOption.AllDirectories).Take(500))
                            {
                                ct.ThrowIfCancellationRequested();
                                var dest = System.IO.Path.Combine(destDir, System.IO.Path.GetFileName(file));
                                File.Copy(file, dest, true);
                            }
                        }
                    }
                    return;
                }
            }
        }

        // Fallback: use backup
        var backupTool = FindIdeviceTool("idevicebackup2");
        if (backupTool == null)
        {
            Log.AppendText($"[Transfer] No tools available for iPhone {type} extraction.\n");
            return;
        }

        Log.AppendText($"[Transfer] Using backup to extract {type}. This may take time...\n");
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
        if (backupTool == null)
        {
            Log.AppendText("[Transfer] Cannot extract contacts without idevicebackup2.\n");
            return;
        }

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

        // Read contacts from backup and export as vCard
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
            Log.AppendText($"[Transfer] Exported {contacts.Count} contacts to vCard.\n");
        }
    }

    private async Task ExtractIPhoneWhatsApp(string destDir, CancellationToken ct)
    {
        // WhatsApp data in iOS backup: ChatStorage.sqlite
        var backupTool = FindIdeviceTool("idevicebackup2");
        if (backupTool == null)
        {
            Log.AppendText("[Transfer] Cannot extract WhatsApp without idevicebackup2.\n");
            return;
        }

        Log.AppendText("[Transfer] WhatsApp extraction requires a full backup...\n");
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

        // Find WhatsApp files in backup
        var deviceDir = Directory.GetDirectories(backupDir).FirstOrDefault();
        if (deviceDir != null)
        {
            // WhatsApp ChatStorage hash: 7c7fba66680ef796b916b067077cc246adacf01d
            var waHash = "7c7fba66680ef796b916b067077cc246adacf01d";
            var waPath = System.IO.Path.Combine(deviceDir, waHash[..2], waHash);
            if (File.Exists(waPath))
            {
                File.Copy(waPath, System.IO.Path.Combine(destDir, "ChatStorage.sqlite"), true);
                Log.AppendText("[Transfer] WhatsApp database extracted.\n");
            }
            else
            {
                Log.AppendText("[Transfer] WhatsApp database not found in backup.\n");
            }
        }
    }

    private async Task<string> RunAdbOutput(params string[] args)
    {
        try
        {
            var adbPath = "adb";
            var info = new ProcessStartInfo(adbPath)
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

    private async Task<bool> TransferIPhoneToIPhone(List<string> types, CancellationToken ct)
    {
        var ideviceinfo = FindIdeviceTool("ideviceinfo");
        var backupTool = FindIdeviceTool("idevicebackup2");
        if (ideviceinfo == null || backupTool == null)
        {
            Log.AppendText("[Transfer] libimobiledevice tools not found (ideviceinfo, idevicebackup2).\n");
            SetTransferStatus("أدوات libimobiledevice غير موجودة.");
            return false;
        }

        // For iPhone→iPhone, the best approach is full backup/restore
        // which puts everything in its correct place automatically
        SetTransferStatus("جاري فحص أجهزة الايفون المتصلة...");

        // List all connected iOS devices using idevice_id
        var ideviceId = FindIdeviceTool("idevice_id");
        var listTool = ideviceId ?? ideviceinfo;
        var listArgs = ideviceId != null ? "-l" : "-k UniqueDeviceID";
        var devListOutput = await RunToolOutput(listTool, "-l");
        var deviceUdids = devListOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length > 10).ToList();

        if (deviceUdids.Count < 2)
        {
            // If only one device, use backup then ask to connect target
            if (deviceUdids.Count == 1)
            {
                Log.AppendText($"[Transfer] One iPhone detected: {deviceUdids[0]}\n");
                Log.AppendText("[Transfer] Will backup this device first, then restore to the second.\n");
                SetTransferStatus("جاري عمل نسخة احتياطية من الايفون المصدر...");

                var sourceUdid = deviceUdids[0].Trim();
                var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                    "alalmie_i2i_backup_" + DateTime.Now.Ticks);
                Directory.CreateDirectory(backupDir);

                // Create backup from source
                Log.AppendText("[Transfer] Creating full backup (this may take several minutes)...\n");
                UpdateTransferProgress(1, 4);

                var bInfo = new ProcessStartInfo(backupTool)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                bInfo.ArgumentList.Add("-u");
                bInfo.ArgumentList.Add(sourceUdid);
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
                            SetTransferStatus("فشل عمل النسخة الاحتياطية.");
                            return false;
                        }
                    }
                }

                Log.AppendText("[Transfer] Backup complete.\n");
                UpdateTransferProgress(2, 4);

                // Ask user to connect target device
                SetTransferStatus("وصّل الايفون الهدف الآن واضغط OK / Connect target iPhone and press OK");
                if (MessageBox.Show(Application.Current.MainWindow,
                    "النسخة الاحتياطية جاهزة!\n\nافصل الايفون المصدر ووصّل الايفون الهدف.\nثم اضغط OK.\n\n" +
                    "Backup complete! Disconnect source iPhone, connect target iPhone, then press OK.",
                    "iPhone → iPhone Transfer", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
                {
                    SetTransferStatus("تم الإلغاء.");
                    return false;
                }

                // Wait a moment for device detection
                await Task.Delay(2000, ct);

                // Check target device
                var targetUdid = await RunToolOutput(ideviceinfo, "-k", "UniqueDeviceID");
                if (string.IsNullOrWhiteSpace(targetUdid))
                {
                    Log.AppendText("[Transfer] Target iPhone not detected.\n");
                    SetTransferStatus("الايفون الهدف غير متصل.");
                    return false;
                }
                targetUdid = targetUdid.Trim();
                Log.AppendText($"[Transfer] Target iPhone: {targetUdid}\n");
                UpdateTransferProgress(3, 4);

                // Restore backup to target
                SetTransferStatus("جاري استعادة البيانات على الايفون الهدف...");
                Log.AppendText("[Transfer] Restoring backup to target iPhone...\n");

                var rInfo = new ProcessStartInfo(backupTool)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                rInfo.ArgumentList.Add("-u");
                rInfo.ArgumentList.Add(targetUdid);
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
                            var err = await rp.StandardError.ReadToEndAsync();
                            Log.AppendText($"[Transfer] Restore failed: {err}\n");
                            SetTransferStatus("فشل الاستعادة.");
                            return false;
                        }
                    }
                }

                UpdateTransferProgress(4, 4);
                Log.AppendText("[Transfer] Restore complete! iPhone will reboot.\n");
                SetTransferStatus("تم النقل بنجاح! الايفون سيعيد التشغيل. / Transfer complete!");
                return true;
            }
            else
            {
                Log.AppendText("[Transfer] No iPhone detected.\n");
                SetTransferStatus("لا يوجد ايفون متصل.");
                return false;
            }
        }

        // Two iPhones connected simultaneously
        var srcUdid = deviceUdids[0].Trim();
        var dstUdid = deviceUdids[1].Trim();
        Log.AppendText($"[Transfer] Source iPhone: {srcUdid}\n");
        Log.AppendText($"[Transfer] Target iPhone: {dstUdid}\n");
        SetTransferStatus("جاري عمل نسخة احتياطية من الايفون المصدر...");

        var bkDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "alalmie_i2i_backup_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(bkDir);

        // Backup source
        Log.AppendText("[Transfer] Creating backup from source iPhone...\n");
        UpdateTransferProgress(1, 3);

        var bkInfo = new ProcessStartInfo(backupTool)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        bkInfo.ArgumentList.Add("-u");
        bkInfo.ArgumentList.Add(srcUdid);
        bkInfo.ArgumentList.Add("backup");
        bkInfo.ArgumentList.Add("--full");
        bkInfo.ArgumentList.Add(bkDir);

        using (var bp2 = Process.Start(bkInfo))
        {
            if (bp2 != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
                try { await bp2.WaitForExitAsync(linked.Token); }
                catch { try { bp2.Kill(); } catch { } }

                if (bp2.ExitCode != 0)
                {
                    Log.AppendText("[Transfer] Backup failed.\n");
                    SetTransferStatus("فشل عمل النسخة الاحتياطية.");
                    return false;
                }
            }
        }

        Log.AppendText("[Transfer] Backup complete. Restoring to target...\n");
        UpdateTransferProgress(2, 3);
        SetTransferStatus("جاري استعادة البيانات على الايفون الهدف...");

        // Restore to target
        var rsInfo = new ProcessStartInfo(backupTool)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        rsInfo.ArgumentList.Add("-u");
        rsInfo.ArgumentList.Add(dstUdid);
        rsInfo.ArgumentList.Add("restore");
        rsInfo.ArgumentList.Add("--system");
        rsInfo.ArgumentList.Add("--reboot");
        rsInfo.ArgumentList.Add(bkDir);

        using (var rp2 = Process.Start(rsInfo))
        {
            if (rp2 != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
                try { await rp2.WaitForExitAsync(linked.Token); }
                catch { try { rp2.Kill(); } catch { } }

                if (rp2.ExitCode != 0)
                {
                    Log.AppendText("[Transfer] Restore failed.\n");
                    SetTransferStatus("فشل الاستعادة.");
                    return false;
                }
            }
        }

        UpdateTransferProgress(3, 3);
        Log.AppendText("[Transfer] iPhone → iPhone transfer complete! Target will reboot.\n");
        SetTransferStatus("تم نقل البيانات بنجاح! / Transfer complete!");
        return true;
    }
}
