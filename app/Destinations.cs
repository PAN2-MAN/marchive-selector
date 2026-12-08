using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

public class Destination {
    public string Path {get;set;}="";
    public string Icon {get;set;}="";
    public bool Separator {get;set;}
}
public partial class MainWindow {
    readonly StackPanel destinationGrid=new(){Margin=new Thickness(4)};
    readonly Dictionary<string,(Border Tile,TextBlock Count)> destinationTiles=new(StringComparer.OrdinalIgnoreCase);
    int destinationVersion;
    bool checkingAvailability;
    async void CheckDestinationAvailability(){if(checkingAvailability||moveBusy)return;checkingAvailability=true;try{var keys=destinationTiles.Keys.ToArray();var states=await System.Threading.Tasks.Task.Run(()=>keys.Select(p=>(Path:p,Exists:Directory.Exists(p))).ToArray());if(states.Any(x=>destinationTiles.TryGetValue(x.Path,out var t)&&(t.Tile.Opacity==1)!=x.Exists))RefreshDestinations();}finally{checkingAvailability=false;}}
    void UpdateDestinationHighlight(){foreach(var entry in destinationTiles){var (tile,count)=entry.Value;bool on=entry.Key==lastDestination&&tile.Opacity==1;tile.BorderBrush=tile.Opacity<1?Brushes.OrangeRed:on?Brushes.LimeGreen:Brushes.Gray;tile.BorderThickness=new Thickness(on?3:1);count.Text="+"+lastMoveCount;count.IsVisible=on;}}
    readonly List<Bitmap> destinationBitmaps=new();
    static string DestinationName(string path){
        var name=Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return string.IsNullOrEmpty(name)?path:name;
    }
    string IconPath(string name)=>Path.Combine(data,"Icons",Path.GetFileName(name));
    Control BuildDestinations(){
        var dock=new DockPanel();
        var trash=new Button{Content="ごみ箱",Height=64,IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(8)};
        DockPanel.SetDock(trash,Dock.Bottom);dock.Children.Add(trash);
        dock.Children.Add(new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,Content=destinationGrid});
        RefreshDestinations();return dock;
    }
    async void RefreshDestinations(){
        int version=++destinationVersion;
        var snapshot=prefs.Destinations.Select(d=>(d.Path,d.Icon,d.Separator)).ToArray();
        var loaded=await System.Threading.Tasks.Task.Run(()=>snapshot.Select(d=>{Bitmap? b=null;bool exists=!d.Separator&&Directory.Exists(d.Path);if(!d.Separator&&!string.IsNullOrEmpty(d.Icon)){try{using var stream=File.OpenRead(IconPath(d.Icon));b=Bitmap.DecodeToWidth(stream,256);}catch{}}return (d.Path,d.Separator,Exists:exists,Bitmap:b);}).ToArray());
        if(version!=destinationVersion){foreach(var d in loaded)d.Bitmap?.Dispose();return;}
        destinationTiles.Clear();
        destinationGrid.Children.Clear();
        foreach(var b in destinationBitmaps)b.Dispose();destinationBitmaps.Clear();
        int size=prefs.IconSize is 32 or 64 or 128?prefs.IconSize:64;
        var group=new WrapPanel();destinationGrid.Children.Add(group);
        foreach(var d in loaded){
            if(d.Separator){destinationGrid.Children.Add(new Border{Height=2,Background=Brushes.Gray,Margin=new Thickness(2,6)});group=new WrapPanel();destinationGrid.Children.Add(group);continue;}
            bool exists=d.Exists;
            Control child=new TextBlock{Text=DestinationName(d.Path),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,FontSize=12};
            if(d.Bitmap is Bitmap bitmap){destinationBitmaps.Add(bitmap);child=new Image{Source=bitmap,Stretch=Stretch.Uniform};}
            var count=new TextBlock{Background=Brushes.DarkGreen,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,IsVisible=false,IsHitTestVisible=false};
            child=new Grid{Children={child,count}};
            var tile=new Border{Width=size,Height=size,Margin=new Thickness(2),Background=Brushes.DimGray,Child=child,Opacity=exists?1:0.4,BorderThickness=new Thickness(1),BorderBrush=exists?Brushes.Gray:Brushes.OrangeRed,ClipToBounds=true};
            ToolTip.SetTip(tile,DestinationName(d.Path)+(exists?"":"（フォルダが見つかりません）"));
            destinationTiles[d.Path]=(tile,count);
            WireDrop(tile,d.Path,exists);group.Children.Add(tile);
        }
        UpdateDestinationHighlight();
        if(prefs.Destinations.Count==0)destinationGrid.Children.Add(new TextBlock{Text="分類先未登録",Foreground=Brushes.Gray,Margin=new Thickness(8)});
    }
    async System.Threading.Tasks.Task ManageDestinations(Window owner){
        var dialog=new Window{Title="分類先管理",Width=760,Height=520,MinWidth=500,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var list=new ListBox();
        var message=new TextBlock{TextWrapping=TextWrapping.Wrap};
        void Refresh(int index){
            list.ItemsSource=prefs.Destinations.Select(d=>d.Separator?"──────── 境界線 ────────":DestinationName(d.Path)+"　"+d.Path+(Directory.Exists(d.Path)?"":"　［未接続］")+(string.IsNullOrEmpty(d.Icon)?"":"　［アイコン登録済］")).ToArray();
            list.SelectedIndex=index>=0&&index<prefs.Destinations.Count?index:-1;
            RefreshDestinations();
        }
        void Changed(int index){Save();Refresh(index);}
        async System.Threading.Tasks.Task PickFolder(bool replace){
            int i=list.SelectedIndex;if(replace&&(i<0||prefs.Destinations[i].Separator))return;
            try{
                var result=await dialog.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions{Title="分類先フォルダを選択",AllowMultiple=false});
                if(result.Count==0||result[0].TryGetLocalPath() is not string p)return;
                p=Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
                if(prefs.Destinations.Where((d,j)=>!d.Separator&&(!replace||j!=i)).Any(d=>string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(d.Path)),p,StringComparison.OrdinalIgnoreCase))){message.Text="既に登録されているフォルダです";return;}
                if(replace)prefs.Destinations[i].Path=p;else{prefs.Destinations.Add(new Destination{Path=p});i=prefs.Destinations.Count-1;}
                message.Text="登録しました";Changed(i);
            }catch(Exception ex){message.Text="登録に失敗しました："+ex.Message;}
        }
        Button Action(string name,Action action){var b=new Button{Content=name};b.Click+=(_,_)=>action();return b;}
        var add=new Button{Content="追加"};add.Click+=async (_,_)=>await PickFolder(false);
        var change=new Button{Content="フォルダ変更"};change.Click+=async (_,_)=>await PickFolder(true);
        var icon=new Button{Content="アイコン登録・変更"};
        icon.Click+=async (_,_)=>{
            int i=list.SelectedIndex;if(i<0||prefs.Destinations[i].Separator)return;
            try{
                Directory.CreateDirectory(Path.Combine(data,"Icons"));
                var start=await dialog.StorageProvider.TryGetFolderFromPathAsync(new Uri(Path.Combine(data,"Icons")));
                var result=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{SuggestedStartLocation=start,Title="Iconsフォルダ内の画像を選択",AllowMultiple=false,FileTypeFilter=new[]{new FilePickerFileType("画像"){Patterns=new[]{"*.png","*.jpg","*.jpeg","*.webp","*.bmp","*.gif"}}}});
                if(result.Count==0||result[0].TryGetLocalPath() is not string p)return;
                using(var stream=File.OpenRead(p))using(var b=new Bitmap(stream)){}
                if(!string.Equals(Path.GetDirectoryName(Path.GetFullPath(p)),Path.Combine(data,"Icons"),StringComparison.OrdinalIgnoreCase)){message.Text="Iconsフォルダ直下に画像を置いてください";return;}
                prefs.Destinations[i].Icon=Path.GetFileName(p);Changed(i);message.Text="アイコンを登録しました";
            }catch(Exception ex){message.Text="アイコン登録に失敗しました："+ex.Message;}
        };
        var controls=new WrapPanel{Children={add,Action("境界線追加",()=>{int i=list.SelectedIndex+1;if(i==0)i=prefs.Destinations.Count;prefs.Destinations.Insert(i,new Destination{Separator=true});Changed(i);}),change,Action("登録解除",()=>{int i=list.SelectedIndex;if(i<0)return;prefs.Destinations.RemoveAt(i);Changed(Math.Min(i,prefs.Destinations.Count-1));}),Action("上へ",()=>{int i=list.SelectedIndex;if(i<=0)return;(prefs.Destinations[i-1],prefs.Destinations[i])=(prefs.Destinations[i],prefs.Destinations[i-1]);Changed(i-1);}),Action("下へ",()=>{int i=list.SelectedIndex;if(i<0||i>=prefs.Destinations.Count-1)return;(prefs.Destinations[i+1],prefs.Destinations[i])=(prefs.Destinations[i],prefs.Destinations[i+1]);Changed(i+1);}),icon,Action("アイコン解除",()=>{int i=list.SelectedIndex;if(i<0)return;prefs.Destinations[i].Icon="";Changed(i);})}};
        var sizes=new ComboBox{ItemsSource=new[]{32,64,128},SelectedItem=prefs.IconSize};
        sizes.SelectionChanged+=(_,_)=>{if(sizes.SelectedItem is int n){prefs.IconSize=n;Changed(list.SelectedIndex);}};
        var openIcons=Action("アイコン保存フォルダを開く",()=>{try{var dir=Path.Combine(data,"Icons");Directory.CreateDirectory(dir);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir){UseShellExecute=true});}catch(Exception ex){message.Text=ex.Message;}});
        var bottom=new StackPanel{Spacing=8,Children={controls,openIcons,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={new TextBlock{Text="アイコンサイズ"},sizes}},message,Action("閉じる",()=>dialog.Close())}};
        var root=new DockPanel{Margin=new Thickness(12)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);root.Children.Add(list);dialog.Content=root;
        Refresh(-1);await dialog.ShowDialog(owner);
    }
}
