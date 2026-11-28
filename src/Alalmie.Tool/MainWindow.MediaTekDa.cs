using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private string? manualMtkDaPath;

    private FrameworkElement CreateMediaTekDaControls(Func<bool> isCurrent)
    {
        var accent = HuaweiBrush("#FBBF24");
        var panel = new StackPanel();
        var card = new Border
        {
            Child = panel,
            Margin = new Thickness(0, 7, 0, 0),
            Padding = new Thickness(10, 7, 10, 7),
            Background = HuaweiBrush("#17263D"),
            BorderBrush = HuaweiBrush("#395578"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7)
        };
        var controls = new WrapPanel();
        panel.Children.Add(controls);
        ComboBox Selector(string label, double width)
        {
            var column = new StackPanel { Margin = new Thickness(0, 0, 8, 3) };
            column.Children.Add(new TextBlock { Text = label, Foreground = accent, FontWeight = FontWeights.SemiBold, Margin = new Thickness(1, 0, 0, 3) });
            var box = new ComboBox { Width = width, MinHeight = 30, Style = (Style)FindResource("MediaTekSelector") };
            AutomationProperties.SetName(box, label);
            column.Children.Add(box);
            controls.Children.Add(column);
            return box;
        }

        var brand = Selector("Brand", 125);
        var model = Selector("Model", 226);
        var mode = Selector("DA selection", 100);
        var browse = new Button { Content = "Browse DA…", Margin = new Thickness(0, 0, 8, 3),
            Padding = new Thickness(9, 4, 9, 4), MinHeight = 30, Foreground = accent, VerticalAlignment = VerticalAlignment.Bottom };
        var check = new Button { Content = "Read & match DA", Margin = new Thickness(0, 0, 0, 3),
            Padding = new Thickness(9, 4, 9, 4), MinHeight = 30, Foreground = accent, VerticalAlignment = VerticalAlignment.Bottom };
        controls.Children.Add(browse);
        controls.Children.Add(check);
        var status = new TextBlock { Foreground = accent, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 3, 0, 0) };
        panel.Children.Add(status);

        brand.ItemsSource = new[] { "Infinix" };
        mode.ItemsSource = new[] { "Automatic", "Manual" };
        void Refresh()
        {
            bool manual = mode.SelectedIndex == 1;
            browse.Visibility = manual ? Visibility.Visible : Visibility.Collapsed;
            browse.IsEnabled = manual;
            check.IsEnabled = model.SelectedItem is InfinixModel && (!manual || manualMtkDaPath is not null);
            status.Text = manual
                ? manualMtkDaPath is null ? "Browse to inspect a local DA file." : $"Manual DA: {Path.GetFileName(manualMtkDaPath)}. Read the device to check the manifest match."
                : "Read the connected device to match an approved DA by model and hardware code.";
        }
        brand.SelectionChanged += (_, _) =>
        {
            model.ItemsSource = brand.SelectedItem as string == "Infinix" ? InfinixModels : null;
            model.SelectedIndex = model.Items.Count > 0 ? 0 : -1;
            Refresh();
        };
        model.ItemTemplate = (DataTemplate)FindResource("MediaTekModelName");
        model.SelectionChanged += (_, _) =>
        {
            Refresh();
            if (model.SelectedItem is InfinixModel profile)
                CatalogModelList.SelectedItem = CatalogModelList.Items.OfType<SidebarModel>()
                    .FirstOrDefault(entry => entry.Brand.Equals("Infinix", StringComparison.OrdinalIgnoreCase)
                        && entry.Code.Equals(profile.Code, StringComparison.OrdinalIgnoreCase));
        };
        mode.SelectionChanged += (_, _) => Refresh();
        brand.SelectedIndex = 0;
        mode.SelectedIndex = 0;
        selectMediaTekCatalogModel = entry =>
        {
            if (serviceBusy || !isCurrent()) return;
            model.SelectedItem = entry.Brand.Equals("Infinix", StringComparison.OrdinalIgnoreCase)
                ? InfinixModels.FirstOrDefault(profile => profile.Code.Equals(entry.Code, StringComparison.OrdinalIgnoreCase))
                : null;
            if (model.SelectedItem is null)
                status.Text = "This catalog model has no DA profile.";
        };

        browse.Click += async (_, _) =>
        {
            if (!isCurrent() || serviceBusy) return;
            var picker = new OpenFileDialog { Title = "Select a local DA", CheckFileExists = true,
                Filter = "DA files (*.bin;*.mtk)|*.bin;*.mtk|All files (*.*)|*.*" };
            if (picker.ShowDialog(this) != true) return;
            panel.IsEnabled = false;
            try
            {
                string info = await Task.Run(() => LocalDaInspector.Inspect(picker.FileName));
                manualMtkDaPath = picker.FileName;
                Refresh();
                if (isCurrent())
                    MessageBox.Show(this, info, "Local DA inspection", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                manualMtkDaPath = null;
                Refresh();
                status.Text = "Cannot inspect DA: " + ex.Message;
            }
            finally { panel.IsEnabled = true; }
        };

        check.Click += async (_, e) =>
        {
            if (!isCurrent() || serviceBusy || model.SelectedItem is not InfinixModel profile
                || brand.SelectedItem is not string selectedBrand) return;
            string? manual = mode.SelectedIndex == 1 ? manualMtkDaPath : null;
            panel.IsEnabled = false;
            status.Text = "Waiting for hardware code…";
            try
            {
                await ReadMediaTekInfoAsync(check, profile, async (report, token) =>
                {
                    if (report.ProfileMismatch)
                    {
                        status.Text = $"Hardware mismatch: read 0x{report.HardwareCode:X4}, expected 0x{profile.HardwareCode:X4}.";
                        return;
                    }
                    try
                    {
                        var entry = MediaTekDaCatalog.Find(selectedBrand, profile.Code, report.HardwareCode);
                        if (entry is null)
                        {
                            status.Text = $"No approved DA for {profile.Code} / 0x{report.HardwareCode:X4}.";
                        }
                        else
                        {
                            await Task.Run(() => MediaTekDaCatalog.Resolve(entry, manual, token), token);
                            status.Text = $"DA verified and cached: {entry.FileName} | 0x{report.HardwareCode:X4}. Confirm the phone model separately.";
                        }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
                    {
                        status.Text = "DA verification failed: " + ex.Message;
                    }
                    Log.AppendText("[MediaTek] " + status.Text + "\n");
                });
                if (status.Text == "Waiting for hardware code…")
                    status.Text = "Hardware code unavailable. See the operation log.";
            }
            finally { panel.IsEnabled = true; }
        };
        return card;
    }
}
