using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Media.Animation;

namespace Alalmie.Tool;

public partial class MainWindow
{
    private sealed record Appearance(string Name, string Canvas, string CanvasEdge, string Surface,
        string SurfaceEdge, string Highlight, string Reflect, string ButtonEdge, string Text,
        string Muted, string Heading, string Outline, string Input);

    private static readonly Appearance[] Appearances =
    [
        new("Neon Cyber", "#060B18", "#0C1324", "#111B30", "#0A1020", "#1A2744", "#0D1526", "#1A2744",
            "#E8EDF5", "#5A6B85", "#22D3EE", "#1A2744", "#0A1020"),
        new("Military Ops", "#0A0A0A", "#141414", "#1A1A1A", "#111111", "#2A2A2A", "#111111", "#2A2A2A",
            "#E5E5E5", "#666666", "#FF6B00", "#2A2A2A", "#0A0A0A"),
        new("Gradient Glass", "#0C0A1D", "#13102B", "#1A1638", "#13102B", "#2D2555", "#1A1638", "#2D2555",
            "#EDE9FE", "#7C72A0", "#A78BFA", "#2D2555", "#0C0A1D"),
        new("Carbon Steel", "#0F1419", "#1A2332", "#232D3F", "#172030", "#2A3545", "#1E2A3C", "#2A3545",
            "#E2E8F0", "#64748B", "#3B82F6", "#2A3545", "#0F1419"),
        new("Dark Titanium", "#111216", "#232529", "#303239", "#17181D", "#62656E", "#3A3C44", "#22242A",
            "#F4F6FA", "#B1B6C0", "#F0F3F8", "#777B87", "#171920"),
        new("Silver Glass", "#E2E5EB", "#F9FBFF", "#F8FAFD", "#DFE4EC", "#FFFFFF", "#E5EAF2", "#CBD3DF",
            "#192435", "#49596C", "#192F47", "#8996A8", "#F3F6FB"),
        new("Midnight Blue", "#07121F", "#152D47", "#203B56", "#101C31", "#456786", "#2C4664", "#182B45",
            "#F3F8FF", "#ACC0D7", "#E6F3FF", "#6583A2", "#101D31")
    ];

    private static readonly string AppearanceFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlalmieToolPro", "appearance.txt");

    private sealed class Tone : DependencyObject
    {
        public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
            nameof(Color), typeof(Color), typeof(Tone));

        public Color Color
        {
            get => (Color)GetValue(ColorProperty);
            set => SetValue(ColorProperty, value);
        }

        public SolidColorBrush Brush { get; } = new();

        public Tone() => BindingOperations.SetBinding(Brush, SolidColorBrush.ColorProperty,
            new Binding(nameof(Color)) { Source = this, Mode = BindingMode.OneWay });
    }

    private readonly Dictionary<string, Tone> appearanceTones = new(StringComparer.OrdinalIgnoreCase);

    private void InitializeAppearance()
    {
        string? stored = null;
        try { if (File.Exists(AppearanceFile)) stored = File.ReadAllText(AppearanceFile).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        var selected = Appearances.FirstOrDefault(item => item.Name == stored) ?? Appearances[0];
        ApplyAppearance(selected);
        ThemeChoice.ItemsSource = Appearances.Select(item => item.Name);
        ThemeChoice.SelectedItem = selected.Name;
        ThemeChoice.SelectionChanged += (_, _) =>
        {
            if (ThemeChoice.SelectedItem is not string name) return;
            var choice = Appearances.First(item => item.Name == name);
            ApplyAppearance(choice);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AppearanceFile)!);
                File.WriteAllText(AppearanceFile, choice.Name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.AppendText("Appearance applied for this session. The preference could not be saved.\n");
            }
        };
        ApplyWorkspaceMarks();
        MarkWorkspace("Samsung");
    }

    private void Appearance_Click(object sender, RoutedEventArgs e) => AppearanceMenu.IsOpen = !AppearanceMenu.IsOpen;

    private static Color ThemeColor(string color) => (Color)ColorConverter.ConvertFromString(color);

    private static LinearGradientBrush Glass(Point end, params (string Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = end };
        foreach (var stop in stops) brush.GradientStops.Add(new GradientStop(ThemeColor(stop.Color), stop.Offset));
        brush.Freeze();
        return brush;
    }

    private void ApplyAppearance(Appearance theme)
    {
        Resources["GlassBackdrop"] = Glass(new Point(1, 1), (theme.CanvasEdge, 0), (theme.Canvas, 0.55), (theme.CanvasEdge, 1));
        Resources["GlassPanel"] = Glass(new Point(0.8, 1), (theme.Surface, 0), (theme.SurfaceEdge, 0.7), (theme.Surface, 1));
        Resources["GlassButton"] = Glass(new Point(0, 1), (theme.Highlight, 0), (theme.Reflect, 0.36),
            (theme.ButtonEdge, 0.5), (theme.Reflect, 1));
        SetTone("ThemeText", theme.Text);
        SetTone("ThemeMuted", theme.Muted);
        SetTone("ThemeHeading", theme.Heading);
        SetTone("ThemeOutline", theme.Outline);
        SetTone("ThemeInput", theme.Input);
        SetTone("ThemeRaised", theme.Reflect);
        bool light = theme.Name == "Silver Glass";
        SetTone("ThemeGreen", light ? "#176444" : theme.Name switch {
            "Neon Cyber" => "#10B981", "Military Ops" => "#00FF88",
            "Gradient Glass" => "#6EE7B7", "Carbon Steel" => "#10B981", _ => "#86EFAC" });
        SetTone("ThemeGold", light ? "#72510A" : theme.Name switch {
            "Neon Cyber" => "#FBBF24", "Military Ops" => "#FFD600",
            "Gradient Glass" => "#FDE68A", "Carbon Steel" => "#F59E0B", _ => "#F4CB62" });
        SetTone("ThemeSelection", light ? "#CFDEEE" : theme.Name switch {
            "Neon Cyber" => "#0D2847", "Military Ops" => "#2A1A00",
            "Gradient Glass" => "#2D2555", "Carbon Steel" => "#1E3A5F", _ => "#365572" });
        SetTone("ThemeSurface", theme.Surface);
        SetTone("ThemeHover", light ? "#E4EAF3" : theme.Name switch {
            "Neon Cyber" => "#1A2744", "Military Ops" => "#2A2A2A",
            "Gradient Glass" => "#251F45", "Carbon Steel" => "#2A3545", _ => "#505660" });
        SetTone("ThemeError", light ? "#DC2626" : theme.Name switch {
            "Neon Cyber" => "#EF4444", "Military Ops" => "#FF3333",
            "Gradient Glass" => "#F87171", "Carbon Steel" => "#EF4444", _ => "#EF4444" });
        SetTone("ThemeErrorMuted", light ? "#EF4444" : theme.Name switch {
            "Neon Cyber" => "#F87171", "Military Ops" => "#FF6B6B",
            "Gradient Glass" => "#FCA5A5", "Carbon Steel" => "#F87171", _ => "#F87171" });
        SetTone("ThemeSuccess", light ? "#059669" : theme.Name switch {
            "Neon Cyber" => "#34D399", "Military Ops" => "#00FF88",
            "Gradient Glass" => "#6EE7B7", "Carbon Steel" => "#34D399", _ => "#34D399" });
        SetTone("ThemeAccent", light ? "#0891B2" : theme.Name switch {
            "Neon Cyber" => "#22D3EE", "Military Ops" => "#00E5FF",
            "Gradient Glass" => "#C4B5FD", "Carbon Steel" => "#38BDF8", _ => "#22D3EE" });
        SetTone("ThemeWarning", light ? "#EA580C" : theme.Name switch {
            "Neon Cyber" => "#FB923C", "Military Ops" => "#FF6B00",
            "Gradient Glass" => "#FDBA74", "Carbon Steel" => "#FB923C", _ => "#FB923C" });
        SetTone("ThemeLink", light ? "#2563EB" : theme.Name switch {
            "Neon Cyber" => "#3B82F6", "Military Ops" => "#60A5FA",
            "Gradient Glass" => "#818CF8", "Carbon Steel" => "#3B82F6", _ => "#60A5FA" });
        SetTone("ThemeDeepBg", light ? "#D5DAE3" : theme.Name switch {
            "Neon Cyber" => "#030712", "Military Ops" => "#050505",
            "Gradient Glass" => "#070515", "Carbon Steel" => "#0A0F14", _ => "#0A0F14" });

        void SetTone(string key, string value)
        {
            if (!appearanceTones.TryGetValue(key, out var tone))
            {
                tone = new Tone();
                appearanceTones.Add(key, tone);
            }
            tone.Color = ThemeColor(value);
            Resources[key] = new SolidColorBrush(tone.Color);
        }
    }

    private Brush HuaweiBrush(string color)
    {
        string? key = color.ToUpperInvariant() switch
        {
            "#60A5FA" => "ThemeHeading",
            "#E2E8F0" or "#FFFFFF" => "ThemeText",
            "#94A3B8" or "#AFC1D6" or "#8493A7" or "#64748B" or "#475569" => "ThemeMuted",
            "#FBBF24" or "#FFB800" => "ThemeGold",
            "#86EFAC" => "ThemeGreen",
            "#395578" or "#304158" => "ThemeOutline",
            "#101827" or "#111827" => "ThemeInput",
            "#24354D" or "#1D2D43" or "#1D2A3C" or "#27364A" or "#1E293B" => "ThemeRaised",
            "#17263D" or "#152238" or "#182438" => "ThemeSurface",
            "#315A86" or "#334A65" or "#1E3A5F" => "ThemeSelection",
            "#EF4444" or "#DC2626" => "ThemeError",
            "#F87171" => "ThemeErrorMuted",
            "#34D399" => "ThemeSuccess",
            "#22D3EE" or "#0891B2" => "ThemeAccent",
            "#FB923C" => "ThemeWarning",
            "#2563EB" => "ThemeLink",
            "#0A0F19" or "#0F172A" or "#111216" => "ThemeDeepBg",
            _ => null
        };
        return key is not null && appearanceTones.TryGetValue(key, out var tone)
            ? tone.Brush : new SolidColorBrush(ThemeColor(color));
    }

    private void ApplyWorkspaceMarks()
    {
        // Brand paths from Simple Icons and artwork from Google, realme, Infinix, itel, UNISOC and TECNO.
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("Alalmie.WorkspaceBrandMarks")
            ?? throw new InvalidOperationException("Workspace brand marks are missing.");
        using var reader = new StreamReader(stream);
        var drawings = new Dictionary<string, DrawingGroup>();
        var images = new Dictionary<string, ImageSource>();
        while (reader.ReadLine() is { } line)
        {
            var columns = line.Split('\t');
            if (columns[1] == "PNG")
            {
                using var data = new MemoryStream(Convert.FromBase64String(columns[2]));
                images.Add(columns[0], System.Windows.Media.Imaging.BitmapFrame.Create(data,
                    System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad));
                continue;
            }
            if (!drawings.TryGetValue(columns[0], out var drawing))
            {
                drawing = new DrawingGroup();
                drawings.Add(columns[0], drawing);
            }
            drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(ThemeColor("#" + columns[1])),
                null, Geometry.Parse(columns[2])));
        }
        foreach (var (brand, group) in drawings)
        {
            group.Freeze();
            images.Add(brand, new DrawingImage(group));
        }

        var lightBadge = new SolidColorBrush(ThemeColor("#F2EAF0F8"));
        var darkBadge = new SolidColorBrush(ThemeColor("#E817202C"));
        foreach (Button button in WorkspaceTabs.Children)
        {
            var label = (string)button.Tag;
            var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (images.TryGetValue(label, out var brandImage))
            {
                content.Children.Add(new Border
                {
                    Height = 20, Padding = new Thickness(3, 1, 3, 1), CornerRadius = new CornerRadius(4),
                    HorizontalAlignment = HorizontalAlignment.Center, Background = label == "Infinix" ? darkBadge : lightBadge,
                    Child = new Image { Source = brandImage, Stretch = Stretch.Uniform,
                        Width = 34, Height = 16, HorizontalAlignment = HorizontalAlignment.Center }
                });
            }
            content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 3, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center });
            button.Content = content;
            System.Windows.Automation.AutomationProperties.SetName(button, label);
        }
    }
    private void MarkWorkspace(string name)
    {
        foreach (Button button in WorkspaceTabs.Children)
        {
            bool current = Equals(button.Tag, name);
            button.Style = (Style)FindResource(current ? "ActiveWorkspaceButton" : "WorkspaceButton");
        }

        if (IsLoaded && SystemParameters.ClientAreaAnimation)
        {
            FrameworkElement workspace = name == "MediaTek" ? MtkWorkspaceHost : StandardWorkspaceScroll;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            // Fade in
            workspace.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = ease, FillBehavior = FillBehavior.Stop
            });

            // Slide from left
            var slide = new TranslateTransform(-18, 0);
            workspace.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250))
            {
                EasingFunction = ease, FillBehavior = FillBehavior.Stop
            });
        }
    }
}
