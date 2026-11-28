using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Alalmie.Tool;

public sealed class OperationLogBox : RichTextBox
{
    private readonly StringBuilder raw=new();
    private sealed record TypedSegment(Paragraph Paragraph, Run Run, string Text);
    private readonly Queue<TypedSegment> pending=new();
    private readonly System.Windows.Threading.DispatcherTimer typingTimer;
    private int offset, remaining, charsPerTick=3;
    private Run? waitCounter;
    private int waitRawIndex;
    private readonly System.Windows.Threading.DispatcherTimer waitTimer=new(System.Windows.Threading.DispatcherPriority.Normal);
    private readonly System.Diagnostics.Stopwatch waitWatch=new();
    private static readonly Brush Primary=Brushes.White;
    private static readonly Brush Value=BrushOf("#67E8F9");
    private static readonly Brush Label=Brushes.White;
    private static readonly Brush Warning=BrushOf("#FBBF24");
    private static readonly Brush Error=BrushOf("#FF7777");
    private static readonly Brush Success=BrushOf("#8BE04E");
    private static readonly Brush Heading=BrushOf("#60A5FA");
    private static readonly Brush Muted=BrushOf("#94A3B8");
    private static readonly Brush ModelValue=BrushOf("#FBBF24");
    private static readonly Brush BuildValue=BrushOf("#E9A5F5");
    private static readonly Brush BrandValue=BrushOf("#86EFAC");
    private static readonly Brush ChipValue=BrushOf("#A5B4FC");
    private static readonly Brush NetworkValue=BrushOf("#FDBA74");
    private static Brush BrushOf(string color)
    {
        var brush=(Brush)new BrushConverter().ConvertFromString(color)!;
        brush.Freeze();
        return brush;
    }
    public OperationLogBox()
    {
        Document=new FlowDocument { PagePadding=new Thickness(10), FontFamily=new FontFamily("Segoe UI"), FontSize=13 };
        Document.Blocks.Clear();
        typingTimer=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        { Interval=TimeSpan.FromMilliseconds(20) };
        typingTimer.Tick+=(_,_)=>TypeNext();
        waitTimer.Interval=TimeSpan.FromMilliseconds(100);
        waitTimer.Tick+=(_,_)=>SetDeviceWait(Math.Min(10,(int)waitWatch.Elapsed.TotalSeconds));
        Unloaded+=(_,_)=> { typingTimer.Stop(); EndDeviceWait(); };
        Loaded+=(_,_)=> { if(pending.Count>0) typingTimer.Start(); };
    }
    public string Text=>raw.ToString();
    public void Clear()
    {
        typingTimer.Stop();
        pending.Clear();
        offset=remaining=0;
        charsPerTick=3;
        raw.Clear();
        EndDeviceWait();
        Document.Blocks.Clear();
    }
    internal void BeginDeviceWait()
    {
        EndDeviceWait();
        waitWatch.Restart();
        SetDeviceWait(0);
        waitTimer.Start();
    }

    internal void SetDeviceWait(int seconds)
    {
        string value=$"{10-Math.Clamp(seconds,0,10):00} s";
        if(waitCounter==null)
        {
            // Live status is immediate, not queued behind the typewriter animation.
            TypeNext(true);
            const string prefix="Waiting for device connection... ";
            var line=new Paragraph { Margin=new Thickness(0,4,0,1),LineHeight=18 };
            line.Inlines.Add(new Run(prefix) { Foreground=Warning });
            waitCounter=new Run(value) { Foreground=Warning,FontWeight=FontWeights.SemiBold };
            line.Inlines.Add(waitCounter);
            Document.Blocks.Add(line);
            waitRawIndex=raw.Length+prefix.Length;
            raw.Append(prefix).Append(value).Append('\n');
        }
        else
        {
            if(waitCounter.Text==value) return;
            raw.Remove(waitRawIndex,waitCounter.Text.Length).Insert(waitRawIndex,value);
            waitCounter.Text=value;
        }
        ScrollToEnd();
    }

    internal void EndDeviceWait()
    {
        waitTimer.Stop();
        waitWatch.Stop();
        waitCounter=null;
    }

    public new void AppendText(string text)
    {
        if(string.IsNullOrEmpty(text)) return;
        bool releaseNotes=text.StartsWith("[WHAT'S NEW",StringComparison.OrdinalIgnoreCase);
        bool hasPrevious=raw.Length>0;
        raw.Append(text);
        // Important live warnings must not be delayed behind decorative output.
        bool urgent=(!hasPrevious && text.Contains("Waiting for device connection",StringComparison.OrdinalIgnoreCase))||text.Contains("Failure detail:",StringComparison.OrdinalIgnoreCase)||text.Contains("Operation cancelled",StringComparison.OrdinalIgnoreCase)||text.Contains("Read Info failed:",StringComparison.OrdinalIgnoreCase)||text.Contains("Stopping...",StringComparison.OrdinalIgnoreCase)||text.StartsWith("[WHAT'S NEW",StringComparison.OrdinalIgnoreCase)||text.Split('\n').Any(line=>line.TrimStart().StartsWith("Writing ",StringComparison.OrdinalIgnoreCase)
            ||line.TrimStart().StartsWith("WARNING:",StringComparison.OrdinalIgnoreCase)
            ||line.Contains("Do not disconnect",StringComparison.OrdinalIgnoreCase));
        var lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
        bool first=true, space=false;
        foreach(var line in lines)
        {
            if(string.IsNullOrWhiteSpace(line)) { space=true; continue; }
            var p=new Paragraph { Margin=new Thickness(0,first&&hasPrevious?4:space?4:0,0,1), LineHeight=18, LineStackingStrategy=LineStackingStrategy.BlockLineHeight };
            first=false; space=false;
            var trimmed=line.Trim();
            Brush? status=null;
            if(trimmed.StartsWith("[")&&trimmed.EndsWith("]")) status=Heading;
            else if(urgent&&trimmed.StartsWith("• Added")) status=Success;
            else if(urgent&&trimmed.StartsWith("• Supported")) status=Success;
            else if(urgent&&trimmed.StartsWith("• Improved")) status=Heading;
            else if(urgent&&trimmed.StartsWith("• Fixed")) status=Warning;
            else if(trimmed.StartsWith("سبب الخطأ:",StringComparison.OrdinalIgnoreCase)) status=Error;
            else if(trimmed.StartsWith("WARNING:",StringComparison.OrdinalIgnoreCase)||trimmed.StartsWith("[ADB] Unauthorized",StringComparison.OrdinalIgnoreCase)||trimmed.StartsWith("[ADB] Offline",StringComparison.OrdinalIgnoreCase)||trimmed.StartsWith("Unavailable",StringComparison.OrdinalIgnoreCase)) status=Warning;
            else if(trimmed.StartsWith("[MediaTek]",StringComparison.OrdinalIgnoreCase)&&(trimmed.Contains("failed",StringComparison.OrdinalIgnoreCase)||trimmed.Contains("Failure detail",StringComparison.OrdinalIgnoreCase))) status=Error;
            else if(trimmed.Contains("Handshake: confirmed",StringComparison.OrdinalIgnoreCase)) status=Success;
            else if(System.Text.RegularExpressions.Regex.IsMatch(trimmed,@"^(?:[\w /-]+ failed:|[\w /-]+ error:|ERROR:|FAILED\b)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) status=Error;
            else if(trimmed=="Exit code: 0"||trimmed.StartsWith("[ADB] Connected:",StringComparison.OrdinalIgnoreCase)||trimmed.StartsWith("Fastboot reported success.",StringComparison.OrdinalIgnoreCase)) status=Success;
            else if(trimmed.StartsWith("Exit code:",StringComparison.OrdinalIgnoreCase)) status=Error;
            int colon=line.IndexOf(':');
            // Keep the action label white; only highlight reported outcomes.
            var resultMatch=System.Text.RegularExpressions.Regex.Match(line,
                @"(?i)(?<![\w])(?:OK|FAIL(?:ED|URE)?|ERROR|SUCCESS|CANCELLED|CONFIRMED|TIMEOUT)(?![\w])");
            if(releaseNotes)
            {
                bool arabic=trimmed.Any(c=>c>='\u0600' && c<='\u06FF');
                int separator=trimmed.StartsWith("• ")?line.IndexOf(" / ",StringComparison.Ordinal):-1;
                if(arabic && separator>=0)
                {
                    p.Inlines.Add(new Run(line[..(separator+3)]) { Foreground=Brushes.White });
                    p.Inlines.Add(new Run(line[(separator+3)..]) { Foreground=Warning });
                }
                else
                {
                    p.Inlines.Add(new Run(line) { Foreground=arabic?Warning:Brushes.White,
                        FontWeight=trimmed.StartsWith("[")||trimmed=="الجديد في الإصدار"?FontWeights.SemiBold:FontWeights.Normal });
                }
            }
            else if(resultMatch.Success && (status==Error || status==Success ||
                System.Text.RegularExpressions.Regex.IsMatch(line,@"(?i)(?:\.\.\.|\b(?:OK|FAIL|FAILED|SUCCESS)\s*$)")))
            {
                var word=resultMatch.Value.ToUpperInvariant();
                var resultBrush=word is "OK" or "SUCCESS" or "CONFIRMED" ? Success : word=="CANCELLED"?Warning:Error;
                p.Inlines.Add(new Run(line[..resultMatch.Index]) { Foreground=Primary });
                p.Inlines.Add(new Run(resultMatch.Value) { Foreground=resultBrush, FontWeight=FontWeights.SemiBold });
                p.Inlines.Add(new Run(line[(resultMatch.Index+resultMatch.Length)..]) { Foreground=status==Error?Error:Primary });
            }
            else if(colon>0&&colon<=55&&!trimmed.StartsWith(">")&&!line[..colon].Contains('|')&&status==null)
            {
                string key=line[..colon].ToLowerInvariant();
                var valueBrush=key.Contains("build")||key.Contains("firmware")||key.Contains("security patch")||key.Contains("fingerprint")?BuildValue:
                    key.Contains("chipset")||key.Contains("hardware")||key.Contains("platform")||key.Contains("cpu")||key.Contains("soc")||key.Contains("board")?ChipValue:
                    key.Contains("baseband")||key.Contains("network")||key.Contains("radio")||key.Contains("sim")||key.Contains("operator")?NetworkValue:
                    key.Contains("android")||key.Contains("xos")||key.Contains("version")||key.Contains("sdk")?BrandValue:
                    key.Contains("brand")||key.Contains("manufacturer")?BrandValue:
                    key.Contains("model")||key.Contains("codename")||key.Contains("device name")||key.Contains("product")?ModelValue:Value;
                string reported=line[(colon+1)..].TrimStart();
                string normalized=reported.Trim().ToLowerInvariant();
                if((normalized is "unavailable" or "not available" or "not read" or "not verified" or "unknown") || normalized.StartsWith("not reported")) valueBrush=Muted;
                else if(key.Contains("lock")||key.Contains("verified boot")||key.Contains("vbmeta")||key.Contains("device state"))
                {
                    if(normalized is "green" or "unlocked" or "unlocked (adb-reported)") valueBrush=Success;
                    else if(normalized is "locked" or "locked (adb-reported)" or "red") valueBrush=Error;
                    else if(key.Contains("bootloader lock") && normalized=="1") valueBrush=Error;
                    else if(key.Contains("bootloader lock") && normalized=="0") valueBrush=Success;
                    else if(normalized is "yellow" or "orange") valueBrush=Warning;
                }
                p.Inlines.Add(new Run(line[..(colon+1)]+" ") { Foreground=Label });
                // Keep brand and model identifier visually distinct within the same value.
                var modelParts=System.Text.RegularExpressions.Regex.Match(reported,@"^(?<brand>Infinix|Samsung|Xiaomi|Redmi|POCO|OPPO|Realme|Vivo|Tecno|itel|Huawei|Honor|Motorola|Nokia|Google)(?<rest>[\s-]+.+)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if((key.Contains("model")||key.Contains("codename")||key.Contains("product.device")||key.Contains("device name"))&&modelParts.Success)
                {
                    p.Inlines.Add(new Run(modelParts.Groups["brand"].Value) { Foreground=BrandValue, FontWeight=FontWeights.SemiBold });
                    p.Inlines.Add(new Run(modelParts.Groups["rest"].Value) { Foreground=Primary, FontWeight=FontWeights.SemiBold });
                }
                else p.Inlines.Add(new Run(reported) { Foreground=valueBrush, FontWeight=FontWeights.SemiBold });
            }
            else if(status!=null)
                p.Inlines.Add(new Run(line) { Foreground=status });
            else
                p.Inlines.Add(new Run(line) { Foreground=trimmed.StartsWith(">")?Heading:Primary });
            // Apply language colors across all messages, preserving explicit diagnostic outcomes.
            foreach(var original in p.Inlines.OfType<Run>().ToArray())
            {
                string value=original.Text;
                // Preserve the semantic field and status colors assigned above.
                var fragments=System.Text.RegularExpressions.Regex.Matches(value,@"[\u0600-\u06FF\u0750-\u077F\u08A0-\u08FF]+|[^\u0600-\u06FF\u0750-\u077F\u08A0-\u08FF]+");
                foreach(System.Text.RegularExpressions.Match fragment in fragments)
                {
                    bool arabic=fragment.Value[0]>='\u0600'&&fragment.Value[0]<='\u08FF';
                    p.Inlines.InsertBefore(original,new Run(fragment.Value) { Foreground=arabic?Warning:original.Foreground,FontWeight=original.FontWeight });
                }
                p.Inlines.Remove(original);
            }
            // Changing Run.Text invalidates the live WPF inline enumerator.
            foreach(var run in p.Inlines.OfType<Run>().ToArray())
            {
                string value=run.Text;
                run.Text="";
                if(value.Length==0) continue;
                pending.Enqueue(new TypedSegment(p,run,value));
                remaining+=value.Length;
            }
        }
        if(urgent)
        {
            typingTimer.Stop();
            TypeNext(true);
        }
        else if(pending.Count>0)
        {
            // Speed up lengthy diagnostics instead of creating a long visual backlog.
            charsPerTick=Math.Clamp((int)Math.Ceiling(remaining/100d),3,18);
            if(IsLoaded&&!typingTimer.IsEnabled) typingTimer.Start();
        }
    }

    private void TypeNext(bool flush=false)
    {
        int budget=flush?int.MaxValue:charsPerTick;
        while(budget>0&&pending.Count>0)
        {
            var segment=pending.Peek();
            if(Document.Blocks.LastBlock!=segment.Paragraph)
                Document.Blocks.Add(segment.Paragraph);
            int count=Math.Min(budget,segment.Text.Length-offset);
            if(offset+count<segment.Text.Length&&char.IsHighSurrogate(segment.Text[offset+count-1]))
                count++;
            segment.Run.Text+=segment.Text.Substring(offset,count);
            offset+=count;
            remaining-=count;
            budget-=count;
            if(offset==segment.Text.Length)
            {
                pending.Dequeue();
                offset=0;
            }
        }
        if(pending.Count==0)
        {
            typingTimer.Stop();
            charsPerTick=3;
            remaining=0;
        }
        ScrollToEnd();
    }
}
