using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private async void SamsungDownloadInfo_Click(object sender, RoutedEventArgs e) =>
        await RunSamsungOdinActionAsync("Samsung Download Mode Read Info",
            SamsungDownloadReader.ReadDeviceInfo);

    private async void SamsungExitDownload_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        if (MessageBox.Show(this, "Restart the connected Samsung phone and exit Download Mode?",
            "Exit Download Mode", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunSamsungOdinActionAsync("Exit Download Mode", (token, progress) =>
            "Samsung accepted the reboot request on " + SamsungDownloadReader.ExitDownloadMode(token, progress) + ".\n");
    }

    private async Task RunSamsungOdinActionAsync(string title, Func<CancellationToken, IProgress<string>, string> action)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        ResetOperationLog();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(connectionCancel.Token);
        bool completed = false;
        serviceBusy = true;
        AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = false;
        BeginCancellableOperation(cancel, title);
        try
        {
            var progress = new Progress<string>(message => Log.AppendText("[Samsung] " + message + "\n"));
            string report = await Task.Run(() => action(cancel.Token, progress), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            Log.AppendText(report);
            completed = true;
        }
        catch (OperationCanceledException) { Log.AppendText(title + " stopped.\n"); }
        catch (Exception ex) { Log.AppendText($"{title} failed: " + ex.Message + "\n"); }
        finally
        {
            EndCancellableOperation(cancel, completed);
            serviceBusy = false;
            AdbButton.IsEnabled = FastbootButton.IsEnabled = ReadInfoButton.IsEnabled = true;
            Log.ScrollToEnd();
        }
    }

    private void AddSamsungOdinPartitionView(Panel host)
    {
        var title = new TextBlock
        {
            Text = "ODIN partition map", FontWeight = FontWeights.SemiBold,
            Foreground = HuaweiBrush("#60A5FA"), Margin = new Thickness(0, 8, 0, 5)
        };
        var actions = new WrapPanel();
        var info = new Button { Content = "Read Info", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "Read device information directly from Samsung Download Mode." };
        info.Click += SamsungDownloadInfo_Click;
        var exit = new Button { Content = "Exit Download Mode", Padding = info.Padding, Margin = info.Margin };
        exit.Click += SamsungExitDownload_Click;
        var read = new Button { Content = "Read partition map", Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 0) };
        var save = new Button { Content = "Save PIT to computer", IsEnabled = false, Padding = new Thickness(10, 6, 10, 6) };
        var status = new TextBlock
        {
            Text = "Connect one Samsung phone in Download Mode.", TextWrapping = TextWrapping.Wrap,
            Foreground = HuaweiBrush("#94A3B8"), Margin = new Thickness(0, 6, 0, 6)
        };
        var grid = new DataGrid
        {
            IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column, Height = 238,
            Background = HuaweiBrush("#101827"), RowBackground = HuaweiBrush("#152238"),
            AlternatingRowBackground = HuaweiBrush("#1D2D43"), AlternationCount = 2,
            Foreground = HuaweiBrush("#E2E8F0"), BorderBrush = HuaweiBrush("#395578")
        };
        var headerStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, HuaweiBrush("#24354D")));
        headerStyle.Setters.Add(new Setter(Control.ForegroundProperty, HuaweiBrush("#E2E8F0")));
        headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 5, 6, 5)));
        grid.ColumnHeaderStyle = headerStyle;
        grid.Columns.Add(new DataGridTextColumn { Header = "ID", Binding = new Binding("Id"), Width = 60 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Partition", Binding = new Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 100 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Blocks", Binding = new Binding("Blocks") { StringFormat = "N0" }, Width = 90 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Offset / size field", Binding = new Binding("StartOrBlockSize") { StringFormat = "N0" }, Width = 130 });
        byte[]? pit = null;
        read.Click += async (_, _) =>
        {
            if (serviceBusy || !AdbButton.IsEnabled) return;
            pit = null;
            grid.ItemsSource = null;
            save.IsEnabled = read.IsEnabled = false;
            status.Text = "Reading Samsung PIT…";
            try
            {
                await ReadSamsungPitAsync(result =>
                {
                    pit = result.RawPit;
                    grid.ItemsSource = result.Partitions;
                    status.Text = $"{result.Port} · {result.Partitions.Count} partitions · block unit unverified";
                    save.IsEnabled = true;
                });
                if (pit is null) status.Text = "No partition map was received. See the operation log.";
            }
            finally { read.IsEnabled = true; }
        };
        save.Click += async (_, _) =>
        {
            if (serviceBusy || pit is null) return;
            var dialog = new SaveFileDialog { FileName = "Samsung-partition-map.pit", Filter = "Samsung PIT (*.pit)|*.pit" };
            if (dialog.ShowDialog(this) != true) return;
            var snapshot = pit;
            try
            {
                await File.WriteAllBytesAsync(dialog.FileName, snapshot);
                Log.AppendText("Saved Samsung partition map: " + dialog.FileName + "\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.AppendText("Could not save PIT: " + ex.Message + "\n");
            }
        };
        actions.Children.Add(info);
        actions.Children.Add(exit);

        actions.Children.Add(read);
        actions.Children.Add(save);
        host.Children.Insert(0, grid);
        host.Children.Insert(0, status);
        host.Children.Insert(0, actions);
        host.Children.Insert(0, title);
    }
}
