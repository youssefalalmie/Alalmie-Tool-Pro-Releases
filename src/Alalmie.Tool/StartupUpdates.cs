using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Alalmie.Tool;

internal static class StartupUpdates
{
    // Public repository that holds only signed installers. The source repository stays private.
    private const string ReleasesRepo="youssefalalmie/Alalmie-Tool-Pro-Releases";
    private const string ManifestFile="update-manifest.json";
    // ECDSA P-256 public key (X/Y). The private key exists only in the CI secret UPDATE_SIGNING_KEY.
    private const string UpdateKeyX="yNtvlq+0MG+tUcLXZ0+mRt9S7QLttvh5mL2OPIvOTkQ=";
    private const string UpdateKeyY="a7+W3ikHYrZHT2Ko3drcMPISGQluGrnnCl7T98wapyI=";
    private sealed record Build(long Number,string Commit,string Notes="");
    private static bool localNotesShown;
    private const string SetupFile="Alalmie-Tool-Pro-Setup.exe";
    private sealed record Package(Build Version,Uri Url,long Bytes,string Digest);
    private static Build ReadBuild(string folder)
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"build-version.json")));
        return new(doc.RootElement.GetProperty("run_number").GetInt64(),doc.RootElement.GetProperty("commit").GetString()??"",doc.RootElement.TryGetProperty("notes",out var notes)&&notes.ValueKind==JsonValueKind.String?notes.GetString()??"":"");
    }
    private sealed class UpdateSetupException(string message) : Exception(message) { }
    private static HttpRequestMessage Request(Uri url)
    {
        var request=new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd("AlalmieToolPro-Updater/2.0");
        return request;
    }
    private static async Task<byte[]> GetSmallAsync(HttpClient client,Uri url,int maximum,CancellationToken ct)
    {
        using var req=Request(url);
        using var res=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
        res.EnsureSuccessStatusCode();
        if(res.Content.Headers.ContentLength>maximum) throw new InvalidDataException("Update manifest is too large.");
        await using var input=await res.Content.ReadAsStreamAsync(ct);
        using var buffer=new MemoryStream();
        var chunk=new byte[16*1024];
        int read;
        while((read=await input.ReadAsync(chunk,ct))>0)
        {
            if(buffer.Length+read>maximum) throw new InvalidDataException("Update manifest is too large.");
            buffer.Write(chunk,0,read);
        }
        return buffer.ToArray();
    }
    // Resolves the latest public release tag, then reads the manifest and its signature from that same tag.
    // No account or GitHub CLI is needed on customer PCs.
    private static async Task<(Package Package,string Notes)> ReadSignedManifestAsync(HttpClient client,CancellationToken ct)
    {
        string tag;
        using(var probe=Request(new Uri($"https://github.com/{ReleasesRepo}/releases/latest")))
        using(var res=await client.SendAsync(probe,HttpCompletionOption.ResponseHeadersRead,ct))
        {
            res.EnsureSuccessStatusCode();
            var path=res.RequestMessage?.RequestUri?.AbsolutePath??"";
            const string marker="/releases/tag/";
            var at=path.LastIndexOf(marker,StringComparison.Ordinal);
            tag=at<0?"":Uri.UnescapeDataString(path[(at+marker.Length)..]);
        }
        if(!tag.StartsWith("build-",StringComparison.Ordinal)||tag.Length<=6||tag.Length>26||!tag[6..].All(char.IsAsciiDigit))
            throw new HttpRequestException("No published update.",null,System.Net.HttpStatusCode.NotFound);
        var baseUrl=$"https://github.com/{ReleasesRepo}/releases/download/{tag}/";
        var manifest=await GetSmallAsync(client,new Uri(baseUrl+ManifestFile),64*1024,ct);
        var signatureText=System.Text.Encoding.ASCII.GetString(await GetSmallAsync(client,new Uri(baseUrl+ManifestFile+".sig"),1024,ct)).Trim();
        byte[] signature;
        try { signature=Convert.FromBase64String(signatureText); }
        catch(FormatException) { throw new InvalidDataException("Update signature is malformed."); }
        using(var key=ECDsa.Create(new ECParameters
        {
            Curve=ECCurve.NamedCurves.nistP256,
            Q=new ECPoint { X=Convert.FromBase64String(UpdateKeyX),Y=Convert.FromBase64String(UpdateKeyY) }
        }))
        {
            if(!key.VerifyData(manifest,signature,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new InvalidDataException("Update signature verification failed.");
        }
        // Only signed content is trusted from here on.
        using var doc=JsonDocument.Parse(manifest);
        var root=doc.RootElement;
        var build=root.GetProperty("build").GetInt64();
        var commit=root.GetProperty("commit").GetString()??"";
        var setup=root.GetProperty("setup");
        var name=setup.GetProperty("name").GetString();
        var size=setup.GetProperty("size").GetInt64();
        var digest=setup.GetProperty("sha256").GetString()??"";
        if(root.GetProperty("product").GetString()!="Alalmie-Tool-Pro" || build<=0 || root.GetProperty("tag").GetString()!=tag || tag!="build-"+build ||
           commit.Length!=40 || !commit.All(Uri.IsHexDigit) || name!=SetupFile || size<=0 || size>(1L<<30) || digest.Length!=64 || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("Update manifest is invalid.");
        var notes=root.TryGetProperty("notes",out var n)&&n.ValueKind==JsonValueKind.String?n.GetString()??"":"";
        return (new Package(new Build(build,commit,notes),new Uri(baseUrl+SetupFile),size,digest),FormatNotes(notes));
    }
    private const string NotesUnavailable="Change notes unavailable.\nملخص تغييرات هذا الإصدار غير متاح.";
    private static string FormatNotes(string? json)
    {
        if(string.IsNullOrWhiteSpace(json)) return NotesUnavailable;
        try
        {
            using var doc=JsonDocument.Parse(json);
            var changes=doc.RootElement.GetProperty("changes").EnumerateArray().Select(c=>new
            {
                Section=c.GetProperty("section").GetString()??"",
                Kind=c.GetProperty("kind").GetString()??"",
                En=c.GetProperty("en").GetString()??"",
                Ar=c.GetProperty("ar").GetString()??""
            }).ToArray();
            if(changes.Length==0||changes.Length>30||changes.Any(c=>string.IsNullOrWhiteSpace(c.Section)||string.IsNullOrWhiteSpace(c.En)||string.IsNullOrWhiteSpace(c.Ar))) return NotesUnavailable;
            var lines=new List<string>();
            foreach(var section in changes.GroupBy(c=>c.Section))
            {
                lines.Add("["+section.Key+"]");
                foreach(var entry in section)
                {
                    var kind=entry.Kind switch { "Added"=>"Added / إضافة", "Improved"=>"Improved / تحسين", "Fixed"=>"Fixed / إصلاح", "Supported"=>"Supported / دعم", _=>"Changed / تعديل" };
                    lines.Add("• "+kind);
                    lines.Add("  "+entry.En);
                    lines.Add("  "+entry.Ar);
                }
                lines.Add("");
            }
            return string.Join("\n",lines).TrimEnd();
        }
        catch { return NotesUnavailable; }
    }
    // The same installed-build notes used by startup, available on demand without network access.
    internal static string InstalledReleaseNotes()
    {
        try
        {
            var installed=ReadBuild(AppContext.BaseDirectory);
            if(installed.Number<=0) return NotesUnavailable;
            return $"[WHAT'S NEW | Build {installed.Number}]\nالجديد في الإصدار\n"+FormatNotes(installed.Notes);
        }
        catch { return NotesUnavailable; }
    }

    internal static async Task CheckAsync(Window owner,Action<string> report,Func<bool> canOfferUpdate,bool manual=false)
    {
        Window? checkWindow=null;
        TextBlock? checkStatus=null;
        ProgressBar? activity=null;
        Button? close=null;
        bool checking=true,closed=false;
        if(manual)
        {
            var panel=UiPanel("Check for updates");
            panel.Children.Add(UiText("جاري التحقق من التحديثات",16,"#FBBF24"));
            var details=new StackPanel();
            checkStatus=UiText("Connecting... / جاري الاتصال",16,"#FFFFFF");
            activity=new ProgressBar { Height=12,IsIndeterminate=true,Foreground=UiBrush("#22D3EE"),Background=UiBrush("#304158"),Margin=new Thickness(0,8,0,8) };
            details.Children.Add(checkStatus); details.Children.Add(activity);
            panel.Children.Add(UiCard(details));
            close=UiButton("Close / إغلاق"); close.IsEnabled=false; close.HorizontalAlignment=HorizontalAlignment.Right;
            panel.Children.Add(close);
            checkWindow=UiWindow(owner,"Alalmie Tool Pro | Update Center",panel);
            checkWindow.Closing+=(_,e)=>{ if(checking) e.Cancel=true; };
            checkWindow.Closed+=(_,_)=>closed=true;
            close.Click+=(_,_)=>checkWindow.Close();
            checkWindow.Show();
        }
        void log(string message)
        {
            report(message);
            if(checkStatus!=null && !closed && !message.StartsWith("[WHAT'S NEW",StringComparison.OrdinalIgnoreCase))
                checkStatus.Text=message;
        }
        void EndCheck(bool dismiss)
        {
            checking=false;
            if(activity!=null) { activity.IsIndeterminate=false; activity.Visibility=Visibility.Collapsed; }
            if(close!=null) close.IsEnabled=true;
            if(dismiss && checkWindow!=null && !closed) checkWindow.Close();
        }
        try
        {
            if(!File.Exists(Path.Combine(AppContext.BaseDirectory,"build-version.json"))) { log("Updater: install a packaged Windows build first."); return; }
            var installed=ReadBuild(AppContext.BaseDirectory);
            if(!localNotesShown)
            {
                localNotesShown=true;
                log(InstalledReleaseNotes());
            }
            log($"Installed Build {installed.Number} | Checking Update...\nالإصدار المثبت {installed.Number} | جاري التحقق من التحديث...");
            log($"Installed Build {installed.Number} | Checking server...\nالإصدار المثبت {installed.Number} | جاري الاتصال بالسيرفر");
            using var client=new HttpClient { Timeout=Timeout.InfiniteTimeSpan };
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var (package,notes)=await ReadSignedManifestAsync(client,limit.Token);
            var version=package.Version;
            if(version.Number<=installed.Number)
            {
                log(version.Number==installed.Number
                    ? $"No update available. You are using the latest version (Build {installed.Number}).\nلا يوجد تحديث جديد. أنت تستخدم أحدث إصدار (Build {installed.Number})."
                    : $"No newer update available (installed Build {installed.Number}; latest server Build {version.Number}).\nلا يوجد تحديث أحدث من الإصدار المثبت.");
                return;
            }
            log($"New update found: Build {version.Number} (signature verified).\nيتوفر تحديث جديد: Build {version.Number} (تم التحقق من التوقيع).");
            if(!canOfferUpdate())
            {
                log($"Updater: Build {version.Number} available. Offer deferred; use Check for updates when ready.");
                return;
            }
            EndCheck(true);
            if(!ShowUpdateOffer(owner,installed,package,notes)) { log("Updater: postponed."); return; }
            var next=ShowDownload(owner,client,package);
            if(next!=null)
            {
                if(!canOfferUpdate())
                {
                    log("Updater: installation deferred. Finish the current operation and check again.");
                    return;
                }
                log("Updater: verified update downloaded.");
                await BeginSetupHandoffAsync(owner,next,package.Version);
            }
        }
        catch(UpdateSetupException ex) { log("Updater: "+ex.Message); }
        catch(HttpRequestException ex) when(ex.StatusCode.HasValue)
        {
            var status=(int)ex.StatusCode.Value;
            log(status switch {
                404=>"No published update found yet.\nلا يوجد تحديث منشور حتى الآن.",
                403 or 429=>$"Updater: update server is busy (HTTP {status}). Try again later.\nسيرفر التحديث مشغول، حاول لاحقاً.",
                _=>$"Updater: update server returned HTTP {status}. Retry from Check for updates.\nتعذر الاتصال بسيرفر التحديث، أعد المحاولة."
            });
        }
        catch(OperationCanceledException) { log("Updater: connection timed out. Check internet and retry.\nانتهت مهلة الاتصال، تأكد من الإنترنت وأعد المحاولة."); }
        catch(HttpRequestException) { log("Updater: network connection failed. Check internet and retry.\nفشل الاتصال بالشبكة، تأكد من الإنترنت وأعد المحاولة."); }
        catch(InvalidDataException ex) { log("Updater: update rejected for safety: "+ex.Message+"\nتم رفض التحديث لأنه لم يجتز التحقق الأمني."); }
        catch(Exception ex) { log("Updater unavailable: "+ex.GetType().Name+": "+ex.Message); }
        finally { EndCheck(false); }
    }

    private static async Task BeginSetupHandoffAsync(Window owner,string staging,Build version)
    {
        const string helperName="Alalmie.Update.exe";
        var logPath=Path.Combine(staging,"handoff.log");
        owner.IsEnabled=false;
        try
        {
            var installedExe=Environment.ProcessPath ?? throw new InvalidOperationException("The running application path is unavailable.");
            var helper=Path.Combine(staging,helperName);
            File.Copy(Path.Combine(AppContext.BaseDirectory,helperName),helper);
            var eventName=@"Local\Alalmie.Tool.Pro.UpdateReady."+Guid.NewGuid().ToString("N");
            using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,eventName);
            var start=new ProcessStartInfo(helper) { WorkingDirectory=staging,UseShellExecute=false };
            foreach(var arg in new[] { Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                installedExe,Path.Combine(staging,SetupFile),version.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                version.Commit,eventName })
                start.ArgumentList.Add(arg);

            using var handoff=Process.Start(start) ?? throw new InvalidOperationException("The update helper did not start.");
            using var wait=new CancellationTokenSource();
            var signaled=Task.Run(()=>ready.WaitOne(TimeSpan.FromSeconds(10)));
            var exited=handoff.WaitForExitAsync(wait.Token);
            if(await Task.WhenAny(signaled,exited)!=signaled || !await signaled)
            {
                // Keep the event alive until the waiting thread has returned.
                await signaled;
                throw new InvalidOperationException("The update helper did not become ready.");
            }
            wait.Cancel();
        }
        catch(Exception ex)
        {
            owner.IsEnabled=true;
            try { File.AppendAllText(logPath,ex+Environment.NewLine); } catch(IOException) { }
            throw new UpdateSetupException($"{ex.Message} Update log: {logPath}");
        }
        owner.Close();
    }

    private static Brush UiBrush(string color)=>(Brush)new BrushConverter().ConvertFromString(color)!;
    private static TextBlock UiText(string value,double size=14,string color="#E2E8F0")
        =>new() { Text=value,FontSize=size,Foreground=UiBrush(color),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8) };
    private static Brush UiGlass(string top,string bottom)=>new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),(Color)ColorConverter.ConvertFromString(bottom),90);
    private static Border UiCard(UIElement child)=>new()
    {
        Child=child,Background=UiGlass("#304962","#16273E"),BorderBrush=UiBrush("#48647E"),BorderThickness=new Thickness(1),
        CornerRadius=new CornerRadius(14),Padding=new Thickness(14),Margin=new Thickness(0,0,0,10)
    };
    private static Button UiButton(string text,bool primary=false)
    {
        var button=new Button
        {
            Content=text,Background=primary?UiGlass("#78D6FF","#3B82F6"):UiGlass("#3A526D","#1A2940"),
            Foreground=UiBrush(primary?"#071626":"#E2E8F0"),BorderBrush=UiBrush("#52779A"),
            MinHeight=40,MinWidth=125,Padding=new Thickness(15,8,15,8),Margin=new Thickness(4),FontWeight=FontWeights.SemiBold,
            Cursor=System.Windows.Input.Cursors.Hand
        };
        var border=new FrameworkElementFactory(typeof(Border),"Surface");
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty,new Thickness(1));
        border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        border.AppendChild(content);
        var template=new ControlTemplate(typeof(Button)) { VisualTree=border };
        var hover=new Trigger { Property=UIElement.IsMouseOverProperty,Value=true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty,UiBrush("#A5E7FF"),"Surface")); template.Triggers.Add(hover);
        var disabled=new Trigger { Property=UIElement.IsEnabledProperty,Value=false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.5,"Surface")); template.Triggers.Add(disabled);
        button.Template=template;
        return button;
    }
    private static Window UiWindow(Window owner,string title,UIElement panel,bool compactOffer=false)
    {
        var dialog=new Window
        {
            Owner=owner,Title=title,WindowStyle=WindowStyle.None,
            Width=Math.Min(500,SystemParameters.WorkArea.Width-16),MaxHeight=SystemParameters.WorkArea.Height-24,
            SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=UiBrush("#0B1728"),Foreground=UiBrush("#E2E8F0"),FontFamily=new FontFamily("Segoe UI")
        };
        dialog.Content=new Border
        {
            BorderBrush=UiBrush("#567C9C"),BorderThickness=new Thickness(1),
            Background=UiGlass("#233E58","#0B1728"),Padding=new Thickness(2),
            Child=compactOffer?panel:new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto }
        };
        if(panel is StackPanel stack && stack.Children.Count>0 && stack.Children[0] is FrameworkElement header)
            header.MouseLeftButtonDown+=(_,e)=>{ if(e.ChangedButton==System.Windows.Input.MouseButton.Left && e.ButtonState==System.Windows.Input.MouseButtonState.Pressed) { try { dialog.DragMove(); } catch(InvalidOperationException) {} } };
        return dialog;
    }
    private static StackPanel UiPanel(string heading)
    {
        var panel=new StackPanel { Margin=new Thickness(16) };
        var brand=new DockPanel { Margin=new Thickness(0,0,0,14),Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.SizeAll };
        var mark=new Border { Width=44,Height=44,CornerRadius=new CornerRadius(10),Background=UiGlass("#256A83","#143B56"),Margin=new Thickness(0,0,12,0),
            Child=new TextBlock { Text="A",FontSize=27,FontWeight=FontWeights.Bold,Foreground=UiBrush("#67E8F9"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center } };
        DockPanel.SetDock(mark,Dock.Left);
        brand.Children.Add(mark);
        var branding=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
        branding.Children.Add(new TextBlock { Text="ALALMIE TOOL PRO",FontSize=16,FontWeight=FontWeights.Bold,Foreground=UiBrush("#E2E8F0") });
        branding.Children.Add(new TextBlock { Text="UPDATE CENTER",FontSize=10,Foreground=UiBrush("#67E8F9") });
        brand.Children.Add(branding);
        panel.Children.Add(brand);
        var title=UiText(heading,23,"#F1F5F9"); title.FontWeight=FontWeights.SemiBold;
        panel.Children.Add(title);
        return panel;
    }
    private static bool ShowUpdateOffer(Window owner,Build installed,Package package,string notes)
    {
        var panel=UiPanel("Update available | تحديث جديد");
        var version=new StackPanel();
        var versions=new System.Windows.Controls.Primitives.UniformGrid { Columns=2 };
        var current=new StackPanel();
        current.Children.Add(UiText("INSTALLED / الحالي",11,"#94A3B8"));
        current.Children.Add(UiText($"Build {installed.Number}",20,"#E2E8F0"));
        var next=new StackPanel();
        next.Children.Add(UiText("NEW VERSION / الجديد",11,"#67E8F9"));
        next.Children.Add(UiText($"Build {package.Version.Number}",24,"#67E8F9"));
        versions.Children.Add(current); versions.Children.Add(next); version.Children.Add(versions);
        var size=UiText($"Download size / حجم التحميل: {package.Bytes/1000000d:F1} MB",12,"#94A3B8");
        size.Margin=new Thickness(0);
        version.Children.Add(size);
        panel.Children.Add(UiCard(version));
        var details=new StackPanel();
        var notesTitle=UiText("",14,"#FFFFFF");
        notesTitle.FontWeight=FontWeights.SemiBold;
        notesTitle.Inlines.Add(new System.Windows.Documents.Run("WHAT'S NEW / ") { Foreground=Brushes.White });
        notesTitle.Inlines.Add(new System.Windows.Documents.Run("الجديد في الإصدار") { Foreground=UiBrush("#FBBF24") });
        details.Children.Add(notesTitle);
        foreach(var line in notes.Split('\n'))
        {
            bool arabic=line.Any(c=>c>='\u0600'&&c<='\u06FF');
            int separator=line.TrimStart().StartsWith("• ")?line.IndexOf(" / ",StringComparison.Ordinal):-1;
            var note=UiText(line,14,arabic?"#FBBF24":"#FFFFFF");
            if(line.StartsWith("[")&&line.EndsWith("]")) note.FontWeight=FontWeights.SemiBold;
            if(arabic&&separator>=0)
            {
                note.Inlines.Clear();
                note.Inlines.Add(new System.Windows.Documents.Run(line[..(separator+3)]) { Foreground=Brushes.White });
                note.Inlines.Add(new System.Windows.Documents.Run(line[(separator+3)..]) { Foreground=UiBrush("#FBBF24") });
            }
            else if(arabic) { note.FlowDirection=FlowDirection.RightToLeft; note.TextAlignment=TextAlignment.Right; }
            details.Children.Add(note);
        }
        // Only release notes scroll. Keep the version summary and action buttons outside the scroller.
        var layout=new DockPanel { Margin=new Thickness(16),LastChildFill=true };
        var header=new StackPanel();
        while(panel.Children.Count>0)
        {
            var element=panel.Children[0];
            panel.Children.RemoveAt(0);
            header.Children.Add(element);
        }
        DockPanel.SetDock(header,Dock.Top);
        layout.Children.Add(header);
        var footer=new StackPanel { Margin=new Thickness(0,8,0,0) };
        var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
        var later=UiButton("Later / لاحقاً"); later.IsCancel=true;
        var install=UiButton("Update now / تحديث الآن",true); install.IsDefault=true;
        actions.Children.Add(later); actions.Children.Add(install); footer.Children.Add(actions);
        DockPanel.SetDock(footer,Dock.Bottom);
        layout.Children.Add(footer);
        details.Children.Remove(notesTitle);
        var noteLayout=new DockPanel { LastChildFill=true };
        DockPanel.SetDock(notesTitle,Dock.Top);
        noteLayout.Children.Add(notesTitle);
        noteLayout.Children.Add(new ScrollViewer
        {
            Content=details,MaxHeight=180,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,
            Padding=new Thickness(0,0,6,0)
        });
        var noteCard=UiCard(noteLayout);
        noteCard.Margin=new Thickness(0);
        layout.Children.Add(noteCard);
        var dialog=UiWindow(owner,"Alalmie Tool Pro | Update",layout,true);
        header.MouseLeftButtonDown+=(_,e)=>{ if(e.ChangedButton==System.Windows.Input.MouseButton.Left && e.ButtonState==System.Windows.Input.MouseButtonState.Pressed) { try { dialog.DragMove(); } catch(InvalidOperationException) {} } };
        later.Click+=(_,_)=>dialog.DialogResult=false;
        install.Click+=(_,_)=>dialog.DialogResult=true;
        return dialog.ShowDialog()==true;
    }

    private static string? ShowDownload(Window owner,HttpClient client,Package package)
    {
        while(true)
        {
            var result=ShowDownloadAttempt(owner,client,package,out bool retry);
            if(!retry) return result;
        }
    }

    private static string? ShowDownloadAttempt(Window owner,HttpClient client,Package package,out bool retry)
    {
        using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(20));
        var panel=UiPanel("Downloading update | جاري التحديث");
        panel.Children.Add(UiText($"Build {package.Version.Number} • {package.Bytes/1000000d:F1} MB",14,"#94A3B8"));
        var progressPanel=new StackPanel();
        var percent=UiText("0%",38,"#60A5FA");
        percent.FontWeight=FontWeights.SemiBold;
        var status=UiText("Connecting... / جاري الاتصال");
        var bar=new ProgressBar { Minimum=0,Maximum=100,Height=18,Foreground=UiBrush("#22D3EE"),Background=UiBrush("#25354A"),BorderThickness=new Thickness(0),Margin=new Thickness(0,6,0,4) };
        // Explicit WPF template avoids the OS theme overriding our update appearance.
        var track=new FrameworkElementFactory(typeof(Border),"PART_Track");
        track.SetValue(Border.BackgroundProperty,UiBrush("#25354A"));
        track.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
        track.SetValue(UIElement.ClipToBoundsProperty,true);
        var fill=new FrameworkElementFactory(typeof(Border),"PART_Indicator");
        fill.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
        fill.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
        fill.SetValue(Border.BackgroundProperty,new LinearGradientBrush(Color.FromRgb(37,99,235),Color.FromRgb(34,211,238),0));
        var surface=new FrameworkElementFactory(typeof(Grid));
        surface.AppendChild(track); surface.AppendChild(fill);
        bar.Template=new ControlTemplate(typeof(ProgressBar)) { VisualTree=surface };
        void SetProgress(double target,bool animate=true)
        {
            target=Math.Clamp(target,0,100);
            double from=bar.Value;
            bar.BeginAnimation(ProgressBar.ValueProperty,null);
            bar.Value=target;
            if(animate && target>from)
                bar.BeginAnimation(ProgressBar.ValueProperty,
                    new DoubleAnimation(from,target,new Duration(TimeSpan.FromMilliseconds(150)))
                    { FillBehavior=FillBehavior.Stop, EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut } });
        }
        var stages=UiText("01  DOWNLOAD    /    02  VERIFY    /    03  INSTALL",10,"#94A3B8");
        foreach(var element in new UIElement[]{stages,percent,status,bar}) progressPanel.Children.Add(element);
        panel.Children.Add(UiCard(progressPanel));
        var metrics=new StackPanel();
        var size=UiText($"Downloaded / تم التحميل: 0.0 / {package.Bytes/1000000d:F1} MB",13);
        var eta=UiText("Speed / السرعة: —",13);
        metrics.Children.Add(size); metrics.Children.Add(eta);
        panel.Children.Add(UiCard(metrics));
        panel.Children.Add(UiText("Integrity is checked before installation. / يتم التحقق من سلامة التحديث قبل التثبيت.",12,"#94A3B8"));
        var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
        var stop=UiButton("Cancel / إلغاء");
        var again=UiButton("Retry / إعادة المحاولة",true); again.Visibility=Visibility.Collapsed;
        actions.Children.Add(stop); actions.Children.Add(again); panel.Children.Add(actions);
        var dialog=UiWindow(owner,"Alalmie Tool Pro | Auto Update",panel);
        string? result=null;
        bool finished=false,verifying=false,failed=false,retryRequested=false;
        stop.Click+=(_,_)=> { if(finished) { dialog.Close(); return; } stop.IsEnabled=false; status.Text="Cancelling... / جاري الإلغاء"; cancel.Cancel(); };
        again.Click+=(_,_)=> { if(finished && failed) { retryRequested=true; dialog.Close(); } };
        dialog.Closing+=(_,e)=> { if(!finished) { e.Cancel=true; cancel.Cancel(); } };
        dialog.Loaded+=async (_,_)=>
        {
            try
            {
                var progress=new Progress<(long Done,long Total,double Seconds)>(p=>
                {
                    if(finished||verifying||cancel.IsCancellationRequested) return;
                    double actual=Math.Min(99.9,100d*p.Done/p.Total);
                    SetProgress(actual);
                    size.Text=$"Downloaded / تم التحميل: {p.Done/1000000d:F1} / {p.Total/1000000d:F1} MB\nRemaining / المتبقي: {Math.Max(0,p.Total-p.Done)/1000000d:F1} MB";
                    var rate=p.Seconds>0?p.Done/p.Seconds:0;
                    eta.Text=rate>0?$"Speed / السرعة: {rate/1000000d:F2} MB/s\nETA / الوقت المتبقي: {Math.Ceiling(Math.Max(0,p.Total-p.Done)/rate):F0} s":"Estimating time / تقدير الوقت...";
                    percent.Text=$"{actual:F1}%"; status.Text="Downloading... / جاري التحميل";
                });
                result=await Task.Run(()=>DownloadAsync(client,package,progress,()=>dialog.Dispatcher.Invoke(()=>{ verifying=true; percent.Text="100%"; SetProgress(100); stages.Text="01  DOWNLOADED    /    02  VERIFYING    /    03  INSTALL"; status.Text="Verifying and extracting... / التحقق وفك الضغط"; size.Text=$"Downloaded / تم التحميل: {package.Bytes/1000000d:F1} MB"; eta.Text=""; }),cancel.Token),cancel.Token);
            }
            catch(OperationCanceledException)
            {
                if(stop.IsEnabled)
                {
                    failed=true;
                    status.Text="Update timed out. / انتهت مهلة التحديث.";
                }
            }
            catch(Exception ex)
            {
                failed=true;
                status.Text="Update failed: "+ex.GetType().Name+" / تعذر التحديث";
            }
            finally
            {
                finished=true;
                if(failed)
                {
                    eta.Text="Current version is unchanged. / الإصدار الحالي لم يتغير.";
                    stop.Content="Close / إغلاق"; stop.IsEnabled=true;
                    again.Visibility=Visibility.Visible;
                }
                else dialog.Close();
            }
        };
        dialog.ShowDialog();
        retry=retryRequested;
        return result;
    }

    private static async Task DownloadFileAsync(HttpClient client,Package package,string path,IProgress<(long,long,double)> progress,CancellationToken ct)
    {
        var route=package.Url;
        if(package.Bytes>=8*1024*1024)
        {
            try
            {
                using var probe=Request(route);
                probe.Headers.Range=new RangeHeaderValue(0,0);
                using var response=await client.SendAsync(probe,HttpCompletionOption.ResponseHeadersRead,ct);
                if(response.StatusCode==System.Net.HttpStatusCode.OK)
                {
                    // Range ignored: use the existing full response, without a second download.
                    await DownloadSequentialAsync(response,package.Bytes,path,progress,ct);
                    return;
                }
                if(ValidRange(response,0,0,package.Bytes))
                {
                    await DownloadRangesAsync(client,route,package.Bytes,path,progress,ct);
                    return;
                }
            }
            catch(Exception ex) when(ex is HttpRequestException or IOException or InvalidOperationException)
            {
                ct.ThrowIfCancellationRequested();
                // Do not trust partially completed ranges. Restart as a single stream.
            }
        }
        ct.ThrowIfCancellationRequested();
        using var req=Request(route);
        using var full=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
        await DownloadSequentialAsync(full,package.Bytes,path,progress,ct);
    }

    private static bool ValidRange(HttpResponseMessage response,long first,long last,long total)
    {
        var range=response.Content.Headers.ContentRange;
        return response.StatusCode==System.Net.HttpStatusCode.PartialContent &&
            range!=null && range.Unit=="bytes" && range.From==first && range.To==last && range.Length==total &&
            (!response.Content.Headers.ContentLength.HasValue || response.Content.Headers.ContentLength.Value==last-first+1);
    }

    private static async Task DownloadRangesAsync(HttpClient client,Uri route,long total,string path,IProgress<(long,long,double)> progress,CancellationToken ct)
    {
        const int workers=4;
        using var file=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None,1,FileOptions.Asynchronous|FileOptions.RandomAccess);
        file.SetLength(total);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var watch=Stopwatch.StartNew();
        long done=0;
        double lastReport=0;
        object gate=new();
        progress.Report((0,total,0));
        async Task ReadRange(int index)
        {
            try
            {
                long first=total*index/workers,last=total*(index+1)/workers-1;
                using var request=Request(route);
                request.Headers.Range=new RangeHeaderValue(first,last);
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,linked.Token);
                if(!ValidRange(response,first,last,total)) throw new InvalidDataException("Server did not return the requested byte range.");
                await using var input=await response.Content.ReadAsStreamAsync(linked.Token);
                byte[] buffer=new byte[512*1024];
                long pos=first;
                int read;
                while((read=await input.ReadAsync(buffer.AsMemory(),linked.Token))>0)
                {
                    if(read>last-pos+1) throw new InvalidDataException("Range exceeds expected length.");
                    await RandomAccess.WriteAsync(file.SafeFileHandle,buffer.AsMemory(0,read),pos,linked.Token);
                    pos+=read;
                    lock(gate)
                    {
                        done+=read;
                        if(watch.Elapsed.TotalSeconds>=lastReport)
                        {
                            progress.Report((done,total,watch.Elapsed.TotalSeconds));
                            lastReport=watch.Elapsed.TotalSeconds+0.10;
                        }
                    }
                }
                if(pos!=last+1) throw new InvalidDataException("Incomplete byte range.");
            }
            catch { linked.Cancel(); throw; }
        }
        var tasks=Enumerable.Range(0,workers).Select(ReadRange).ToArray();
        try { await Task.WhenAll(tasks); }
        catch
        {
            ct.ThrowIfCancellationRequested();
            throw new IOException("Parallel download unavailable; retrying as a single stream.");
        }
        if(done!=total) throw new InvalidDataException("Incomplete parallel download.");
        await file.FlushAsync(ct);
        progress.Report((done,total,watch.Elapsed.TotalSeconds));
    }

    private static async Task DownloadSequentialAsync(HttpResponseMessage response,long total,string path,IProgress<(long,long,double)> progress,CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();
        if(response.StatusCode!=System.Net.HttpStatusCode.OK ||
            (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value!=total))
            throw new InvalidDataException("Artifact size or response mismatch.");
        var watch=Stopwatch.StartNew();
        long count=0;
        await using var input=await response.Content.ReadAsStreamAsync(ct);
        await using var output=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None,512*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);
        byte[] buffer=new byte[512*1024];
        double nextReport=0;
        progress.Report((0,total,0));
        int read;
        while((read=await input.ReadAsync(buffer.AsMemory(),ct))>0)
        {
            count+=read;
            if(count>total) throw new InvalidDataException("Artifact larger than expected.");
            await output.WriteAsync(buffer.AsMemory(0,read),ct);
            if(watch.Elapsed.TotalSeconds>=nextReport)
            {
                progress.Report((count,total,watch.Elapsed.TotalSeconds));
                nextReport=watch.Elapsed.TotalSeconds+0.10;
            }
        }
        if(count!=total) throw new InvalidDataException("Incomplete artifact.");
        progress.Report((count,total,watch.Elapsed.TotalSeconds));
    }

    private static async Task<string> DownloadAsync(HttpClient client,Package package,IProgress<(long,long,double)> progress,Action verifying,CancellationToken ct)
    {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Alalmie Tool Pro","Updates");
        Directory.CreateDirectory(root);
        var temp=Path.Combine(root,"download-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var setupPath=Path.Combine(temp,SetupFile);
        try
        {
            await DownloadFileAsync(client,package,setupPath,progress,ct);
            verifying();
            await using(var stream=File.OpenRead(setupPath))
            {
                // The expected digest comes from the signed manifest.
                var hash=Convert.ToHexString(await SHA256.HashDataAsync(stream,ct));
                if(!hash.Equals(package.Digest,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installer digest mismatch.");
            }
            using(var setup=File.OpenRead(setupPath))
            {
                if(setup.Length<2||setup.ReadByte()!='M'||setup.ReadByte()!='Z') throw new InvalidDataException("Invalid Setup executable.");
            }
            ct.ThrowIfCancellationRequested();
            var destination=Path.Combine(root,"build-"+package.Version.Number+"-"+Guid.NewGuid().ToString("N"));
            Directory.Move(temp,destination);
            return destination;
        }
        finally { try { if(Directory.Exists(temp)) Directory.Delete(temp,true); } catch { } }
    }
}
