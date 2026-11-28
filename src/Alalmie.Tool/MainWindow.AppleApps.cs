using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private async void AppleMessages_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var win = CreateAppleAppWindow("Messages / الرسائل", 700, 500);
        var root = (StackPanel)((ScrollViewer)((Grid)win.Content).Children[0]).Content;

        root.Children.Add(MakeAppHeader("Messages", "Reading messages from device backup..."));

        var listBox = new ListBox
        {
            Background = HuaweiBrush("#101827"), Foreground = HuaweiBrush("#E2E8F0"),
            BorderBrush = HuaweiBrush("#395578"), MinHeight = 300,
            FontSize = 13
        };
        root.Children.Add(listBox);
        win.Show();

        await ReadDeviceBackupData(win, listBox, "messages", items =>
        {
            if (items.Count == 0)
            {
                listBox.Items.Add(CreateMessageItem("No messages found", "Connect device, trust, and ensure a backup exists.", ""));
                return;
            }
            foreach (var msg in items)
                listBox.Items.Add(CreateMessageItem(msg.GetValueOrDefault("address", "Unknown"), msg.GetValueOrDefault("text", ""), msg.GetValueOrDefault("date", "")));
        });
    }

    private async void ApplePhotos_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var win = CreateAppleAppWindow("Photos / الاستوديو", 800, 550);
        var root = (StackPanel)((ScrollViewer)((Grid)win.Content).Children[0]).Content;

        root.Children.Add(MakeAppHeader("Photos", "Reading photos from device..."));

        var wrapPanel = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var scrollHost = new ScrollViewer
        {
            Content = wrapPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 400
        };
        root.Children.Add(scrollHost);
        win.Show();

        await ReadDevicePhotos(win, wrapPanel);
    }

    private async void AppleMail_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var win = CreateAppleAppWindow("Mail / البريد", 700, 500);
        var root = (StackPanel)((ScrollViewer)((Grid)win.Content).Children[0]).Content;

        root.Children.Add(MakeAppHeader("Mail", "Reading mail from device backup..."));

        var listBox = new ListBox
        {
            Background = HuaweiBrush("#101827"), Foreground = HuaweiBrush("#E2E8F0"),
            BorderBrush = HuaweiBrush("#395578"), MinHeight = 300,
            FontSize = 13
        };
        root.Children.Add(listBox);
        win.Show();

        await ReadDeviceBackupData(win, listBox, "mail", items =>
        {
            if (items.Count == 0)
            {
                listBox.Items.Add(CreateMessageItem("No mail found", "Connect device, trust, and create a backup first.", ""));
                return;
            }
            foreach (var msg in items)
                listBox.Items.Add(CreateMessageItem(
                    msg.GetValueOrDefault("from", "Unknown"),
                    msg.GetValueOrDefault("subject", "(No subject)"),
                    msg.GetValueOrDefault("date", "")));
        });
    }

    private async void AppleContacts_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var win = CreateAppleAppWindow("Contacts / جهات الاتصال", 600, 500);
        var root = (StackPanel)((ScrollViewer)((Grid)win.Content).Children[0]).Content;

        root.Children.Add(MakeAppHeader("Contacts", "Reading contacts from device..."));

        var listBox = new ListBox
        {
            Background = HuaweiBrush("#101827"), Foreground = HuaweiBrush("#E2E8F0"),
            BorderBrush = HuaweiBrush("#395578"), MinHeight = 300,
            FontSize = 13
        };
        root.Children.Add(listBox);
        win.Show();

        await ReadDeviceBackupData(win, listBox, "contacts", items =>
        {
            if (items.Count == 0)
            {
                listBox.Items.Add(CreateMessageItem("No contacts found", "Connect device and create a backup.", ""));
                return;
            }
            foreach (var c in items)
                listBox.Items.Add(CreateMessageItem(
                    c.GetValueOrDefault("name", "Unknown"),
                    c.GetValueOrDefault("phone", ""),
                    c.GetValueOrDefault("email", "")));
        });
    }

    private async void AppleNotes_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var win = CreateAppleAppWindow("Notes / الملاحظات", 700, 550);
        var root = (StackPanel)((ScrollViewer)((Grid)win.Content).Children[0]).Content;

        root.Children.Add(MakeAppHeader("Notes", "Reading notes from device backup..."));

        var listBox = new ListBox
        {
            Background = HuaweiBrush("#101827"), Foreground = HuaweiBrush("#E2E8F0"),
            BorderBrush = HuaweiBrush("#395578"), MinHeight = 300,
            FontSize = 13
        };
        root.Children.Add(listBox);
        win.Show();

        await ReadDeviceBackupData(win, listBox, "notes", items =>
        {
            if (items.Count == 0)
            {
                listBox.Items.Add(CreateMessageItem("No notes found", "Connect device, trust, and create a backup.", ""));
                return;
            }
            foreach (var n in items)
                listBox.Items.Add(CreateMessageItem(
                    n.GetValueOrDefault("title", "Untitled"),
                    n.GetValueOrDefault("body", ""),
                    n.GetValueOrDefault("date", "")));
        });
    }

    private Window CreateAppleAppWindow(string title, double width, double height)
    {
        var win = new Window
        {
            Title = title, Width = width, Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#111216"),
            ResizeMode = ResizeMode.CanResize
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(16)
        };
        var root = new StackPanel();
        scroll.Content = root;
        Grid.SetRow(scroll, 0);
        grid.Children.Add(scroll);

        var statusBar = new Border
        {
            Background = HuaweiBrush("#1D2D43"), Padding = new Thickness(12, 8, 12, 8)
        };
        var statusText = new TextBlock
        {
            Text = "Connecting to device...", Foreground = HuaweiBrush("#94A3B8"), FontSize = 12
        };
        statusBar.Child = statusText;
        Grid.SetRow(statusBar, 1);
        grid.Children.Add(statusBar);

        win.Content = grid;
        win.Tag = statusText;
        return win;
    }

    private Border MakeAppHeader(string icon, string subtitle)
    {
        var header = new Border
        {
            Background = HuaweiBrush("#1D2D43"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10)
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = icon, Foreground = HuaweiBrush("#60A5FA"),
            FontWeight = FontWeights.SemiBold, FontSize = 16
        });
        stack.Children.Add(new TextBlock
        {
            Text = subtitle, Foreground = HuaweiBrush("#94A3B8"),
            FontSize = 12, Margin = new Thickness(0, 4, 0, 0)
        });
        header.Child = stack;
        return header;
    }

    private Border CreateMessageItem(string title, string body, string meta)
    {
        var border = new Border
        {
            Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 2, 0, 2)
        };
        var stack = new StackPanel();
        var headerRow = new DockPanel();
        headerRow.Children.Add(new TextBlock
        {
            Text = title, Foreground = HuaweiBrush("#E2E8F0"),
            FontWeight = FontWeights.SemiBold, FontSize = 13
        });
        if (!string.IsNullOrWhiteSpace(meta))
        {
            var metaTb = new TextBlock
            {
                Text = meta, Foreground = HuaweiBrush("#94A3B8"), FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(metaTb, Dock.Right);
            headerRow.Children.Insert(0, metaTb);
        }
        stack.Children.Add(headerRow);
        if (!string.IsNullOrWhiteSpace(body))
        {
            stack.Children.Add(new TextBlock
            {
                Text = body, Foreground = HuaweiBrush("#94A3B8"), FontSize = 12,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
                MaxHeight = 60, TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        border.Child = stack;
        return border;
    }

    private void SetWindowStatus(Window win, string text)
    {
        if (win.Tag is TextBlock tb)
            tb.Text = text;
    }

    private async Task ReadDeviceBackupData(Window win, ListBox list,
        string dataType, Action<List<Dictionary<string, string>>> onComplete)
    {
        try
        {
            SetWindowStatus(win, "Looking for idevicebackup2...");

            var backupTool = FindIdeviceTool("idevicebackup2");
            if (backupTool == null)
            {
                SetWindowStatus(win, "idevicebackup2 not found. Install libimobiledevice.");
                onComplete([]);
                return;
            }

            // Get UDID first
            var infoTool = FindIdeviceTool("ideviceinfo");
            if (infoTool == null)
            {
                SetWindowStatus(win, "ideviceinfo not found.");
                onComplete([]);
                return;
            }

            SetWindowStatus(win, "Getting device UDID...");
            var udid = await RunToolOutput(infoTool, "-k", "UniqueDeviceID");
            if (string.IsNullOrWhiteSpace(udid))
            {
                SetWindowStatus(win, "No device connected. Connect iPhone and trust.");
                onComplete([]);
                return;
            }

            var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_backup_" + udid.Trim()[..8]);
            Directory.CreateDirectory(backupDir);

            SetWindowStatus(win, $"Creating device backup for {dataType}... This may take a moment.");

            // Run backup
            var info = new ProcessStartInfo(backupTool)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.ArgumentList.Add("backup");
            info.ArgumentList.Add("--full");
            info.ArgumentList.Add(backupDir);

            using var process = Process.Start(info);
            if (process == null)
            {
                SetWindowStatus(win, "Cannot start backup tool.");
                onComplete([]);
                return;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(); } catch { }
                SetWindowStatus(win, "Backup timed out. Try with a shorter backup.");
                onComplete([]);
                return;
            }

            SetWindowStatus(win, "Backup complete. Reading data...");

            // Read data from backup based on type
            var results = new List<Dictionary<string, string>>();
            var deviceDir = Directory.GetDirectories(backupDir).FirstOrDefault();
            if (deviceDir != null)
            {
                results = dataType switch
                {
                    "messages" => ReadMessagesFromBackup(deviceDir),
                    "mail" => ReadMailFromBackup(deviceDir),
                    "contacts" => ReadContactsFromBackup(deviceDir),
                    "notes" => ReadNotesFromBackup(deviceDir),
                    _ => []
                };
            }

            SetWindowStatus(win, $"Found {results.Count} {dataType} items.");
            onComplete(results);
        }
        catch (Exception ex)
        {
            SetWindowStatus(win, $"Error: {ex.Message}");
            onComplete([]);
        }
    }

    private async Task ReadDevicePhotos(Window win, WrapPanel panel)
    {
        try
        {
            SetWindowStatus(win, "Looking for ifuse or AFC tools...");

            // Try to use AFC to list photos
            var infoTool = FindIdeviceTool("ideviceinfo");
            if (infoTool == null)
            {
                SetWindowStatus(win, "ideviceinfo not found. Install libimobiledevice.");
                AddPhotoPlaceholder(panel, "Install libimobiledevice to browse photos.");
                return;
            }

            var udid = await RunToolOutput(infoTool, "-k", "UniqueDeviceID");
            if (string.IsNullOrWhiteSpace(udid))
            {
                SetWindowStatus(win, "No device connected.");
                AddPhotoPlaceholder(panel, "Connect iPhone and trust to browse photos.");
                return;
            }

            // Try ifuse for direct photo access
            var ifuse = FindIdeviceTool("ifuse");
            if (ifuse != null)
            {
                var mountPoint = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_photos_mount");
                Directory.CreateDirectory(mountPoint);

                SetWindowStatus(win, "Mounting device media...");
                var mountInfo = new ProcessStartInfo(ifuse)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                mountInfo.ArgumentList.Add("--documents");
                mountInfo.ArgumentList.Add(mountPoint);
                using var mp = Process.Start(mountInfo);
                if (mp != null) await mp.WaitForExitAsync();

                var dcim = System.IO.Path.Combine(mountPoint, "DCIM");
                if (Directory.Exists(dcim))
                {
                    var photos = Directory.GetFiles(dcim, "*.jpg", SearchOption.AllDirectories)
                        .Concat(Directory.GetFiles(dcim, "*.png", SearchOption.AllDirectories))
                        .Concat(Directory.GetFiles(dcim, "*.heic", SearchOption.AllDirectories))
                        .Take(50).ToArray();

                    SetWindowStatus(win, $"Found {photos.Length} photos.");
                    foreach (var photo in photos)
                        AddPhotoThumbnail(panel, photo);
                    return;
                }
            }

            // Fallback: use idevicebackup2 to extract camera roll
            var backupTool = FindIdeviceTool("idevicebackup2");
            if (backupTool != null)
            {
                SetWindowStatus(win, "Creating backup to extract photos...");
                var backupDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alalmie_photo_backup");
                Directory.CreateDirectory(backupDir);

                var info = new ProcessStartInfo(backupTool)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                info.ArgumentList.Add("backup");
                info.ArgumentList.Add("--full");
                info.ArgumentList.Add(backupDir);
                using var process = Process.Start(info);
                if (process != null)
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                    try { await process.WaitForExitAsync(timeout.Token); }
                    catch { try { process.Kill(); } catch { } }
                }

                var deviceDir = Directory.GetDirectories(backupDir).FirstOrDefault();
                if (deviceDir != null)
                {
                    var jpgFiles = Directory.GetFiles(deviceDir, "*.jpg", SearchOption.AllDirectories)
                        .Concat(Directory.GetFiles(deviceDir, "*.png", SearchOption.AllDirectories))
                        .Take(50).ToArray();
                    SetWindowStatus(win, $"Found {jpgFiles.Length} photos from backup.");
                    foreach (var photo in jpgFiles)
                        AddPhotoThumbnail(panel, photo);
                    if (jpgFiles.Length == 0)
                        AddPhotoPlaceholder(panel, "No photos found in backup.");
                    return;
                }
            }

            SetWindowStatus(win, "No photo tools available. Install ifuse or idevicebackup2.");
            AddPhotoPlaceholder(panel, "Install libimobiledevice (ifuse) to browse device photos.");
        }
        catch (Exception ex)
        {
            SetWindowStatus(win, $"Error: {ex.Message}");
            AddPhotoPlaceholder(panel, "Error reading photos: " + ex.Message);
        }
    }

    private void AddPhotoThumbnail(WrapPanel panel, string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 120;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();

            var border = new Border
            {
                Background = HuaweiBrush("#152238"), CornerRadius = new CornerRadius(6),
                Margin = new Thickness(4), Padding = new Thickness(3),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var img = new Image { Source = bitmap, Width = 110, Height = 110, Stretch = Stretch.UniformToFill };
            border.Child = img;

            border.MouseLeftButtonUp += (_, _) =>
            {
                var viewer = new Window
                {
                    Title = System.IO.Path.GetFileName(path),
                    Width = 800, Height = 600,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Background = Brushes.Black
                };
                var fullBitmap = new BitmapImage();
                fullBitmap.BeginInit();
                fullBitmap.CacheOption = BitmapCacheOption.OnLoad;
                fullBitmap.UriSource = new Uri(path);
                fullBitmap.EndInit();
                fullBitmap.Freeze();
                viewer.Content = new Image { Source = fullBitmap, Stretch = Stretch.Uniform };
                viewer.Show();
            };

            panel.Children.Add(border);
        }
        catch { }
    }

    private void AddPhotoPlaceholder(WrapPanel panel, string text)
    {
        panel.Children.Add(new TextBlock
        {
            Text = text, Foreground = HuaweiBrush("#94A3B8"),
            FontSize = 13, Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap
        });
    }

    private static List<Dictionary<string, string>> ReadMessagesFromBackup(string backupDir)
    {
        // SMS database in iOS backup: hash 3d0d7e5fb2ce288813306e4d4636395e047a3d28
        var smsDbHash = "3d0d7e5fb2ce288813306e4d4636395e047a3d28";
        var smsPath = System.IO.Path.Combine(backupDir, smsDbHash[..2], smsDbHash);
        if (!File.Exists(smsPath)) return [];

        var results = new List<Dictionary<string, string>>();
        try
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={smsPath};Mode=ReadOnly");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = @"
                SELECT h.id as address, m.text, m.date
                FROM message m
                LEFT JOIN handle h ON m.handle_id = h.ROWID
                WHERE m.text IS NOT NULL AND m.text != ''
                ORDER BY m.date DESC
                LIMIT 100";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                results.Add(new Dictionary<string, string>
                {
                    ["address"] = reader.IsDBNull(0) ? "Unknown" : reader.GetString(0),
                    ["text"] = reader.IsDBNull(1) ? "" : reader.GetString(1),
                    ["date"] = reader.IsDBNull(2) ? "" : FormatAppleDate(reader.GetInt64(2))
                });
            }
        }
        catch { }
        return results;
    }

    private static List<Dictionary<string, string>> ReadMailFromBackup(string backupDir)
    {
        // Protected Index database for mail
        var results = new List<Dictionary<string, string>>();
        var emlFiles = Directory.GetFiles(backupDir, "*.emlx", SearchOption.AllDirectories).Take(100);
        foreach (var file in emlFiles)
        {
            try
            {
                var lines = File.ReadAllLines(file);
                string from = "", subject = "", date = "";
                foreach (var line in lines)
                {
                    if (line.StartsWith("From:", StringComparison.OrdinalIgnoreCase))
                        from = line[5..].Trim();
                    else if (line.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase))
                        subject = line[8..].Trim();
                    else if (line.StartsWith("Date:", StringComparison.OrdinalIgnoreCase))
                        date = line[5..].Trim();
                    if (!string.IsNullOrEmpty(from) && !string.IsNullOrEmpty(subject)) break;
                }
                if (!string.IsNullOrEmpty(from) || !string.IsNullOrEmpty(subject))
                    results.Add(new Dictionary<string, string> { ["from"] = from, ["subject"] = subject, ["date"] = date });
            }
            catch { }
        }
        return results;
    }

    private static List<Dictionary<string, string>> ReadContactsFromBackup(string backupDir)
    {
        // AddressBook in iOS backup: hash 31bb7ba8914766d4ba40d6dfb6113c8b614be442
        var abDbHash = "31bb7ba8914766d4ba40d6dfb6113c8b614be442";
        var abPath = System.IO.Path.Combine(backupDir, abDbHash[..2], abDbHash);
        if (!File.Exists(abPath)) return [];

        var results = new List<Dictionary<string, string>>();
        try
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={abPath};Mode=ReadOnly");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = @"
                SELECT p.First || ' ' || COALESCE(p.Last, '') as name,
                       mv.value as phone
                FROM ABPerson p
                LEFT JOIN ABMultiValue mv ON mv.record_id = p.ROWID AND mv.property = 3
                ORDER BY p.First
                LIMIT 200";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                results.Add(new Dictionary<string, string>
                {
                    ["name"] = reader.IsDBNull(0) ? "Unknown" : reader.GetString(0).Trim(),
                    ["phone"] = reader.IsDBNull(1) ? "" : reader.GetString(1)
                });
            }
        }
        catch { }
        return results;
    }

    private static List<Dictionary<string, string>> ReadNotesFromBackup(string backupDir)
    {
        // NoteStore.sqlite in iOS backup: hash ca3bc056d4da0bbf88b5fb3be254f3b7147e639c
        var notesDbHash = "ca3bc056d4da0bbf88b5fb3be254f3b7147e639c";
        var notesPath = System.IO.Path.Combine(backupDir, notesDbHash[..2], notesDbHash);
        if (!File.Exists(notesPath)) return [];

        var results = new List<Dictionary<string, string>>();
        try
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={notesPath};Mode=ReadOnly");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = @"
                SELECT ZTITLE, ZSNIPPET, ZMODIFICATIONDATE
                FROM ZICCLOUDSYNCINGOBJECT
                WHERE ZTITLE IS NOT NULL AND ZTITLE != ''
                ORDER BY ZMODIFICATIONDATE DESC
                LIMIT 100";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var modDate = "";
                if (!reader.IsDBNull(2))
                {
                    // Core Data timestamps: seconds since 2001-01-01
                    var epoch = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    var date = epoch.AddSeconds(reader.GetDouble(2));
                    modDate = date.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                }
                results.Add(new Dictionary<string, string>
                {
                    ["title"] = reader.IsDBNull(0) ? "Untitled" : reader.GetString(0),
                    ["body"] = reader.IsDBNull(1) ? "" : reader.GetString(1),
                    ["date"] = modDate
                });
            }
        }
        catch { }
        return results;
    }

    private static string FormatAppleDate(long timestamp)
    {
        try
        {
            // iOS timestamps are nanoseconds since 2001-01-01
            var epoch = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var date = epoch.AddSeconds(timestamp / 1_000_000_000.0);
            return date.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }
        catch { return ""; }
    }

    private async Task<string> RunToolOutput(string tool, params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(tool)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            if (process == null) return "";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await process.WaitForExitAsync(timeout.Token);
            return (await process.StandardOutput.ReadToEndAsync()).Trim();
        }
        catch { return ""; }
    }
}
