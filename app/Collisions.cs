using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

public partial class MainWindow {
    async Task<HashSet<int>> CompareCollisions(List<(int Index,string Source,string Target)> collisions){
        var accepted=new HashSet<int>();
        if(collisions.Count==0)return accepted;
        var dialog=new Window{Title="同名ファイルの比較",Width=900,Height=700,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var rows=new StackPanel{Spacing=12,Margin=new Thickness(8)};
        var bitmaps=new List<Bitmap>();
        var choices=new List<(int Index,CheckBox Left,CheckBox Right)>();
        var execute=new Button{Content="選択を実行",IsEnabled=false};
        void Update(){execute.IsEnabled=choices.Count==collisions.Count&&choices.All(c=>c.Left.IsChecked==true&&c.Right.IsChecked==true);}
        async Task<Control> Side(string path,CheckBox check){
            Bitmap? b=null;
            try{if(videos.Contains(Path.GetExtension(path)))b=(await VideoThumbnail(path,CancellationToken.None)).Bitmap;else b=await Task.Run(()=>{using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);return Bitmap.DecodeToWidth(stream,400);});}catch{}
            if(b!=null)bitmaps.Add(b);
            var image=new Image{Source=b,Height=180,Stretch=Stretch.Uniform};
            var preview=new Border{Background=Brushes.Transparent,Child=image};
            preview.PointerPressed+=(_,e)=>{if(e.GetCurrentPoint(preview).Properties.IsLeftButtonPressed){check.IsChecked=check.IsChecked!=true;e.Handled=true;}};
            return new StackPanel{Spacing=4,Children={check,preview,new TextBlock{Text=Path.GetFileName(path),TextWrapping=TextWrapping.Wrap},new TextBlock{Text=b==null?"プレビューなし":""}}};
        }
        foreach(var c in collisions){
            var left=new CheckBox{Content="既存ファイルを残す"};var right=new CheckBox{Content="移動元ファイルを残す"};
            choices.Add((c.Index,left,right));left.IsCheckedChanged+=(_,_)=>Update();right.IsCheckedChanged+=(_,_)=>Update();
            var grid=new Grid{ColumnDefinitions=new ColumnDefinitions("*,*")};
            var l=await Side(c.Target,left);var rr=await Side(c.Source,right);Grid.SetColumn(rr,1);grid.Children.Add(l);grid.Children.Add(rr);
            rows.Children.Add(new Border{BorderBrush=Brushes.Gray,BorderThickness=new Thickness(1),Padding=new Thickness(8),Child=grid});
        }
        var cancel=new Button{Content="キャンセル"};cancel.Click+=(_,_)=>dialog.Close();
        execute.Click+=(_,_)=>{foreach(var c in choices)accepted.Add(c.Index);dialog.Close();};
        var footer=new StackPanel{Spacing=6,Children={new TextBlock{Text="現在は両方を残す操作のみ有効です。片方をごみ箱へ移す操作は未対応です。",TextWrapping=TextWrapping.Wrap},new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={execute,cancel}}}};
        var dock=new DockPanel{Margin=new Thickness(8)};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(new ScrollViewer{Content=rows});dialog.Content=dock;
        try{await dialog.ShowDialog(this);}finally{foreach(var b in bitmaps)b.Dispose();}
        return accepted;
    }
}
