using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace Alalmie.Tool;

// Local metadata preview only; no device or firmware writes.
internal static class ScatterPreview
{
    internal sealed record Row(string Index,string Partition,string Image,string FileSize,string Begin,string End,string PartSize,string Region,string Operation,string Status);
    internal sealed record Report(string Source,string Platform,IReadOnlyList<Row> Rows);
    private static bool Number(string s,out ulong n) => s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)
        ? ulong.TryParse(s.AsSpan(2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n)
        : ulong.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out n);
    private static string Hex(ulong n) => "0x"+n.ToString("X",CultureInfo.InvariantCulture);
    private static string Size(ulong n) => n>=1073741824 ? $"{n/1073741824d:0.##} GiB" :
        n>=1048576 ? $"{n/1048576d:0.##} MiB" : n>=1024 ? $"{n/1024d:0.##} KiB" : $"{n} B";
    internal static Report Read(string path)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length==0 || stream.Length>2*1024*1024) throw new InvalidDataException("Select a nonempty text scatter up to 2 MiB.");
        using var reader=new StreamReader(stream);
        var rows=new List<Row>();
        var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var folder=Path.GetDirectoryName(Path.GetFullPath(path))!;
        string platform="";
        bool entry=false;
        string Get(string key)=>fields.TryGetValue(key,out var value)?value:"";
        void Flush()
        {
            if(!entry)return;
            if(rows.Count>=4096)throw new InvalidDataException("Too many partition entries.");
            string name=Get("partition_name"),image=Get("file_name"),region=Get("region");
            bool a=Number(Get("linear_start_addr"),out ulong start),b=Number(Get("partition_size"),out ulong bytes);
            bool reserved=Get("is_reserved").Equals("true",StringComparison.OrdinalIgnoreCase);
            bool valid=a && b && bytes>0 && start<=ulong.MaxValue-bytes && !reserved;
            var issues=new List<string>();
            if(!valid)issues.Add(reserved?"Reserved entry":"Invalid or unspecified range");
            if(name.Length==0 || region.Length==0)issues.Add("Missing metadata");
            string fileSize="—";
            if(image.Length>0 && !image.Equals("NONE",StringComparison.OrdinalIgnoreCase))
            {
                if(image.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || image is "." or ".." || image.Contains('/') || image.Contains('\\'))
                    issues.Add("Non-local image filename");
                else
                {
                    try
                    {
                        var file=new FileInfo(Path.Combine(folder,image));
                        if(file.Exists)fileSize=Size((ulong)file.Length);else issues.Add("Image missing");
                    }
                    catch(IOException){issues.Add("File size unavailable");}
                    catch(UnauthorizedAccessException){issues.Add("File size unavailable");}
                }
            }
            rows.Add(new Row(Get("partition_index"),name,image,fileSize,a?Hex(start):Get("linear_start_addr"),
                valid?Hex(start+bytes):"—",b?Size(bytes):Get("partition_size"),region,Get("operation_type"),
                issues.Count==0?"Metadata only":string.Join("; ",issues)));
        }
        while(reader.ReadLine() is string line)
        {
            var s=line.Trim();
            if(s.Length==0 || s.StartsWith("#"))continue;
            if(s.Contains('\0'))throw new InvalidDataException("Not a text scatter.");
            if(s.StartsWith("-"))s=s[1..].TrimStart();
            int colon=s.IndexOf(':');if(colon<=0)continue;
            string key=s[..colon].Trim().ToLowerInvariant(),value=s[(colon+1)..].Trim().Trim('"','\'');
            if(key=="partition_index"){Flush();fields.Clear();entry=true;}
            if(!entry && key=="platform")platform=value;
            if(entry && key is ("partition_index" or "partition_name" or "file_name" or "linear_start_addr" or "partition_size" or "region" or "operation_type" or "is_reserved"))
                if(!fields.TryAdd(key,value))throw new InvalidDataException("Duplicate field: "+key);
        }
        Flush();
        if(rows.Count==0 || !rows.Any(r=>r.Partition.Length>0))throw new InvalidDataException("No supported MTK text scatter entries found.");
        return new Report(Path.GetFileName(path),platform,rows.AsReadOnly());
    }
}

public partial class MainWindow
{
    private readonly Dictionary<string,ScatterPreview.Report> scatterReports=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string> scatterPaths=new(StringComparer.OrdinalIgnoreCase);
    private static readonly string MtkLocalPathsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AlalmieToolPro", "mtk-local-paths.json");
    private readonly Dictionary<string,string> mtkLocalPaths=LoadMtkLocalPaths();
    private static Dictionary<string,string> LoadMtkLocalPaths()
    {
        try
        {
            if (File.Exists(MtkLocalPathsFile))
            {
                var data = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(MtkLocalPathsFile));
                if (data is not null)
                    return new Dictionary<string,string>(data, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        return new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    }
    private void SaveMtkLocalPaths()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MtkLocalPathsFile)!);
            File.WriteAllText(MtkLocalPathsFile, System.Text.Json.JsonSerializer.Serialize(mtkLocalPaths));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
    }
    private void AddScatterPreview(Grid host,StackPanel footer,string model,string chipset,Func<bool> isCurrent,bool modelSpecific)
    {
        var load=new Button {Content="Browse…",MinHeight=30,MinWidth=78,Padding=new Thickness(8,4,8,4),Margin=new Thickness(5,0,0,0)};
        var pathBox=new TextBox {IsReadOnly=true,Background=HuaweiBrush("#101827"),Foreground=HuaweiBrush("#E2E8F0"),BorderBrush=HuaweiBrush("#395578"),Padding=new Thickness(5),VerticalContentAlignment=VerticalAlignment.Center,MinHeight=30};
        var fileRow=new DockPanel {LastChildFill=true,Margin=new Thickness(0,6,0,4)};
        var label=new TextBlock {Text="Scatter file",Width=115,Foreground=HuaweiBrush("#86EFAC"),VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(label,Dock.Left);fileRow.Children.Add(label);
        DockPanel.SetDock(load,Dock.Right);fileRow.Children.Add(load);fileRow.Children.Add(pathBox);
        var status=new TextBlock {Foreground=HuaweiBrush("#94A3B8"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,6)};
        var table=new DataGrid
        {
            AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,
            HeadersVisibility=DataGridHeadersVisibility.Column,MinHeight=0,MinWidth=0,
            Background=HuaweiBrush("#101827"),Foreground=HuaweiBrush("#E2E8F0"),
            BorderBrush=HuaweiBrush("#395578"),BorderThickness=new Thickness(1),
            RowBackground=HuaweiBrush("#152238"),AlternatingRowBackground=HuaweiBrush("#1D2D43"),
            AlternationCount=2,RowHeight=26,ColumnHeaderHeight=32,FontSize=12,
            GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,HorizontalGridLinesBrush=HuaweiBrush("#304158"),
            SelectionMode=DataGridSelectionMode.Extended,SelectionUnit=DataGridSelectionUnit.FullRow,
            EnableRowVirtualization=true,EnableColumnVirtualization=true,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto
        };
        var headerStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,HuaweiBrush("#24354D")));
        headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,HuaweiBrush("#E2E8F0")));
        headerStyle.Setters.Add(new Setter(Control.FontWeightProperty,FontWeights.SemiBold));
        headerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(7,4,7,4)));
        table.ColumnHeaderStyle=headerStyle;
        var cellStyle=new Style(typeof(DataGridCell));
        cellStyle.Setters.Add(new Setter(Control.ForegroundProperty,HuaweiBrush("#E2E8F0")));
        cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));
        var selected=new Trigger {Property=DataGridCell.IsSelectedProperty,Value=true};
        selected.Setters.Add(new Setter(Control.BackgroundProperty,HuaweiBrush("#315A86")));
        selected.Setters.Add(new Setter(Control.ForegroundProperty,HuaweiBrush("#FFFFFF")));
        cellStyle.Triggers.Add(selected);
        table.CellStyle=cellStyle;
        var textStyle=new Style(typeof(TextBlock));
        textStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(6,0,6,0)));
        textStyle.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center));
        textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
        void Column(string header,string property,int width,bool stretch=false)
        {
            table.Columns.Add(new DataGridTextColumn
            {
                Header=header,Binding=new Binding(property),ElementStyle=textStyle,
                Width=stretch?new DataGridLength(1,DataGridLengthUnitType.Star):new DataGridLength(width),
                MinWidth=width
            });
        }
        Column("Index","Index",62);Column("Partition","Partition",112);Column("Image","Image",150,true);
        Column("File Size","FileSize",86);Column("Begin (linear)","Begin",122);Column("End (exclusive)","End",122);
        Column("Part Size","PartSize",86);Column("Region","Region",112);Column("Operation","Operation",96);Column("Status","Status",142,true);
        table.VerticalAlignment=VerticalAlignment.Stretch;
        table.HorizontalAlignment=HorizontalAlignment.Stretch;
        void Display(ScatterPreview.Report? report)
        {
            pathBox.Text=scatterPaths.TryGetValue(model,out var savedPath)?savedPath:"";
            pathBox.ToolTip=pathBox.Text;
            table.ItemsSource=report?.Rows;
            table.Visibility=Visibility.Visible;
            if(report!=null && report.Rows.Count>0)
                table.Dispatcher.BeginInvoke(new Action(()=>{if(ReferenceEquals(table.ItemsSource,report.Rows))table.ScrollIntoView(report.Rows[0]);}),System.Windows.Threading.DispatcherPriority.Loaded);
            if(report==null){status.Text="Local firmware map only. Select an extracted MTK text scatter; no DA or phone required.";return;}
            bool match=chipset.Split('/').Any(c=>c.Trim().Equals(report.Platform,StringComparison.OrdinalIgnoreCase));
            status.Text=report.Source+" | "+report.Platform+" | "+report.Rows.Count+" partitions"
                +(modelSpecific?(match?"\nChipset label matches; model unverified.":"\nWARNING: chipset mismatch or unknown."):"\nGeneric MediaTek view; device identity unverified.")
                +"\nLocal metadata only, not device GPT. End address is exclusive. File size is on-disk size.";
        }
        load.Click+=(_,_)=>{
            if(serviceBusy || !AdbButton.IsEnabled || !isCurrent())return;
            var picker=new OpenFileDialog {Title="Select MTK text scatter",Filter="Scatter text (*.txt)|*.txt|All files (*.*)|*.*",CheckFileExists=true};
            if(picker.ShowDialog(this)!=true)return;
            try{var report=ScatterPreview.Read(picker.FileName);scatterReports[model]=report;scatterPaths[model]=picker.FileName;Display(report);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidDataException)
            {scatterReports.Remove(model);scatterPaths.Remove(model);Display(null);status.Text="Scatter load failed: "+ex.Message;}
        };
        Grid.SetRow(status,1);host.Children.Add(status);Grid.SetRow(table,2);host.Children.Add(table);footer.Children.Add(fileRow);
        Display(scatterReports.TryGetValue(model,out var current)?current:null);
    }
 
    private void AddMtkUniversalWorkspace(Grid layout,string model,string chipset,Func<bool> isCurrent,bool bootRead,bool modelSpecific)
    {
        var title=new TextBlock {Text="MTK UNIVERSAL  |  PARTITION MAP",Foreground=HuaweiBrush("#60A5FA"),
            FontSize=14,FontWeight=FontWeights.Bold,Margin=new Thickness(0,2,0,4)};
        layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        layout.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star),MinHeight=0});
        layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        var header = new StackPanel();
        header.Children.Add(title);
        Grid.SetRow(header, 0);
        layout.Children.Add(header);
        var host=new StackPanel {Margin=new Thickness(0,3,0,0)};
        var footerScroll=new ScrollViewer {Content=host,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            MaxHeight=260};
        Grid.SetRow(footerScroll,3);layout.Children.Add(footerScroll);
        void ResizeFooter() {footerScroll.MaxHeight=Math.Max(0,layout.ActualHeight*(modelSpecific?0.58:0.72));}
        layout.SizeChanged+=(_,_)=>ResizeFooter();
        footerScroll.Loaded+=(_,_)=>ResizeFooter();
        AddScatterPreview(layout,host,model,chipset,isCurrent,modelSpecific);
        void LocalFileRow(string caption,string key,string filter)
        {
            var row=new DockPanel {LastChildFill=true,Margin=new Thickness(0,0,0,4)};
            var label=new TextBlock {Text=caption,Width=115,Foreground=HuaweiBrush("#94A3B8"),VerticalAlignment=VerticalAlignment.Center};
            var field=new TextBox {IsReadOnly=true,Background=HuaweiBrush("#101827"),Foreground=HuaweiBrush("#E2E8F0"),BorderBrush=HuaweiBrush("#395578"),Padding=new Thickness(5),MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center};
            var browse=new Button {Content="Browse…",MinWidth=78,Padding=new Thickness(8,4,8,4),Margin=new Thickness(5,0,0,0)};
            var clear=new Button {Content="×",MinWidth=30,Margin=new Thickness(5,0,0,0),ToolTip="Clear selected local file"};
            string id=model+"|"+key;
            void Refresh(){field.Text=mtkLocalPaths.TryGetValue(id,out var value)?value:"";field.ToolTip=field.Text;}
            browse.Click+=(_,_)=>{
                if(!isCurrent()||serviceBusy||!AdbButton.IsEnabled)return;
                var picker=new OpenFileDialog {Title="Select local "+caption,Filter=filter,CheckFileExists=true};
                if(picker.ShowDialog(this)!=true)return;
                mtkLocalPaths[id]=picker.FileName;SaveMtkLocalPaths();Refresh();
            };
            clear.Click+=(_,_)=>{if(isCurrent()&&!serviceBusy&&AdbButton.IsEnabled){mtkLocalPaths.Remove(id);SaveMtkLocalPaths();Refresh();}};
            DockPanel.SetDock(label,Dock.Left);row.Children.Add(label);
            DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);
            DockPanel.SetDock(browse,Dock.Right);row.Children.Add(browse);row.Children.Add(field);
            host.Children.Add(row);Refresh();
        }
        LocalFileRow("Local DA","da","DA files (*.bin;*.mtk)|*.bin;*.mtk|All files (*.*)|*.*");
        LocalFileRow("Preloader / EMI","emi","Firmware files (*.bin;*.img)|*.bin;*.img|All files (*.*)|*.*");
        LocalFileRow("MTKClient mtk.py","engine","MTKClient script (mtk.py)|mtk.py|Python scripts (*.py)|*.py");
        host.Children.Add(new TextBlock {Text="Local DA/Preloader files are inspected offline. Live DA/GPT/Read Back uses a separately installed MTKClient (GPLv3) in stock mode. No bypass or writes.",
            Foreground=HuaweiBrush("#94A3B8"),FontSize=11,TextWrapping=TextWrapping.Wrap});
        if (!modelSpecific) host.Children.Add(CreateMediaTekDaControls(isCurrent));
        host.Children.Add(new TextBlock {Text="MTK OPERATIONS / أوامر الصيانة",Foreground=HuaweiBrush("#60A5FA"),
            FontWeight=FontWeights.Bold,Margin=new Thickness(0,8,0,5)});
        var tiles=new System.Windows.Controls.Primitives.UniformGrid {Columns=5,Margin=new Thickness(0,0,0,3)};
        tiles.SizeChanged+=(_,_)=>{int columns=tiles.ActualWidth>=800?5:tiles.ActualWidth>=480?4:3;if(tiles.Columns!=columns)tiles.Columns=columns;};
        host.Children.Add(tiles);
        void Tile(string title,RoutedEventHandler? action=null,string? tag=null)
        {
            string glyph=title switch
            {
                "Read Info (BROM)" => "\uE946",
                "Scan USB / COM" => "\uE88E",
                "Inspect Firmware" => "\uE8A5",
                "Firmware Inventory" => "\uE8B7",
                "DA Upload + GPT" => "\uE946",
                "Read GPT (device)" => "\uE8FD",
                "Read Back (device)" => "\uE74E",
                "Full Dump (unavailable)" => "\uE896",
                "Read Scatter from Device (unavailable)" => "\uE8A5",
                "BROM Flash (unavailable)" => "\uE945",
                "Factory Reset BROM (unavailable)" => "\uE777",
                "Inspect Local GPT" => "\uE8FD",
                "Loader Inventory" => "\uE8B7",
                _ => "\uE713"
            };
            var content=new DockPanel {LastChildFill=true};
            var icon=new TextBlock {Text=glyph,FontFamily=new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),FontSize=13,
                Foreground=HuaweiBrush(action==null?"#8493A7":"#FBBF24"),Width=18,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(icon,Dock.Left);content.Children.Add(icon);
            content.Children.Add(new TextBlock {Text=title,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            var button=new Button {Content=content,
                Tag=tag,MinHeight=27,Padding=new Thickness(4,2,4,2),Margin=new Thickness(0,0,3,3),FontSize=11,
                IsEnabled=action!=null,HorizontalContentAlignment=HorizontalAlignment.Stretch};
            if(action!=null)button.Click+=(sender,e)=>{if(isCurrent()&&!serviceBusy&&AdbButton.IsEnabled)action(sender,e);};
            else
            {
                button.ToolTip="Not available: supported manufacturer interface and device authorization required.";
                ToolTipService.SetShowOnDisabled(button,true);
            }
            tiles.Children.Add(button);
        }
        Tile("Read Info (BROM)",bootRead?MediaTekReadInfo_Click:null);
        Tile("Scan USB / COM",UsbScan_Click,"mtk");
        Tile("Inspect Firmware",Firmware_Click);
        Tile("Firmware Inventory",FamilyFirmwareCheck_Click,"MediaTek");
        Tile("Inspect Local DA",(_,_)=>
        {
            string id=model+"|da";
            if(!mtkLocalPaths.TryGetValue(id,out var daPath) || !File.Exists(daPath))
            {
                MessageBox.Show(this,"Select an existing Local DA file first.","Local DA inspection",MessageBoxButton.OK,MessageBoxImage.Information);
                return;
            }
            try
            {
                var file=new FileInfo(daPath);
                if(file.Length==0 || file.Length>128L*1024*1024)
                    throw new InvalidDataException("DA file must be nonempty and no larger than 128 MiB.");
                var info=LocalDaInspector.Inspect(daPath,chipset);
                MessageBox.Show(this,info,
                    "Local DA inspection",MessageBoxButton.OK,MessageBoxImage.Information);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
            {
                MessageBox.Show(this,"Cannot inspect DA: "+ex.Message,"Local DA inspection",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        });
        Tile("DA Preflight (Read Info)",(sender,e)=>
        {
            string id=model+"|da";
            if(!mtkLocalPaths.TryGetValue(id,out var daPath) || !File.Exists(daPath))
            {
                MessageBox.Show(this,"Select a Local DA file first.","DA preflight",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            var file=new FileInfo(daPath);
            if(file.Length<=0 || file.Length>128L*1024*1024)
            {
                MessageBox.Show(this,"Invalid DA file size.","DA preflight",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            if(!bootRead)
            {
                MessageBox.Show(this,"BROM Read Info is not supported for this profile.","DA preflight",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            // Validate the full on-disk DA entry table and payload file ranges before BROM.
            // A chipset-label match does not establish signing, authenticity or authorization.
            try
            {
                var package=LocalDaInspector.Parse(daPath);
                var profiles=chipset.Split('/').Select(x=>x.Trim())
                    .Where(x=>x.StartsWith("MT",StringComparison.OrdinalIgnoreCase)&&x.Length==6).ToArray();
                if(profiles.Length>0 && !package.Entries.Any(entry=>
                    profiles.Any(profile=>profile.Equals("MT"+entry.HardwareCode.ToString("X4"),StringComparison.OrdinalIgnoreCase))))
                {
                    MessageBox.Show(this,"The DA container has no exact chipset-label entry for "+chipset+
                        ". Select the correct DA before continuing. No device operation was started.",
                        "DA preflight",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return;
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
            {
                MessageBox.Show(this,"DA package validation failed: "+ex.Message+
                    "\nNo device operation was started.","DA preflight",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            var confirmation=MessageBox.Show(this,
                "DA file: "+file.Name+"\nChipset profile: "+chipset+
                "\n\nThis runs the existing read-only BROM identification only. It does NOT upload the DA or access storage. Continue?",
                "DA preflight (read-only)",MessageBoxButton.YesNo,MessageBoxImage.Information);
            if(confirmation==MessageBoxResult.Yes) MediaTekReadInfo_Click(sender,e);
        });
        Tile("DA Upload + GPT",async (_,_)=>await MtkConnectAndReadGptAsync(model,chipset,true));
        Tile("Read GPT (device)",async (_,_)=>await MtkConnectAndReadGptAsync(model,chipset,false));
        Tile("Read Back (device)",async (_,_)=>await MtkReadBackAsync(model,chipset));
        Tile("Full Dump (unavailable)");
        Tile("Read Scatter from Device (unavailable)");
        Tile("BROM Flash (unavailable)");
        Tile("Factory Reset BROM (unavailable)");
        Tile("Inspect Local GPT",InspectPartitionImage_Click);
        if(modelSpecific)
            Tile("Infinix Catalog",Catalog_Click,"Infinix");
        else
        {
            Tile("Loader Inventory",LoaderInventory_Click,"MediaTek");
        }
        host.Children.Add(new TextBlock {Text="Read GPT and Read Back use the separately installed stock MTKClient. The DA must be accepted by the phone. Full Dump, Flash and Factory Reset are not enabled.",
            Foreground=HuaweiBrush("#94A3B8"),FontSize=11,TextWrapping=TextWrapping.Wrap});
    }
}
