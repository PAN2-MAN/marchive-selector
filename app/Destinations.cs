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
}
public partial class MainWindow {
    readonly WrapPanel destinationGrid=new(){Margin=new Thickness(4)};
    readonly List<Bitmap> destinationBitmaps=new();
    static string DestinationName(string path){
        var name=Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return string.IsNullOrEmpty(name)?path:name;
    }
    string IconPath(string name)=>Path.Combine(data,"Icons",Path.GetFileName(name));
    Control BuildDestinations(){
        var dock=new DockPanel();
        var manage=new Button{Content="分類先管理",HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(4)};
        manage.Click+=async (_,_)=>await ManageDestinations();
        DockPanel.SetDock(manage,Dock.Top);dock.Children.Add(manage);
        var trash=new Button{Content="ごみ箱",IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(8)};
        DockPanel.SetDock(trash,Dock.Bottom);dock.Children.Add(trash);
        dock.Children.Add(new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,Content=destinationGrid});
        RefreshDestinations();return dock;
    }
    void RefreshDestinations(){
        destinationGrid.Children.Clear();
        foreach(var b in destinationBitmaps)b.Dispose();destinationBitmaps.Clear();
        int size=prefs.IconSize is 32 or 64 or 128?prefs.IconSize:64;
        foreach(var d in prefs.Destinations){
            bool exists=Directory.Exists(d.Path);
            Control child=new TextBlock{Text=DestinationName(d.Path),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,FontSize=12};
            if(!string.IsNullOrEmpty(d.Icon)){
                try{using var stream=File.OpenRead(IconPath(d.Icon));var b=Bitmap.DecodeToWidth(stream,256);destinationBitmaps.Add(b);child=new Image{Source=b,Stretch=Stretch.Uniform};}catch{}
            }
            var tile=new Border{Width=size,Height=size,Margin=new Thickness(2),Background=Brushes.DimGray,Child=child,Opacity=exists?1:0.4,BorderThickness=new Thickness(1),BorderBrush=exists?Brushes.Gray:Brushes.OrangeRed,ClipToBounds=true};
            ToolTip.SetTip(tile,DestinationName(d.Path)+(exists?"":"（フォルダが見つかりません）"));
            destinationGrid.Children.Add(tile);
        }
        if(prefs.Destinations.Count==0)destinationGrid.Children.Add(new TextBlock{Text="分類先未登録",Foreground=Brushes.Gray,Margin=new Thickness(8)});
    }
    async System.Threading.Tasks.Task ManageDestinations(){
        var dialog=new Window{Title="分類先管理",Width=760,Height=520,MinWidth=500,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var list=new ListBox();
        var message=new TextBlock{TextWrapping=TextWrapping.Wrap};
        void Refresh(int index){
            list.ItemsSource=prefs.Destinations.Select(d=>DestinationName(d.Path)+"　"+d.Path+(Directory.Exists(d.Path)?"":"　［未接続］")+(string.IsNullOrEmpty(d.Icon)?"":"　［アイコン登録済］")).ToArray();
            list.SelectedIndex=index>=0&&index<prefs.Destinations.Count?index:-1;
            RefreshDestinations();
        }
        void Changed(int index){Save();Refresh(index);}
        async System.Threading.Tasks.Task PickFolder(bool replace){
            int i=list.SelectedIndex;if(replace&&i<0)return;
            try{
                var result=await dialog.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions{Title="分類先フォルダを選択",AllowMultiple=false});
                if(result.Count==0||result[0].TryGetLocalPath() is not string p)return;
                p=Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
                if(prefs.Destinations.Where((d,j)=>!replace||j!=i).Any(d=>string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(d.Path)),p,StringComparison.OrdinalIgnoreCase))){message.Text="既に登録されているフォルダです";return;}
                if(replace)prefs.Destinations[i].Path=p;else{prefs.Destinations.Add(new Destination{Path=p});i=prefs.Destinations.Count-1;}
                message.Text="登録しました";Changed(i);
            }catch(Exception ex){message.Text="登録に失敗しました："+ex.Message;}
        }
        Button Action(string name,Action action){var b=new Button{Content=name};b.Click+=(_,_)=>action();return b;}
        var add=new Button{Content="追加"};add.Click+=async (_,_)=>await PickFolder(false);
        var change=new Button{Content="フォルダ変更"};change.Click+=async (_,_)=>await PickFolder(true);
        var icon=new Button{Content="アイコン登録・変更"};
        icon.Click+=async (_,_)=>{
            int i=list.SelectedIndex;if(i<0)return;
            try{
                var result=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{Title="アイコン画像を選択",AllowMultiple=false,FileTypeFilter=new[]{new FilePickerFileType("画像"){Patterns=new[]{"*.png","*.jpg","*.jpeg","*.webp","*.bmp","*.gif"}}}});
                if(result.Count==0||result[0].TryGetLocalPath() is not string p)return;
                using(var stream=File.OpenRead(p))using(var b=new Bitmap(stream)){}
                Directory.CreateDirectory(Path.Combine(data,"Icons"));
                string name=Guid.NewGuid().ToString("N")+Path.GetExtension(p);
                File.Copy(p,IconPath(name),false);prefs.Destinations[i].Icon=name;Changed(i);message.Text="アイコンを登録しました";
            }catch(Exception ex){message.Text="アイコン登録に失敗しました："+ex.Message;}
        };
        var controls=new WrapPanel{Children={add,change,Action("登録解除",()=>{int i=list.SelectedIndex;if(i<0)return;prefs.Destinations.RemoveAt(i);Changed(Math.Min(i,prefs.Destinations.Count-1));}),Action("上へ",()=>{int i=list.SelectedIndex;if(i<=0)return;(prefs.Destinations[i-1],prefs.Destinations[i])=(prefs.Destinations[i],prefs.Destinations[i-1]);Changed(i-1);}),Action("下へ",()=>{int i=list.SelectedIndex;if(i<0||i>=prefs.Destinations.Count-1)return;(prefs.Destinations[i+1],prefs.Destinations[i])=(prefs.Destinations[i],prefs.Destinations[i+1]);Changed(i+1);}),icon,Action("アイコン解除",()=>{int i=list.SelectedIndex;if(i<0)return;prefs.Destinations[i].Icon="";Changed(i);})}};
        var sizes=new ComboBox{ItemsSource=new[]{32,64,128},SelectedItem=prefs.IconSize};
        sizes.SelectionChanged+=(_,_)=>{if(sizes.SelectedItem is int n){prefs.IconSize=n;Changed(list.SelectedIndex);}};
        var bottom=new StackPanel{Spacing=8,Children={controls,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={new TextBlock{Text="アイコンサイズ"},sizes}},message,Action("閉じる",()=>dialog.Close())}};
        var root=new DockPanel{Margin=new Thickness(12)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);root.Children.Add(list);dialog.Content=root;
        Refresh(-1);await dialog.ShowDialog(this);
    }
}
