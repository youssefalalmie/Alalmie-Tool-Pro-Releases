using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private sealed record SidebarModel(string Brand, string Name, string Code, string Chipset = "")
    {
        public string Detail => string.Join(" · ", new[] {
            string.Equals(Name, Code, StringComparison.OrdinalIgnoreCase) ? "" : Code, Chipset
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    // Model names and codes: Google Play supported devices, storage.googleapis.com/play_public/supported_devices.csv.
    // Chipset families come from Samsung, Motorola, Xiaomi and HMD specifications.
    private static readonly SidebarModel[] StarterModels =
    [
        new("Samsung", "Galaxy A03", "SM-A035F", "Unisoc T606"),
        new("Samsung", "Galaxy A04s", "SM-A047F"),
        new("Samsung", "Galaxy A15", "SM-A155F"),
        new("Samsung", "Galaxy A55 5G", "SM-A556B"),
        new("Xiaomi", "Xiaomi 14", "23127PN0CG", "Qualcomm Snapdragon 8 Gen 3"),
        new("Xiaomi", "Redmi Note 13", "23129RAA4G"),
        new("Xiaomi", "POCO X6 Pro 5G", "2311DRK48G"),
        new("OPPO", "A58", "CPH2577"),
        new("OPPO", "A78", "CPH2565"),
        new("OPPO", "Reno11 F 5G", "CPH2603"),
        new("Realme", "realme C55", "RMX3710"),
        new("Realme", "realme C67", "RMX3890"),
        new("Realme", "realme 12 5G", "RMX3999"),
        new("Vivo", "Vivo Y21", "vivo Y21"),
        new("Vivo", "Vivo Y36", "V2247"),
        new("Vivo", "Vivo V29", "V2250"),
        new("Honor", "Honor 90", "REA-NX9"),
        new("Honor", "Honor X8", "TFY-LX1"),
        new("Honor", "Honor X9b 5G", "ALI-NX1"),
        new("Google Pixel", "Pixel 7", "Pixel 7"),
        new("Google Pixel", "Pixel 8", "Pixel 8"),
        new("Google Pixel", "Pixel 9", "Pixel 9"),
        new("Motorola", "moto g power 5G - 2024", "moto g power 5G - 2024", "MediaTek Dimensity 7020"),
        new("Motorola", "moto g54 5G", "XT2343-3"),
        new("Motorola", "moto g84 5G", "XT2347-2", "Qualcomm Snapdragon 695 5G"),
        new("Tecno", "Tecno Spark 20", "TECNO KJ5"),
        new("Tecno", "Tecno Camon 20", "TECNO CK6"),
        new("Tecno", "Tecno Pova 5", "TECNO LH7n"),
        new("itel", "itel A70", "itel A665L"),
        new("itel", "itel P55", "itel A666L"),
        new("itel", "itel S23", "itel S665L"),
        new("Nokia / HMD", "Nokia C32", "Nokia C32"),
        new("Nokia / HMD", "Nokia G22", "Nokia G22", "Unisoc T606"),
        new("Nokia / HMD", "Nokia G42 5G", "Nokia G42 5G"),
        new("Nokia / HMD", "HMD Pulse", "HMD Pulse"),
        new("Nokia / HMD", "HMD Skyline", "HMD Skyline"),
    ];

    private static readonly Lazy<SidebarModel[]> HuaweiKirinModels = new(() =>
    {
        // User-provided model reference. These entries do not drive device operations.
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("Alalmie.HuaweiKirinModels")
            ?? throw new InvalidDataException("The Huawei model catalog is missing.");
        using var reader = new StreamReader(stream);
        var rows = new List<(string Name, string Chipset, string Code)>();
        while (reader.ReadLine() is { } line)
        {
            var columns = line.Split('\t');
            rows.Add((columns[0], columns[1], columns[2]));
        }
        return rows.GroupBy(row => (row.Name, row.Chipset))
            .Select(group => new SidebarModel("Huawei", group.Key.Name,
                string.Join(" / ", group.Select(row => row.Code)), group.Key.Chipset)).ToArray();
    });

    private static IEnumerable<SidebarModel> BuiltInModels(string workspace)
    {
        if (workspace == "Huawei") return HuaweiKirinModels.Value;
        var models = StarterModels.Concat(
            InfinixModels.Select(model => new SidebarModel("Infinix", model.Name, model.Code, "MediaTek " + model.Chipset)));
        if (workspace == "Android") return models.Concat(HuaweiKirinModels.Value);
        return models;
    }
    private string catalogWorkspace = "Android";
    private SidebarModel[] workspaceModels = [];
    private int modelCatalogRequest;
    private Action<SidebarModel>? selectMediaTekCatalogModel;

    private static string SidebarBrand(string brand) => brand.Trim().ToUpperInvariant() switch
    {
        "GOOGLE" => "Google Pixel",
        "NOKIA" or "HMD" => "Nokia / HMD",
        "REDMI" or "POCO" => "Xiaomi",
        _ => brand.Trim()
    };

    private static bool ModelBelongsTo(string workspace, SidebarModel model) => workspace switch
    {
        "Android" => true,
        "MediaTek" => MatchesChipset(model.Chipset, "MediaTek", "MTK", "Dimensity", "Helio")
            || System.Text.RegularExpressions.Regex.IsMatch(model.Chipset, @"^MT\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
        "Qualcomm" => MatchesChipset(model.Chipset, "Qualcomm", "Snapdragon"),
        "Unisoc" => MatchesChipset(model.Chipset, "Unisoc", "Spreadtrum"),
        _ => model.Brand.Equals(workspace, StringComparison.OrdinalIgnoreCase)
    };

    private static bool MatchesChipset(string value, params string[] families) =>
        families.Any(family => value.Equals(family, StringComparison.OrdinalIgnoreCase)
            || value.StartsWith(family + " ", StringComparison.OrdinalIgnoreCase));

    private string CatalogHeading => catalogWorkspace == "Huawei" ? "HUAWEI · KIRIN MODELS" : catalogWorkspace.ToUpperInvariant() + " MODELS";

    private async Task LoadCatalogModelsAsync(string workspace, bool clearSearch = true)
    {
        int request = ++modelCatalogRequest;
        catalogWorkspace = workspace;
        if (workspace == "Infinix") return;
        CatalogModelHeading.Text = CatalogHeading;
        if (clearSearch)
        {
            workspaceModels = BuiltInModels(workspace).Where(model => ModelBelongsTo(workspace, model)).ToArray();
            CatalogModelList.SelectedItem = null;
            CatalogModelSearch.Clear();
            ApplyCatalogModelSearch();
        }
        try
        {
            var saved = await Task.Run(() => DeviceCatalog.SearchAsync("", limit: -1));
            await Dispatcher.InvokeAsync(() =>
            {
                if (request != modelCatalogRequest || connectionCancel.IsCancellationRequested) return;
                workspaceModels = BuiltInModels(workspace).Concat(saved.Select(entry =>
                    new SidebarModel(SidebarBrand(entry.Brand), entry.Model, entry.Model, entry.Chipset)))
                    .DistinctBy(model => (model.Brand.ToUpperInvariant(), model.Code.ToUpperInvariant()))
                    .Where(model => ModelBelongsTo(workspace, model)).ToArray();
                ApplyCatalogModelSearch();
            });
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (request != modelCatalogRequest || connectionCancel.IsCancellationRequested) return;
                CatalogModelStatus.Text = "Saved models unavailable.";
                CatalogModelStatus.Visibility = Visibility.Visible;
            });
        }
    }

    private void CatalogModelSearch_Changed(object sender, TextChangedEventArgs e)
    {
        if (CatalogModelList is not null) ApplyCatalogModelSearch();
    }

    private void ApplyCatalogModelSearch()
    {
        string query = CatalogModelSearch.Text.Trim();
        var selected = CatalogModelList.SelectedItem as SidebarModel;
        var visible = workspaceModels.Where(model =>
            (model.Brand + " " + model.Name + " " + model.Code + " " + model.Chipset)
                .Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        CatalogModelList.ItemsSource = visible;
        if (selected is not null && visible.Contains(selected))
            CatalogModelList.SelectedItem = selected;
        CatalogModelStatus.Text = query.Length == 0 ? "No models in the catalog." : "No matching models.";
        CatalogModelStatus.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CatalogModelList_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        var model = CatalogModelList.SelectedItem as SidebarModel;
        if (catalogWorkspace == "MediaTek")
        {
            if (model is not null) selectMediaTekCatalogModel?.Invoke(model);
            return;
        }
        if (catalogWorkspace != "Infinix")
            WorkspaceTitle.Text = model is null ? catalogWorkspace : $"{catalogWorkspace} | {model.Name}";
    }
}
