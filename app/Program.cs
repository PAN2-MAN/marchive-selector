using System;
using System.IO;
using System.Text.Json;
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
}
public class MainWindow : Window
{
    readonly string data = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, "UserData");
    readonly Preferences prefs;
    readonly TextBlock status = new() { Text = "基礎画面テスト：ファイル操作は未実装", Margin = new Thickness(8) };
    readonly Grid panes = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    bool ready;
    public MainWindow()
    {
        Title = "マーカイブ選別ツール - 基礎画面テスト";
        MinWidth = 720; MinHeight = 420;
        string? error = null;
        try { prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(data,"settings.json"))) ?? new(); }
        catch(FileNotFoundException) { prefs = new(); }
        catch(DirectoryNotFoundException) { prefs = new(); }
        catch(Exception ex) { prefs = new(); error = "設定の読み込みに失敗しました：" + ex.Message; }
        Width = Math.Clamp(prefs.Width,720,4000); Height = Math.Clamp(prefs.Height,420,3000);
        if(prefs.X is int x && prefs.Y is int y) Position = new PixelPoint(x,y);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        var top = new DockPanel { Margin = new Thickness(8) };
        var settings = new Button { Content = "環境設定" };
        DockPanel.SetDock(settings,Dock.Right); top.Children.Add(settings);
        top.Children.Add(new TextBlock { Text = "マーカイブ選別ツール", FontSize = 20, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(top);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8,0,8,8) };
        foreach(var label in new[]{"前日","日付未選択","カレンダー","翌日","初期 0","現在 0","移動 0","選択 0","選択解除","取り消し"})
            bar.Children.Add(new Button { Content = label, IsEnabled = false });
        Grid.SetRow(bar,1); root.Children.Add(bar);
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(prefs.Left,120,1200)), MinWidth=120 });
        panes.ColumnDefinitions.Add(new ColumnDefinition(5,GridUnitType.Pixel));
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(prefs.Center,160,1800)), MinWidth=160 });
        panes.ColumnDefinitions.Add(new ColumnDefinition(5,GridUnitType.Pixel));
        panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star), MinWidth=180 });
        var left = new DockPanel();
        var trash = new Button { Content="ごみ箱", IsEnabled=false, HorizontalAlignment=HorizontalAlignment.Stretch, Margin=new Thickness(8) };
        DockPanel.SetDock(trash,Dock.Bottom); left.Children.Add(trash);
        left.Children.Add(new TextBlock { Text="分類先未登録", Margin=new Thickness(12), Foreground=Brushes.Gray });
        AddPane(left,0);
        AddPane(new TextBlock { Text="メディア一覧（未実装）", HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center, Foreground=Brushes.Gray },2);
        AddPane(new TextBlock { Text="プレビュー（未実装）", HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center, Foreground=Brushes.Gray },4);
        foreach(int col in new[]{1,3}) {
            var splitter = new GridSplitter { ResizeDirection=GridResizeDirection.Columns, ResizeBehavior=GridResizeBehavior.PreviousAndNext, HorizontalAlignment=HorizontalAlignment.Stretch, VerticalAlignment=VerticalAlignment.Stretch, Background=Brushes.DimGray };
            Grid.SetColumn(splitter,col); panes.Children.Add(splitter);
            splitter.PointerReleased += (_,_)=>Schedule();
        }
        Grid.SetRow(panes,2); root.Children.Add(panes);
        Grid.SetRow(status,3); root.Children.Add(status); Content=root;
        if(error!=null) status.Text=error;
        settings.Click += async (_,_) => {
            var dialog = new Window { Title="環境設定", Width=600, Height=260, CanResize=false, WindowStartupLocation=WindowStartupLocation.CenterOwner };
            var source = new TextBlock { Text=string.IsNullOrEmpty(prefs.Source)?"未登録":prefs.Source, TextWrapping=TextWrapping.Wrap };
            string pending=prefs.Source;
            var choose=new Button {Content="分類元フォルダを選択"};
            choose.Click += async (_,_)=> {
                try { var folders=await dialog.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions {Title="分類元フォルダを選択",AllowMultiple=false});
                    if(folders.Count>0 && folders[0].TryGetLocalPath() is string path) {pending=path;source.Text=path;}
                } catch(Exception ex){source.Text="選択に失敗しました："+ex.Message;}
            };
            var columns=new ComboBox {ItemsSource=new[]{1,2,3,4,5},SelectedIndex=Math.Clamp(prefs.Columns,1,5)-1};
            var save=new Button {Content="保存"}; var cancel=new Button {Content="キャンセル"};
            save.Click+=(_,_)=>{prefs.Source=pending;prefs.Columns=columns.SelectedIndex+1;Save();dialog.Close();};
            cancel.Click+=(_,_)=>dialog.Close();
            dialog.Content=new StackPanel {Margin=new Thickness(16),Spacing=10,Children={new TextBlock{Text="分類元"},source,choose,new TextBlock{Text="一覧の列数（次工程で反映）"},columns,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={save,cancel}}}};
            await dialog.ShowDialog(this);
        };
        timer.Tick+=(_,_)=>{timer.Stop();Save();};
        Opened+=(_,_)=>ready=true;
        PositionChanged+=(_,_)=>Schedule();
        SizeChanged+=(_,_)=>Schedule();
        Closing+=(_,_)=>{timer.Stop();Save();};
    }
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
