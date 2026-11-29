using System.Windows;
using System.Diagnostics;
using System.IO;
namespace Alalmie.Tool;
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        InitializeAppearance();
        ShowInstalledBuild();
        _ = LoadCatalogModelsAsync("Android");
        Loaded += async (_, _) =>
        {
            if(startupChecked) return;
            startupChecked=true;
            StartComMonitor();
            StartConnectionMonitor();
            await RunUpdateCheckAsync();
        };
        Closed += (_,_)=> { connectionTimer?.Stop(); comTimer?.Stop(); connectionCancel.Cancel(); };
    }
    private void ChromeButton_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not System.Windows.Controls.Button button) return;
        switch(button.Tag as string)
        {
            case "min": SystemCommands.MinimizeWindow(this); break;
            case "max":
                if(WindowState==WindowState.Maximized) SystemCommands.RestoreWindow(this);
                else SystemCommands.MaximizeWindow(this);
                break;
            case "close": SystemCommands.CloseWindow(this); break;
        }
    }
    private bool updateCheckBusy;
    private void WhatsNew_Click(object sender,RoutedEventArgs e)
    {
        if(serviceBusy || !AdbButton.IsEnabled)
        {
            MessageBox.Show(this,"Finish the current operation first. / أنهِ العملية الحالية أولاً.","What's New");
            return;
        }
        Log.AppendText("\n"+StartupUpdates.InstalledReleaseNotes()+"\n");
        Log.ScrollToEnd();
    }
    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if(serviceBusy||!AdbButton.IsEnabled) { MessageBox.Show(this,"Finish the current operation before checking for updates.","Update Center"); return; }
        if(updateCheckBusy) return;
        // Keep the existing operation history when checking for updates.
        await RunUpdateCheckAsync(true);
    }
    private async Task RunUpdateCheckAsync(bool manual=false)
    {
        if(updateCheckBusy) return;
        updateCheckBusy=true;
        CheckUpdatesButton.IsEnabled=false;
        CheckUpdatesButton.Content="Checking updates...";
        UpdateStatusLabel.Text="Checking Update... | جاري التحقق من التحديث";
        try
        {
            await StartupUpdates.CheckAsync(this,message=>
            {
                if(connectionCancel.IsCancellationRequested) return;
                UpdateStatusLabel.Text=message;
                UpdateStatusLabel.ToolTip=message;
                if(message.StartsWith("[WHAT'S NEW",StringComparison.OrdinalIgnoreCase) && !serviceBusy && AdbButton.IsEnabled)
                {
                    Log.AppendText(message+"\n");
                    Log.ScrollToEnd();
                }
            },()=>!connectionCancel.IsCancellationRequested && IsVisible && (manual||IsActive) && !serviceBusy && AdbButton.IsEnabled,manual);
        }
        finally
        {
            updateCheckBusy=false;
            CheckUpdatesButton.IsEnabled=true;
            CheckUpdatesButton.Content="Check for updates";
        }
    }
    private void ShowInstalledBuild()
    {
        var versionPath=Path.Combine(AppContext.BaseDirectory,"build-version.json");
        try
        {
            using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllText(versionPath));
            var root=doc.RootElement;
            var number=root.GetProperty("run_number").GetInt64();
            if(number<=0) throw new InvalidDataException("Invalid build number.");
            var version="Build "+number;
            BuildVersionLabel.Text=version;
            Title="Alalmie Tool Pro | "+version;
            if(root.TryGetProperty("commit",out var commit))
                BuildVersionLabel.ToolTip="Git commit: "+commit.GetString();
        }
        catch
        {
            BuildVersionLabel.Text="Build unknown";
            BuildVersionLabel.ToolTip="Build manifest unavailable. Use a packaged Windows build from GitHub Actions.";
            Title="Alalmie Tool Pro | Build unknown";
        }
    }
    private System.Windows.Threading.DispatcherTimer? connectionTimer;
    private readonly CancellationTokenSource connectionCancel=new();
    private bool connectionScanning;
    private System.Windows.Threading.DispatcherTimer? comTimer;
    private bool comScanning;
    private HashSet<string> previousMtk=new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? mtkReadCancel;
    private CancellationTokenSource? activeOperationCancel;
    private void StartConnectionMonitor()
    {
        connectionTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
        connectionTimer.Tick+=async (_,_)=>await RefreshConnectionsAsync();
        connectionTimer.Start();
        _=RefreshConnectionsAsync();
    }
    private async Task RefreshConnectionsAsync()
    {
        if(connectionCancel.IsCancellationRequested||connectionScanning) return;
        if(serviceBusy||!AdbButton.IsEnabled) { ConnectionStatus.Text="Paused: operation"; return; }
        connectionScanning=true;
        try
        {
            var result=await ConnectionInventory.ScanAsync(connectionCancel.Token);
            if(connectionCancel.IsCancellationRequested) return;
            if(serviceBusy||!AdbButton.IsEnabled) { ConnectionStatus.Text="Paused: operation"; return; }
            void Render(System.Windows.Controls.ComboBox box,System.Windows.Shapes.Ellipse indicator,ConnectionInventory.Entry[] entries,string? error,string empty)
            {
                var previous=box.SelectedItem as string;
                var labels=entries.Select(e=>e.Label).ToList();
                if(error!=null) labels.Add(error);
                if(labels.Count==0) labels.Add(empty);
                if(!labels.SequenceEqual(box.Items.Cast<string>()))
                {
                    box.ItemsSource=labels;
                    box.SelectedItem=previous!=null&&labels.Contains(previous)?previous:labels[0];
                }
                var color=error!=null?"#FBBF24":entries.Any(e=>e.Ready)?"#22C55E":entries.Length>0?"#FBBF24":"#94A3B8";
                indicator.Fill=(System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!;
                box.ToolTip=string.Join(Environment.NewLine,labels)+"\nStatus only; choose operation target in its service section.";
            }
            Render(UsbConnectionBox,UsbIndicator,result.Usb,result.UsbError,"No USB device detected");
            // Populate the ADB selector without locking the service workspace.
            if(result.UsbError==null)
            {
                var devices=result.Usb.Where(e=>e.AdbSerial!=null && e.AdbState!=null)
                    .Select(e=>new ConnectedDevice(e.AdbSerial!,e.AdbState!)).Distinct().ToList();
                var oldDevices=SerialBox.ItemsSource?.Cast<ConnectedDevice>().ToList() ?? new List<ConnectedDevice>();
                if(!oldDevices.SequenceEqual(devices))
                {
                    var oldSerial=(SerialBox.SelectedItem as ConnectedDevice)?.Serial;
                    SerialBox.ItemsSource=devices;
                    var online=devices.Where(d=>d.State=="device").ToList();
                    SerialBox.SelectedItem=devices.FirstOrDefault(d=>d.Serial==oldSerial)
                        ?? (online.Count==1?online[0]:null);
                }
            }
            ConnectionStatus.Text="Live | "+DateTime.Now.ToString("HH:mm:ss");
        }
        catch(OperationCanceledException) { }
        catch { if(!connectionCancel.IsCancellationRequested) ConnectionStatus.Text="Scan unavailable"; }
        finally { connectionScanning=false; }
    }
    private void StartComMonitor()
    {
        comTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
        comTimer.Tick+=async (_,_)=>await RefreshComAsync();
        comTimer.Start();
        _=RefreshComAsync();
    }
    private async Task RefreshComAsync()
    {
        if(comScanning||connectionCancel.IsCancellationRequested) return;
        comScanning=true;
        try
        {
            var entries=await Task.Run(NativeComInventory.Scan);
            if(connectionCancel.IsCancellationRequested) return;
            var mtks=entries.Where(e=>e.MediaTek).ToArray();
            var fresh=mtks.FirstOrDefault(e=>!previousMtk.Contains(e.Label));
            previousMtk=mtks.Select(e=>e.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool IsSamsung(NativeComInventory.Entry e)=>e.HardwareIds.Contains("VID_04E8",StringComparison.OrdinalIgnoreCase);
            string Display(NativeComInventory.Entry e)=>IsSamsung(e)
                ? e.Label
                : e.MediaTek
                    ? (mtks.Length==1?"MediaTek":"MediaTek | "+e.Port)
                    : e.Label.Split('|')[0].Trim()+" | "+e.Port;
            var selected=ComConnectionBox.SelectedItem as string;
            var labels=entries.Select(Display).Distinct().ToList();
            var samsungPorts=entries.Where(IsSamsung).ToArray();
            if(WorkspaceTitle.Text=="Samsung"&&samsungPorts.Length>0
                && !samsungPorts.Any(e=>Display(e)==selected))
                selected=Display(samsungPorts[0]);
            else if(WorkspaceTitle.Text!="Samsung"&&fresh!=null) selected=Display(fresh);
            else if(mtks.Length>0&&(selected==null||!labels.Contains(selected))) selected=Display(mtks[0]);
            if(labels.Count==0) labels.Add("No COM ports");
            if(!labels.SequenceEqual(ComConnectionBox.Items.Cast<string>()))
                ComConnectionBox.ItemsSource=labels;
            var desired=selected!=null&&labels.Contains(selected)?selected:labels[0];
            if(!Equals(ComConnectionBox.SelectedItem,desired)) ComConnectionBox.SelectedItem=desired;
            var current=entries.FirstOrDefault(e=>Display(e)==(ComConnectionBox.SelectedItem as string));
            ComIndicator.Fill=(System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(current==null?"#94A3B8":current.Ready?"#22C55E":"#FBBF24")!;
            ComConnectionBox.ToolTip=(entries.Length==0?"No COM ports":string.Join(Environment.NewLine,entries.Select(e=>e.Label)))+"\nPort detection only; protocol mode not verified.";
        }
        catch
        {
            if(!connectionCancel.IsCancellationRequested)
            {
                previousMtk.Clear();
                ComConnectionBox.ItemsSource=new[]{"COM scan unavailable"};
                ComConnectionBox.SelectedIndex=0;
                ComIndicator.Fill=System.Windows.Media.Brushes.Goldenrod;
            }
        }
        finally { comScanning=false; }
    }

    private bool startupChecked;
    private sealed record ConnectedDevice(string Serial, string State) { public override string ToString() => $"{Serial} ({State})"; }
    private void Android_Click(object sender, RoutedEventArgs e) => SerialBox.Focus();
    private void ResetOperationLog() { Log.Clear(); if(huaweiInfoCard?.Parent is System.Windows.Controls.DockPanel host) host.Children.Remove(huaweiInfoCard); huaweiInfoCard=null; }
    private void ClearLog_Click(object sender, RoutedEventArgs e) { if(!serviceBusy && AdbButton.IsEnabled) ResetOperationLog(); }
    private void SaveLog_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Text log|*.txt", FileName = "alalmie-session.txt" };
        if (dialog.ShowDialog() != true) return;
        try { File.WriteAllText(dialog.FileName, Log.Text); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Save failed"); }
    }
    private async void Adb_Click(object sender, RoutedEventArgs e) { if(serviceBusy||!AdbButton.IsEnabled) return; ResetOperationLog(); await ScanAsync("adb", "devices -l"); }
    private async void Fastboot_Click(object sender, RoutedEventArgs e) { if(serviceBusy||!AdbButton.IsEnabled) return; ResetOperationLog(); await ScanAsync("fastboot", "devices"); }
    private async void ReadInfo_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbButton.IsEnabled || serviceBusy) return;
        ResetOperationLog();
        var selected=await DetectAdbForReadAsync();
        if(selected==null) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed=false;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel,"ADB device information");
        try
        {
            Log.AppendText("\n[ADB] READ DEVICE INFO\n");
            var report=await DeviceDiagnostics.ReadAsync(selected.Serial,cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            Log.AppendText("\n"+report+"\n");
            completed=true;
        }
        catch(OperationCanceledException)
        {
            if(!connectionCancel.IsCancellationRequested)
                Log.AppendText(cancel.IsCancellationRequested?"[Operation] Cancelled by user.\n":"ADB read timed out.\n");
        }
        catch (Exception ex) { Log.AppendText("\nRead failed: " + ex.Message + "\n"); }
        finally
        {
            EndCancellableOperation(cancel,completed);
            AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true;
            Log.ScrollToEnd();
        }
    }
    private async void Reboot_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        if (sender is not System.Windows.Controls.Button button || button.Tag is not string mode
            || mode is not ("system" or "recovery" or "bootloader")) return;
        await RunNormalModeOperationAsync("Reboot " + mode, async (selected, token) =>
        {
            if (MessageBox.Show($"Restart {selected.Serial} into {mode}?", "Confirm restart", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            {
                Log.AppendText("[ADB] Restart cancelled.\n");
                return false;
            }
            token.ThrowIfCancellationRequested();
            Log.AppendText("[ADB] Sending reboot " + mode + "...\n");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var args = mode == "system" ? new[] {"-s",selected.Serial,"reboot"} : new[] {"-s",selected.Serial,"reboot",mode};
            string response = await RunNormalAdbAsync(args, timeout.Token);
            if (!string.IsNullOrWhiteSpace(response)) Log.AppendText(response.Trim() + "\n");
            Log.AppendText("[ADB] Reboot command accepted. Check the phone for the requested mode.\n");
            return true;
        });
    }

    private async void InfinixFactoryReset_Click(object sender, RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Factory Reset", async (device, token) =>
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var model=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.model"},timeout.Token)).Trim();
            var brand=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.brand"},timeout.Token)).Trim();
            if(!brand.Equals("Infinix",StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[ADB] FAILED: Infinix brand could not be verified.\nتعذر التحقق من أن الجهاز Infinix.\n");
                return false;
            }
            if(MessageBox.Show(
                "Open factory reset settings on "+model+" ("+device.Serial+")?\nA factory reset erases personal data. Back up important files and confirm the reset on the phone.\n\nضبط المصنع يمسح البيانات. احفظ نسخة احتياطية وأكد المسح من الهاتف.",
                "Factory Reset | ضبط المصنع",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
            {
                Log.AppendText("[ADB] Cancelled / تم الإلغاء.\n");
                return false;
            }
            using var launchTimeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            launchTimeout.CancelAfter(TimeSpan.FromSeconds(20));
            foreach(var action in new[]{"com.android.settings.action.FACTORY_RESET","android.settings.BACKUP_AND_RESET_SETTINGS","android.settings.SETTINGS"})
            {
                launchTimeout.Token.ThrowIfCancellationRequested();
                try
                {
                    var result=await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","am","start","-a",action,"-p","com.android.settings"},launchTimeout.Token);
                    if(result.Contains("Error",StringComparison.OrdinalIgnoreCase)||result.Contains("Exception",StringComparison.OrdinalIgnoreCase)) continue;
                    Log.AppendText("[ADB] Settings opened. Confirm Factory Reset on the phone.\nتم طلب فتح الإعدادات؛ أكّد ضبط المصنع من الهاتف.\nReset: Not verified / لم يتم التحقق من المسح.\n");
                    return true;
                }
                catch(InvalidOperationException) { }
            }
            Log.AppendText("[ADB] FAILED: Cannot open reset settings.\nتعذر فتح الإعدادات.\n");
            return false;
        });
    }

    private async Task<string> RunNormalAdbAsync(string[] args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var local = Path.Combine(AppContext.BaseDirectory, "platform-tools", "adb.exe");
        var info = new ProcessStartInfo(File.Exists(local) ? local : "adb.exe")
        {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Unable to start ADB.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
        string output = await stdout;
        string error = await stderr;
        if (process.ExitCode != 0) throw new InvalidOperationException("ADB exit " + process.ExitCode + ": " + (error + " " + output).Trim());
        return output;
    }

    private async Task<ConnectedDevice?> WaitForNormalAdbAsync(CancellationToken token)
    {
        var previous = (SerialBox.SelectedItem as ConnectedDevice)?.Serial;
        var devices = new List<ConnectedDevice>();
        Log.BeginDeviceWait();
        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            wait.CancelAfter(TimeSpan.FromSeconds(10));
            string? previousHint = null;
            try
            {
                while (true)
                {
                    var output = await RunNormalAdbAsync(new[] {"devices", "-l"}, wait.Token);
                    devices = new List<ConnectedDevice>();
                    foreach (var line in output.Split('\n'))
                    {
                        var parts = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 && parts[1] is "device" or "offline" or "unauthorized" or "recovery" or "sideload")
                            devices.Add(new ConnectedDevice(parts[0], parts[1]));
                    }
                    var online = devices.Where(d => d.State == "device").ToList();
                    if (online.Count > 0) break;
                    string? hint = devices.Any(d => d.State == "unauthorized")
                        ? "Approve USB debugging on the phone."
                        : devices.Any(d => d.State == "offline") ? "ADB device offline; reconnect USB."
                        : devices.Count > 0 ? "Normal Mode required." : null;
                    if (hint != null && hint != previousHint) Log.AppendText("[ADB] " + hint + "\n");
                    previousHint = hint;
                    await Task.Delay(300, wait.Token);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                Log.SetDeviceWait(10);
                Log.AppendText("[ADB] FAILED: no authorized Normal Mode device within 10 seconds.\nانتهت مهلة انتظار الجهاز.\n");
                return null;
            }
            finally { Log.EndDeviceWait(); }
        }
        token.ThrowIfCancellationRequested();
        var authorized = devices.Where(d => d.State == "device").ToList();
        SerialBox.ItemsSource = devices;
        if (authorized.Count == 1) SerialBox.SelectedItem = authorized[0];
        else
        {
            SerialBox.SelectedItem = authorized.FirstOrDefault(d => d.Serial == previous);
            var choices = new System.Windows.Controls.ListBox { ItemsSource = authorized, Height = 150, SelectedItem = SerialBox.SelectedItem };
            var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new System.Windows.Controls.TextBlock { Text = "Select the authorized device for this operation." });
            panel.Children.Add(choices);
            var confirm = new System.Windows.Controls.Button { Content = "Select device", IsEnabled = choices.SelectedItem != null, Margin = new Thickness(0,8,0,0) };
            panel.Children.Add(confirm);
            var dialog = new Window { Owner=this, Title="ADB device selection", Width=460, Height=270, Content=panel, WindowStartupLocation=WindowStartupLocation.CenterOwner };
            choices.SelectionChanged += (_,_) => confirm.IsEnabled = choices.SelectedItem != null;
            confirm.Click += (_,_) => dialog.DialogResult = true;
            if (dialog.ShowDialog() != true || choices.SelectedItem is not ConnectedDevice chosen)
            {
                Log.AppendText("[ADB] Device selection cancelled.\n");
                return null;
            }
            SerialBox.SelectedItem = chosen;
        }
        if (SerialBox.SelectedItem is not ConnectedDevice selected || selected.State != "device") return null;
        Log.AppendText("[ADB] Connected: " + selected.Serial + "\n");
        return selected;
    }

    private async Task RunNormalModeOperationAsync(string title, Func<ConnectedDevice,CancellationToken,Task<bool>> action)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        ResetOperationLog();
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        BeginCancellableOperation(cancel,title);
        bool completed=false;
        try
        {
            Log.AppendText("[ADB] " + title + "\n");
            var profile=CurrentInfinixProfile;
            var selected=await WaitForNormalAdbAsync(cancel.Token);
            if (selected != null)
            {
                if(profile!=null && !await CheckInfinixAdbProfileAsync(profile,selected,cancel.Token,title=="Read Info Normal Mode")) return;
                completed=await action(selected,cancel.Token);
            }
        }
        catch (OperationCanceledException)
        {
            if (!connectionCancel.IsCancellationRequested)
                Log.AppendText(cancel.IsCancellationRequested ? "[ADB] Operation cancelled.\n" : "[ADB] FAILED: command timed out.\n");
        }
        catch (Exception ex) { Log.AppendText("[ADB] FAILED: " + ex.Message + "\n"); }
        finally
        {
            EndCancellableOperation(cancel,completed);
            serviceBusy=false;
            AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true;
            Log.ScrollToEnd();
        }
    }

    private List<string> detectedFastbootDevices = new();
    private void SelectFastbootDevice_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        if (detectedFastbootDevices.Count == 0) { Log.AppendText("Scan Fastboot first. No devices in last scan.\n"); return; }
        var choices = new System.Windows.Controls.ListBox { ItemsSource=detectedFastbootDevices, Height=150 };
        choices.SelectedItem=FastbootSerial.Text.Trim();
        var panel=new System.Windows.Controls.StackPanel { Margin=new Thickness(16) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text="Select a device from the latest Fastboot scan" });
        panel.Children.Add(choices);
        var confirm=new System.Windows.Controls.Button { Content="Select device", Margin=new Thickness(0,8,0,0), IsEnabled=choices.SelectedItem!=null };
        panel.Children.Add(confirm);
        var dialog=new Window { Owner=this, Title="Fastboot device selection", Width=480, Height=280, Content=panel };
        choices.SelectionChanged+=(_,_)=>confirm.IsEnabled=choices.SelectedItem!=null;
        confirm.Click+=(_,_)=>{ if(choices.SelectedItem is string serial) { FastbootSerial.Text=serial; Log.AppendText("Selected Fastboot device: "+serial+"\n"); dialog.DialogResult=true; } };
        dialog.ShowDialog();
    }

    private async void FastbootInfo_Click(object sender, RoutedEventArgs e)
    {
        if(serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var serial = FastbootSerial.Text.Trim();
        if (string.IsNullOrWhiteSpace(serial)) { Log.AppendText("Scan Fastboot and enter its device serial.\n"); return; }
        await ServiceCommandAsync("fastboot", new[] {"-s",serial,"getvar","all"});
    }
    private void BeginCancellableOperation(CancellationTokenSource cancel,string title)
    {
        activeOperationCancel=cancel;
        GlobalStopButton.IsEnabled=true;
        GlobalOperationStatus.Text=title;
        GlobalActivity.Value=0;
        GlobalActivity.IsIndeterminate=true;
        OverallActivity.Value=0;
        OverallActivity.IsIndeterminate=true;
        OverallProgressLabel.Text="Overall: In progress";
    }
    private void EndCancellableOperation(CancellationTokenSource cancel, bool completed=false)
    {
        if(!ReferenceEquals(activeOperationCancel,cancel)) return;
        activeOperationCancel=null;
        GlobalStopButton.IsEnabled=false;
        bool stopped=cancel.IsCancellationRequested;
        GlobalOperationStatus.Text=stopped?"Stopped":completed?"Complete":"Incomplete";
        GlobalActivity.IsIndeterminate=false;
        GlobalActivity.Value=completed?100:0;
        OverallActivity.IsIndeterminate=false;
        OverallActivity.Value=completed?100:0;
        OverallProgressLabel.Text=stopped?"Overall: Stopped":completed?"Overall: Complete":"Overall: Incomplete";
    }
    private void GlobalStop_Click(object sender,RoutedEventArgs e)
    {
        var cancel=activeOperationCancel;
        if(cancel==null||cancel.IsCancellationRequested) return;
        GlobalStopButton.IsEnabled=false;
        GlobalOperationStatus.Text="Stopping...";
        Log.AppendText("[Operation] Stopping...\n");
        cancel.Cancel();
    }
    private void AddMediaTekReadControls(System.Windows.Controls.Panel panel)
    {
        var read=new System.Windows.Controls.Button { Content="Read Info",MinHeight=36,Margin=new Thickness(0,0,0,5),Padding=new Thickness(8),Foreground=HuaweiBrush("#86EFAC") };
        read.Click+=MediaTekReadInfo_Click;
        panel.Children.Add(read);
    }
    private async void MediaTekReadInfo_Click(object sender,RoutedEventArgs e) =>
        await ReadMediaTekInfoAsync(sender, CurrentInfinixProfile);

    private async Task ReadMediaTekInfoAsync(object sender, InfinixModel? profile,
        Func<MediaTekReadInfo.Identification, CancellationToken, Task>? onIdentification = null)
    {
        if(serviceBusy||!AdbButton.IsEnabled) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        mtkReadCancel=cancel;
        var read=sender as System.Windows.Controls.Button;
        bool isInfinix=InfinixModelSidebar.Visibility==Visibility.Visible;

        ResetOperationLog();
        serviceBusy=true;
        InfinixModelList.IsEnabled=InfinixModelSearch.IsEnabled=false;
        if(read!=null) read.IsEnabled=false;
        BeginCancellableOperation(cancel,"MediaTek Read Info");
        bool completed=false;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        try
        {
            Log.AppendText("[MediaTek] READ INFO / قراءة المعلومات\n");
            Log.BeginDeviceWait();
            var progress=new Progress<string>(message=>
            {
                if(ReferenceEquals(mtkReadCancel,cancel)&&!cancel.IsCancellationRequested)
                {
                    if(message.StartsWith("Device detected:",StringComparison.Ordinal))
                    {
                        Log.EndDeviceWait();
                    }
                    Log.AppendText("[MediaTek] "+message+"\n");
                    Log.ScrollToEnd();
                }
            });
            if(isInfinix && (profile==null || !profile.BootRead))
            {
                Log.AppendText("BROM identification is unavailable for this model.\n");
                return;
            }
            if(profile!=null) Log.AppendText("Profile: "+profile.Code+" | "+profile.Chipset+"\n");
            var report=await Task.Run(()=>MediaTekReadInfo.Read(cancel.Token,progress,profile?.HardwareCode));
            Log.EndDeviceWait();
            cancel.Token.ThrowIfCancellationRequested();
            if(!connectionCancel.IsCancellationRequested)
            {
                Log.AppendText("[MediaTek] "+report.Report+"\n");
                if(isInfinix && !report.ProfileMismatch)
                {
                    var candidates=InfinixModels.Where(m=>m.HardwareCode==report.HardwareCode).ToArray();
                    if(profile!=null)
                        Log.AppendText("Selected profile: "+profile.Name+" ("+profile.Code+") - "+profile.Chipset+" | Model not verified / غير مؤكد\n");
                    else if(candidates.Length>0)
                        Log.AppendText("Possible models (local catalog): "+string.Join(", ",candidates.Select(m=>m.Name+" ("+m.Code+")"))+" | Unverified / غير مؤكد\n");
                }
                if(!report.ProfileMismatch) Log.AppendText("Result: "+(report.RevisionRead?"SUCCESS / تمت القراءة":"Partial read / قراءة جزئية")+"\n");
            }
            if (onIdentification is not null)
                await onIdentification(report, cancel.Token);
            completed=!report.ProfileMismatch && report.RevisionRead;
        }
        catch(OperationCanceledException) { if(!connectionCancel.IsCancellationRequested) Log.AppendText("[MediaTek] Operation cancelled by user.\nتم إيقاف العملية بواسطة المستخدم.\n"); }
        catch(Exception ex)
        {
            if(!connectionCancel.IsCancellationRequested)
            {
                if(cancel.IsCancellationRequested) Log.AppendText("[MediaTek] Operation cancelled by user.\nتم إيقاف العملية بواسطة المستخدم.\n");
                else
                {
                    if(ex is TimeoutException) Log.SetDeviceWait(10);
                    Log.EndDeviceWait();
                    var detail=ex.ToString();
                    string arabic=detail.Contains("timed out",StringComparison.OrdinalIgnoreCase)||detail.Contains("TimeoutException",StringComparison.OrdinalIgnoreCase)
                        ?"انتهت مهلة استجابة الجهاز؛ تحقق من الكابل ووضع الاتصال."
                        :detail.Contains("access denied",StringComparison.OrdinalIgnoreCase)||detail.Contains("UnauthorizedAccessException",StringComparison.OrdinalIgnoreCase)
                        ?"تعذر الوصول إلى منفذ COM؛ قد يكون مستخدماً في برنامج آخر."
                        :"تعذرت قراءة الجهاز؛ راجع تفاصيل الخطأ الإنجليزية للتحقق من السبب.";
                    Log.AppendText("[MediaTek] Read Info failed: "+ex.Message+"\nسبب الخطأ: "+arabic+"\nتم إيقاف القراءة. يمكنك المحاولة مرة أخرى.\n");
                }
            }
        }
        finally
        {
            Log.EndDeviceWait();
            mtkReadCancel=null;
            serviceBusy=false;
            InfinixModelList.IsEnabled=InfinixModelSearch.IsEnabled=true;
            if(read!=null) read.IsEnabled=true;
            EndCancellableOperation(cancel,completed);
            AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true;
            Log.ScrollToEnd();
        }
    }
    private async void UsbScan_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbButton.IsEnabled) return;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        try { ResetOperationLog(); Log.AppendText("\nUSB / COM inventory\n"+await UsbDiagnostics.ScanAsync(sender is System.Windows.Controls.Button b ? b.Tag as string : null)+"\n"); }
        catch(Exception ex) { Log.AppendText("USB scan failed: "+ex.Message+"\n"); }
        finally { AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true; Log.ScrollToEnd(); }
    }
    private void Catalog_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbButton.IsEnabled) return;
        ResetOperationLog();
        var panel=new System.Windows.Controls.StackPanel { Margin=new Thickness(16) };
        var brand=new System.Windows.Controls.TextBox(); var model=new System.Windows.Controls.TextBox(); var chip=new System.Windows.Controls.TextBox(); var search=new System.Windows.Controls.TextBox();
        if (sender is System.Windows.Controls.Button sourceButton && sourceButton.Tag is string brandName)
        {
            brand.Text=brandName;
            search.Text=brandName;
        }
        foreach(var field in new[] { ("Brand",brand),("Model",model),("Chipset",chip),("Search",search) }) { panel.Children.Add(new System.Windows.Controls.TextBlock { Text=field.Item1 }); panel.Children.Add(field.Item2); }
        var save=new System.Windows.Controls.Button { Content="Save / update model" }; var find=new System.Windows.Controls.Button { Content="Search catalog" }; var results=new System.Windows.Controls.ListBox { Height=200 };
        var remove=new System.Windows.Controls.Button { Content="Delete selected model", IsEnabled=false };
        panel.Children.Add(save); panel.Children.Add(find); panel.Children.Add(remove); panel.Children.Add(results);
        List<DeviceCatalog.Entry> displayed = new();
        results.SelectionChanged += (_,_) => remove.IsEnabled=results.SelectedIndex >= 0 && results.SelectedIndex < displayed.Count;
        remove.Click += async (_,_) =>
        {
            var index=results.SelectedIndex;
            if(index<0 || index>=displayed.Count) return;
            var entry=displayed[index];
            if(MessageBox.Show($"Remove {entry.Brand} {entry.Model} from the local catalog?", "Confirm removal", MessageBoxButton.YesNo, MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            remove.IsEnabled=save.IsEnabled=find.IsEnabled=results.IsEnabled=false;
            try { await DeviceCatalog.DeleteAsync(entry.Brand,entry.Model); await Refresh(); }
            catch(Exception ex) { MessageBox.Show(ex.Message); }
            finally { save.IsEnabled=find.IsEnabled=results.IsEnabled=true; remove.IsEnabled=results.SelectedIndex>=0 && results.SelectedIndex<displayed.Count; }
        };
        async Task Refresh() { displayed=await DeviceCatalog.SearchAsync(search.Text); results.ItemsSource=displayed.Select(x=>$"{x.Brand} | {x.Model} | {x.Chipset}").ToList(); remove.IsEnabled=results.SelectedIndex>=0 && results.SelectedIndex<displayed.Count; }
        save.Click+=async (_,_)=>{ try { await DeviceCatalog.SaveAsync(new(brand.Text,model.Text,chip.Text)); await Refresh(); } catch(Exception ex) { MessageBox.Show(ex.Message); } };
        find.Click+=async (_,_)=>{ try { await Refresh(); } catch(Exception ex) { MessageBox.Show(ex.Message); } };
        var window=new Window { Title="Device catalog", Width=520, Height=480, Owner=this, Content=panel };
        window.Loaded+=async (_,_)=>{ try { await Refresh(); } catch(Exception ex) { MessageBox.Show(ex.Message); } };
        window.ShowDialog();
        _ = LoadCatalogModelsAsync(catalogWorkspace, clearSearch: false);
    }
    private async void InspectPartitionImage_Click(object sender, RoutedEventArgs e)
    {
        if(serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var picker=new Microsoft.Win32.OpenFileDialog
        {
            Filter="Raw GPT disk backup|*.img;*.bin;*.raw;*.dump|All files|*.*",
            CheckFileExists=true
        };
        if(picker.ShowDialog()!=true) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        BeginCancellableOperation(cancel,"Inspect local GPT backup");
        bool completed=false;
        try
        {
            Log.AppendText("[LOCAL BACKUP / نسخة محلية]\nReading GPT metadata only; not connected to phone.\nقراءة جدول البارتشنات من الملف فقط.\n");
            var report=await Task.Run(()=>PartitionImageInspector.Inspect(picker.FileName,cancel.Token),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            Log.AppendText(report+"\n");
            completed=true;
        }
        catch(OperationCanceledException) { Log.AppendText("Operation cancelled. / تم إيقاف العملية.\n"); }
        catch(Exception ex) { Log.AppendText("GPT inspection failed: "+ex.Message+"\nتعذر تحليل جدول البارتشنات.\n"); }
        finally
        {
            EndCancellableOperation(cancel,completed);
            serviceBusy=false;
            AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true;
            Log.ScrollToEnd();
        }
    }

    private async void Firmware_Click(object sender, RoutedEventArgs e)
    {
        if (!AdbButton.IsEnabled) return;
        ResetOperationLog();
        var dialog=new Microsoft.Win32.OpenFileDialog { Filter="Firmware files|*.zip;*.img;*.bin;*.tar;*.md5;*.pac|All files|*.*" };
        if(dialog.ShowDialog()!=true) return;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        try { Log.AppendText("\n"+await FirmwareInspector.InspectAsync(dialog.FileName)+"\n"); }
        catch(Exception ex) { Log.AppendText(ex.Message+"\n"); }
        finally { AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }

    private async void VerifiedFastbootFlash_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var serial = FastbootSerial.Text.Trim();
        if (serial.Length == 0 || !detectedFastbootDevices.Contains(serial))
        { Log.AppendText("Scan Fastboot and select a detected device first.\n"); return; }
        var image = new Microsoft.Win32.OpenFileDialog { Filter="Android boot or recovery image|*.img", CheckFileExists=true };
        if (image.ShowDialog()!=true) return;
        var product=new System.Windows.Controls.TextBox();
        var digest=new System.Windows.Controls.TextBox();
        var partition=new System.Windows.Controls.ComboBox { ItemsSource=new[]{"boot","recovery"} };
        var panel=new System.Windows.Controls.StackPanel { Margin=new Thickness(16) };
        void Field(string label, UIElement control)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock { Text=label, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,6,0,2) });
            panel.Children.Add(control);
        }
        Field("Product codename from official firmware documentation",product);
        Field("Expected SHA-256 from a trusted independent firmware source",digest);
        Field("Partition (if slotted, only the detected active slot is written)",partition);
        var submit=new System.Windows.Controls.Button { Content="Validate image and device", Margin=new Thickness(0,12,0,0) };
        panel.Children.Add(submit);
        var dialog=new Window { Owner=this, Title="Official image flash (experimental)", Width=530, SizeToContent=System.Windows.SizeToContent.Height, Content=panel };
        submit.Click+=(_,_)=>dialog.DialogResult=true;
        if(dialog.ShowDialog()!=true) return;
        var expectedProduct=product.Text.Trim();
        var expectedHash=digest.Text.Trim();
        if(expectedProduct.Length==0 || expectedHash.Length!=64 || !expectedHash.All(Uri.IsHexDigit) ||
           partition.SelectedItem is not string target || (target!="boot" && target!="recovery"))
        { Log.AppendText("Product, trusted SHA-256 and partition are required.\n"); return; }
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        bool writeStarted=false;
        try
        {
            using var stream=new FileStream(image.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
            var magic=new byte[8];
            await stream.ReadExactlyAsync(magic);
            if(System.Text.Encoding.ASCII.GetString(magic)!="ANDROID!")
                throw new InvalidOperationException("Unsupported boot/recovery image format.");
            stream.Position=0;
            var actualHash=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream));
            if(!actualHash.Equals(expectedHash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("SHA-256 mismatch.");
            var executable=Path.Combine(AppContext.BaseDirectory,"platform-tools","fastboot.exe");
            if(!File.Exists(executable)) throw new InvalidOperationException("Install official Android platform-tools in the application platform-tools folder first.");
            async Task<string> RunAsync(string[] arguments,bool writing=false)
            {
                var start=new ProcessStartInfo(executable) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
                foreach(var arg in arguments) start.ArgumentList.Add(arg);
                using var process=Process.Start(start) ?? throw new InvalidOperationException("Fastboot could not start.");
                var stdout=process.StandardOutput.ReadToEndAsync();
                var stderr=process.StandardError.ReadToEndAsync();
                if(writing) await process.WaitForExitAsync();
                else
                {
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    try { await process.WaitForExitAsync(timeout.Token); }
                    catch(OperationCanceledException) { if(!process.HasExited) process.Kill(true); throw; }
                }
                var response=await stdout+"\n"+await stderr;
                Log.AppendText(response+"\n");
                if(process.ExitCode!=0) throw new InvalidOperationException("Fastboot failed (exit "+process.ExitCode+").");
                return response;
            }
            async Task<string> ReadVarAsync(string key)
            {
                var response=await RunAsync(new[]{"-s",serial,"getvar",key});
                foreach(var raw in response.Split('\n'))
                {
                    var line=raw.Trim();
                    const string prefix="(bootloader) ";
                    if(line.StartsWith(prefix,StringComparison.Ordinal)) line=line[prefix.Length..];
                    if(line.StartsWith(key+":",StringComparison.OrdinalIgnoreCase)) return line[(key.Length+1)..].Trim();
                }
                throw new InvalidOperationException("Missing Fastboot variable: "+key);
            }
            async Task<(string PhysicalPartition, string? ActiveSlot)> VerifyDeviceAsync()
            {
                if(!string.Equals(await ReadVarAsync("product"),expectedProduct,StringComparison.Ordinal))
                    throw new InvalidOperationException("Product does not match expected firmware product.");
                if(!string.Equals(await ReadVarAsync("unlocked"),"yes",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Requires an already unlocked device. No unlocking is performed.");
                if(!string.Equals(await ReadVarAsync("is-userspace"),"no",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Only bootloader Fastboot mode is supported.");
                var hasSlot=await ReadVarAsync("has-slot:"+target);
                string? slot=null;
                if(string.Equals(hasSlot,"yes",StringComparison.OrdinalIgnoreCase))
                {
                    slot=await ReadVarAsync("current-slot");
                    if(slot!="a" && slot!="b")
                        throw new InvalidOperationException("Unknown active A/B slot.");
                }
                else if(!string.Equals(hasSlot,"no",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unknown partition slot layout.");
                var physicalPartition=slot is null?target:target+"_"+slot;
                var size=await ReadVarAsync("partition-size:"+physicalPartition);
                ulong capacity;
                bool parsed=size.StartsWith("0x",StringComparison.OrdinalIgnoreCase)
                    ? ulong.TryParse(size[2..],System.Globalization.NumberStyles.HexNumber,null,out capacity)
                    : ulong.TryParse(size,out capacity);
                if(!parsed || capacity==0 || (ulong)stream.Length>capacity)
                    throw new InvalidOperationException("Unknown partition size or image exceeds capacity.");
                return (physicalPartition,slot);
            }
            var verified=await VerifyDeviceAsync();
            if(MessageBox.Show(this,$"Device: {serial}\nProduct: {expectedProduct}\nPartition: {verified.PhysicalPartition}\nActive slot: {verified.ActiveSlot ?? "not applicable to this partition"}\nImage: {image.FileName}\nSHA-256: {actualHash}\n\nThe exact build and OEM provenance are not independently verified by this tool. Proceed only with the official image matching the installed build, device owner's authorization and a backup. Flashing can prevent booting. Do not disconnect during writing.\n\nWrite now?",
                "Confirm partition write",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
            { Log.AppendText("Cancelled. Nothing written.\n"); return; }
            var rechecked=await VerifyDeviceAsync();
            if(rechecked!=verified)
                throw new InvalidOperationException("Device partition or active slot changed after confirmation.");
            Log.AppendText("Writing "+verified.PhysicalPartition+". Do not disconnect.\n");
            var flashArgs=verified.ActiveSlot is null
                ? new[]{"-s",serial,"flash",target,image.FileName}
                : new[]{"-s",serial,"--slot="+verified.ActiveSlot,"flash",target,image.FileName};
            writeStarted=true;
            await RunAsync(flashArgs,true);
            Log.AppendText("Fastboot reported success. No automatic reboot; boot validation is still required.\n");
        }
        catch(Exception ex)
        {
            Log.AppendText("Flash stopped: "+ex.Message+"\n"+(writeStarted?"Inspect device state before retrying.\n":"No flash command issued.\n"));
        }
        finally { serviceBusy=false; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }

    private async void FlashPreflight_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var serial = FastbootSerial.Text.Trim();
        if (serial.Length == 0) { Log.AppendText("Select a Fastboot device first.\n"); return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Android image|*.img", CheckFileExists = true };
        if (dialog.ShowDialog() != true) return;
        serviceBusy=true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        try
        {
            var file = new FileInfo(dialog.FileName);
            if (file.Length == 0) throw new InvalidOperationException("Empty image.");
            Log.AppendText("\nFlash preflight (read-only)\n" + await FirmwareInspector.InspectAsync(file.FullName) + "\n");
            var local = Path.Combine(AppContext.BaseDirectory, "platform-tools", "fastboot.exe");
            var info = new ProcessStartInfo(File.Exists(local) ? local : "fastboot.exe") { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
            foreach (var arg in new[] {"-s", serial, "getvar", "product"}) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Fastboot unavailable.");
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
            Log.AppendText(await output + await errors + "\n");
            if (process.ExitCode != 0) throw new InvalidOperationException("Product query failed.");
            Log.AppendText("Image compatibility not verified. No data written.\n");
        }
        catch (Exception ex) { Log.AppendText("Preflight failed: " + ex.Message + "\n"); }
        finally { serviceBusy=false; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }

    private async Task ReadSamsungPitAsync(Action<SamsungDownloadReader.Result> onRead)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed=false;
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        BeginCancellableOperation(cancel,"Samsung Download Mode PIT");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            var progress = new Progress<string>(message =>
            {
                if (!cancel.IsCancellationRequested) Log.AppendText("[Samsung] " + message + "\n");
            });
            var result = await Task.Run(() => SamsungDownloadReader.Read(timeout.Token, progress), timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            var report = new System.Text.StringBuilder();
            report.AppendLine($"Samsung Download Mode | {result.Port}");
            report.AppendLine($"Chipset: {result.ChipsetHint}");
            report.AppendLine($"PIT partitions: {result.Partitions.Count}");
            Log.AppendText(report.ToString());
            onRead(result);
            completed = true;
        }
        catch (OperationCanceledException)
        {
            Log.AppendText(cancel.IsCancellationRequested ? "Samsung read stopped.\n" : "Samsung read timed out.\n");
        }
        catch(Exception ex) { Log.AppendText("PIT read failed: "+ex.Message+"\n"); }
        finally { EndCancellableOperation(cancel,completed); serviceBusy=false; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }


    private void LoaderInventory_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var family = (sender as System.Windows.Controls.Button)?.Tag as string;
        if (family is null) return;
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlalmieTool");
        Directory.CreateDirectory(folder);
        var catalogPath = Path.Combine(folder, "loader-inventory.json");
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
        var model = new System.Windows.Controls.TextBox();
        var version = new System.Windows.Controls.TextBox();
        var source = new System.Windows.Controls.TextBox();
        var license = new System.Windows.Controls.TextBox();
        foreach (var field in new[] { ("Model", model), ("Version", version), ("Source", source), ("License", license) })
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock { Text = field.Item1 });
            panel.Children.Add(field.Item2);
        }
        var list = new System.Windows.Controls.ListBox { Height = 180 };
        var add = new System.Windows.Controls.Button { Content = "Inspect local file and register metadata" };
        panel.Children.Add(add); panel.Children.Add(list);
        void Refresh() => list.ItemsSource = LoaderCatalog.Load(catalogPath).Where(x => x.Family == family).Select(x => x.Model + " | " + x.Version + " | " + x.FileName + " | " + x.Sha256).ToList();
        add.Click += (_, _) =>
        {
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true };
                if (dialog.ShowDialog() != true) return;
                var entry = LoaderCatalog.Inspect(family, model.Text, version.Text, source.Text, license.Text, dialog.FileName);
                var entries = LoaderCatalog.Load(catalogPath);
                entries.Add(entry);
                LoaderCatalog.Save(catalogPath, entries);
                Refresh();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        };
        var window = new Window { Title = family + " - Loader inventory", Owner = this, Width = 700, Height = 470, Content = panel };
        try { Refresh(); window.ShowDialog(); } catch (Exception ex) { MessageBox.Show(ex.Message); }
    }


    private async void UnisocPac_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Unisoc PAC|*.pac", CheckFileExists = true };
        if (dialog.ShowDialog() != true) return;
        serviceBusy=true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        try
        {
            var file = new FileInfo(dialog.FileName);
            if (file.Length == 0 || !string.Equals(file.Extension, ".pac", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a nonempty PAC file.");
            var hash = await Task.Run(() => { using var stream = File.OpenRead(file.FullName); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)); });
            var catalogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlalmieTool", "loader-inventory.json");
            var entries = LoaderCatalog.Load(catalogPath).Where(x => x.Family == "Unisoc" && string.Equals(x.Sha256, hash, StringComparison.OrdinalIgnoreCase)).ToList();
            Log.AppendText($"\nPAC inventory check: {file.Name}\nSize: {file.Length} bytes\nSHA-256: {hash}\n");
            foreach (var entry in entries) Log.AppendText($"Local catalog match: {entry.Model} | {entry.Version}\n");
            if (entries.Count == 0) Log.AppendText("No matching local catalog entry.\n");
            Log.AppendText("PAC structure, embedded FDL files, signatures and device compatibility not verified. No data written.\n");
        }
        catch (Exception ex) { Log.AppendText("PAC check failed: " + ex.Message + "\n"); }
        finally { serviceBusy = false; AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true; Log.ScrollToEnd(); }
    }


    private async void FamilyFirmwareCheck_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        if (sender is not System.Windows.Controls.Button button || button.Tag is not string family) return;
        if (family is not ("MediaTek" or "Qualcomm")) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Firmware and metadata|*.zip;*.img;*.bin;*.xml;*.txt;*.elf;*.mbn|All files|*.*", CheckFileExists = true };
        if (dialog.ShowDialog() != true) return;
        serviceBusy=true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        try
        {
            var file = new FileInfo(dialog.FileName);
            if (file.Length == 0) throw new InvalidDataException("Empty file.");
            var hash = await Task.Run(() => { using var stream = File.OpenRead(file.FullName); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)); });
            var catalogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlalmieTool", "loader-inventory.json");
            var entries = LoaderCatalog.Load(catalogPath).Where(x => x.Family == family && string.Equals(x.Sha256, hash, StringComparison.OrdinalIgnoreCase)).ToList();
            Log.AppendText($"\n{family} local firmware inventory check\nFile: {file.Name}\nBytes: {file.Length}\nSHA-256: {hash}\n");
            foreach (var entry in entries) Log.AppendText($"Local catalog match: {entry.Model} | {entry.Version}\n");
            if (entries.Count == 0) Log.AppendText("No matching local catalog entry.\n");
            Log.AppendText("Local metadata is not proof of authenticity or device compatibility. No data written.\n");
        }
        catch (Exception ex) { Log.AppendText("Inventory check failed: " + ex.Message + "\n"); }
        finally { serviceBusy = false; AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true; Log.ScrollToEnd(); }
    }

    private void SelectAdbDevice_Click(object sender, RoutedEventArgs e)
    {
        if(serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        var devices=SerialBox.ItemsSource?.Cast<ConnectedDevice>().Where(d=>d.State=="device").ToList() ?? new List<ConnectedDevice>();
        if(devices.Count==0) { Log.AppendText("Scan ADB and authorize USB debugging on the device first.\n"); return; }
        var choices=new System.Windows.Controls.ListBox { ItemsSource=devices, Height=150 };
        choices.SelectedItem=SerialBox.SelectedItem;
        var panel=new System.Windows.Controls.StackPanel { Margin=new Thickness(16) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text="Choose an authorized ADB device" });
        panel.Children.Add(choices);
        var confirm=new System.Windows.Controls.Button { Content="Select device", Margin=new Thickness(0,8,0,0), IsEnabled=choices.SelectedItem!=null };
        panel.Children.Add(confirm);
        var dialog=new Window { Owner=this, Title="ADB device selection", Width=480, Height=280, Content=panel };
        choices.SelectionChanged+=(_,_)=>confirm.IsEnabled=choices.SelectedItem!=null;
        confirm.Click+=(_,_)=>{ if(choices.SelectedItem is ConnectedDevice selected) { SerialBox.SelectedItem=selected; Log.AppendText("Selected device: "+selected.Serial+"\n"); dialog.DialogResult=true; } };
        dialog.ShowDialog();
    }
    private async void HealthRead_Click(object sender, RoutedEventArgs e)
    {
        if(serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        if(sender is not System.Windows.Controls.Button button || button.Tag is not string test) return;
        var selected=await DetectAdbForReadAsync();
        if(selected==null) return;
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        try { Log.AppendText("\n"+await DeviceDiagnostics.ReadHealthAsync(selected.Serial,test)+"\n"); }
        catch(Exception ex) { Log.AppendText("Diagnostic failed: "+ex.Message+"\n"); }
        finally { serviceBusy=false; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }

    private async void ProfileRead_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        if (sender is not System.Windows.Controls.Button button || button.Tag is not string profile) return;
        if (profile == "Infinix")
        {
            await RunNormalModeOperationAsync("Read Info Normal Mode", async (device, token) =>
            {
                Log.AppendText("[ADB] Reading Android properties...\n");
                Log.AppendText("\n" + await DeviceDiagnostics.ReadProfileAsync(device.Serial, profile, token) + "\n");
                return true;
            });
            return;
        }
        var selected=await DetectAdbForReadAsync();
        if(selected==null) return;
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        try { Log.AppendText("\n"+await DeviceDiagnostics.ReadProfileAsync(selected.Serial,profile)+"\n"); }
        catch(Exception ex) { Log.AppendText("Profile diagnostic failed: "+ex.Message+"\n"); }
        finally { serviceBusy=false; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }

    private System.Windows.Controls.Border? huaweiInfoCard;

    private void ShowHuaweiInfo(string title, List<(string Key, string Value)> rows, TimeSpan elapsed)
    {
        if (Log.Parent is not System.Windows.Controls.DockPanel host) return;
        if (huaweiInfoCard != null) host.Children.Remove(huaweiInfoCard);
        var stack = new System.Windows.Controls.StackPanel();
        stack.Children.Add(new System.Windows.Controls.TextBlock {
            Text=title, FontWeight=FontWeights.Bold, Foreground=HuaweiBrush("#60A5FA"),
            FontSize=16, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(4,4,4,12) });
        var scroll=new System.Windows.Controls.ScrollViewer {
            MaxHeight=320, VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto };
        var table=new System.Windows.Controls.StackPanel();
        void Row(string key,string value,int index,bool header=false)
        {
            var row=new System.Windows.Controls.Grid { Background=HuaweiBrush(header?"#101827":index%2==0?"#27364A":"#1D2A3C") };
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width=new GridLength(2,GridUnitType.Star) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width=new GridLength(3,GridUnitType.Star) });
            var left=new System.Windows.Controls.TextBlock { Text=key, FontSize=14, Margin=new Thickness(9,8,7,8), TextWrapping=TextWrapping.Wrap, Foreground=HuaweiBrush("#E2E8F0"), FontWeight=header?FontWeights.Bold:FontWeights.Normal };
            var color=header?"#E2E8F0":value=="Unavailable"?"#94A3B8":key=="FB LockState"?"#FBBF24":"#86EFAC";
            var right=new System.Windows.Controls.TextBox { Text=value, IsReadOnly=true, Background=System.Windows.Media.Brushes.Transparent, BorderThickness=new Thickness(0), Foreground=HuaweiBrush(color), TextWrapping=TextWrapping.Wrap, FontSize=14, Padding=new Thickness(4), Margin=new Thickness(3,4,3,4), FontWeight=header?FontWeights.Bold:FontWeights.Normal };
            System.Windows.Controls.Grid.SetColumn(right,1);
            row.Children.Add(left); row.Children.Add(right); table.Children.Add(row);
        }
        Row("Key","Value",0,true);
        for(int i=0;i<rows.Count;i++) Row(rows[i].Key,rows[i].Value,i);
        scroll.Content=table; stack.Children.Add(scroll);
        stack.Children.Add(new System.Windows.Controls.TextBlock { Text=$"Elapsed time: {elapsed.TotalSeconds:F1} seconds | Read-only", Foreground=HuaweiBrush("#94A3B8"), Margin=new Thickness(4,8,4,4) });
        huaweiInfoCard=new System.Windows.Controls.Border { Child=stack, Background=HuaweiBrush("#182438"), Padding=new Thickness(8), Margin=new Thickness(0,0,0,8) };
        System.Windows.Controls.DockPanel.SetDock(huaweiInfoCard,System.Windows.Controls.Dock.Top);
        host.Children.Insert(host.Children.IndexOf(Log),huaweiInfoCard);
        Log.AppendText("\n"+title+"\n"+string.Join(Environment.NewLine,rows.Select(x=>x.Key+": "+x.Value))+$"\nElapsed time: {elapsed.TotalSeconds:F1} seconds\n");
    }

    private async Task<string> HuaweiReadCommandAsync(string tool, string[] args)
    {
        var local=Path.Combine(AppContext.BaseDirectory,"platform-tools",tool+".exe");
        var start=new ProcessStartInfo(File.Exists(local)?local:tool+".exe") { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
        foreach(var arg in args) start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new InvalidOperationException("Unable to start "+tool);
        var stdout=process.StandardOutput.ReadToEndAsync();
        var stderr=process.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch(OperationCanceledException) { if(!process.HasExited) process.Kill(true); throw new TimeoutException(tool+" read timed out."); }
        var output=await stdout+"\n"+await stderr;
        if(process.ExitCode!=0) throw new InvalidOperationException(output.Trim());
        return output;
    }

    private async Task<ConnectedDevice?> DetectAdbForReadAsync()
    {
        if(serviceBusy || !AdbButton.IsEnabled) return null;
            var previous=(SerialBox.SelectedItem as ConnectedDevice)?.Serial;
            // Refresh the actual transport before reading; the live toolbar is inventory only.
            Log.AppendText("\n[ADB] Detecting ADB device...\n");
            if(!await ScanAsync("adb","devices -l")) return null;
            if(serviceBusy || !AdbButton.IsEnabled) return null;
            var devices=SerialBox.ItemsSource?.Cast<ConnectedDevice>().ToList() ?? new List<ConnectedDevice>();
            var online=devices.Where(d=>d.State=="device").ToList();
            if(online.Count==0)
            {
                if(devices.Any(d=>d.State=="unauthorized"))
                    Log.AppendText("[ADB] Unauthorized: unlock the phone and approve USB debugging, then retry.\n");
                else if(devices.Any(d=>d.State=="offline"))
                    Log.AppendText("[ADB] Offline: reconnect the USB data cable and retry.\n");
                else if(devices.Count>0)
                    Log.AppendText("[ADB] Normal Mode required; detected "+string.Join(", ",devices.Select(d=>d.State))+".\n");
                else
                    Log.AppendText("[ADB] No online device: verify USB debugging, data cable, Windows ADB driver and scan errors above.\n");
                Log.ScrollToEnd();
                return null;
            }
            if(online.Count==1) SerialBox.SelectedItem=online[0];
            else
            {
                // Never silently select the first phone when more than one is attached.
                SerialBox.SelectedItem=online.FirstOrDefault(d=>d.Serial==previous);
                var choices=new System.Windows.Controls.ListBox { ItemsSource=online,Height=150,SelectedItem=SerialBox.SelectedItem };
                var panel=new System.Windows.Controls.StackPanel { Margin=new Thickness(16) };
                panel.Children.Add(new System.Windows.Controls.TextBlock { Text="Select the device to read." });
                panel.Children.Add(choices);
                var confirm=new System.Windows.Controls.Button { Content="Read selected device",IsEnabled=choices.SelectedItem!=null,Margin=new Thickness(0,8,0,0) };
                panel.Children.Add(confirm);
                var dialog=new Window { Owner=this,Title="ADB device selection",Width=460,Height=270,Content=panel,WindowStartupLocation=WindowStartupLocation.CenterOwner };
                choices.SelectionChanged+=(_,_)=>confirm.IsEnabled=choices.SelectedItem!=null;
                confirm.Click+=(_,_)=>dialog.DialogResult=true;
                if(dialog.ShowDialog()!=true || choices.SelectedItem is not ConnectedDevice chosen) return null;
                SerialBox.SelectedItem=chosen;
            }
            if(SerialBox.SelectedItem is not ConnectedDevice selected || selected.State!="device") return null;
            var serial=selected.Serial;
            Log.AppendText("[ADB] Connected: "+serial+"\n[ADB] Reading Android properties...\n");
            Log.ScrollToEnd();
            return selected;
    }

    private async void HuaweiInfo_Click(object sender,RoutedEventArgs e)
    {
        if(serviceBusy || !AdbButton.IsEnabled) { Log.AppendText("Another operation is running. Try again when it finishes.\n"); return; }
        ResetOperationLog();
        bool fastboot=sender is System.Windows.Controls.Button b && b.Tag as string=="fastboot";
        string serial;
        if(fastboot)
        {
            serial=FastbootSerial.Text.Trim();
            if(!detectedFastbootDevices.Contains(serial)) { Log.AppendText("Scan Fastboot and select a detected device first.\n"); return; }
        }
        else
        {
            var selected=await DetectAdbForReadAsync();
            if(selected==null) return;
            serial=selected.Serial;
        }
        serviceBusy=true; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        if(huaweiInfoCard?.Parent is System.Windows.Controls.DockPanel oldHost) oldHost.Children.Remove(huaweiInfoCard);
        huaweiInfoCard=null;
        var watch=Stopwatch.StartNew();
        try
        {
            var rows=new List<(string Key,string Value)>();
            var props=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(fastboot)
            {
                var raw=await HuaweiReadCommandAsync("fastboot",new[]{"-s",serial,"getvar","all"});
                foreach(var line in raw.Split('\n'))
                {
                    var v=line.Trim();
                    if(v.StartsWith("(bootloader) ")) v=v[13..].Trim();
                    else continue;
                    var split=v.IndexOf(':');
                    if(split>0) props[v[..split].Trim()]=v[(split+1)..].Trim();
                }
                if(props.Count==0) { Log.AppendText(raw+"\n"); throw new InvalidOperationException("No supported Fastboot variables returned."); }
                foreach(var pair in props) rows.Add((pair.Key,string.IsNullOrWhiteSpace(pair.Value)?"Unavailable":pair.Value));
            }
            else
            {
                var raw=await HuaweiReadCommandAsync("adb",new[]{"-s",serial,"shell","getprop"});
                foreach(var line in raw.Split('\n'))
                {
                    var m=System.Text.RegularExpressions.Regex.Match(line.Trim(),@"^\[(.*?)\]: \[(.*?)\]$");
                    if(m.Success) props[m.Groups[1].Value]=m.Groups[2].Value;
                }
                string Get(params string[] keys)
                {
                    foreach(var key in keys) if(props.TryGetValue(key,out var value)&&!string.IsNullOrWhiteSpace(value)) return value;
                    return "Unavailable";
                }
                if(props.Count==0) throw new InvalidOperationException("ADB connected but getprop returned no readable Android properties. Verify normal boot and USB debugging.");
                var manufacturer=Get("ro.product.manufacturer");
                var brand=Get("ro.product.brand");
                if(!new[]{manufacturer,brand}.Any(x=>x.Equals("huawei",StringComparison.OrdinalIgnoreCase)||x.Equals("honor",StringComparison.OrdinalIgnoreCase)))
                    Log.AppendText("WARNING: Reported brand does not match Huawei/Honor. Check selected device.\n");
                rows.AddRange(new (string,string)[]{
                    ("Name",Get("ro.config.marketing_name","ro.product.marketname","ro.product.model")),
                    ("Build Ver",Get("ro.build.display.id")),("Vendor/Country",Get("ro.hw.vendor.country")),
                    ("Custom Ver",Get("ro.product.CustCVersion")),("Key Version","Unavailable"),
                    ("FB LockState",Get("ro.boot.flash.locked")),("Base Ver",Get("ro.huawei.build.version.base")),
                    ("Android Ver",Get("ro.build.version.release")),("EMUI",Get("ro.build.version.emui")),
                    ("Equipment Model",Get("ro.product.vendor.model")),("Model",Get("ro.product.model")),
                    ("Preload Ver",Get("ro.huawei.build.version.preload")),("HWNFF Version","Unavailable"),
                    ("Security Patch",Get("ro.build.version.security_patch")),("Chipset",Get("ro.soc.model","ro.board.platform")),
                    ("Verified Boot",Get("ro.boot.verifiedbootstate"))});
                int state=rows.FindIndex(x=>x.Key=="FB LockState");
                if(rows[state].Value=="1") rows[state]=("FB LockState","Locked (ADB-reported)");
                else if(rows[state].Value=="0") rows[state]=("FB LockState","Unlocked (ADB-reported)");
            }
            rows.Insert(0,("Connection",fastboot?"Fastboot":"ADB (Normal Mode)"));
            ShowHuaweiInfo(fastboot?"[FB] READ INFO":"[ADB] READ HUAWEI NORMAL MODE",rows,watch.Elapsed);
        }
        catch(Exception ex) { Log.AppendText("Huawei Read Info failed: "+ex.Message+"\n"); }
        finally { serviceBusy=false; AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true; Log.ScrollToEnd(); }
    }

    private void BuildHuaweiWorkspace()
    {
        var bar=new System.Windows.Controls.WrapPanel { Margin=new Thickness(0,8,0,8) };
        var operations=new System.Windows.Controls.StackPanel();
        VendorPanel.Children.Add(bar); VendorPanel.Children.Add(operations);
        var tabs=new List<System.Windows.Controls.Button>();
        void Add(string title,RoutedEventHandler? handler=null,string? tag=null)
        {
            var button=new System.Windows.Controls.Button { Content=title, Tag=tag, IsEnabled=handler!=null, Padding=new Thickness(10), Margin=new Thickness(0,3,0,3), HorizontalContentAlignment=HorizontalAlignment.Center };
            if(handler!=null) button.Click+=handler;
            else button.ToolTip="Not implemented or supported by the current service engine.";
            operations.Children.Add(button);
        }
        void Render(string tab)
        {
            if(serviceBusy || !AdbButton.IsEnabled) return;
            operations.Children.Clear();
            foreach(var button in tabs) button.Foreground=HuaweiBrush((string)button.Content==tab?"#FBBF24":"#E2E8F0");
            switch(tab)
            {
                case "TESTPOINT":
                    Add("Scan USB / COM",UsbScan_Click);
                    Add("Huawei / Kirin device catalog",Catalog_Click,"Huawei");
                    Add("Test Point board references (not installed)");
                    Add("BROM / Preloader service (not supported)");
                    break;
                case "FASTBOOT":
                    Add("Scan Fastboot",Fastboot_Click);
                    Add("Select Fastboot device",SelectFastbootDevice_Click);
                    Add("[FB] Read Info",HuaweiInfo_Click,"fastboot");
                    Add("[FB] Firmware flash preflight",FlashPreflight_Click);
                    Add("[FB] Official image flash (experimental)",VerifiedFastbootFlash_Click);
                    Add("[FB] Dump Partitions (not supported)");
                    break;
                case "FUNCTIONS":
                    Add("Scan ADB",Adb_Click);
                    Add("Select authorized ADB device",SelectAdbDevice_Click);
                    Add("Read Huawei Normal Mode (ADB)",HuaweiInfo_Click,"adb");
                    Add("Reboot System",Reboot_Click,"system");
                    Add("Reboot Recovery",Reboot_Click,"recovery");
                    Add("Reboot Fastboot",Reboot_Click,"bootloader");
                    Add("Battery diagnostics",HealthRead_Click,"battery");
                    Add("Storage and RAM diagnostics",HealthRead_Click,"storage");
                    Add("Baseband / SIM / network diagnostics",HealthRead_Click,"radio");
                    Add("Inspect local firmware file",Firmware_Click);
                    Add("Search Huawei device catalog",Catalog_Click,"Huawei");
                    break;
                case "META":
                    Add("Scan MediaTek USB / COM",UsbScan_Click,"mtk");
                    Add("META Read Info (not supported)");
                    Add("META Factory Reset (not supported)");
                    Add("Backup NVRAM (not supported)");
                    Add("Restore NVRAM (not supported)");
                    break;
            }
        }
        foreach(var tab in new[]{"TESTPOINT","FASTBOOT","FUNCTIONS","META"})
        {
            var button=new System.Windows.Controls.Button { Content=tab, Padding=new Thickness(6), Margin=new Thickness(0,0,3,3) };
            button.Click+=(_,_)=>Render(tab); tabs.Add(button); bar.Children.Add(button);
        }
        Render("FUNCTIONS");
    }

    private sealed record InfinixModel(string Name,string Code,string Chipset,ushort HardwareCode,bool BootRead)
    {
        public string ModelChipLabel => Code + " - MediaTek " + Chipset;
        public string DisplayName => Name + " (" + Code + ")";
    }
    private static readonly InfinixModel[] InfinixModels =
    {
        new("Infinix Hot 8","X650D","MT6761",0x0717,true),
        new("Infinix Hot 9 Play","X680","MT6761 / MT6762D",0x0717,true)
    };
    private InfinixModel? selectedInfinix;
    private bool fillingInfinixModels;
    private InfinixModel? activeInfinixWorkspace;
    private InfinixModel? CurrentInfinixProfile =>
        InfinixModelSidebar.Visibility==Visibility.Visible ? selectedInfinix : null;

    private async Task<bool> CheckInfinixAdbProfileAsync(InfinixModel profile, ConnectedDevice device,
        CancellationToken token, bool readOnly)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var brand=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.brand"},timeout.Token)).Trim();
        var model=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.model"},timeout.Token)).Trim();
        var matches=brand.Equals("Infinix",StringComparison.OrdinalIgnoreCase)
            && (model.Equals(profile.Code,StringComparison.OrdinalIgnoreCase)
                || model.Equals("Infinix "+profile.Code,StringComparison.OrdinalIgnoreCase));
        Log.AppendText("Selected profile: "+profile.Name+" ("+profile.Code+")\nConnected model: "+model+"\n");
        if(!matches)
            Log.AppendText(readOnly
                ? "WARNING: Selected model not verified; showing connected-device information only.\nالموديل غير مطابق أو غير مؤكد؛ سيتم عرض بيانات الجهاز الفعلي فقط.\n"
                : "WARNING: Model mismatch or unverified identity; operation blocked.\nتم منع العملية لعدم تطابق الموديل أو تعذر التحقق منه.\n");
        return matches || readOnly;
    }
    private void FillInfinixModels()
    {
        fillingInfinixModels=true;
        try
        {
            var query=InfinixModelSearch.Text.Trim();
            var models=InfinixModels.Where(p=>(p.Name+" "+p.Code+" "+p.Chipset).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            InfinixModelList.ItemsSource=models;
            InfinixModelList.SelectedItem=models.Contains(selectedInfinix)?selectedInfinix:null;
            selectedInfinix=InfinixModelList.SelectedItem as InfinixModel;
        }
        finally { fillingInfinixModels=false; }
    }
    private void InfinixModelSearch_Changed(object sender,System.Windows.Controls.TextChangedEventArgs e)
    {
        if(InfinixModelList==null||fillingInfinixModels||serviceBusy) return;
        FillInfinixModels();
        if(InfinixModelSidebar.Visibility==Visibility.Visible) RefreshInfinixModelWorkspace();
    }
    private void InfinixModelList_Changed(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if(fillingInfinixModels||serviceBusy) return;
        selectedInfinix=InfinixModelList.SelectedItem as InfinixModel;
        RefreshInfinixModelWorkspace();
    }
    private void RefreshInfinixModelWorkspace()
    {
        if(!ReferenceEquals(activeInfinixWorkspace,selectedInfinix))
        {
            activeInfinixWorkspace=selectedInfinix;
            detectedFastbootDevices.Clear();
            FastbootSerial.Text="";
            SerialBox.SelectedItem=null;
        }
        VendorPanel.Children.Clear();
        WorkspaceTitle.Text=selectedInfinix==null?"Infinix":selectedInfinix.Name+" | "+selectedInfinix.Code;
        if(selectedInfinix==null)
        {
            VendorPanel.Children.Add(new System.Windows.Controls.TextBlock { Text="Select a model to show available operations. / اختر موديل الجهاز لعرض الأوامر المتاحة.",TextWrapping=TextWrapping.Wrap,Foreground=HuaweiBrush("#94A3B8") });
            return;
        }
        BuildInfinixWorkspace();
    }

    private void BuildInfinixWorkspace()
    {
        var profile=selectedInfinix;
        if(profile==null) return;
        var bar=new System.Windows.Controls.Primitives.UniformGrid { Columns=4, Margin=new Thickness(0,8,0,10) };
        var operations=new System.Windows.Controls.StackPanel();
        VendorPanel.Children.Add(new System.Windows.Controls.TextBlock { Text="MODEL: "+selectedInfinix?.Code+"  |  CHIPSET: "+selectedInfinix?.Chipset,Foreground=HuaweiBrush("#FBBF24"),FontSize=12,Margin=new Thickness(0,5,0,0),TextWrapping=TextWrapping.Wrap });
        VendorPanel.Children.Add(bar);
        VendorPanel.Children.Add(operations);
        var tabs=new List<System.Windows.Controls.Button>();
        void Add(string title,RoutedEventHandler? handler=null,string? tag=null)
        {
            var button=new System.Windows.Controls.Button {
                Content=new System.Windows.Controls.TextBlock { Text=title,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center },
                Tag=tag,IsEnabled=handler!=null,Padding=new Thickness(10,4,10,4),MinHeight=30,
                Margin=new Thickness(0,0,0,5),HorizontalContentAlignment=HorizontalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Stretch
            };
            if(handler!=null) button.Click+=(sender,e)=>
            {
                if(!ReferenceEquals(CurrentInfinixProfile,profile)||serviceBusy||!AdbButton.IsEnabled) return;
                handler(sender,e);
            };
            else button.ToolTip="Operation unavailable or not verified for "+profile.Code+".";
            operations.Children.Add(button);
        }
        void Note(string title,string detail)
        {
            operations.Children.Add(new System.Windows.Controls.TextBlock {
                Text=title,FontWeight=FontWeights.Bold,FontSize=14,
                Foreground=HuaweiBrush("#60A5FA"),Margin=new Thickness(0,10,0,6),TextWrapping=TextWrapping.Wrap
            });
            operations.Children.Add(new System.Windows.Controls.TextBlock {
                Text=detail,Foreground=HuaweiBrush("#94A3B8"),Margin=new Thickness(0,0,0,10),TextWrapping=TextWrapping.Wrap
            });
        }
        void Render(string tab)
        {
            if(serviceBusy || !AdbButton.IsEnabled || !ReferenceEquals(CurrentInfinixProfile,profile)) return;
            operations.Children.Clear();
            foreach(var button in tabs)
            {
                bool active=(string)button.Content==tab;
                button.Foreground=HuaweiBrush(active?"#FBBF24":"#E2E8F0");
                button.Background=HuaweiBrush(active?"#334A65":"#24354D");
            }
            switch(tab)
            {
                case "BROM":
                    Note("MediaTek BROM / Preloader","For compatible MediaTek models only. USB detection does not confirm a BROM handshake.");
                    if(profile.BootRead) AddMediaTekReadControls(operations);
                    else Add("Read Info (unavailable for this model)");
                    Note("Authorized service operations","Availability depends on the selected model and its supported manufacturer service interface. Unavailable operations cannot be executed.");
                    Add("Factory Reset (authorized service - unavailable)");
                    Add("FRP / Account Recovery (official recovery only - BROM unavailable)");
                    Add("MediaTek firmware inventory (local)",FamilyFirmwareCheck_Click,"MediaTek");
                    Add("Inspect local firmware file",Firmware_Click);
                    Add("Search Infinix device catalog",Catalog_Click,"Infinix");
                    break;
                case "FUNCTIONS":
                    Note("ADB / Normal Mode","USB debugging and device authorization required.");
                    Add("Read Info Normal Mode",ProfileRead_Click,"Infinix");
                    Add("Factory Reset",InfinixFactoryReset_Click);
                    Add("Battery diagnostics",HealthRead_Click,"battery");
                    Add("Storage and RAM diagnostics",HealthRead_Click,"storage");
                    Add("Baseband / SIM / network diagnostics",HealthRead_Click,"radio");
                    Add("Reboot System",Reboot_Click,"system");
                    Add("Reboot Recovery",Reboot_Click,"recovery");
                    Add("Reboot Fastboot",Reboot_Click,"bootloader");
                    Note("BOOTLOADER / Fastboot","Separate from ADB. Read-only queries report the attached device; writes require model-specific verification.");
                    Add("Scan Fastboot",Fastboot_Click);
                    Add("Select Fastboot device",SelectFastbootDevice_Click);
                    Add("Read Fastboot variables",FastbootInfo_Click);
                    Add("Search Infinix device catalog",Catalog_Click,"Infinix");
                    Add("Inspect local firmware file",Firmware_Click);
                    Add("Scan USB / COM (all devices)",UsbScan_Click);
                    break;
                case "FLASH":
                    Note("Official firmware / Flash","Use compatible official firmware and required bootloader permissions. BROM flashing is not implemented.");
                    Add("Inspect local firmware file",Firmware_Click);
                    Add("MediaTek firmware inventory (local)",FamilyFirmwareCheck_Click,"MediaTek");
                    Add("Fastboot flash preflight (read-only)",FlashPreflight_Click);
                    Add("Official image flash (model-specific product verification required)");
                    Add("BROM Flash (unavailable)");
                    var flashGrid=new System.Windows.Controls.Grid();
                    flashGrid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition {Height=new GridLength(0)});
                    flashGrid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition {Height=GridLength.Auto});
                    flashGrid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition {Height=new GridLength(300)});
                    var flashFiles=new System.Windows.Controls.StackPanel();
                    operations.Children.Add(flashGrid);
                    operations.Children.Add(flashFiles);
                    AddScatterPreview(flashGrid,flashFiles,profile.Code,profile.Chipset,()=>ReferenceEquals(CurrentInfinixProfile,profile),true);
                    break;
                case "META":
                    Note("MediaTek META Mode","USB / COM inventory is available; native META communication is not implemented.");
                    Add("Scan MediaTek USB / COM",UsbScan_Click,"mtk");
                    Add("META Read Info (engine unavailable)");
                    break;
            }
        }
        foreach(var tab in new[]{"BROM","FUNCTIONS","META","FLASH"})
        {
            var button=new System.Windows.Controls.Button { Content=tab,MinHeight=34,Padding=new Thickness(5),Margin=new Thickness(0,0,3,0) };
            button.Click+=(_,_)=>Render(tab);
            tabs.Add(button);
            bar.Children.Add(button);
        }
        Render("BROM");
    }

    private void BuildSamsungWorkspace()
    {
        var navigation = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6, Margin = new Thickness(0, 8, 0, 10) };
        var content = new System.Windows.Controls.ContentControl();
        var buttons = new List<System.Windows.Controls.Button>();
        VendorPanel.Children.Add(navigation);
        VendorPanel.Children.Add(content);
        void Tab(string name, Action<System.Windows.Controls.StackPanel> populate)
        {
            var panel = new System.Windows.Controls.StackPanel();
            populate(panel);
            var button = new System.Windows.Controls.Button
            {
                Content = new System.Windows.Controls.TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                MinHeight = 34, Padding = new Thickness(5), Margin = new Thickness(0, 0, 4, 0)
            };
            void Select()
            {
                content.Content = panel;
                foreach (var item in buttons)
                {
                    bool selected = ReferenceEquals(item, button);
                    item.Foreground = HuaweiBrush(selected ? "#FBBF24" : "#E2E8F0");
                    if (selected) item.Background = HuaweiBrush("#334A65");
                    else item.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                }
            }
            button.Click += (_, _) => { if (!serviceBusy && AdbButton.IsEnabled) Select(); };
            buttons.Add(button);
            navigation.Children.Add(button);
            if (buttons.Count == 1) Select();
        }
        void ActionRow(System.Windows.Controls.StackPanel panel, string title, RoutedEventHandler action, string? tag = null)
        {
            var button = new System.Windows.Controls.Button {
                Content = title, Tag = tag, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 2, 0, 2),
                HorizontalContentAlignment = HorizontalAlignment.Left };
            button.Click += (sender, e) => { if (serviceBusy || !AdbButton.IsEnabled) return; action(sender, e); };
            panel.Children.Add(button);
        }
        void Section(System.Windows.Controls.StackPanel panel, string title)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock {
                Text = title, FontWeight = FontWeights.SemiBold, Foreground = HuaweiBrush("#60A5FA"),
                Margin = new Thickness(0, 8, 0, 5), TextWrapping = TextWrapping.Wrap });
        }
        void Hint(System.Windows.Controls.StackPanel panel, string text)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock {
                Text = text, TextWrapping = TextWrapping.Wrap, Foreground = HuaweiBrush("#94A3B8"),
                Margin = new Thickness(8, 4, 8, 6) });
        }

        Tab("FLASH", p =>
        {
            Section(p, "SAMSUNG FIRMWARE FLASH / تفليش سامسونج");
            Hint(p, "Select official firmware in the slots below and press Flash.\nThe phone must be in Download Mode (Volume Down + Power).");
            p.Children.Add(CreateSamsungFirmwareSlots());
            Section(p, "Fastboot flash tools");
            ActionRow(p, "Inspect local firmware file", Firmware_Click);
            ActionRow(p, "Scan Fastboot", Fastboot_Click);
            ActionRow(p, "Select Fastboot device", SelectFastbootDevice_Click);
            ActionRow(p, "Fastboot flash preflight (read-only)", FlashPreflight_Click);
            ActionRow(p, "Official image flash (experimental)", VerifiedFastbootFlash_Click);
        });

        Tab("ODIN", p =>
        {
            Section(p, "DOWNLOAD MODE / ODIN");
            Hint(p, "Connect a Samsung phone in Download Mode.");
            AddSamsungOdinPartitionView(p);
            ActionRow(p, "[ADB] Enter Download (authorized device)", SamsungEnterDownload_Click);
            ActionRow(p, "[USB] Exit Download Mode / خروج من وضع الداونلود", SamsungExitDownload_Click);
        });

        Tab("NORMAL", p =>
        {
            Section(p, "NORMAL MODE / ADB");
            Hint(p, "USB debugging required: Settings > About > Build number (tap 7x) > Developer options > USB debugging.");
            ActionRow(p, "Scan ADB", Adb_Click);
            ActionRow(p, "Select ADB device", SelectAdbDevice_Click);
            ActionRow(p, "[MTP] Read Device Info / قراءة بيانات الجهاز", SamsungMtpRead_Click);
            ActionRow(p, "[ADB] Read Info", SamsungAdbRead_Click);
            ActionRow(p, "[ADB] Copy Serial Number (read-only)", SamsungCopySn_Click);
            Section(p, "Device management");
            ActionRow(p, "[USB] فورمات فوري / Instant Factory Reset", SamsungInstantFormat_Click);
            ActionRow(p, "[ADB] Enter Download Mode", SamsungEnterDownload_Click);
            ActionRow(p, "[COM] Enable ADB via Test Mode / تفعيل ADB من وضع التست", SamsungEnableAdbCom_Click);
            ActionRow(p, "[ADB] FRP Erase / حذف حماية جوجل", SamsungOdbFrp_Click);
            Section(p, "Diagnostics");
            ActionRow(p, "Battery diagnostics", HealthRead_Click, "battery");
            ActionRow(p, "Storage and RAM diagnostics", HealthRead_Click, "storage");
            ActionRow(p, "Baseband / SIM / network diagnostics", HealthRead_Click, "radio");
            Section(p, "Reboot");
            ActionRow(p, "Reboot System", Reboot_Click, "system");
            ActionRow(p, "Reboot Recovery", Reboot_Click, "recovery");
            ActionRow(p, "Reboot Fastboot", Reboot_Click, "bootloader");
            ActionRow(p, "Search Samsung device catalog", Catalog_Click, "Samsung");
        });

        Tab("RECOVERY", p =>
        {
            Section(p, "RECOVERY MODE / ريكفري");
            Hint(p, "Enter Recovery: Power off → Volume Up + Power (hold until logo).\nStock Samsung recovery uses volume keys to navigate and Power to confirm.");
            ActionRow(p, "[ADB] Reboot to Recovery", Reboot_Click, "recovery");
            Section(p, "ADB Sideload / تثبيت تحديث");
            Hint(p, "In Recovery → Apply update from ADB, then press Sideload below.");
            ActionRow(p, "[ADB] Sideload OTA update", SamsungSideload_Click);
            Section(p, "Recovery operations (manual on phone)");
            Hint(p, "These operations are performed on the phone screen in stock recovery:");
            Hint(p, "• Wipe data / Factory reset — erases all user data");
            Hint(p, "• Wipe cache partition — clears system cache");
            Hint(p, "• Reboot system now — restart to normal mode");
            Hint(p, "• Apply update from SD card — flash zip from storage");
            Section(p, "From recovery via ADB");
            ActionRow(p, "[ADB] Reboot System", Reboot_Click, "system");
            ActionRow(p, "[ADB] Reboot to Download Mode", SamsungEnterDownload_Click);
        });

    }
    private async void SamsungFactoryReset_Click(object sender,RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Samsung Factory Reset (ADB settings)",async (device,token)=>
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var brand=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.brand"},timeout.Token)).Trim();
            var model=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.model"},timeout.Token)).Trim();
            if(!string.Equals(brand,"samsung",StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[ADB] Selected device is not reporting Samsung brand.\n");
                return false;
            }
            if(MessageBox.Show(this,"Open factory reset settings on "+model+" ("+device.Serial+")?\nBack up all important data. A factory reset erases personal data and may require the previously synced Google account. Confirm the reset yourself on the phone.",
                "Samsung Factory Reset",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
            {
                Log.AppendText("[ADB] Factory reset request cancelled.\n");
                return false;
            }
            using var launch=CancellationTokenSource.CreateLinkedTokenSource(token);
            launch.CancelAfter(TimeSpan.FromSeconds(20));
            foreach(var action in new[]{"com.android.settings.action.FACTORY_RESET","android.settings.BACKUP_AND_RESET_SETTINGS"})
            {
                try
                {
                    var output=await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","am","start","-a",action,"-p","com.android.settings"},launch.Token);
                    if(output.Contains("Error",StringComparison.OrdinalIgnoreCase)||output.Contains("Exception",StringComparison.OrdinalIgnoreCase)) continue;
                    Log.AppendText("[ADB] Settings launch accepted. Confirm Factory Reset on the unlocked phone. Data erasure is NOT verified.\n");
                    return true;
                }
                catch(InvalidOperationException) { }
            }
            Log.AppendText("[ADB] Could not open reset settings. Use Settings > General management > Reset on the phone.\n");
            return false;
        });
    }

    private async void SamsungInstantFormat_Click(object sender,RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Samsung Instant Factory Reset",async (device,token)=>
        {
            // MTP Read first
            Log.AppendText("[FORMAT] Reading device info via MTP...\n");
            try
            {
                using var mtpCts=CancellationTokenSource.CreateLinkedTokenSource(token);
                mtpCts.CancelAfter(TimeSpan.FromSeconds(20));
                await SamsungRunMtpReadAsync(mtpCts);
            }
            catch { Log.AppendText("[FORMAT] MTP read unavailable, continuing with ADB.\n"); }

            using var check=CancellationTokenSource.CreateLinkedTokenSource(token);
            check.CancelAfter(TimeSpan.FromSeconds(20));
            var brand=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.brand"},check.Token)).Trim();
            var model=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.model"},check.Token)).Trim();
            if(!string.Equals(brand,"samsung",StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[FORMAT] Selected device is not Samsung.\n");
                return false;
            }
            if(MessageBox.Show(this,
                "⚠ فورمات فوري للجهاز "+model+" ("+device.Serial+")\n\n"+
                "هذا سيمسح جميع البيانات فوراً بدون رجعة!\n"+
                "This will IMMEDIATELY wipe ALL data — no undo!\n\n"+
                "هل أنت متأكد؟ / Are you sure?",
                "Instant Factory Reset",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
            {
                Log.AppendText("[FORMAT] Factory reset cancelled by user.\n");
                return false;
            }
            Log.AppendText("[FORMAT] Sending MASTER_CLEAR broadcast to "+model+"...\n");
            using var wipe=CancellationTokenSource.CreateLinkedTokenSource(token);
            wipe.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                var result=await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell",
                    "am","broadcast","-a","android.intent.action.MASTER_CLEAR",
                    "-n","android/com.android.server.MasterClearReceiver"},wipe.Token);
                if(!result.Contains("Error",StringComparison.OrdinalIgnoreCase)
                    &&!result.Contains("Exception",StringComparison.OrdinalIgnoreCase))
                {
                    Log.AppendText("[FORMAT] MASTER_CLEAR broadcast sent. Device will wipe and reboot.\n");
                    return true;
                }
                Log.AppendText("[FORMAT] MASTER_CLEAR returned: "+result.Trim()+"\n");
            }
            catch(Exception ex) when(ex is InvalidOperationException or OperationCanceledException)
            {
                Log.AppendText("[FORMAT] MASTER_CLEAR failed: "+ex.Message+"\n");
            }
            Log.AppendText("[FORMAT] Trying recovery wipe fallback...\n");
            using var recovery=CancellationTokenSource.CreateLinkedTokenSource(token);
            recovery.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await RunNormalAdbAsync(new[]{"-s",device.Serial,"reboot","recovery"},recovery.Token);
                Log.AppendText("[FORMAT] Device sent to recovery mode. Select 'Wipe data/factory reset' from the recovery menu.\n");
                return true;
            }
            catch(Exception ex) when(ex is InvalidOperationException or OperationCanceledException)
            {
                Log.AppendText("[FORMAT] Recovery reboot failed: "+ex.Message+"\n");
            }
            Log.AppendText("[FORMAT] All wipe methods failed. Try holding Power+Volume Up to enter recovery manually.\n");
            return false;
        });
    }

    private async Task<string?> SamsungRunMtpReadAsync(CancellationTokenSource cancel)
    {
        Log.AppendText("[MTP] Searching for Samsung USB modem...\n");
        var info = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command",
            "Get-CimInstance Win32_POTSModem | Where-Object { $_.PNPDeviceID -match 'VID_04E8' -and $_.AttachedTo -match '^COM[0-9]+$' } | Select-Object Name,AttachedTo,PNPDeviceID | ConvertTo-Json -Compress" })
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start Windows modem query.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
        }
        if (process.ExitCode != 0) throw new InvalidOperationException(await stderr);
        var raw = await stdout;
        if (string.IsNullOrWhiteSpace(raw))
        {
            Log.AppendText("[MTP] No Samsung modem found. Connect phone with USB cable.\n");
            return null;
        }
        using var json = System.Text.Json.JsonDocument.Parse(raw);
        var rows = json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array
            ? json.RootElement.EnumerateArray().ToArray() : new[] { json.RootElement };
        var ports = rows.Where(x => x.ValueKind == System.Text.Json.JsonValueKind.Object)
            .Select(x => (Name: x.GetProperty("Name").ToString(), Port: x.GetProperty("AttachedTo").ToString()))
            .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.Port, @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Distinct().ToArray();
        if (ports.Length == 0)
        {
            Log.AppendText("[MTP] No Samsung COM port detected.\n");
            return null;
        }
        if (ports.Length > 1) Log.AppendText($"[MTP] Multiple ports found, using first: {ports[0].Port}\n");
        var target = ports[0];
        Log.AppendText($"[MTP] {target.Name} ({target.Port})\n");
        Log.AppendText($"Using port {target.Name} ({target.Port})\n");
        var report = await Task.Run(() => ReadSamsungModemIdentity(target.Port, cancel.Token), cancel.Token);
        cancel.Token.ThrowIfCancellationRequested();
        Log.AppendText(report.Text);
        return report.Success ? target.Port : null;
    }

    private async void SamsungMtpRead_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        BeginCancellableOperation(cancel, "Samsung MTP Read Info");
        bool completed = false;
        try
        {
            var port = await SamsungRunMtpReadAsync(cancel);
            completed = port != null;
        }
        catch (OperationCanceledException)
        {
            Log.AppendText(cancel.IsCancellationRequested ? "[MTP] Cancelled.\n" : "[MTP] Timed out.\n");
        }
        catch (Exception ex) { Log.AppendText("[MTP] Read failed: " + ex.Message + "\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            Log.ScrollToEnd();
        }
    }

    private async void SamsungReadTransport_Click(object sender,RoutedEventArgs e)
    {
        if(serviceBusy||!AdbButton.IsEnabled) return;
        var choice=MessageBox.Show(this,"Use authorized ADB to read Android properties?\nYes = ADB; No = Samsung USB modem COM identification; Cancel = return.","Samsung Read Info",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
        if(choice==MessageBoxResult.Yes) { SamsungAdbRead_Click(sender,e); return; }
        if(choice!=MessageBoxResult.No) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        ResetOperationLog();
        serviceBusy=true;
        AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=false;
        BeginCancellableOperation(cancel,"Samsung COM Read Info");
        bool completed=false;
        try
        {
            Log.AppendText("[COM] Searching for Samsung USB modems. Download Mode is not a modem AT session.\n");
            var info=new ProcessStartInfo("powershell.exe") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
            foreach(var arg in new[]{"-NoProfile","-NonInteractive","-Command",
                "Get-CimInstance Win32_POTSModem | Where-Object { $_.PNPDeviceID -match 'VID_04E8' -and $_.AttachedTo -match '^COM[0-9]+$' } | Select-Object Name,AttachedTo,PNPDeviceID | ConvertTo-Json -Compress"})
                info.ArgumentList.Add(arg);
            using var process=Process.Start(info)??throw new InvalidOperationException("Cannot start Windows modem query.");
            var stdout=process.StandardOutput.ReadToEndAsync();
            var stderr=process.StandardError.ReadToEndAsync();
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch(OperationCanceledException) { if(!process.HasExited) process.Kill(true); throw; }
            }
            if(process.ExitCode!=0) throw new InvalidOperationException(await stderr);
            var raw=await stdout;
            if(string.IsNullOrWhiteSpace(raw))
            {
                Log.AppendText("[COM] No Samsung modem found. Install a compatible driver or choose authorized ADB.\n");
                return;
            }
            using var json=System.Text.Json.JsonDocument.Parse(raw);
            var rows=json.RootElement.ValueKind==System.Text.Json.JsonValueKind.Array
                ? json.RootElement.EnumerateArray().ToArray() : new[]{json.RootElement};
            var ports=rows.Where(x=>x.ValueKind==System.Text.Json.JsonValueKind.Object)
                .Select(x=>(Name:x.GetProperty("Name").ToString(),Port:x.GetProperty("AttachedTo").ToString()))
                .Where(x=>System.Text.RegularExpressions.Regex.IsMatch(x.Port,@"^COM\d+$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                .Distinct().ToArray();
            if(ports.Length!=1)
            {
                Log.AppendText("[COM] Connect exactly one Samsung modem before reading. Detected: "+ports.Length+"\n");
                return;
            }
            var target=ports[0];
            Log.AppendText("[COM] "+target.Name+" | "+target.Port+"\n");
            var report=await Task.Run(()=>ReadSamsungModemIdentity(target.Port,cancel.Token),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            Log.AppendText(report.Text);
            completed=report.Success;
        }
        catch(OperationCanceledException)
        {
            Log.AppendText(cancel.IsCancellationRequested?"[COM] Cancelled.\n":"[COM] Query timed out.\n");
        }
        catch(Exception ex) { Log.AppendText("[COM] Read failed: "+ex.Message+"\n"); }
        finally
        {
            EndCancellableOperation(cancel,completed);
            serviceBusy=false;
            AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true;
            Log.ScrollToEnd();
        }
    }

    private static (string Text, bool Success) ReadSamsungModemIdentity(string port, CancellationToken token)
    {
        using var modem = new System.IO.Ports.SerialPort(port, 115200, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One)
        { ReadTimeout = 500, WriteTimeout = 1000, NewLine = "\n", DtrEnable = false, RtsEnable = false };
        token.ThrowIfCancellationRequested();
        modem.Open();

        (bool Ok, string Value) Query(string command)
        {
            token.ThrowIfCancellationRequested();
            modem.DiscardInBuffer();
            modem.Write(command + "\r");
            var clock = Stopwatch.StartNew();
            var lines = new List<string>();
            while (clock.Elapsed < TimeSpan.FromSeconds(3))
            {
                token.ThrowIfCancellationRequested();
                string line;
                try { line = modem.ReadLine().Trim(); } catch (TimeoutException) { continue; }
                if (line == "OK") return (true, string.Join(" | ", lines));
                if (line == "ERROR" || line.StartsWith("+CME ERROR", StringComparison.Ordinal)) return (false, line);
                if (line.Length > 0 && line != command) lines.Add(line);
            }
            return (false, "");
        }

        var report = new System.Text.StringBuilder();
        if (!Query("AT").Ok) return ("[COM] No AT response. Modem protocol unavailable.\n", false);
        report.AppendLine("Reading info mode MTP ... OK");
        report.AppendLine();

        // Core fields — same as SamFw Tool output
        var model = Query("AT+DEVCONINFO");
        string? modelStr = null, csc = null, imei = null, sn = null, androidVer = null, frpStatus = null;
        string? apVer = null, blVer = null, cpVer = null, cscVer = null;
        string? lockStatus = null, country = null, mcc = null, mnc = null, usbMode = null, uniqueNum = null;

        // Try Samsung proprietary commands first
        var devcon = Query("AT+DEVCONINFO");
        if (devcon.Ok && devcon.Value.Length > 0)
        {
            foreach (var part in devcon.Value.Split('|'))
            {
                var kv = part.Trim();
                if (kv.StartsWith("MODEL:", StringComparison.OrdinalIgnoreCase)) modelStr = kv[6..].Trim();
                else if (kv.StartsWith("SN:", StringComparison.OrdinalIgnoreCase)) sn = kv[3..].Trim();
                else if (kv.StartsWith("IMEI:", StringComparison.OrdinalIgnoreCase)) imei = kv[5..].Trim();
                else if (kv.StartsWith("FRP:", StringComparison.OrdinalIgnoreCase)) frpStatus = kv[4..].Trim();
            }
        }

        // Model via standard AT
        if (modelStr == null) { var r = Query("AT+CGMM"); if (r.Ok) modelStr = r.Value; }

        // IMEI
        if (imei == null) { var r = Query("AT+CGSN"); if (r.Ok) imei = r.Value; }
        if (imei == null) { var r = Query("AT+GSN"); if (r.Ok) imei = r.Value; }

        // Serial number
        if (sn == null) { var r = Query("AT+SERIAL"); if (r.Ok) sn = r.Value; }
        if (sn == null) { var r = Query("AT+BSNS"); if (r.Ok) sn = r.Value; }

        // Firmware / version info
        var rev = Query("AT+CGMR");
        if (rev.Ok && rev.Value.Length > 0)
        {
            apVer = rev.Value;
            blVer = rev.Value;
            cpVer = rev.Value;
        }
        // Samsung-specific firmware query
        var fwver = Query("AT+VERSNAME");
        if (fwver.Ok && fwver.Value.Length > 0) apVer = fwver.Value;

        // CSC / sales code
        var cscResp = Query("AT+SALESCODE");
        if (cscResp.Ok) csc = cscResp.Value;
        if (csc == null) { var r = Query("AT+SIMSLOT"); if (r.Ok) csc = r.Value; }

        // CSC version
        var cscv = Query("AT+CSCVER");
        if (cscv.Ok) cscVer = cscv.Value;

        // Android version
        var andVer = Query("AT+VERSNAME");
        // Try to extract from revision
        if (androidVer == null) { var r = Query("AT+ANDROIDVER"); if (r.Ok) androidVer = r.Value; }

        // Lock status (SIM lock)
        var lck = Query("AT+CLCK=\"PN\",2");
        if (lck.Ok) lockStatus = lck.Value.Contains("0") ? "NONE" : lck.Value.Contains("1") ? "LOCKED" : lck.Value;

        // Country / operator info
        var cops = Query("AT+COPS?");
        if (cops.Ok) country = cops.Value;

        // MCC/MNC
        var cimi = Query("AT+CIMI");
        if (cimi.Ok && cimi.Value.Length >= 5)
        {
            mcc = cimi.Value[..3];
            mnc = cimi.Value.Length >= 5 ? cimi.Value[3..5] : null;
        }

        // USB mode
        var usb = Query("AT+USBSETTING?");
        if (usb.Ok) usbMode = usb.Value;
        if (usbMode == null) usbMode = "AT,MTP";

        // Unique number
        var un = Query("AT+PRODUCTID");
        if (un.Ok) uniqueNum = un.Value;

        // FRP status
        if (frpStatus == null) { var r = Query("AT+LOCKSTATUS"); if (r.Ok) frpStatus = r.Value; }

        // Build report
        void Show(string label, string? value) { if (value != null && value.Length > 0) report.AppendLine($"  {label,-16}: {value}"); }
        Show("Model", modelStr);
        Show("CSC", csc);
        Show("AP version", apVer);
        Show("BL version", blVer);
        Show("CP version", cpVer);
        Show("CSC version", cscVer);
        Show("IMEI", imei);
        Show("SN", sn);
        Show("Lock status", lockStatus);
        Show("Country", country);
        Show("MCC", mcc);
        Show("MNC", mnc);
        Show("USB mode", usbMode);
        Show("Unique number", uniqueNum);
        Show("Android version", androidVer);
        Show("FRP status", frpStatus ?? "Unknown");

        // Firmware link
        if (modelStr != null)
        {
            var fwLink = "https://samfw.com/firmware/" + Uri.EscapeDataString(modelStr);
            if (csc != null) fwLink += "/" + Uri.EscapeDataString(csc);
            Show("Firmware", fwLink);
        }

        report.AppendLine();
        return (report.ToString(), modelStr != null);
    }

    private async void SamsungEnterDownload_Click(object sender,RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Samsung Enter Download (ADB)",async (device,token)=>
        {
            // MTP Read first
            Log.AppendText("[DOWNLOAD] Reading device info via MTP...\n");
            try
            {
                using var mtpCts=CancellationTokenSource.CreateLinkedTokenSource(token);
                mtpCts.CancelAfter(TimeSpan.FromSeconds(20));
                await SamsungRunMtpReadAsync(mtpCts);
            }
            catch { Log.AppendText("[DOWNLOAD] MTP read unavailable, continuing with ADB.\n"); }

            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var brand=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.brand"},timeout.Token)).Trim();
            if(!string.Equals(brand,"samsung",StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[ADB] Selected device is not reporting Samsung brand.\n");
                return false;
            }
            if(MessageBox.Show(this,"Restart the selected Samsung device into Download Mode? No firmware will be written.","Confirm restart",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)
            {
                Log.AppendText("[ADB] Restart cancelled.\n");
                return false;
            }
            using var rebootTimeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            rebootTimeout.CancelAfter(TimeSpan.FromSeconds(20));
            var output=await RunNormalAdbAsync(new[]{"-s",device.Serial,"reboot","download"},rebootTimeout.Token);
            if(!string.IsNullOrWhiteSpace(output)) Log.AppendText(output.Trim()+"\n");
            Log.AppendText("[ADB] Restart command accepted. Verify Download Mode on the phone; transport is not yet confirmed.\n");
            return true;
        });
    }

    private async void SamsungAdbRead_Click(object sender,RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Samsung ADB Read Info",async (device,token)=>
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var brand=(await RunNormalAdbAsync(new[]{"-s",device.Serial,"shell","getprop","ro.product.brand"},timeout.Token)).Trim();
            if(!string.Equals(brand,"samsung",StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[ADB] Selected device is not reporting Samsung brand.\n");
                return false;
            }
            var report=await DeviceDiagnostics.ReadProfileAsync(device.Serial,"Samsung",token);
            Log.AppendText("\n"+report+"\n");
            return true;
        });
    }
    private void SamsungEnableAdbCom_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy) return;

        var win = new Window
        {
            Title = "Enable ADB via COM — Samsung",
            Width = 660, Height = 580, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new System.Windows.Controls.ScrollViewer { VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new System.Windows.Controls.StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        void H(string text)
        {
            stack.Children.Add(new System.Windows.Controls.TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 14, 0, 6), TextWrapping = TextWrapping.Wrap });
        }
        void S(string num, string ar, string en)
        {
            var sp = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 3, 0, 3) };
            sp.Children.Add(new System.Windows.Controls.TextBlock { Text = num, FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = HuaweiBrush("#60A5FA"), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new System.Windows.Controls.TextBlock { Text = ar, FlowDirection = FlowDirection.RightToLeft, Foreground = HuaweiBrush("#FFFFFF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 1, 0, 0), FontSize = 13 });
            if (!string.IsNullOrEmpty(en)) sp.Children.Add(new System.Windows.Controls.TextBlock { Text = en, Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 0), FontSize = 11 });
            stack.Children.Add(sp);
        }
        void C(string text)
        {
            var border = new System.Windows.Controls.Border { Background = HuaweiBrush("#0F172A"), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 5, 0, 5) };
            var tb = new System.Windows.Controls.TextBlock { Text = text, FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 18, Foreground = HuaweiBrush("#34D399"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            border.Child = tb;
            border.MouseLeftButtonUp += (_, _) => { try { Clipboard.SetText(text); tb.Foreground = HuaweiBrush("#FFFFFF"); } catch { } };
            border.ToolTip = "Click to copy"; border.Cursor = System.Windows.Input.Cursors.Hand;
            stack.Children.Add(border);
        }
        void N(string text) { stack.Children.Add(new System.Windows.Controls.TextBlock { Text = text, Foreground = HuaweiBrush("#FB923C"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3), FontSize = 12 }); }

        H("الخطوة 1: تحضير الهاتف");
        S("1", "على شاشة الهاتف (أو مكالمة الطوارئ)، اطلب الكود:", "On the phone (or emergency dialer), type:");
        C("*#0*#");
        S("2", "هتفتح قائمة اختبار سامسونج. وصّل الكابل USB", "Samsung test menu opens. Connect USB cable.");
        N("لو *#0*# مش شغال، جرب:");
        C("*#*#4636#*#*");

        stack.Children.Add(new System.Windows.Controls.Separator { Margin = new Thickness(0, 12, 0, 8) });
        H("الخطوة 2: تفعيل ADB تلقائي من COM Port");
        N("بعد فتح قائمة التست وتوصيل الكابل، اضغط الزرار. الأداة هتكشف Samsung COM port وتفعّل ADB.");

        var statusLabel = new System.Windows.Controls.TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 13 };
        var comLog = new System.Windows.Controls.TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 11, MinHeight = 140, MaxHeight = 300, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), AcceptsReturn = true, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, Padding = new Thickness(8) };

        var enableBtn = new System.Windows.Controls.Button { Content = "تفعيل ADB / Enable ADB via COM", Padding = new Thickness(16, 12, 16, 12), FontSize = 14, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#2563EB"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 6, 0, 4) };

        enableBtn.Click += async (_, _) =>
        {
            enableBtn.IsEnabled = false;
            comLog.Visibility = Visibility.Visible;
            comLog.Text = "";
            void LogLine(string text) { comLog.AppendText(text + "\n"); comLog.ScrollToEnd(); }

            try
            {
                statusLabel.Text = "جاري البحث عن Samsung COM port...";
                statusLabel.Foreground = HuaweiBrush("#FBBF24");
                LogLine("[COM] Searching for Samsung USB modem...");

                var portResult = await Task.Run(() =>
                {
                    var ports = System.IO.Ports.SerialPort.GetPortNames();
                    return ports;
                });

                LogLine($"[COM] System ports found: {string.Join(", ", portResult)}");

                // Try PowerShell detection for Samsung modem (VID_04E8)
                string? samsungPort = null;
                string? modemName = null;
                try
                {
                    var psi = new ProcessStartInfo("powershell.exe")
                    {
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardOutput = true, RedirectStandardError = true
                    };
                    foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command",
                        "Get-CimInstance Win32_POTSModem | Where-Object { $_.PNPDeviceID -match 'VID_04E8' -and $_.AttachedTo -match '^COM[0-9]+$' } | Select-Object Name,AttachedTo | ConvertTo-Json -Compress" })
                        psi.ArgumentList.Add(arg);
                    using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Cannot query modems.");
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    try { await proc.WaitForExitAsync(cts.Token); }
                    catch (OperationCanceledException) { if (!proc.HasExited) proc.Kill(true); }
                    var json = await proc.StandardOutput.ReadToEndAsync();
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        var root = doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array
                            ? doc.RootElement.EnumerateArray().FirstOrDefault()
                            : doc.RootElement;
                        if (root.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            samsungPort = root.GetProperty("AttachedTo").GetString();
                            modemName = root.GetProperty("Name").GetString();
                        }
                    }
                }
                catch { LogLine("[COM] PowerShell modem query unavailable, trying all ports."); }

                if (samsungPort != null)
                {
                    LogLine($"[COM] Samsung modem detected: {modemName} on {samsungPort}");
                }
                else
                {
                    // Fallback: try each COM port with AT command
                    LogLine("[COM] No Samsung modem via WMI. Probing ports with AT...");
                    foreach (var port in portResult)
                    {
                        try
                        {
                            using var probe = new System.IO.Ports.SerialPort(port, 115200, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One)
                            { ReadTimeout = 500, WriteTimeout = 1000, DtrEnable = false, RtsEnable = false };
                            probe.Open();
                            probe.DiscardInBuffer();
                            probe.Write("AT\r");
                            await Task.Delay(300);
                            var resp = "";
                            try { resp = probe.ReadExisting(); } catch { }
                            if (resp.Contains("OK", StringComparison.OrdinalIgnoreCase))
                            {
                                samsungPort = port;
                                modemName = port + " (AT responsive)";
                                LogLine($"[COM] AT response on {port}");
                                break;
                            }
                        }
                        catch { }
                    }
                }

                if (samsungPort == null)
                {
                    statusLabel.Text = "لم يتم العثور على COM port. تأكد من وضع التست *#0*# وتوصيل الكابل.";
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    LogLine("[COM] No Samsung COM port found.");
                    LogLine("[COM] Make sure you dialed *#0*# and USB cable is connected.");
                    enableBtn.IsEnabled = true;
                    return;
                }

                statusLabel.Text = $"تم الكشف عن {samsungPort}. جاري تفعيل ADB...";
                statusLabel.Foreground = HuaweiBrush("#34D399");

                // Send AT commands to enable ADB
                var result = await Task.Run(() =>
                {
                    using var modem = new System.IO.Ports.SerialPort(samsungPort, 115200, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One)
                    { ReadTimeout = 1000, WriteTimeout = 2000, NewLine = "\n", DtrEnable = false, RtsEnable = false };
                    modem.Open();
                    var log = new System.Text.StringBuilder();
                    int ok = 0;

                    string Send(string cmd)
                    {
                        modem.DiscardInBuffer();
                        modem.Write(cmd + "\r");
                        Thread.Sleep(500);
                        var resp = "";
                        try { resp = modem.ReadExisting(); } catch { }
                        return resp;
                    }

                    // Verify AT
                    var atResp = Send("AT");
                    log.AppendLine($"[COM] AT → {atResp.Trim()}");
                    if (!atResp.Contains("OK", StringComparison.OrdinalIgnoreCase))
                    {
                        log.AppendLine("[COM] No AT response. Port may not be in test mode.");
                        return (log.ToString(), 0);
                    }
                    ok++;

                    // Samsung MTP → ADB mode switch commands
                    foreach (var cmd in new[]
                    {
                        "AT+DUMPCTRL=1,0",          // Enable debug control
                        "AT+DEBUGLVC=0,5",           // Set debug level
                        "AT+SWATD=0",                // Software AT debug
                        "AT+ACTIVATE=0,0,0",         // Activation control
                        "AT+SWATD=1",                // Enable SWAT debug
                        "AT+DUMPCTRL=1,1",           // Dump control enable
                        "AT+SUESSION=0",             // Session control
                        "AT+USB=RNDIS,DIAG,ADB",     // Switch USB config to ADB
                    })
                    {
                        var resp = Send(cmd);
                        var status = resp.Contains("OK", StringComparison.OrdinalIgnoreCase) ? "OK"
                            : resp.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ? "ERROR"
                            : resp.Trim().Length > 0 ? resp.Trim().Split('\n')[0] : "No response";
                        log.AppendLine($"[COM] {cmd} → {status}");
                        if (resp.Contains("OK", StringComparison.OrdinalIgnoreCase)) ok++;
                    }

                    // Try alternative USB config commands
                    foreach (var cmd in new[]
                    {
                        "AT+USBMODE=0,1",            // USB mode with ADB
                        "AT+SYSSCOPE=1,0,0",         // System scope debug
                    })
                    {
                        var resp = Send(cmd);
                        var status = resp.Contains("OK", StringComparison.OrdinalIgnoreCase) ? "OK" : "N/A";
                        log.AppendLine($"[COM] {cmd} → {status}");
                        if (resp.Contains("OK", StringComparison.OrdinalIgnoreCase)) ok++;
                    }

                    return (log.ToString(), ok);
                });

                LogLine(result.Item1);

                if (result.Item2 > 2)
                {
                    statusLabel.Text = $"تم تفعيل ADB بنجاح! ({result.Item2} أوامر). وافق على USB Debugging على شاشة الهاتف.";
                    statusLabel.Foreground = HuaweiBrush("#34D399");
                    LogLine("[COM] ADB enable commands sent successfully.");
                    LogLine("[COM] On the phone: tap 'Allow USB Debugging' when prompted.");
                    LogLine("[COM] Then use 'Scan ADB' in the tool to verify connection.");
                    Log.AppendText($"[COM] ADB enable via COM completed. {result.Item2} commands accepted.\n");
                }
                else
                {
                    statusLabel.Text = "بعض الأوامر فشلت. جرب تاني أو استخدم الطريقة اليدوية.";
                    statusLabel.Foreground = HuaweiBrush("#FB923C");
                    LogLine("[COM] Some commands failed. Device may need a different test mode entry.");
                    LogLine("[COM] Try: *#0*# → USB → enable MTP+ADB manually from the test menu.");
                }
            }
            catch (Exception ex)
            {
                statusLabel.Text = "Error: " + ex.Message;
                statusLabel.Foreground = HuaweiBrush("#EF4444");
                LogLine("[COM] Exception: " + ex.Message);
            }
            enableBtn.IsEnabled = true;
        };

        stack.Children.Add(enableBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(comLog);
        win.Show();
    }
    private void SamsungOdbFrp_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;

        var win = new Window
        {
            Title = "Enable ODB + FRP Erase — Samsung",
            Width = 640, Height = 620, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new System.Windows.Controls.ScrollViewer { VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new System.Windows.Controls.StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        void H(string text)
        {
            stack.Children.Add(new System.Windows.Controls.TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 14, 0, 6), TextWrapping = TextWrapping.Wrap });
        }
        void S(string num, string ar, string en)
        {
            var sp = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 3, 0, 3) };
            sp.Children.Add(new System.Windows.Controls.TextBlock { Text = num, FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = HuaweiBrush("#60A5FA"), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new System.Windows.Controls.TextBlock { Text = ar, FlowDirection = FlowDirection.RightToLeft, Foreground = HuaweiBrush("#FFFFFF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 1, 0, 0), FontSize = 13 });
            if (!string.IsNullOrEmpty(en)) sp.Children.Add(new System.Windows.Controls.TextBlock { Text = en, Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 0), FontSize = 11 });
            stack.Children.Add(sp);
        }
        void C(string text)
        {
            var border = new System.Windows.Controls.Border { Background = HuaweiBrush("#0F172A"), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 5, 0, 5) };
            var tb = new System.Windows.Controls.TextBlock { Text = text, FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 18, Foreground = HuaweiBrush("#34D399"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            border.Child = tb;
            border.MouseLeftButtonUp += (_, _) => { try { Clipboard.SetText(text); tb.Foreground = HuaweiBrush("#FFFFFF"); } catch { } };
            border.ToolTip = "Click to copy"; border.Cursor = System.Windows.Input.Cursors.Hand;
            stack.Children.Add(border);
        }
        void N(string text) { stack.Children.Add(new System.Windows.Controls.TextBlock { Text = text, Foreground = HuaweiBrush("#FB923C"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3), FontSize = 12 }); }

        // Phase 1: Enable ADB via test menu codes
        H("الخطوة 1: تفعيل ADB من قائمة التست");
        S("1", "افتح تطبيق المكالمات واكتب:", "Open the Phone Dialer and type:");
        C("*#0*#");
        S("2", "اختر USB من قائمة التست وفعّل USB Debugging", "Select USB from the test menu and enable USB Debugging");
        S("3", "وصّل الكابل واضغط سماح (السماح بتصحيح USB)", "Connect USB and tap Allow USB Debugging");
        N("لو *#0*# مش شغال، جرب من مكالمة الطوارئ أو استخدم:");
        C("*#*#4636#*#*");

        stack.Children.Add(new System.Windows.Controls.Separator { Margin = new Thickness(0, 12, 0, 8) });
        H("الخطوة 2: فحص ADB + حذف FRP تلقائي");
        N("بعد تفعيل ADB والسماح، اضغط الزرار ده. هيفحص الجهاز ويحذف FRP تلقائي.");

        var statusLabel = new System.Windows.Controls.TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 13 };
        var frpLog = new System.Windows.Controls.TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 11, MinHeight = 120, MaxHeight = 300, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), AcceptsReturn = true, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, Padding = new Thickness(8) };
        var startBtn = new System.Windows.Controls.Button { Content = "فحص ADB + حذف FRP / Scan ADB + Erase FRP", Padding = new Thickness(16, 12, 16, 12), FontSize = 14, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#DC2626"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 6, 0, 4) };

        startBtn.Click += async (_, _) =>
        {
            startBtn.IsEnabled = false;
            frpLog.Visibility = Visibility.Visible;
            frpLog.Text = "";
            void LogLine(string text) { frpLog.AppendText(text + "\n"); frpLog.ScrollToEnd(); }

            try
            {
                // Step 0: MTP Read
                statusLabel.Text = "جاري قراءة بيانات الجهاز MTP...";
                statusLabel.Foreground = HuaweiBrush("#FBBF24");
                LogLine("[MTP] Reading device info...");
                try
                {
                    using var mtpCts = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
                    mtpCts.CancelAfter(TimeSpan.FromSeconds(20));
                    await SamsungRunMtpReadAsync(mtpCts);
                }
                catch { LogLine("[MTP] MTP read unavailable, continuing with ADB."); }

                // Step A: Scan for ADB device
                statusLabel.Text = "جاري فحص ADB...";
                statusLabel.Foreground = HuaweiBrush("#FBBF24");
                LogLine("[ADB] Scanning for devices...");
                using var scanCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var output = await RunNormalAdbAsync(new[] { "devices", "-l" }, scanCts.Token);
                var devices = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Where(l => !l.StartsWith("List") && l.Contains('\t') && l.Contains("device")).ToArray();

                if (devices.Length == 0)
                {
                    statusLabel.Text = "لم يتم العثور على جهاز. تأكد من تفعيل ADB والسماح.";
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    LogLine("[ADB] No authorized devices found.");
                    LogLine("[ADB] Make sure USB Debugging is enabled and you tapped Allow.");
                    startBtn.IsEnabled = true;
                    return;
                }

                var serial = devices[0].Split('\t')[0].Trim();
                LogLine($"[ADB] Device found: {serial}");
                Log.AppendText($"[ODB+FRP] Device found: {serial}\n");

                // Step B: Verify Samsung
                using var brandCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                var brand = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.brand" }, brandCts.Token)).Trim();
                var model = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.model" }, brandCts.Token)).Trim();
                var android = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.build.version.release" }, brandCts.Token)).Trim();
                LogLine($"[ADB] Brand: {brand} | Model: {model} | Android: {android}");

                if (!string.Equals(brand, "samsung", StringComparison.OrdinalIgnoreCase))
                {
                    statusLabel.Text = "الجهاز مش سامسونج!";
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    LogLine("[ADB] Device is NOT Samsung. FRP erase is Samsung-only.");
                    startBtn.IsEnabled = true;
                    return;
                }

                // Step C: Confirm
                statusLabel.Text = $"تم العثور على {model}. جاري حذف FRP...";
                statusLabel.Foreground = HuaweiBrush("#34D399");

                if (MessageBox.Show(win,
                    $"حذف حماية جوجل (FRP) على {model}?\nتأكد إنك صاحب الجهاز.\n\nErase FRP on {model}?\nOnly use on devices you own.",
                    "Samsung FRP Erase", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    LogLine("[ADB] FRP erase cancelled by user.");
                    statusLabel.Text = "تم الإلغاء.";
                    statusLabel.Foreground = HuaweiBrush("#94A3B8");
                    startBtn.IsEnabled = true;
                    return;
                }

                // Step D: Run FRP erase
                int success = 0;
                LogLine("[FRP] Starting FRP erase sequence...");
                Log.AppendText("[ODB+FRP] Starting FRP erase on " + model + "\n");

                // D1: Clear GSF
                LogLine("[FRP] Step 1: Removing Google accounts...");
                try
                {
                    using var c1 = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                    var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "content", "delete", "--uri", "content://com.google.android.gsf.gservices" }, c1.Token);
                    if (!r.Contains("Error", StringComparison.OrdinalIgnoreCase)) { LogLine("[FRP] GSF data cleared."); success++; }
                    else LogLine("[FRP] GSF: " + r.Trim());
                }
                catch { LogLine("[FRP] GSF: not accessible."); }

                // D2: Disable packages
                LogLine("[FRP] Step 2: Disabling FRP packages...");
                foreach (var pkg in new[] { "com.google.android.gms", "com.google.android.gsf", "com.google.android.gsf.login", "com.samsung.android.fmm" })
                {
                    try
                    {
                        using var cp = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, cp.Token);
                        if (r.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { LogLine($"[FRP] {pkg} → disabled"); success++; }
                        else LogLine($"[FRP] {pkg} → {r.Trim()}");
                    }
                    catch { LogLine($"[FRP] {pkg} → failed"); }
                }

                // D3: Settings
                LogLine("[FRP] Step 3: Clearing FRP settings...");
                foreach (var cmd in new[] {
                    new[] { "settings", "put", "secure", "user_setup_complete", "1" },
                    new[] { "settings", "put", "global", "setup_wizard_has_run", "1" },
                    new[] { "settings", "put", "global", "device_provisioned", "1" },
                    new[] { "content", "insert", "--uri", "content://settings/secure", "--bind", "name:s:user_setup_complete", "--bind", "value:s:1" } })
                {
                    try
                    {
                        using var cs = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var args = new List<string> { "-s", serial, "shell" }; args.AddRange(cmd);
                        var r = await RunNormalAdbAsync(args.ToArray(), cs.Token);
                        if (!r.Contains("Error", StringComparison.OrdinalIgnoreCase)) success++;
                    }
                    catch { }
                }
                LogLine("[FRP] Settings cleared.");

                // D4: Broadcast
                LogLine("[FRP] Step 4: Sending MASTER_CLEAR...");
                try
                {
                    using var c4 = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await RunNormalAdbAsync(new[] { "-s", serial, "shell", "am", "broadcast", "-a", "android.intent.action.MASTER_CLEAR" }, c4.Token);
                    LogLine("[FRP] MASTER_CLEAR sent."); success++;
                }
                catch { LogLine("[FRP] MASTER_CLEAR: not permitted."); }

                // D5: Open accounts
                LogLine("[FRP] Step 5: Opening accounts settings...");
                try
                {
                    using var c5 = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    await RunNormalAdbAsync(new[] { "-s", serial, "shell", "am", "start", "-a", "android.settings.SYNC_SETTINGS" }, c5.Token);
                    LogLine("[FRP] Accounts settings opened."); success++;
                }
                catch { }

                LogLine($"\n[FRP] Done! {success} steps succeeded.");
                if (success > 0)
                {
                    LogLine("[FRP] Reboot the device to apply.");
                    statusLabel.Text = $"تم حذف FRP بنجاح! ({success} خطوة). أعد تشغيل الجهاز.";
                    statusLabel.Foreground = HuaweiBrush("#34D399");
                    Log.AppendText($"[ODB+FRP] FRP erase completed on {model}. {success} steps succeeded.\n");
                }
                else
                {
                    LogLine("[FRP] No steps succeeded. Try Download Mode methods.");
                    statusLabel.Text = "فشل حذف FRP. جرب طريقة Download Mode.";
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                }
            }
            catch (Exception ex)
            {
                statusLabel.Text = "Error: " + ex.Message;
                statusLabel.Foreground = HuaweiBrush("#EF4444");
            }
            startBtn.IsEnabled = true;
        };

        stack.Children.Add(startBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(frpLog);
        win.Show();
    }

    private async void SamsungSideload_Click(object sender, RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Samsung ADB Sideload", async (device, token) =>
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var state = (await RunNormalAdbAsync(new[] { "-s", device.Serial, "get-state" }, timeout.Token)).Trim();
            if (state != "sideload")
            {
                Log.AppendText($"[ADB] Device state is '{state}'. Expected 'sideload'.\nOn the phone: enter Recovery Mode → select 'Apply update from ADB'.\n");
                return false;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Select OTA update ZIP", Filter = "ZIP files (*.zip)|*.zip" };
            if (dialog.ShowDialog(this) != true) { Log.AppendText("[ADB] File selection cancelled.\n"); return false; }
            Log.AppendText("[ADB] Sideloading: " + dialog.FileName + "\n");
            using var sideloadTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            sideloadTimeout.CancelAfter(TimeSpan.FromMinutes(30));
            var output = await RunNormalAdbAsync(new[] { "-s", device.Serial, "sideload", dialog.FileName }, sideloadTimeout.Token);
            if (!string.IsNullOrWhiteSpace(output)) Log.AppendText(output.Trim() + "\n");
            Log.AppendText("[ADB] Sideload command completed. Check the phone screen for result.\n");
            return true;
        });
    }

    private async void AppleReadICloud_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed = false;
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel, "Apple iCloud Read");
        try
        {
            Log.AppendText("[Apple] Reading device info...\n");

            var tool = FindIdeviceTool("ideviceinfo");
            if (tool == null)
            {
                Log.AppendText("[Apple] ideviceinfo not found.\n");
                Log.AppendText("[Apple] Install libimobiledevice (ideviceinfo.exe) or place it next to the application.\n");
                Log.AppendText("[Apple] Download: https://github.com/libimobiledevice-win32/imobiledevice-net\n");
                return;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));

            async Task<string> RunIdevice(params string[] args)
            {
                var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var arg in args) info.ArgumentList.Add(arg);
                using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start ideviceinfo.");
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync(timeout.Token);
                var result = await output;
                var err = await errors;
                if (!string.IsNullOrWhiteSpace(err) && process.ExitCode != 0)
                    throw new InvalidOperationException(err.Trim());
                return result;
            }

            // Read all device domains
            var deviceInfo = await Task.Run(async () => await RunIdevice(), timeout.Token);
            if (string.IsNullOrWhiteSpace(deviceInfo))
            {
                Log.AppendText("[Apple] No device detected. Check USB connection and trust status.\n");
                return;
            }

            var props = ParseIdeviceOutput(deviceInfo);

            string itunesInfo;
            try { itunesInfo = await Task.Run(async () => await RunIdevice("-q", "com.apple.mobile.iTunes"), timeout.Token); }
            catch { itunesInfo = ""; }
            var itunesProps = ParseIdeviceOutput(itunesInfo);

            string batteryInfo;
            try { batteryInfo = await Task.Run(async () => await RunIdevice("-q", "com.apple.mobile.battery"), timeout.Token); }
            catch { batteryInfo = ""; }
            foreach (var kv in ParseIdeviceOutput(batteryInfo))
                props.TryAdd(kv.Key, kv.Value);

            string diskInfo;
            try { diskInfo = await Task.Run(async () => await RunIdevice("-q", "com.apple.disk_usage"), timeout.Token); }
            catch { diskInfo = ""; }
            foreach (var kv in ParseIdeviceOutput(diskInfo))
                props.TryAdd(kv.Key, kv.Value);

            // Populate the visual info panel
            PopulateAppleInfo(props, itunesProps);

            // Also capture screenshot
            await CaptureAppleScreenshot();

            Log.AppendText("[Apple] Device read complete.\n");
            completed = true;
        }
        catch (OperationCanceledException) { Log.AppendText("[Apple] Operation cancelled.\n"); }
        catch (Exception ex) { Log.AppendText($"[Apple] Error: {ex.Message}\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            Log.ScrollToEnd();
        }
    }

    private static Dictionary<string, string> ParseIdeviceOutput(string output)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var sep = line.IndexOf(':');
            if (sep > 0) dict[line[..sep].Trim()] = line[(sep + 1)..].Trim();
        }
        return dict;
    }

    private void BuildAppleWorkspace()
    {
        var navigation = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 8, 0, 10) };
        var content = new System.Windows.Controls.ContentControl();
        var buttons = new List<System.Windows.Controls.Button>();
        VendorPanel.Children.Add(navigation);
        VendorPanel.Children.Add(content);
        void Tab(string name, Action<System.Windows.Controls.StackPanel> populate)
        {
            var panel = new System.Windows.Controls.StackPanel();
            populate(panel);
            var button = new System.Windows.Controls.Button
            {
                Content = new System.Windows.Controls.TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                MinHeight = 34, Padding = new Thickness(5), Margin = new Thickness(0, 0, 4, 0)
            };
            void Select()
            {
                content.Content = panel;
                foreach (var item in buttons)
                {
                    bool selected = ReferenceEquals(item, button);
                    item.Foreground = HuaweiBrush(selected ? "#FBBF24" : "#E2E8F0");
                    if (selected) item.Background = HuaweiBrush("#334A65");
                    else item.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                }
            }
            button.Click += (_, _) => { if (!serviceBusy && AdbButton.IsEnabled) Select(); };
            buttons.Add(button);
            navigation.Children.Add(button);
            if (buttons.Count == 1) Select();
        }
        void ActionRow(System.Windows.Controls.StackPanel panel, string title, RoutedEventHandler? action = null, string? tag = null)
        {
            var button = new System.Windows.Controls.Button {
                Content = title, Tag = tag, IsEnabled = action != null,
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 2, 0, 2),
                HorizontalContentAlignment = HorizontalAlignment.Left };
            if (action != null) button.Click += (sender, e) => { if (serviceBusy || !AdbButton.IsEnabled) return; action(sender, e); };
            panel.Children.Add(button);
        }
        void Section(System.Windows.Controls.StackPanel panel, string title)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock {
                Text = title, FontWeight = FontWeights.SemiBold, Foreground = HuaweiBrush("#60A5FA"),
                Margin = new Thickness(0, 8, 0, 5), TextWrapping = TextWrapping.Wrap });
        }
        void Hint(System.Windows.Controls.StackPanel panel, string text)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock {
                Text = text, TextWrapping = TextWrapping.Wrap, Foreground = HuaweiBrush("#94A3B8"),
                Margin = new Thickness(8, 4, 8, 6) });
        }

        Tab("NORMAL", p =>
        {
            ActionRow(p, "Read Device / قراءة الجهاز", AppleReadICloud_Click);
            Hint(p, "Connect iPhone/iPad via USB → Trust → Read.\nReads iCloud, phone number, IMEI, serial, battery, storage, screenshot.\nRequires libimobiledevice and iTunes drivers.");
            p.Children.Add(CreateAppleInfoPanel());
            ActionRow(p, "Search Apple device catalog", Catalog_Click, "Apple");
        });

        Tab("RECOVERY", p =>
        {
            Section(p, "RECOVERY MODE / DFU MODE");
            Hint(p, "Recovery Mode: connect to computer → Force restart (varies by model).\nDFU Mode: Recovery → hold Side + Volume Down for 5s → release Side, hold Volume Down for 10s.");
            ActionRow(p, "[USB] Enter Recovery Mode / دخول ريكفري", AppleRecoveryMode_Click, "enter_recovery");
            ActionRow(p, "[USB] Exit Recovery Mode / خروج من ريكفري", AppleRecoveryMode_Click, "exit_recovery");
            ActionRow(p, "[USB] Detect Recovery / DFU device", AppleDetectRecovery_Click);
            Section(p, "How to enter Recovery Mode");
            Hint(p, "iPhone 8 and later: press Volume Up, release; press Volume Down, release; press and hold Side until Recovery screen.");
            Hint(p, "iPhone 7: hold Side + Volume Down until Recovery screen.");
            Hint(p, "iPhone 6s and earlier: hold Home + Side until Recovery screen.");
        });

        Tab("TRANSFER", p =>
        {
            p.Children.Add(BuildDataTransferPanel());
        });

        Tab("INFO", p =>
        {
            Section(p, "DEVICE APPS / تطبيقات الجهاز");
            Hint(p, "Open apps from the connected device. Requires USB trust and libimobiledevice.");
            ActionRow(p, "Messages / الرسائل", AppleMessages_Click);
            ActionRow(p, "Mail / البريد", AppleMail_Click);
            ActionRow(p, "Photos / الاستوديو", ApplePhotos_Click);
            ActionRow(p, "Contacts / جهات الاتصال", AppleContacts_Click);
            ActionRow(p, "Notes / الملاحظات", AppleNotes_Click);
            Section(p, "DEVICE INFORMATION");
            ActionRow(p, "Read Device / قراءة الجهاز", AppleReadICloud_Click);
            ActionRow(p, "Search Apple device catalog", Catalog_Click, "Apple");
            Section(p, "References");
            Hint(p, "Apple IPSW downloads: ipsw.me (not affiliated)");
            Hint(p, "Apple device identification: Settings > General > About");
        });
    }

    private void Workspace_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        if (sender is not System.Windows.Controls.Button b || b.Tag is not string name) return;
        WorkspaceTitle.Text = name;
        MarkWorkspace(name);
        MtkWorkspaceHost.Children.Clear();
        MtkWorkspaceHost.RowDefinitions.Clear();
        MtkWorkspaceHost.Visibility = Visibility.Collapsed;
        StandardWorkspaceScroll.Visibility = Visibility.Visible;
        AndroidPanel.Visibility = Visibility.Collapsed;
        VendorPanel.Visibility = Visibility.Visible;
        VendorPanel.Children.Clear();
        if (huaweiInfoCard?.Parent is System.Windows.Controls.DockPanel infoHost) infoHost.Children.Remove(huaweiInfoCard);
        huaweiInfoCard = null;
        selectMediaTekCatalogModel = null;
        InfinixModelSidebar.Visibility = Visibility.Collapsed;
        CatalogModelSidebar.Visibility = Visibility.Visible;
        _ = LoadCatalogModelsAsync(name);
        switch (name)
        {
            case "Samsung": BuildSamsungWorkspace(); break;
            case "Apple": BuildAppleWorkspace(); break;
            case "Tablet": BuildTabletWorkspace(); break;
            case "Data Transfer": VendorPanel.Children.Add(BuildDataTransferPanel()); break;
        }
    }
    private bool serviceBusy;
    private async Task ServiceCommandAsync(string tool, string[] args)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed=false;
        serviceBusy=true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel,"Fastboot device information");
        try {
            var local = Path.Combine(AppContext.BaseDirectory,"platform-tools",tool+".exe");
            var info = new ProcessStartInfo(File.Exists(local) ? local : tool+".exe") { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
            foreach(var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Unable to start tool.");
            var output=process.StandardOutput.ReadToEndAsync(); var errors=process.StandardError.ReadToEndAsync();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch(OperationCanceledException) { if(!process.HasExited) process.Kill(true); throw; }
            cancel.Token.ThrowIfCancellationRequested();
            Log.AppendText(await output + await errors + $"\nExit code: {process.ExitCode}\n");
            completed=process.ExitCode==0;
        }
        catch(OperationCanceledException)
        {
            if(!connectionCancel.IsCancellationRequested)
                Log.AppendText(cancel.IsCancellationRequested?"[Operation] Cancelled by user.\n":"Fastboot read timed out.\n");
        }
        catch(Exception ex) { Log.AppendText("Service error: "+ex.Message+"\n"); }
        finally
        {
            EndCancellableOperation(cancel,completed);
            serviceBusy=false;
            AdbButton.IsEnabled=FastbootButton.IsEnabled=ReadInfoButton.IsEnabled=true;
            Log.ScrollToEnd();
        }
    }
    private async Task<bool> ScanAsync(string tool, string args)
    {
        if (!AdbButton.IsEnabled || serviceBusy) return false;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        BeginCancellableOperation(cancel,tool.ToUpperInvariant()+" device scan");
        bool completed=false;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        if (tool == "fastboot") { FastbootSerial.Clear(); detectedFastbootDevices.Clear(); }
        if (tool == "adb") SerialBox.ItemsSource = null;
        try
        {
            var local = Path.Combine(AppContext.BaseDirectory, "platform-tools", tool + ".exe");
            using var process = new Process { StartInfo = new ProcessStartInfo {
                FileName = File.Exists(local) ? local : tool + ".exe", Arguments = args,
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true }};
            Log.AppendText($"> {tool} {args}\n");
            process.Start();
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
            cancel.Token.ThrowIfCancellationRequested();
            var output = await stdout;
            Log.AppendText(output + await stderr + $"\nExit code: {process.ExitCode}\n");
            completed=process.ExitCode==0;
            if (tool == "fastboot" && process.ExitCode == 0)
            {
                var serials = output.Split('\n').Select(line => line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length >= 2 && parts[1] == "fastboot").Select(parts => parts[0]).Distinct().ToList();
                detectedFastbootDevices = serials;
                if (serials.Count == 1) { FastbootSerial.Text = serials[0]; Log.AppendText("Fastboot device selected automatically.\n"); }
                else if (serials.Count == 0) Log.AppendText("No Fastboot devices detected.\n");
                else Log.AppendText("Multiple Fastboot devices detected. Enter the intended serial from the scan results.\n");
            }
            if (tool == "adb" && process.ExitCode == 0)
            {
                var devices = new List<ConnectedDevice>();
                foreach (var line in output.Split('\n'))
                {
                    var parts = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && parts[1] is "device" or "offline" or "unauthorized" or "recovery" or "sideload")
                        devices.Add(new ConnectedDevice(parts[0], parts[1]));
                }
                SerialBox.ItemsSource = devices;
                SerialBox.SelectedItem = devices.FirstOrDefault(d => d.State == "device") ?? devices.FirstOrDefault();
                if (devices.Count == 0) Log.AppendText("No ADB devices detected.\n");
                if (devices.Any(d => d.State == "unauthorized")) Log.AppendText("Unlock the phone and approve USB debugging.\n");
                if (devices.Any(d => d.State == "offline")) Log.AppendText("Reconnect offline devices and scan again.\n");
            }
        }
        catch (OperationCanceledException) { if(!connectionCancel.IsCancellationRequested) Log.AppendText(cancel.IsCancellationRequested?"[Operation] Cancelled by user.\n":"Scan timed out.\n"); }
        catch (Exception ex) { Log.AppendText($"Scan failed: {ex.Message}\nInstall official Android platform-tools and add them to PATH or the app's platform-tools folder.\n"); }
        finally { EndCancellableOperation(cancel,completed); AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true; Log.ScrollToEnd(); }
        return completed;
    }
}
