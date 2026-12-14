using System;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

internal static class Program
{
    [STAThread] public static void Main(string[] args) =>
        AppBuilder.Configure<SelectorApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public class SelectorApp : Application
{
    public override void Initialize() { Styles.Add(new FluentTheme()); RequestedThemeVariant = ThemeVariant.Dark; }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
public class ProgressData { public string Source {get;set;}=""; public List<string> Viewed {get;set;}=new(); public List<string> Completed {get;set;}=new(); }
public class Preferences
{
    public double Width {get;set;} = 1200;
    public double Height {get;set;} = 760;
    public int? X {get;set;}
    public int? Y {get;set;}
    public double Left {get;set;} = 220;
    public double Center {get;set;} = 380;
    public string Source {get;set;} = "";
    public int Columns {get;set;} = 1;
    public string Date {get;set;} = "";
    public System.Collections.Generic.List<Destination> Destinations {get;set;} = new();
    public int IconSize {get;set;} = 64;
    public int ScrollPercent {get;set;} = 100;
    public int SelectionBorderWidth {get;set;} = 6;
    public int VideoThumbnailPercent {get;set;} = 10;
    public List<string> ViewedDates {get;set;} = new();
    public List<string> CompletedDates {get;set;} = new();
}
public partial class MainWindow : Window
{
    readonly string data = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, "UserData");
    readonly Preferences prefs;
    readonly TextBlock status = new() { Text = "日付・一覧テスト：ファイル操作は未実装", Margin = new Thickness(8) };
    readonly Grid panes = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    bool ready;
    readonly HashSet<string> viewedDates = new(StringComparer.Ordinal);
    readonly HashSet<string> completedDates = new(StringComparer.Ordinal);
    string progressSource = "";
    public MainWindow()
    {
        Title = "マーカイブ選別ツール - Dev-007";
        MinWidth = 720; MinHeight = 420;
        string? error = null;
        try { prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(data,"settings.json"))) ?? new(); }
        catch(FileNotFoundException) { prefs = new(); }
        catch(DirectoryNotFoundException) { prefs = new(); }
        catch(Exception ex) { prefs = new(); error = "設定の読み込みに失敗しました：" + ex.Message; }
        Width = Math.Clamp(prefs.Width,720,4000); Height = Math.Clamp(prefs.Height,420,3000);
        if(prefs.X is int x && prefs.Y is int y) Position = new PixelPoint(x,y);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var settings = new Button { Content = "環境設定" };
        var top = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(settings,Dock.Right);top.Children.Add(settings);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        BuildDateBar(bar);
        top.Children.Add(new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,Content=bar});
        root.Children.Add(top);
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(prefs.Left,120,1200)), MinWidth=120 });
        panes.ColumnDefinitions.Add(new ColumnDefinition(5,GridUnitType.Pixel));
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(prefs.Center,160,1800)), MinWidth=160 });
        panes.ColumnDefinitions.Add(new ColumnDefinition(5,GridUnitType.Pixel));
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star), MinWidth=180 });
        AddPane(BuildDestinations(),0);
        AddPane(mediaScroll,2);
        AddPane(BuildPreview(),4);
        foreach(int col in new[]{1,3}) {
            var splitter = new GridSplitter { ResizeDirection=GridResizeDirection.Columns, ResizeBehavior=GridResizeBehavior.PreviousAndNext, HorizontalAlignment=HorizontalAlignment.Stretch, VerticalAlignment=VerticalAlignment.Stretch, Background=Brushes.DimGray };
            Grid.SetColumn(splitter,col); panes.Children.Add(splitter);
            splitter.PointerReleased += (_,_)=>Schedule();
        }
        Grid.SetRow(panes,1); root.Children.Add(panes);
        Grid.SetRow(status,2); root.Children.Add(status); Content=root;
        if(error!=null) status.Text=error;
        settings.Click += async (_,_) => {
            if(moveBusy)return;
            var dialog = new Window { Title="環境設定", Width=600, Height=500, CanResize=true, WindowStartupLocation=WindowStartupLocation.CenterOwner };
            var source = new TextBlock { Text=string.IsNullOrEmpty(prefs.Source)?"未登録":prefs.Source, TextWrapping=TextWrapping.Wrap };
            string pending=prefs.Source;
            var choose=new Button {Content="分類元フォルダを選択"};
            choose.Click += async (_,_)=> {
                try { var folders=await dialog.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions {Title="分類元フォルダを選択",AllowMultiple=false});
                    if(folders.Count>0 && folders[0].TryGetLocalPath() is string path) {pending=path;source.Text=path;}
                } catch(Exception ex){source.Text="選択に失敗しました："+ex.Message;}
            };
            var columns=new ComboBox {ItemsSource=new[]{1,2,3,4,5},SelectedIndex=Math.Clamp(prefs.Columns,1,5)-1};
            var scrollValue=new Slider{Minimum=25,Maximum=500,TickFrequency=25,IsSnapToTickEnabled=true,Value=Math.Clamp(prefs.ScrollPercent,25,500)};
            var scrollLabel=new TextBlock{Text="ホイールスクロール量："+scrollValue.Value+"%"};
            scrollValue.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)scrollLabel.Text="ホイールスクロール量："+scrollValue.Value+"%";};
            var selectionBorder=new Slider{Minimum=2,Maximum=12,TickFrequency=1,IsSnapToTickEnabled=true,Value=Math.Clamp(prefs.SelectionBorderWidth,2,12)};
            var selectionBorderLabel=new TextBlock{Text="選択枠の太さ："+selectionBorder.Value+"px"};
            var thumbnailPosition=new Slider{Minimum=0,Maximum=100,TickFrequency=5,IsSnapToTickEnabled=true,Value=Math.Clamp(prefs.VideoThumbnailPercent,0,100)};
            var thumbnailPositionLabel=new TextBlock{Text="動画サムネイル取得位置："+thumbnailPosition.Value+"%"};
            thumbnailPosition.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)thumbnailPositionLabel.Text="動画サムネイル取得位置："+thumbnailPosition.Value+"%";};
            selectionBorder.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)selectionBorderLabel.Text="選択枠の太さ："+selectionBorder.Value+"px";};
            var manage=new Button{Content="分類先管理"};
            manage.Click+=async (_,_)=>await ManageDestinations(dialog);
            var save=new Button {Content="保存"}; var cancel=new Button {Content="キャンセル"};
            save.Click+=(_,_)=>{if(prefs.Source!=pending)prefs.Date="";prefs.Source=pending;prefs.Columns=columns.SelectedIndex+1;prefs.ScrollPercent=(int)scrollValue.Value;prefs.SelectionBorderWidth=(int)selectionBorder.Value;prefs.VideoThumbnailPercent=(int)thumbnailPosition.Value;UpdateSelection();Save();dialog.Close();ReloadDates();};
            cancel.Click+=(_,_)=>dialog.Close();

            var settingsFields = new StackPanel {
                Margin=new Thickness(16),
                Spacing=10,
                Children={
                    new TextBlock{Text="分類元"},source,
                    new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={choose,manage}},
                    new TextBlock{Text="一覧の列数"},columns,
                    scrollLabel,scrollValue,
                    selectionBorderLabel,selectionBorder,
                    thumbnailPositionLabel,thumbnailPosition
                }
            };
            var settingsActions = new StackPanel {
                Orientation=Orientation.Horizontal,
                Spacing=8,
                Margin=new Thickness(16,8,16,16),
                HorizontalAlignment=HorizontalAlignment.Right,
                Children={save,cancel}
            };
            var settingsLayout = new Grid { RowDefinitions=new RowDefinitions("*,Auto") };
            settingsLayout.Children.Add(new ScrollViewer {
                HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content=settingsFields
            });
            Grid.SetRow(settingsActions,1);
            settingsLayout.Children.Add(settingsActions);
            dialog.Content=settingsLayout;
            await dialog.ShowDialog(this);
        };
        timer.Tick+=(_,_)=>{timer.Stop();if(moveBusy){Schedule();return;}Save();};
        Opened+=(_,_)=>{ready=true;ReloadDates();};
        Activated+=(_,_)=>CheckDestinationAvailability();
        PositionChanged+=(_,_)=>Schedule();
        SizeChanged+=(_,_)=>Schedule();
        Closing+=(_,e)=>{if(moveBusy){e.Cancel=true;status.Text="移動完了後に終了してください";return;}loadCancel?.Cancel();ForgetClick();ClearPreview();timer.Stop();Save();};
    }
    static string NormalizeSourcePath(string source) {
        var full=Path.GetFullPath(source);var root=Path.GetPathRoot(full)??"";
        return full.Length>root.Length?full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar):full;
    }
    string ProgressPath(string source) {
        var normalized=NormalizeSourcePath(source);
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
        return Path.Combine(data,"Progress",hash+".json");
    }
    void LoadProgress(string source) {
        string normalized=string.IsNullOrWhiteSpace(source)?"":NormalizeSourcePath(source);
        if(string.Equals(progressSource,normalized,StringComparison.OrdinalIgnoreCase))return;
        progressSource=normalized;viewedDates.Clear();completedDates.Clear();
        if(normalized.Length==0)return;
        try {
            var path=ProgressPath(normalized);if(!File.Exists(path))return;
            var saved=JsonSerializer.Deserialize<ProgressData>(File.ReadAllText(path));
            if(saved==null||!string.Equals(saved.Source,normalized,StringComparison.OrdinalIgnoreCase))return;
            foreach(var day in saved.Viewed)if(ProgressRules.IsDayKey(day))viewedDates.Add(day);
            foreach(var day in saved.Completed)if(ProgressRules.IsDayKey(day))completedDates.Add(day);
        } catch { status.Text="日付進捗の読み込みに失敗しました"; }
    }
    void SaveProgress() {
        if(progressSource.Length==0)return;
        try {
            var path=ProgressPath(progressSource);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp=path+".tmp";var json=JsonSerializer.Serialize(new ProgressData{Source=progressSource,Viewed=viewedDates.Order().ToList(),Completed=completedDates.Order().ToList()},new JsonSerializerOptions{WriteIndented=true});
            File.WriteAllText(tmp,json);if(File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
        } catch(Exception ex){status.Text="日付進捗の保存に失敗しました："+ex.Message;}
    }
    void MarkViewed(string day){if(viewedDates.Add(day))SaveProgress();}
    void MarkCompleted(string day){viewedDates.Add(day);completedDates.Add(day);SaveProgress();}
    void AddPane(Control child,int col) {
        var border=new Border {Background=new SolidColorBrush(Color.Parse("#191919")),Child=child};
        Grid.SetColumn(border,col);panes.Children.Add(border);
    }
    void Schedule(){if(!ready)return;timer.Stop();timer.Start();}
    void Save(){
        try {
            if(WindowState==WindowState.Normal){prefs.Width=Width;prefs.Height=Height;prefs.X=Position.X;prefs.Y=Position.Y;}
            prefs.Left=panes.ColumnDefinitions[0].ActualWidth;prefs.Center=panes.ColumnDefinitions[2].ActualWidth;
            Directory.CreateDirectory(data);
            var path=Path.Combine(data,"settings.json");var tmp=path+".tmp";
            var json=JsonSerializer.Serialize(prefs,new JsonSerializerOptions{WriteIndented=true});
            if(File.Exists(path)&&File.ReadAllText(path)==json)return;
            File.WriteAllText(tmp,json);
            if(File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
            status.Text="設定保存済み（UserData）";
        } catch(Exception ex){status.Text="設定の保存に失敗しました："+ex.Message;}
    }
}
