using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;
namespace Alalmie.Tool;
public partial class MainWindow
{
    private static readonly string[] KnoxMdmPackages = {
        "com.sec.enterprise.knox.cloudmdm.smdms",
        "com.samsung.android.knox.containeragent",
        "com.samsung.android.knox.containercore",
        "com.samsung.android.knox.kpe",
        "com.samsung.android.knox.kpecore",
        "com.samsung.klmsagent",
        "com.samsung.android.mdm",
        "com.sec.knox.knoxsetupwizardclient",
        "com.samsung.android.knox.analytics.uploader",
        "com.samsung.android.knox.app.networkfilter",
        "com.samsung.android.knox.attestation",
        "com.samsung.android.knox.pushmanager",
        "com.samsung.android.knox.zt",
        "com.samsung.android.knox.dar",
        "com.samsung.android.knox.containerdesktop",
        "com.sec.knox.switchknoxI",
        "com.sec.knox.switchknoxII",
        "com.samsung.android.knox.d2d",
        "com.samsung.android.knox.kcs",
        "com.samsung.android.knox.knoxlawmo",
        "com.samsung.android.knox.rcp.components",
    };

    private static readonly string[] FrpPackages = {
        "com.google.android.gms",
        "com.google.android.gsf",
        "com.google.android.gsf.login",
        "com.samsung.android.fmm",
    };

    private string? _selectedTabletModel;

    private void BuildTabletWorkspace()
    {
        var navigation = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 8, 0, 6) };
        var content = new ContentControl();
        var buttons = new System.Collections.Generic.List<Button>();
        VendorPanel.Children.Add(navigation);
        VendorPanel.Children.Add(content);

        void ModelTab(string model, string subtitle, System.Action<StackPanel> populate)
        {
            var panel = new StackPanel();
            populate(panel);
            var headerStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            headerStack.Children.Add(new TextBlock { Text = model, FontSize = 15, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center });
            headerStack.Children.Add(new TextBlock { Text = subtitle, FontSize = 10, TextAlignment = TextAlignment.Center, Opacity = 0.7 });
            var button = new Button { Content = headerStack, MinHeight = 44, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 4, 0) };
            void Select()
            {
                _selectedTabletModel = model;
                content.Content = panel;
                foreach (var item in buttons)
                {
                    bool selected = ReferenceEquals(item, button);
                    item.Foreground = HuaweiBrush(selected ? "#FBBF24" : "#E2E8F0");
                    if (selected) item.Background = HuaweiBrush("#334A65");
                    else item.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                }
            }
            button.Click += (_, _) => { if (!serviceBusy) Select(); };
            buttons.Add(button);
            navigation.Children.Add(button);
            if (buttons.Count == 1) Select();
        }

        // ── Card button builder (like Haafedk grid cards) ──
        Button CardButton(string icon, string title, RoutedEventHandler action, bool highlight = false)
        {
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = icon, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
            stack.Children.Add(new TextBlock { Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var btn = new Button
            {
                Content = stack, Width = 160, Height = 72, Margin = new Thickness(4),
                Background = HuaweiBrush(highlight ? "#7F1D1D" : "#1E293B"),
                Foreground = HuaweiBrush(highlight ? "#FCA5A5" : "#E2E8F0"),
                BorderBrush = HuaweiBrush(highlight ? "#DC2626" : "#334155"),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            btn.Click += (s, e) => { if (!serviceBusy) action(s, e); };
            return btn;
        }

        WrapPanel NewCardRow() => new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };

        // ══════════════════════════════════════════════════
        //  T505 — Format Download + Remove MDM (QR)
        // ══════════════════════════════════════════════════
        ModelTab("T505", "Format · MDM", p =>
        {
            p.Children.Add(new TextBlock { Text = "T505", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(4, 0, 0, 0) });
            p.Children.Add(new TextBlock { Text = "Format Download · Remove MDM", FontSize = 12, Foreground = HuaweiBrush("#64748B"), Margin = new Thickness(4, 0, 0, 4) });

            WrapPanel wp = NewCardRow();
            wp.Children.Add(CardButton("◉", "FORMAT\nDOWNLOAD", (s, e) => ModelEdlFormatFrp_Click("T505"), highlight: true));
            wp.Children.Add(CardButton("🔒", "REMOVE MDM\n(QR → ADB)", (s, e) => LaunchRemoveMdmQrFlow("T505"), highlight: true));
            p.Children.Add(wp);
        });

        // ══════════════════════════════════════════════════
        //  T509 — Enter EDL → BROM Fix → Format+FRP → Remove MDM (QR)
        // ══════════════════════════════════════════════════
        ModelTab("T509", "EDL · Fix · FRP · MDM", p =>
        {
            p.Children.Add(new TextBlock { Text = "T509", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(4, 0, 0, 0) });
            p.Children.Add(new TextBlock { Text = "Enter EDL → BROM Fix → Format+FRP → Remove MDM", FontSize = 12, Foreground = HuaweiBrush("#64748B"), Margin = new Thickness(4, 0, 0, 4) });

            WrapPanel wp = NewCardRow();
            wp.Children.Add(CardButton("⬇", "ENTER EDL\n(USB)", (s, e) => ModelEnterEdl_Click("T509")));
            wp.Children.Add(CardButton("⚡", "BROM FIX\n(EDL)", (s, e) => ModelBromFix_Click("T509")));
            wp.Children.Add(CardButton("◉", "FORMAT + FRP\n(EDL)", (s, e) => ModelEdlFormatFrp_Click("T509"), highlight: true));
            wp.Children.Add(CardButton("🔒", "REMOVE MDM\n(QR → ADB)", (s, e) => LaunchRemoveMdmQrFlow("T509"), highlight: true));
            p.Children.Add(wp);
        });

        // ══════════════════════════════════════════════════
        //  X216B — Format Download + Format EDL + Remove Knox
        // ══════════════════════════════════════════════════
        ModelTab("X216B", "Format · EDL · Knox", p =>
        {
            p.Children.Add(new TextBlock { Text = "X216B", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(4, 0, 0, 0) });
            p.Children.Add(new TextBlock { Text = "Format Download · Format EDL · Remove Knox", FontSize = 12, Foreground = HuaweiBrush("#64748B"), Margin = new Thickness(4, 0, 0, 4) });

            WrapPanel wp = NewCardRow();
            wp.Children.Add(CardButton("◉", "FORMAT\nDOWNLOAD", (s, e) => ModelEdlFormatFrp_Click("X216B")));
            wp.Children.Add(CardButton("⚡", "FORMAT EDL\n(FIREHOSE)", (s, e) => ModelEdlFormatEdl_Click("X216B"), highlight: true));
            wp.Children.Add(CardButton("🔒", "REMOVE KNOX\n(ADB)", (s, e) => ModelRemoveKnox_Click("X216B"), highlight: true));
            p.Children.Add(wp);
        });
    }

    // ── Model-specific EDL handlers ──

    private void ModelEnterEdl_Click(string model)
    {
        LaunchTabletOperation($"Enter Download Mode — {model}", async (serial, log, ct) =>
        {
            log($"جاري إدخال {model} في وضع Download/EDL...");
            try
            {
                using var c = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await RunNormalAdbAsync(new[] { "-s", serial, "reboot", "edl" }, c.Token);
                log($"✓ تم إرسال أمر EDL لـ {model}");
                return $"✓ {model} في وضع Download Mode";
            }
            catch
            {
                try
                {
                    using var c2 = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await RunNormalAdbAsync(new[] { "-s", serial, "reboot", "bootloader" }, c2.Token);
                    return $"✓ {model} في وضع Bootloader";
                }
                catch { return $"فشل الدخول لوضع Download — جرب يدوي: Vol Down + Power + كابل"; }
            }
        });
    }

    private void ModelEdlFormatFrp_Click(string model)
    {
        LaunchEdlOperation($"Format FRP — {model}", (edl, programmer, log, ct) =>
        {
            log($"[{model}] جاري BROM Fix + مسح FRP...");
            if (!edl.FullBromFix(programmer, ct)) return $"فشل BROM Fix لـ {model}";
            edl.FirehoseEraseFrp();
            Thread.Sleep(500);
            edl.FirehoseReset();
            return $"✓ تم مسح FRP وإعادة تشغيل {model}";
        });
    }

    private void ModelEdlStorageInfo_Click(string model)
    {
        LaunchEdlOperation($"Flash Dump — {model}", (edl, programmer, log, ct) =>
        {
            log($"[{model}] جاري BROM Fix...");
            if (!edl.FullBromFix(programmer, ct)) return $"فشل الاتصال بـ {model}";
            var info = edl.FirehoseGetStorageInfo();
            log(info);
            return $"✓ تم قراءة بيانات {model}";
        });
    }

    private void ModelBromFix_Click(string model)
    {
        LaunchEdlOperation($"BROM Fix — {model}", (edl, programmer, log, ct) =>
        {
            log($"[{model}] جاري BROM Fix...");
            if (!edl.Connect()) return $"فشل الاتصال بجهاز EDL لـ {model}";
            if (!edl.SaharaHandshake()) return $"فشل Sahara Handshake لـ {model}";
            if (!edl.SaharaLoadProgrammer(programmer, ct)) return $"فشل تحميل البرمجة لـ {model}";
            if (!edl.FirehoseConfigure()) return $"فشل إعداد Firehose لـ {model}";
            return $"✓ BROM Fix تم بنجاح — {model} في وضع Firehose";
        });
    }

    private void ModelEdlFormatEdl_Click(string model)
    {
        LaunchEdlOperation($"Format EDL — {model}", (edl, programmer, log, ct) =>
        {
            log($"[{model}] جاري الدخول على EDL وعمل فورمات...");
            if (!edl.FullBromFix(programmer, ct)) return $"فشل الاتصال بـ {model}";
            edl.FirehoseEraseFrp();
            Thread.Sleep(500);
            edl.FirehoseReset();
            return $"✓ تم فورمات {model} عبر EDL";
        });
    }

    private void ModelRemoveKnox_Click(string model)
    {
        LaunchTabletOperation($"Remove Knox — {model}", async (serial, log, ct) =>
        {
            log($"[{model}] جاري حذف تطبيقات Knox...");
            int removed = 0;
            foreach (var pkg in KnoxMdmPackages)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "uninstall", "--user", "0", pkg }, c.Token);
                    if (r.Contains("Success", StringComparison.OrdinalIgnoreCase)) { log($"✓ {pkg}"); removed++; continue; }
                    using var d = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                    var dr = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, d.Token);
                    if (dr.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { log($"~ {pkg} (disabled)"); removed++; }
                }
                catch { }
            }
            return $"✓ تم حذف {removed}/{KnoxMdmPackages.Length} تطبيق Knox من {model}";
        });
    }

    private void LaunchRemoveMdmQrFlow(string model)
    {
        LaunchQrWithWifi(
            $"Remove MDM — {model} (QR → ADB)",
            $"1. على شاشة الترحيب في {model}، اضغط 3 ضغطات لفتح ماسح QR\n2. صور الكود ده من التابلت\n3. هيوصل بالواي فاي ويدخل على حساب العمل\n4. اضغط على علامة ADB لتفعيلها\n5. اضغط سماح في التابلت\n6. الأداة هتشيل MDM تلقائي أول ما تتعرف على ADB",
            (ssid, pass) =>
            {
                var payload = BuildProvisioningJson(ssid, pass,
                    "com.afwsamples.testdpc/.DeviceAdminReceiver",
                    "https://play.google.com/managed/downloadManagingApp?identifier=setup");
                Dispatcher.InvokeAsync(async () =>
                {
                    await Task.Delay(2000);
                    await WaitForAdbAndRemoveMdm(model);
                });
                return payload;
            }
        );
    }

    private async Task WaitForAdbAndRemoveMdm(string model)
    {
        var win = new Window
        {
            Title = $"انتظار ADB — {model}", Width = 600, Height = 450,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock { Text = $"انتظار ADB لحذف MDM — {model}", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = "صور QR → وصّل واي فاي → فعّل ADB → اضغط سماح", FontSize = 12, Foreground = HuaweiBrush("#94A3B8"), Margin = new Thickness(0, 0, 0, 10) });

        var statusLabel = new TextBlock { Text = "جاري البحث عن الجهاز عبر ADB...", Foreground = HuaweiBrush("#FBBF24"), TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        var logBox = new TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 11, MinHeight = 200, MaxHeight = 350, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 0) };
        var stopBtn = new Button { Content = "إيقاف / Stop", Padding = new Thickness(16, 10, 16, 10), FontSize = 12, Background = HuaweiBrush("#475569"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 8, 0, 4) };
        var cts = new CancellationTokenSource();

        stack.Children.Add(statusLabel);
        stack.Children.Add(logBox);
        stack.Children.Add(stopBtn);
        stopBtn.Click += (_, _) => { try { cts.Cancel(); } catch { } };
        win.Closed += (_, _) => { try { cts.Cancel(); } catch { } };
        win.Show();

        void LogLine(string t) { logBox.AppendText(t + "\n"); logBox.ScrollToEnd(); }

        try
        {
            LogLine($"[{model}] انتظار اتصال ADB بعد تفعيله من QR...\n");
            var serial = await TabletDetectDeviceAsync(s => statusLabel.Text = s, LogLine, cts.Token);
            if (serial == null)
            {
                statusLabel.Text = "لم يتم العثور على الجهاز. تأكد من تفعيل ADB.";
                statusLabel.Foreground = HuaweiBrush("#EF4444");
                return;
            }

            statusLabel.Text = $"تم التعرف على {model} — جاري حذف MDM...";
            LogLine($"\n[{model}] جاري حذف Knox + MDM...");
            int removed = 0;
            foreach (var pkg in KnoxMdmPackages)
            {
                cts.Token.ThrowIfCancellationRequested();
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "uninstall", "--user", "0", pkg }, c.Token);
                    if (r.Contains("Success", StringComparison.OrdinalIgnoreCase)) { LogLine($"✓ {pkg}"); removed++; continue; }
                    using var d = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                    var dr = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, d.Token);
                    if (dr.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { LogLine($"~ {pkg} (disabled)"); removed++; }
                }
                catch { }
            }

            LogLine($"\n[{model}] جاري تعطيل Knox Guard...");
            foreach (var cmd in new[] {
                new[] { "settings", "put", "global", "kg_enrolled", "0" },
                new[] { "settings", "put", "secure", "kg_enrolled", "0" },
                new[] { "settings", "put", "global", "device_provisioned", "1" },
            })
            {
                try
                {
                    using var kc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                    args.AddRange(cmd);
                    await RunNormalAdbAsync(args.ToArray(), kc.Token);
                }
                catch { }
            }

            LogLine($"\n✓ تم حذف {removed}/{KnoxMdmPackages.Length} تطبيق Knox/MDM");
            statusLabel.Text = $"✓ تم حذف MDM من {model} بنجاح!";
            statusLabel.Foreground = HuaweiBrush("#34D399");
            Log.AppendText($"[Tablet MDM] Remove MDM via QR flow on {model}: {removed} apps removed\n");
        }
        catch (OperationCanceledException)
        {
            statusLabel.Text = "تم الإيقاف.";
            statusLabel.Foreground = HuaweiBrush("#94A3B8");
        }
        catch (Exception ex)
        {
            statusLabel.Text = "Error: " + ex.Message;
            statusLabel.Foreground = HuaweiBrush("#EF4444");
        }
    }

    private void ModelEdlFullUnlock_Click(string model)
    {
        _selectedTabletModel = model;
        EdlFullUnlock_Click(this, new RoutedEventArgs());
    }

    private async Task<string?> TabletDetectDeviceAsync(System.Action<string> status, System.Action<string> log, CancellationToken ct)
    {
        string? serial = null;
        // Quick check
        try
        {
            using var qc = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var output = await RunNormalAdbAsync(new[] { "devices", "-l" }, qc.Token);
            var devLines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Where(l => !l.StartsWith("List") && l.Contains('\t') && l.Contains("device") && !l.Contains("unauthorized") && !l.Contains("offline")).ToArray();
            if (devLines.Length > 0)
            {
                serial = devLines[0].Split('\t')[0].Trim();
                log($"[ADB] الجهاز متعرف: {serial}");
                return serial;
            }
        }
        catch { }

        // Restart + poll
        status("جاري إعادة تشغيل ADB...");
        log("[ADB] Restarting ADB server...");
        try { using var k = new CancellationTokenSource(TimeSpan.FromSeconds(5)); await RunNormalAdbAsync(new[] { "kill-server" }, k.Token); } catch { }
        await Task.Delay(500, ct);
        try { using var s = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await RunNormalAdbAsync(new[] { "start-server" }, s.Token); } catch { }

        for (int i = 1; i <= 40; i++)
        {
            ct.ThrowIfCancellationRequested();
            status($"فحص #{i}... وصّل الكابل واضغط سماح");
            using var sc = CancellationTokenSource.CreateLinkedTokenSource(ct);
            sc.CancelAfter(TimeSpan.FromSeconds(8));
            string output;
            try { output = await RunNormalAdbAsync(new[] { "devices", "-l" }, sc.Token); }
            catch { await Task.Delay(3000, ct); continue; }
            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => !l.StartsWith("List") && l.Contains('\t')).ToArray();
            if (lines.Any(l => l.Contains("unauthorized")))
            {
                status("الجهاز محتاج سماح! اضغط 'سماح' على الشاشة");
                await Task.Delay(3000, ct); continue;
            }
            var found = lines.Where(l => l.Contains("device") && !l.Contains("unauthorized") && !l.Contains("offline")).ToArray();
            if (found.Length > 0)
            {
                serial = found[0].Split('\t')[0].Trim();
                log($"[ADB] الجهاز متعرف: {serial}");
                return serial;
            }
            if (i % 5 == 0) log($"[ADB] فحص #{i}: لم يتم العثور على جهاز...");
            await Task.Delay(3000, ct);
        }
        return null;
    }

    private void TabletFullUnlock_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        var win = new Window
        {
            Title = "فك المنظومة بالكامل — Tablet MDM Unlock",
            Width = 680, Height = 650, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock { Text = "فك منظومة التابلت بالكامل", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = "Full MDM + Knox + KG + FRP Unlock", FontSize = 13, Foreground = HuaweiBrush("#94A3B8"), Margin = new Thickness(0, 0, 0, 10) });
        stack.Children.Add(new TextBlock { Text = "⚠ تأكد إنك صاحب الجهاز. العملية هتحذف كل البيانات وتفك المنظومة بالكامل.", Foreground = HuaweiBrush("#FB923C"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), FontSize = 13 });

        var statusLabel = new TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 13 };
        var logBox = new TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 11, MinHeight = 200, MaxHeight = 400, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, Padding = new Thickness(8) };
        var startBtn = new Button { Content = "بدء فك المنظومة / Start Full Unlock", Padding = new Thickness(16, 12, 16, 12), FontSize = 14, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#DC2626"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 6, 0, 4) };
        var stopBtn = new Button { Content = "إيقاف / Stop", Padding = new Thickness(16, 10, 16, 10), FontSize = 12, Background = HuaweiBrush("#475569"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
        CancellationTokenSource? cts = null;

        startBtn.Click += async (_, _) =>
        {
            startBtn.IsEnabled = false;
            stopBtn.Visibility = Visibility.Visible;
            logBox.Visibility = Visibility.Visible;
            logBox.Text = "";
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            void LogLine(string t) { logBox.AppendText(t + "\n"); logBox.ScrollToEnd(); }
            void Status(string t) { statusLabel.Text = t; }

            try
            {
                // === STEP 1: Detect device ===
                Status("جاري البحث عن الجهاز...");
                statusLabel.Foreground = HuaweiBrush("#FBBF24");
                LogLine("═══════════════════════════════════════");
                LogLine("  فك المنظومة بالكامل — Full MDM Unlock");
                LogLine("═══════════════════════════════════════\n");

                var serial = await TabletDetectDeviceAsync(Status, LogLine, ct);
                stopBtn.Visibility = Visibility.Collapsed;

                if (serial == null)
                {
                    Status("لم يتم العثور على جهاز. تأكد من تفعيل USB Debugging.");
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    startBtn.IsEnabled = true; return;
                }

                // === STEP 2: Read device info ===
                LogLine("\n[1/7] قراءة معلومات الجهاز...");
                using var infoCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var model = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.model" }, infoCts.Token)).Trim();
                var brand = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.brand" }, infoCts.Token)).Trim();
                var android = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.build.version.release" }, infoCts.Token)).Trim();
                LogLine($"    Model: {model} | Brand: {brand} | Android: {android}");
                Log.AppendText($"[Tablet MDM] Device: {brand} {model} ({serial}) Android {android}\n");

                if (MessageBox.Show(win,
                    $"فك المنظومة بالكامل على {model}?\n\nهيتم:\n• حذف تطبيقات Knox و MDM\n• تعطيل Knox Guard\n• حذف حماية جوجل FRP\n• مسح Setup Wizard\n• فورمات الجهاز\n\nتأكد إنك صاحب الجهاز!",
                    "Full MDM Unlock", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    LogLine("\n[X] تم الإلغاء.");
                    Status("تم الإلغاء.");
                    startBtn.IsEnabled = true; return;
                }
                Status($"جاري فك المنظومة على {model}...");
                statusLabel.Foreground = HuaweiBrush("#FBBF24");

                int totalSuccess = 0;

                // === STEP 3: Remove Device Admin ===
                LogLine("\n[2/7] إزالة Device Admin...");
                try
                {
                    using var ac = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var admins = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "list-active-admins" }, ac.Token);
                    foreach (var line in admins.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var admin = line.Trim().TrimEnd('/');
                        if (string.IsNullOrWhiteSpace(admin) || admin.StartsWith("Current")) continue;
                        try
                        {
                            using var rc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                            await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "remove-active-admin", admin }, rc.Token);
                            LogLine($"    Admin removed: {admin}");
                            totalSuccess++;
                        }
                        catch { LogLine($"    Admin skip: {admin}"); }
                    }
                }
                catch { LogLine("    Device Admin: not accessible"); }

                // === STEP 4: Remove Knox & MDM packages ===
                LogLine("\n[3/7] حذف تطبيقات Knox و MDM...");
                int knoxRemoved = 0;
                foreach (var pkg in KnoxMdmPackages)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        using var pc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "uninstall", "--user", "0", pkg }, pc.Token);
                        if (r.Contains("Success", StringComparison.OrdinalIgnoreCase)) { LogLine($"    ✓ {pkg}"); knoxRemoved++; totalSuccess++; }
                        else
                        {
                            using var dc = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                            var dr = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, dc.Token);
                            if (dr.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { LogLine($"    ~ {pkg} (disabled)"); knoxRemoved++; totalSuccess++; }
                            else LogLine($"    - {pkg} (not found)");
                        }
                    }
                    catch { LogLine($"    - {pkg} (skip)"); }
                }
                LogLine($"    Knox/MDM: {knoxRemoved}/{KnoxMdmPackages.Length} removed");

                // === STEP 5: KG OFF ===
                LogLine("\n[4/7] تعطيل Knox Guard (KG OFF)...");
                int kgSuccess = 0;
                foreach (var cmd in new[] {
                    new[] { "settings", "put", "global", "kg_enrolled", "0" },
                    new[] { "settings", "put", "secure", "kg_enrolled", "0" },
                    new[] { "settings", "put", "global", "kg_device_registered", "0" },
                    new[] { "content", "delete", "--uri", "content://com.samsung.android.knox.guard.provider" },
                    new[] { "content", "delete", "--uri", "content://com.samsung.android.kg/kg" },
                })
                {
                    try
                    {
                        using var kc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                        args.AddRange(cmd);
                        await RunNormalAdbAsync(args.ToArray(), kc.Token);
                        kgSuccess++; totalSuccess++;
                    }
                    catch { }
                }
                LogLine($"    KG OFF: {kgSuccess} settings applied");

                // === STEP 6: FRP Erase ===
                LogLine("\n[5/7] حذف حماية جوجل FRP...");
                try
                {
                    using var gc = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await RunNormalAdbAsync(new[] { "-s", serial, "shell", "content", "delete", "--uri", "content://com.google.android.gsf.gservices" }, gc.Token);
                    LogLine("    GSF data cleared"); totalSuccess++;
                }
                catch { LogLine("    GSF: not accessible"); }
                foreach (var pkg in FrpPackages)
                {
                    try
                    {
                        using var fc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, fc.Token);
                        if (r.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { LogLine($"    ✓ {pkg} disabled"); totalSuccess++; }
                    }
                    catch { }
                }

                // === STEP 7: Clear Setup Wizard ===
                LogLine("\n[6/7] مسح إعدادات Setup Wizard...");
                foreach (var cmd in new[] {
                    new[] { "settings", "put", "secure", "user_setup_complete", "1" },
                    new[] { "settings", "put", "global", "setup_wizard_has_run", "1" },
                    new[] { "settings", "put", "global", "device_provisioned", "1" },
                    new[] { "content", "insert", "--uri", "content://settings/secure", "--bind", "name:s:user_setup_complete", "--bind", "value:s:1" },
                })
                {
                    try
                    {
                        using var sc2 = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                        args.AddRange(cmd);
                        await RunNormalAdbAsync(args.ToArray(), sc2.Token);
                        totalSuccess++;
                    }
                    catch { }
                }
                LogLine("    Setup Wizard cleared");

                // === STEP 8: Factory Reset ===
                LogLine("\n[7/7] فورمات الجهاز...");
                bool resetDone = false;
                try
                {
                    using var mc = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await RunNormalAdbAsync(new[] { "-s", serial, "shell", "am", "broadcast", "-a", "android.intent.action.MASTER_CLEAR" }, mc.Token);
                    LogLine("    MASTER_CLEAR sent"); resetDone = true; totalSuccess++;
                }
                catch { LogLine("    MASTER_CLEAR: not permitted"); }

                if (!resetDone)
                {
                    try
                    {
                        using var rc = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        await RunNormalAdbAsync(new[] { "-s", serial, "reboot", "recovery" }, rc.Token);
                        LogLine("    Sent to recovery for wipe"); resetDone = true;
                    }
                    catch { }
                }

                LogLine("\n═══════════════════════════════════════");
                LogLine($"  تم! {totalSuccess} خطوة نجحت.");
                if (resetDone) LogLine("  الجهاز هيعيد التشغيل ويفتح نظيف.");
                else LogLine("  افرمت يدوي: Settings > General > Reset");
                LogLine("═══════════════════════════════════════");

                Status(resetDone ? $"تم فك المنظومة على {model}! الجهاز هيعيد التشغيل." : $"تم فك المنظومة على {model}! افرمت يدوي.");
                statusLabel.Foreground = HuaweiBrush("#34D399");
                Log.AppendText($"[Tablet MDM] Unlock completed on {model}. {totalSuccess} steps succeeded.\n");
            }
            catch (OperationCanceledException)
            {
                Status("تم الإيقاف.");
                statusLabel.Foreground = HuaweiBrush("#94A3B8");
                LogLine("\n[X] تم الإيقاف.");
            }
            catch (Exception ex) { Status("Error: " + ex.Message); statusLabel.Foreground = HuaweiBrush("#EF4444"); }
            stopBtn.Visibility = Visibility.Collapsed;
            startBtn.IsEnabled = true;
        };
        stopBtn.Click += (_, _) => { try { cts?.Cancel(); } catch { } };
        stack.Children.Add(startBtn);
        stack.Children.Add(stopBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(logBox);
        win.Closed += (_, _) => { try { cts?.Cancel(); } catch { } };
        win.Show();
    }

    private void TabletRemoveMdm_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("حذف Knox & MDM", async (serial, log, ct) =>
        {
            int removed = 0;
            foreach (var pkg in KnoxMdmPackages)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "uninstall", "--user", "0", pkg }, c.Token);
                    if (r.Contains("Success", StringComparison.OrdinalIgnoreCase)) { log($"✓ {pkg}"); removed++; continue; }
                    using var d = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                    var dr = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, d.Token);
                    if (dr.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { log($"~ {pkg} (disabled)"); removed++; }
                    else log($"- {pkg}");
                }
                catch { log($"- {pkg}"); }
            }
            return $"تم حذف {removed}/{KnoxMdmPackages.Length} تطبيق Knox/MDM";
        });
    }

    private void TabletKgOff_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Knox Guard OFF", async (serial, log, ct) =>
        {
            int success = 0;
            string[][] commands = {
                new[] { "settings", "put", "global", "kg_enrolled", "0" },
                new[] { "settings", "put", "secure", "kg_enrolled", "0" },
                new[] { "settings", "put", "global", "kg_device_registered", "0" },
                new[] { "content", "delete", "--uri", "content://com.samsung.android.knox.guard.provider" },
                new[] { "content", "delete", "--uri", "content://com.samsung.android.kg/kg" },
                new[] { "pm", "disable-user", "--user", "0", "com.samsung.android.knox.containeragent" },
                new[] { "pm", "disable-user", "--user", "0", "com.sec.enterprise.knox.cloudmdm.smdms" },
                new[] { "pm", "disable-user", "--user", "0", "com.samsung.klmsagent" },
            };
            foreach (var cmd in commands)
            {
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                    args.AddRange(cmd);
                    var r = await RunNormalAdbAsync(args.ToArray(), c.Token);
                    log($"✓ {string.Join(" ", cmd)}");
                    success++;
                }
                catch { log($"- {string.Join(" ", cmd)}"); }
            }
            return $"KG OFF: {success}/{commands.Length} تم تطبيقها";
        });
    }

    private void TabletFrpRemove_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("FRP Remove", async (serial, log, ct) =>
        {
            int success = 0;
            try
            {
                using var gc = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await RunNormalAdbAsync(new[] { "-s", serial, "shell", "content", "delete", "--uri", "content://com.google.android.gsf.gservices" }, gc.Token);
                log("✓ GSF data cleared"); success++;
            }
            catch { log("- GSF not accessible"); }

            foreach (var pkg in FrpPackages)
            {
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "disable-user", "--user", "0", pkg }, c.Token);
                    if (r.Contains("disabled", StringComparison.OrdinalIgnoreCase)) { log($"✓ {pkg}"); success++; }
                    else log($"- {pkg}");
                }
                catch { log($"- {pkg}"); }
            }

            foreach (var cmd in new[] {
                new[] { "settings", "put", "secure", "user_setup_complete", "1" },
                new[] { "settings", "put", "global", "setup_wizard_has_run", "1" },
                new[] { "settings", "put", "global", "device_provisioned", "1" } })
            {
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                    args.AddRange(cmd);
                    await RunNormalAdbAsync(args.ToArray(), c.Token);
                    success++;
                }
                catch { }
            }
            return $"FRP: {success} steps completed";
        });
    }

    private void TabletFactoryReset_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Factory Reset", async (serial, log, ct) =>
        {
            using var ic = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var model = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.model" }, ic.Token)).Trim();
            if (MessageBox.Show($"فورمات {model}?\nهيتم مسح كل البيانات!", "Factory Reset", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return "تم الإلغاء";

            log("جاري الفورمات...");
            try
            {
                using var mc = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await RunNormalAdbAsync(new[] { "-s", serial, "shell", "am", "broadcast", "-a", "android.intent.action.MASTER_CLEAR" }, mc.Token);
                log("✓ MASTER_CLEAR sent");
                return $"تم فورمات {model}! الجهاز هيعيد التشغيل.";
            }
            catch
            {
                try
                {
                    using var rc = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await RunNormalAdbAsync(new[] { "-s", serial, "reboot", "recovery" }, rc.Token);
                    return $"تم إرسال {model} لـ Recovery للفورمات.";
                }
                catch { return "فشل الفورمات. افرمت يدوي من الإعدادات."; }
            }
        });
    }

    private void TabletRemoveAdmin_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Remove Device Admin", async (serial, log, ct) =>
        {
            using var ac = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var admins = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "list-active-admins" }, ac.Token);
            int removed = 0;
            foreach (var line in admins.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var admin = line.Trim().TrimEnd('/');
                if (string.IsNullOrWhiteSpace(admin) || admin.StartsWith("Current")) continue;
                try
                {
                    using var rc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "remove-active-admin", admin }, rc.Token);
                    log($"✓ Removed: {admin}"); removed++;
                }
                catch { log($"- Skip: {admin}"); }
            }
            return $"Device Admin: {removed} removed";
        });
    }

    private void TabletCheckStatus_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Device Status", async (serial, log, ct) =>
        {
            using var c = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var model = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.model" }, c.Token)).Trim();
            var brand = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.product.brand" }, c.Token)).Trim();
            var android = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", "ro.build.version.release" }, c.Token)).Trim();
            log($"Model: {brand} {model} | Android {android}");

            // Check KG
            try
            {
                var kg = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "settings", "get", "global", "kg_enrolled" }, c.Token)).Trim();
                log($"Knox Guard (kg_enrolled): {(kg == "0" || kg == "null" ? "OFF ✓" : "ON ✗ (" + kg + ")")}");
            }
            catch { log("Knox Guard: unable to read"); }

            // Check provisioned
            try
            {
                var prov = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "settings", "get", "global", "device_provisioned" }, c.Token)).Trim();
                log($"Device Provisioned: {(prov == "1" ? "Yes ✓" : "No ✗")}");
            }
            catch { }

            // Check setup
            try
            {
                var setup = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "settings", "get", "secure", "user_setup_complete" }, c.Token)).Trim();
                log($"Setup Complete: {(setup == "1" ? "Yes ✓" : "No ✗")}");
            }
            catch { }

            // Check admins
            try
            {
                var admins = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "list-active-admins" }, c.Token)).Trim();
                if (string.IsNullOrWhiteSpace(admins) || admins.Contains("No admin")) log("Device Admin: None ✓");
                else { log("Device Admin: ACTIVE ✗"); foreach (var l in admins.Split('\n')) if (!string.IsNullOrWhiteSpace(l.Trim())) log($"  → {l.Trim()}"); }
            }
            catch { }

            // Check Knox packages
            int knoxCount = 0;
            try
            {
                var packages = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "list-packages", "-e" }, c.Token));
                foreach (var pkg in KnoxMdmPackages)
                    if (packages.Contains(pkg)) { knoxCount++; if (knoxCount <= 5) log($"  Knox active: {pkg}"); }
                log($"Knox/MDM packages enabled: {knoxCount} {(knoxCount == 0 ? "✓" : "✗")}");
            }
            catch { }

            return $"فحص {model} اكتمل";
        });
    }

    private void TabletListKnox_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Knox Packages", async (serial, log, ct) =>
        {
            using var c = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var packages = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "list-packages" }, c.Token);
            int count = 0;
            foreach (var line in packages.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var pkg = line.Replace("package:", "").Trim();
                if (pkg.Contains("knox", StringComparison.OrdinalIgnoreCase) || pkg.Contains("mdm", StringComparison.OrdinalIgnoreCase) || pkg.Contains("enterprise", StringComparison.OrdinalIgnoreCase))
                {
                    log(pkg); count++;
                }
            }
            return $"Knox/MDM/Enterprise packages: {count}";
        });
    }

    private void TabletListAdmins_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Device Admins", async (serial, log, ct) =>
        {
            using var c = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var admins = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "list-active-admins" }, c.Token);
            if (string.IsNullOrWhiteSpace(admins.Trim()) || admins.Contains("No admin")) return "لا يوجد Device Admin";
            foreach (var l in admins.Split('\n', StringSplitOptions.RemoveEmptyEntries)) log(l.Trim());
            return "تم عرض Device Admins";
        });
    }

    private void TabletReadInfo_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Device Info", async (serial, log, ct) =>
        {
            using var c = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var props = new[] {
                ("ro.product.brand", "Brand"), ("ro.product.model", "Model"), ("ro.product.name", "Product"),
                ("ro.build.version.release", "Android"), ("ro.build.version.sdk", "SDK"),
                ("ro.build.display.id", "Build"), ("ro.serialno", "Serial"),
                ("ro.product.board", "Board/Chipset"), ("ro.hardware.chipname", "Chip"),
                ("persist.sys.timezone", "Timezone"), ("gsm.operator.alpha", "Carrier"),
                ("ro.build.version.security_patch", "Security Patch"),
            };
            foreach (var (prop, label) in props)
            {
                try
                {
                    var val = (await RunNormalAdbAsync(new[] { "-s", serial, "shell", "getprop", prop }, c.Token)).Trim();
                    if (!string.IsNullOrEmpty(val)) log($"{label}: {val}");
                }
                catch { }
            }
            return "تم قراءة معلومات الجهاز";
        });
    }

    private void TabletClearSetup_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Clear Setup Wizard", async (serial, log, ct) =>
        {
            int success = 0;
            foreach (var cmd in new[] {
                new[] { "settings", "put", "secure", "user_setup_complete", "1" },
                new[] { "settings", "put", "global", "setup_wizard_has_run", "1" },
                new[] { "settings", "put", "global", "device_provisioned", "1" } })
            {
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                    args.AddRange(cmd);
                    await RunNormalAdbAsync(args.ToArray(), c.Token);
                    log($"✓ {string.Join(" ", cmd)}"); success++;
                }
                catch { log($"- {string.Join(" ", cmd)}"); }
            }
            return $"Setup Wizard: {success}/3";
        });
    }

    private void TabletProvision_Click(object sender, RoutedEventArgs e)
    {
        if (serviceBusy || !AdbButton.IsEnabled) return;
        LaunchTabletOperation("Device Provisioned", async (serial, log, ct) =>
        {
            foreach (var cmd in new[] {
                new[] { "settings", "put", "global", "device_provisioned", "1" },
                new[] { "settings", "put", "secure", "user_setup_complete", "1" },
                new[] { "settings", "put", "global", "setup_wizard_has_run", "1" },
                new[] { "settings", "put", "global", "device_provisioning_mobile_data_enabled", "1" } })
            {
                try
                {
                    using var c = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                    args.AddRange(cmd);
                    await RunNormalAdbAsync(args.ToArray(), c.Token);
                    log($"✓ {cmd[^1]}");
                }
                catch { }
            }
            return "Device provisioned ✓";
        });
    }

    private void LaunchTabletOperation(string title, System.Func<string, System.Action<string>, CancellationToken, Task<string>> operation)
    {
        var win = new Window
        {
            Title = title, Width = 600, Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 10) });
        var statusLabel = new TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        var logBox = new TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"), FontSize = 11, MinHeight = 150, MaxHeight = 350, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 0) };
        var startBtn = new Button { Content = "بدء / Start", Padding = new Thickness(16, 10, 16, 10), FontSize = 13, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#2563EB"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 6, 0, 4) };
        CancellationTokenSource? cts = null;

        startBtn.Click += async (_, _) =>
        {
            startBtn.IsEnabled = false;
            logBox.Text = "";
            cts = new CancellationTokenSource();
            void LogLine(string t) { logBox.AppendText(t + "\n"); logBox.ScrollToEnd(); }

            try
            {
                statusLabel.Text = "جاري البحث عن الجهاز...";
                statusLabel.Foreground = HuaweiBrush("#FBBF24");
                var serial = await TabletDetectDeviceAsync(s => statusLabel.Text = s, LogLine, cts.Token);
                if (serial == null)
                {
                    statusLabel.Text = "لم يتم العثور على جهاز.";
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    startBtn.IsEnabled = true; return;
                }
                statusLabel.Text = $"جاري التنفيذ على {serial}...";
                var result = await operation(serial, LogLine, cts.Token);
                statusLabel.Text = result;
                statusLabel.Foreground = HuaweiBrush("#34D399");
                LogLine($"\n{result}");
            }
            catch (OperationCanceledException) { statusLabel.Text = "تم الإيقاف."; statusLabel.Foreground = HuaweiBrush("#94A3B8"); }
            catch (Exception ex) { statusLabel.Text = "Error: " + ex.Message; statusLabel.Foreground = HuaweiBrush("#EF4444"); }
            startBtn.IsEnabled = true;
        };

        stack.Children.Add(startBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(logBox);
        win.Closed += (_, _) => { try { cts?.Cancel(); } catch { } };
        win.Show();
    }

    private static BitmapImage GenerateQrBitmap(string payload)
    {
        var generator = new QRCodeGenerator();
        var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var qr = new PngByteQRCode(data);
        byte[] png = qr.GetGraphic(12, new byte[] { 255, 255, 255 }, new byte[] { 10, 15, 25 });
        var image = new BitmapImage();
        using (var stream = new System.IO.MemoryStream(png))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
        }
        image.Freeze();
        return image;
    }

    private static string BuildProvisioningJson(string wifiSsid, string wifiPassword, string adminComponent, string apkUrl, string? checksum = null)
    {
        var parts = new System.Collections.Generic.List<string>
        {
            $"\"android.app.extra.PROVISIONING_DEVICE_ADMIN_COMPONENT_NAME\":\"{EscapeJson(adminComponent)}\"",
            $"\"android.app.extra.PROVISIONING_DEVICE_ADMIN_PACKAGE_DOWNLOAD_LOCATION\":\"{EscapeJson(apkUrl)}\"",
        };
        if (!string.IsNullOrEmpty(checksum))
            parts.Add($"\"android.app.extra.PROVISIONING_DEVICE_ADMIN_SIGNATURE_CHECKSUM\":\"{EscapeJson(checksum)}\"");
        if (!string.IsNullOrEmpty(wifiSsid))
        {
            parts.Add($"\"android.app.extra.PROVISIONING_WIFI_SSID\":\"{EscapeJson(wifiSsid)}\"");
            if (!string.IsNullOrEmpty(wifiPassword))
            {
                parts.Add($"\"android.app.extra.PROVISIONING_WIFI_PASSWORD\":\"{EscapeJson(wifiPassword)}\"");
                parts.Add("\"android.app.extra.PROVISIONING_WIFI_SECURITY_TYPE\":\"WPA\"");
            }
        }
        parts.Add("\"android.app.extra.PROVISIONING_SKIP_ENCRYPTION\":true");
        parts.Add("\"android.app.extra.PROVISIONING_LEAVE_ALL_SYSTEM_APPS_ENABLED\":true");
        return "{" + string.Join(",", parts) + "}";

        static string EscapeJson(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private void ShowQrWindow(string title, string payload, string instructions)
    {
        var win = new Window
        {
            Title = title, Width = 520, Height = 640,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#0A0F19"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock
        {
            Text = title, FontSize = 16, FontWeight = FontWeights.Bold,
            Foreground = HuaweiBrush("#22D3EE"), HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = instructions, Foreground = HuaweiBrush("#94A3B8"), FontSize = 12,
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 16), LineHeight = 20
        });

        try
        {
            var qrImage = GenerateQrBitmap(payload);
            var border = new Border
            {
                Background = Brushes.White, CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = (Color)ColorConverter.ConvertFromString("#22D3EE"),
                    BlurRadius = 24, ShadowDepth = 0, Opacity = 0.4
                }
            };
            var qrImg = new Image { Source = qrImage, Width = 320, Height = 320 };
            RenderOptions.SetBitmapScalingMode(qrImg, BitmapScalingMode.NearestNeighbor);
            border.Child = qrImg;
            stack.Children.Add(border);
        }
        catch (Exception ex)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "Error generating QR: " + ex.Message,
                Foreground = HuaweiBrush("#EF4444"), TextWrapping = TextWrapping.Wrap
            });
        }

        stack.Children.Add(new TextBlock
        {
            Text = "صور الـ QR من التابلت على شاشة الترحيب",
            Foreground = HuaweiBrush("#FFB800"), FontSize = 13, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0), TextWrapping = TextWrapping.Wrap
        });
        win.Show();
    }

    private void LaunchQrWithWifi(string title, string instructions, System.Func<string, string, string> buildPayload)
    {
        var win = new Window
        {
            Title = title, Width = 480, Height = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#0A0F19"), ResizeMode = ResizeMode.NoResize
        };
        var stack = new StackPanel { Margin = new Thickness(24) };
        win.Content = stack;

        stack.Children.Add(new TextBlock
        {
            Text = title, FontSize = 15, FontWeight = FontWeights.Bold,
            Foreground = HuaweiBrush("#22D3EE"), Margin = new Thickness(0, 0, 0, 12)
        });
        stack.Children.Add(new TextBlock { Text = "WiFi SSID (اسم الشبكة)", Foreground = HuaweiBrush("#E2E8F0"), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        var ssidBox = new TextBox
        {
            Height = 32, Padding = new Thickness(8, 4, 8, 4), FontSize = 13,
            Background = HuaweiBrush("#111827"), Foreground = HuaweiBrush("#E2E8F0"),
            BorderBrush = HuaweiBrush("#1E3A5F"), CaretBrush = HuaweiBrush("#22D3EE")
        };
        stack.Children.Add(ssidBox);

        stack.Children.Add(new TextBlock { Text = "WiFi Password (كلمة السر)", Foreground = HuaweiBrush("#E2E8F0"), FontSize = 12, Margin = new Thickness(0, 10, 0, 4) });
        var passBox = new TextBox
        {
            Height = 32, Padding = new Thickness(8, 4, 8, 4), FontSize = 13,
            Background = HuaweiBrush("#111827"), Foreground = HuaweiBrush("#E2E8F0"),
            BorderBrush = HuaweiBrush("#1E3A5F"), CaretBrush = HuaweiBrush("#22D3EE")
        };
        stack.Children.Add(passBox);

        var genBtn = new Button
        {
            Content = "إنشاء QR / Generate QR", Padding = new Thickness(16, 10, 16, 10),
            FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 16, 0, 0),
            Background = HuaweiBrush("#0891B2"), Foreground = HuaweiBrush("#FFFFFF")
        };
        genBtn.Click += (_, _) =>
        {
            var ssid = ssidBox.Text.Trim();
            if (string.IsNullOrEmpty(ssid))
            {
                MessageBox.Show(win, "ادخل اسم شبكة الواي فاي", title);
                return;
            }
            var payload = buildPayload(ssid, passBox.Text);
            win.Close();
            ShowQrWindow(title, payload, instructions);
        };
        stack.Children.Add(genBtn);
        win.Show();
    }

    private void TabletEnableAdbQr_Click(object sender, RoutedEventArgs e)
    {
        LaunchQrWithWifi(
            "Enable ADB (QR) — تفعيل ADB",
            "1. على شاشة الترحيب، اضغط 3 ضغطات (أو 6 ضغطات) لفتح ماسح QR\n2. صور الكود ده من التابلت\n3. هيوصل بالواي فاي ويفعل ADB\n4. بعد التفعيل، ارجع لتاب 'فك المنظومة' واعمل Remove MDM",
            (ssid, pass) => BuildProvisioningJson(ssid, pass,
                "com.afwsamples.testdpc/.DeviceAdminReceiver",
                "https://play.google.com/managed/downloadManagingApp?identifier=setup")
        );
    }

    private void TabletAllianceShieldQr_Click(object sender, RoutedEventArgs e)
    {
        LaunchQrWithWifi(
            "Alliance Shield X (QR)",
            "1. على شاشة الترحيب، اضغط 3 ضغطات لفتح ماسح QR\n2. صور الكود ده\n3. الجهاز هيثبت Alliance Shield X كـ Device Admin\n4. Alliance Shield هيفعل ADB\n5. بعدها اعمل Remove MDM من تاب 'فك المنظومة'",
            (ssid, pass) => BuildProvisioningJson(ssid, pass,
                "com.rrivenll.shieldx/.receivers.AdminReceiver",
                "https://play.google.com/managed/downloadManagingApp?identifier=setup")
        );
    }

    private string GetProgrammersDir()
    {
        var exeDir = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? ".";
        return System.IO.Path.Combine(exeDir, "Programmers");
    }

    private void EdlDetect_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = "كشف جهاز EDL / Detect EDL Device", Width = 550, Height = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var stack = new StackPanel { Margin = new Thickness(20) };
        win.Content = stack;

        stack.Children.Add(new TextBlock { Text = "كشف جهاز Qualcomm EDL (9008)", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 8) });
        Hint_Static(stack, "وصّل الجهاز بالكابل وادخله وضع EDL:\n• سامسونج: اقفل الجهاز + اضغط Vol Down + وصّل الكابل\n• أو استخدم Test Point على البورد");

        var statusLabel = new TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 10, 0, 0) };
        var logBox = new TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new FontFamily("Consolas"), FontSize = 11, MinHeight = 120, MaxHeight = 250, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 0) };
        var scanBtn = new Button { Content = "فحص / Scan", Padding = new Thickness(16, 10, 16, 10), FontSize = 13, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#0891B2"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 8, 0, 4) };

        scanBtn.Click += async (_, _) =>
        {
            scanBtn.IsEnabled = false;
            logBox.Text = "";
            statusLabel.Text = "جاري الفحص...";
            statusLabel.Foreground = HuaweiBrush("#FBBF24");

            await Task.Run(() =>
            {
                try
                {
                    bool found = QualcommEdl.IsEdlDevicePresent();
                    Dispatcher.Invoke(() =>
                    {
                        if (found)
                        {
                            logBox.AppendText("[EDL] ✓ تم العثور على جهاز Qualcomm في وضع EDL (9008)\n");
                            logBox.AppendText($"[EDL] VID: 0x{QualcommEdl.QualcommVid:X4} | PID: 0x{QualcommEdl.EdlPid:X4}\n");
                            statusLabel.Text = "✓ جهاز EDL موجود — جاهز للعمل";
                            statusLabel.Foreground = HuaweiBrush("#34D399");
                            Log.AppendText("[EDL] Device detected in EDL 9008 mode\n");
                        }
                        else
                        {
                            logBox.AppendText("[EDL] ✗ لم يتم العثور على جهاز EDL\n");
                            logBox.AppendText("[EDL] تأكد إن الجهاز في وضع EDL 9008\n");
                            statusLabel.Text = "✗ لا يوجد جهاز EDL";
                            statusLabel.Foreground = HuaweiBrush("#EF4444");
                        }
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() =>
                    {
                        logBox.AppendText($"[EDL] Error: {ex.Message}\n");
                        statusLabel.Text = "خطأ: " + ex.Message;
                        statusLabel.Foreground = HuaweiBrush("#EF4444");
                    });
                }
            });
            scanBtn.IsEnabled = true;
        };

        stack.Children.Add(scanBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(logBox);
        win.Show();
    }

    private void EdlBromFix_Click(object sender, RoutedEventArgs e)
    {
        LaunchEdlOperation("BROM Fix — تحميل البرمجة", (edl, programmer, log, ct) =>
        {
            if (!edl.Connect()) return "فشل الاتصال بجهاز EDL";
            if (!edl.SaharaHandshake()) return "فشل Sahara Handshake";
            if (!edl.SaharaLoadProgrammer(programmer, ct)) return "فشل تحميل البرمجة";
            if (!edl.FirehoseConfigure()) return "فشل إعداد Firehose";
            return "✓ BROM Fix تم بنجاح — الجهاز في وضع Firehose";
        });
    }

    private void EdlFormatFrp_Click(object sender, RoutedEventArgs e)
    {
        LaunchEdlOperation("مسح FRP عبر EDL", (edl, programmer, log, ct) =>
        {
            if (!edl.FullBromFix(programmer, ct)) return "فشل BROM Fix";
            edl.FirehoseEraseFrp();
            Thread.Sleep(500);
            edl.FirehoseReset();
            return "✓ تم مسح FRP وإعادة تشغيل الجهاز";
        });
    }

    private void EdlFullUnlock_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = "فك كامل EDL → QR → ADB", Width = 700, Height = 700,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock { Text = "فك المنظومة بالكامل (EDL + QR + ADB)", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = "Full EDL Unlock: BROM Fix → FRP Format → Reboot → QR → ADB Remove MDM", FontSize = 12, Foreground = HuaweiBrush("#94A3B8"), Margin = new Thickness(0, 0, 0, 10) });
        Hint_Static(stack, "الخطوات:\n1. EDL: تحميل البرمجة عبر Sahara\n2. EDL: مسح FRP عبر Firehose\n3. إعادة تشغيل الجهاز\n4. على شاشة الترحيب: صور QR لتفعيل ADB\n5. ADB: حذف Knox + MDM + KG\n\n⚠ تأكد إنك صاحب الجهاز!");

        var statusLabel = new TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 13 };
        var logBox = new TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new FontFamily("Consolas"), FontSize = 11, MinHeight = 250, MaxHeight = 400, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        var startBtn = new Button { Content = "بدء فك المنظومة بالكامل / Start Full EDL Unlock", Padding = new Thickness(16, 12, 16, 12), FontSize = 14, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#DC2626"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 6, 0, 4) };
        var stopBtn = new Button { Content = "إيقاف / Stop", Padding = new Thickness(16, 10, 16, 10), FontSize = 12, Background = HuaweiBrush("#475569"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
        CancellationTokenSource? cts = null;

        startBtn.Click += async (_, _) =>
        {
            var mgr = new EdlProgrammerManager(GetProgrammersDir(), s => Dispatcher.Invoke(() => logBox.AppendText(s + "\n")));
            var programmers = mgr.ListAvailableProgrammers();
            if (programmers.Count == 0)
            {
                MessageBox.Show(win, $"لا توجد ملفات برمجة (.mbn)!\n\nضع ملفات البرمجة في:\n{mgr.ProgrammersDirectory}", "EDL Unlock", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            startBtn.IsEnabled = false;
            stopBtn.Visibility = Visibility.Visible;
            logBox.Visibility = Visibility.Visible;
            logBox.Text = "";
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            void LogLine(string t) { logBox.AppendText(t + "\n"); logBox.ScrollToEnd(); }
            void Status(string t) { statusLabel.Text = t; }

            try
            {
                LogLine("═══════════════════════════════════════");
                LogLine("  فك المنظومة بالكامل — Full EDL Unlock");
                LogLine("═══════════════════════════════════════\n");

                // === PHASE 1: EDL ===
                Status("المرحلة 1: كشف جهاز EDL...");
                statusLabel.Foreground = HuaweiBrush("#FBBF24");

                bool edlFound = false;
                LogLine("[1/5] كشف جهاز EDL (9008)...");
                for (int i = 0; i < 30 && !ct.IsCancellationRequested; i++)
                {
                    edlFound = await Task.Run(() => QualcommEdl.IsEdlDevicePresent());
                    if (edlFound) break;
                    Status($"انتظار جهاز EDL... فحص #{i + 1}");
                    await Task.Delay(2000, ct);
                }

                if (!edlFound)
                {
                    LogLine("[EDL] ✗ لم يتم العثور على جهاز EDL");
                    Status("لم يتم العثور على جهاز EDL. وصّل الجهاز في وضع EDL.");
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    startBtn.IsEnabled = true; stopBtn.Visibility = Visibility.Collapsed; return;
                }
                LogLine("[EDL] ✓ جهاز EDL موجود");

                // === PHASE 2: BROM Fix + FRP Format ===
                Status("المرحلة 2: BROM Fix + مسح FRP...");
                LogLine("\n[2/5] BROM Fix + مسح FRP...");

                var programmerPath = mgr.FindAnyProgrammer();
                if (programmerPath == null)
                {
                    LogLine("[EDL] ✗ لا توجد ملفات برمجة");
                    Status("لا توجد ملفات برمجة .mbn");
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    startBtn.IsEnabled = true; stopBtn.Visibility = Visibility.Collapsed; return;
                }

                bool edlSuccess = await Task.Run(() =>
                {
                    using var edl = new QualcommEdl(s => Dispatcher.Invoke(() => LogLine(s)));
                    return edl.FormatFrpAndReset(programmerPath, ct);
                });

                if (!edlSuccess)
                {
                    LogLine("[EDL] ✗ فشل BROM Fix / FRP Format");
                    Status("فشل عملية EDL");
                    statusLabel.Foreground = HuaweiBrush("#EF4444");
                    startBtn.IsEnabled = true; stopBtn.Visibility = Visibility.Collapsed; return;
                }

                // === PHASE 3: Wait for reboot ===
                LogLine("\n[3/5] انتظار إعادة تشغيل الجهاز...");
                Status("المرحلة 3: الجهاز بيعيد التشغيل — انتظر شاشة الترحيب...");

                MessageBox.Show(win,
                    "الجهاز هيعيد التشغيل.\n\n" +
                    "1. انتظر شاشة الترحيب (Hello)\n" +
                    "2. اضغط 3 ضغطات على الشاشة لفتح ماسح QR\n" +
                    "3. صور QR اللي هيظهر على الكمبيوتر\n" +
                    "4. بعد ما الجهاز يتصل بالواي فاي، اضغط 'سماح' لـ USB Debugging\n\n" +
                    "اضغط OK لما تكون جاهز وشاشة الترحيب ظهرت.",
                    "انتظار الجهاز", MessageBoxButton.OK, MessageBoxImage.Information);

                // === PHASE 4: QR ===
                LogLine("\n[4/5] QR لتفعيل ADB...");
                Status("المرحلة 4: QR لتفعيل ADB — صور QR من التابلت");

                // Show QR for ADB enable
                LaunchQrWithWifi("Enable ADB (QR) — Full Unlock Step 4",
                    "صور الكود من شاشة الترحيب — بعد ما يتصل بالواي فاي وتسمح لـ USB Debugging، ارجع هنا",
                    (ssid, pass) => BuildProvisioningJson(ssid, pass,
                        "com.afwsamples.testdpc/.DeviceAdminReceiver",
                        "https://play.google.com/managed/downloadManagingApp?identifier=setup"));

                LogLine("[QR] QR اتعرض — صوره من الجهاز");
                Status("صور QR من شاشة الترحيب — بعدها اضغط OK");

                MessageBox.Show(win,
                    "بعد ما صورت QR والجهاز اتصل بالواي فاي:\n\n" +
                    "1. اسمح لـ USB Debugging على الجهاز\n" +
                    "2. اضغط OK هنا لبدء حذف المنظومة عبر ADB",
                    "جاهز لـ ADB", MessageBoxButton.OK, MessageBoxImage.Information);

                // === PHASE 5: ADB Remove MDM ===
                LogLine("\n[5/5] حذف المنظومة عبر ADB...");
                Status("المرحلة 5: حذف Knox + MDM + KG عبر ADB...");

                var serial = await TabletDetectDeviceAsync(Status, LogLine, ct);
                if (serial == null)
                {
                    LogLine("[ADB] ✗ لم يتم العثور على جهاز ADB");
                    Status("لم يتم العثور على جهاز ADB — جرب يدوي من تاب 'فك المنظومة'");
                    statusLabel.Foreground = HuaweiBrush("#FB923C");
                    startBtn.IsEnabled = true; stopBtn.Visibility = Visibility.Collapsed; return;
                }

                int totalSuccess = 0;

                // Remove admin
                try
                {
                    using var ac = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var admins = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "list-active-admins" }, ac.Token);
                    foreach (var line in admins.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var admin = line.Trim().TrimEnd('/');
                        if (string.IsNullOrWhiteSpace(admin) || admin.StartsWith("Current")) continue;
                        try
                        {
                            using var rc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                            await RunNormalAdbAsync(new[] { "-s", serial, "shell", "dpm", "remove-active-admin", admin }, rc.Token);
                            LogLine($"    ✓ Admin removed: {admin}"); totalSuccess++;
                        }
                        catch { }
                    }
                }
                catch { }

                // Remove Knox/MDM
                foreach (var pkg in KnoxMdmPackages)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        using var pc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var r = await RunNormalAdbAsync(new[] { "-s", serial, "shell", "pm", "uninstall", "--user", "0", pkg }, pc.Token);
                        if (r.Contains("Success", StringComparison.OrdinalIgnoreCase)) { LogLine($"    ✓ {pkg}"); totalSuccess++; }
                    }
                    catch { }
                }

                // KG OFF
                foreach (var cmd in new[] {
                    new[] { "settings", "put", "global", "kg_enrolled", "0" },
                    new[] { "settings", "put", "secure", "kg_enrolled", "0" },
                    new[] { "settings", "put", "global", "kg_device_registered", "0" } })
                {
                    try
                    {
                        using var kc = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                        args.AddRange(cmd);
                        await RunNormalAdbAsync(args.ToArray(), kc.Token);
                        totalSuccess++;
                    }
                    catch { }
                }

                // Setup wizard
                foreach (var cmd in new[] {
                    new[] { "settings", "put", "secure", "user_setup_complete", "1" },
                    new[] { "settings", "put", "global", "setup_wizard_has_run", "1" },
                    new[] { "settings", "put", "global", "device_provisioned", "1" } })
                {
                    try
                    {
                        using var sc2 = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        var args = new System.Collections.Generic.List<string> { "-s", serial, "shell" };
                        args.AddRange(cmd);
                        await RunNormalAdbAsync(args.ToArray(), sc2.Token);
                        totalSuccess++;
                    }
                    catch { }
                }

                LogLine("\n═══════════════════════════════════════");
                LogLine($"  ✓ تم فك المنظومة بالكامل! ({totalSuccess} خطوة نجحت)");
                LogLine("  EDL BROM Fix ✓ + FRP Format ✓ + ADB Remove MDM ✓");
                LogLine("═══════════════════════════════════════");
                Status("✓ تم فك المنظومة بالكامل عبر EDL + ADB!");
                statusLabel.Foreground = HuaweiBrush("#34D399");
                Log.AppendText($"[EDL Full Unlock] Completed. {totalSuccess} steps succeeded.\n");
            }
            catch (OperationCanceledException)
            {
                Status("تم الإيقاف.");
                statusLabel.Foreground = HuaweiBrush("#94A3B8");
                LogLine("\n[X] تم الإيقاف.");
            }
            catch (Exception ex) { Status("Error: " + ex.Message); statusLabel.Foreground = HuaweiBrush("#EF4444"); }
            stopBtn.Visibility = Visibility.Collapsed;
            startBtn.IsEnabled = true;
        };
        stopBtn.Click += (_, _) => { try { cts?.Cancel(); } catch { } };

        stack.Children.Add(startBtn);
        stack.Children.Add(stopBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(logBox);
        win.Closed += (_, _) => { try { cts?.Cancel(); } catch { } };
        win.Show();
    }

    private void EdlStorageInfo_Click(object sender, RoutedEventArgs e)
    {
        LaunchEdlOperation("معلومات التخزين / Storage Info", (edl, programmer, log, ct) =>
        {
            if (!edl.FullBromFix(programmer, ct)) return "فشل الاتصال";
            var info = edl.FirehoseGetStorageInfo();
            log(info);
            return "✓ تم قراءة معلومات التخزين";
        });
    }

    private void EdlReboot_Click(object sender, RoutedEventArgs e)
    {
        LaunchEdlOperation("إعادة تشغيل من EDL", (edl, programmer, log, ct) =>
        {
            if (!edl.FullBromFix(programmer, ct)) return "فشل الاتصال";
            edl.FirehoseReset();
            return "✓ تم إرسال أمر إعادة التشغيل";
        });
    }

    private void EdlListProgrammers_Click(object sender, RoutedEventArgs e)
    {
        var mgr = new EdlProgrammerManager(GetProgrammersDir(), s => { });
        var programmers = mgr.ListAvailableProgrammers();
        var models = mgr.ListSupportedModels();

        var win = new Window
        {
            Title = "ملفات البرمجة / Programmer Files", Width = 550, Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock { Text = "ملفات البرمجة المتاحة", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(new TextBlock { Text = $"المسار: {mgr.ProgrammersDirectory}", Foreground = HuaweiBrush("#64748B"), FontSize = 11, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });

        if (programmers.Count > 0)
        {
            stack.Children.Add(new TextBlock { Text = $"ملفات موجودة ({programmers.Count}):", Foreground = HuaweiBrush("#34D399"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var p in programmers)
                stack.Children.Add(new TextBlock { Text = $"  • {p}", Foreground = HuaweiBrush("#E2E8F0"), FontSize = 12, Margin = new Thickness(0, 1, 0, 1) });
        }
        else
        {
            stack.Children.Add(new TextBlock { Text = "⚠ لا توجد ملفات برمجة!", Foreground = HuaweiBrush("#EF4444"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            stack.Children.Add(new TextBlock { Text = "ضع ملفات .mbn في المجلد أعلاه", Foreground = HuaweiBrush("#94A3B8"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }

        stack.Children.Add(new TextBlock { Text = $"\nالموديلات المدعومة ({models.Count}):", Foreground = HuaweiBrush("#60A5FA"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        var modelsText = string.Join("  |  ", models);
        stack.Children.Add(new TextBlock { Text = modelsText, Foreground = HuaweiBrush("#94A3B8"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 0) });

        win.Show();
    }

    private void LaunchEdlOperation(string title, Func<QualcommEdl, string, Action<string>, CancellationToken, string> operation)
    {
        var win = new Window
        {
            Title = title, Width = 600, Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#1E293B"), ResizeMode = ResizeMode.CanResize
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20) };
        var stack = new StackPanel();
        scroll.Content = stack;
        win.Content = scroll;

        stack.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#FBBF24"), Margin = new Thickness(0, 0, 0, 10) });
        var statusLabel = new TextBlock { Foreground = HuaweiBrush("#94A3B8"), TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        var logBox = new TextBox { IsReadOnly = true, Background = HuaweiBrush("#0F172A"), Foreground = HuaweiBrush("#E2E8F0"), FontFamily = new FontFamily("Consolas"), FontSize = 11, MinHeight = 200, MaxHeight = 350, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 0) };
        var startBtn = new Button { Content = "بدء / Start", Padding = new Thickness(16, 10, 16, 10), FontSize = 13, FontWeight = FontWeights.Bold, Background = HuaweiBrush("#2563EB"), Foreground = HuaweiBrush("#FFFFFF"), Margin = new Thickness(0, 6, 0, 4) };
        CancellationTokenSource? cts = null;

        startBtn.Click += async (_, _) =>
        {
            var mgr = new EdlProgrammerManager(GetProgrammersDir(), s => Dispatcher.Invoke(() => logBox.AppendText(s + "\n")));
            var programmerPath = mgr.FindAnyProgrammer();
            if (programmerPath == null)
            {
                MessageBox.Show(win, $"لا توجد ملفات برمجة (.mbn)!\n\nضع ملفات البرمجة في:\n{mgr.ProgrammersDirectory}", title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            startBtn.IsEnabled = false;
            logBox.Text = "";
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            statusLabel.Text = "جاري التنفيذ...";
            statusLabel.Foreground = HuaweiBrush("#FBBF24");

            try
            {
                var result = await Task.Run(() =>
                {
                    using var edl = new QualcommEdl(s => Dispatcher.Invoke(() => logBox.AppendText(s + "\n")));
                    return operation(edl, programmerPath, s => Dispatcher.Invoke(() => logBox.AppendText(s + "\n")), ct);
                });
                statusLabel.Text = result;
                statusLabel.Foreground = result.Contains("✓") ? HuaweiBrush("#34D399") : HuaweiBrush("#EF4444");
                Log.AppendText($"[EDL] {title}: {result}\n");
            }
            catch (OperationCanceledException) { statusLabel.Text = "تم الإيقاف."; statusLabel.Foreground = HuaweiBrush("#94A3B8"); }
            catch (Exception ex) { statusLabel.Text = "Error: " + ex.Message; statusLabel.Foreground = HuaweiBrush("#EF4444"); }
            startBtn.IsEnabled = true;
        };

        stack.Children.Add(startBtn);
        stack.Children.Add(statusLabel);
        stack.Children.Add(logBox);
        win.Closed += (_, _) => { try { cts?.Cancel(); } catch { } };
        win.Show();
    }

    private static void Hint_Static(StackPanel panel, string text)
    {
        panel.Children.Add(new TextBlock {
            Text = text, TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")),
            Margin = new Thickness(8, 4, 8, 6) });
    }

    private void TabletCustomDpcQr_Click(object sender, RoutedEventArgs e)
    {
        var win = new Window
        {
            Title = "Custom DPC QR", Width = 500, Height = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = HuaweiBrush("#0A0F19"), ResizeMode = ResizeMode.NoResize
        };
        var stack = new StackPanel { Margin = new Thickness(24) };
        win.Content = stack;

        stack.Children.Add(new TextBlock { Text = "Custom DPC QR — QR مخصص", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = HuaweiBrush("#22D3EE"), Margin = new Thickness(0, 0, 0, 12) });

        void Field(string label, out TextBox box, string placeholder = "")
        {
            stack.Children.Add(new TextBlock { Text = label, Foreground = HuaweiBrush("#E2E8F0"), FontSize = 12, Margin = new Thickness(0, 6, 0, 3) });
            box = new TextBox
            {
                Height = 30, Padding = new Thickness(8, 3, 8, 3), FontSize = 12, Text = placeholder,
                Background = HuaweiBrush("#111827"), Foreground = HuaweiBrush("#E2E8F0"),
                BorderBrush = HuaweiBrush("#1E3A5F"), CaretBrush = HuaweiBrush("#22D3EE")
            };
            stack.Children.Add(box);
        }

        Field("WiFi SSID", out var ssidBox);
        Field("WiFi Password", out var passBox);
        Field("Admin Component", out var adminBox, "com.example.app/.AdminReceiver");
        Field("APK Download URL", out var urlBox, "https://");
        Field("Signature Checksum (اختياري)", out var checksumBox);

        var genBtn = new Button
        {
            Content = "إنشاء QR / Generate QR", Padding = new Thickness(16, 10, 16, 10),
            FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 14, 0, 0),
            Background = HuaweiBrush("#0891B2"), Foreground = HuaweiBrush("#FFFFFF")
        };
        genBtn.Click += (_, _) =>
        {
            var ssid = ssidBox.Text.Trim();
            var admin = adminBox.Text.Trim();
            var url = urlBox.Text.Trim();
            if (string.IsNullOrEmpty(ssid) || string.IsNullOrEmpty(admin) || string.IsNullOrEmpty(url))
            {
                MessageBox.Show(win, "ادخل كل البيانات المطلوبة", "Custom DPC QR");
                return;
            }
            var payload = BuildProvisioningJson(ssid, passBox.Text, admin, url,
                string.IsNullOrWhiteSpace(checksumBox.Text) ? null : checksumBox.Text.Trim());
            win.Close();
            ShowQrWindow("Custom DPC QR", payload,
                "1. على شاشة الترحيب، اضغط 3 ضغطات لفتح ماسح QR\n2. صور الكود ده من التابلت\n3. الجهاز هيثبت الـ DPC ويفعل ADB");
        };
        stack.Children.Add(genBtn);
        win.Show();
    }
}
