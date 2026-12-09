using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;

public partial class MainWindow
{
    MenuItem FileAction(string title,Func<Task> action)
    {
        var item=new MenuItem{Header=title};
        item.Click+=async (_,_)=>{
            try{await action();}
            catch(Exception ex){await ShowFileActionError(title,ex.Message);}
        };
        return item;
    }
    Task ShowInExplorer(string path)
    {
        if(!File.Exists(path))throw new FileNotFoundException("ファイルが見つかりません",path);
        var start=new ProcessStartInfo("explorer.exe"){Arguments="/select,\""+path+"\"",UseShellExecute=true};
        Process.Start(start);
        return Task.CompletedTask;
    }
    Task OpenInDefaultApp(string path)
    {
        if(!File.Exists(path))throw new FileNotFoundException("ファイルが見つかりません",path);
        Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        return Task.CompletedTask;
    }
    async Task CopyText(string value)
    {
        var clipboard=TopLevel.GetTopLevel(this)?.Clipboard;
        if(clipboard==null)throw new InvalidOperationException("クリップボードを利用できません");
        await clipboard.SetTextAsync(value);
    }
    async Task ReportUnreadableMedia(string path,string kind)
    {
        if(!File.Exists(path))
        {
            await ShowFileActionError("メディアを開けません",kind+"が見つからないか、アクセスできません。");
            return;
        }
        await ShowFileActionError("メディアを開けません",kind+"を読み込めませんでした。形式が未対応か、ファイルが破損している可能性があります。エクスプローラーでファイルを選択します。");
        try{await ShowInExplorer(path);}
        catch(Exception ex){await ShowFileActionError("エクスプローラーで表示",ex.Message);}
    }
    async Task ShowFileInformation(string path)
    {
        var file=new FileInfo(path);
        if(!file.Exists)throw new FileNotFoundException("ファイルが見つかりません",path);
        string info=$"名前：{file.Name}\n保存場所：{file.DirectoryName}\n容量：{file.Length:N0} バイト\n形式：{file.Extension}";
        string ext=file.Extension;
        if(images.Contains(ext))
        {
            try
            {
                using var bitmap=await Task.Run(()=>new Bitmap(path));
                info+=$"\n解像度：{bitmap.PixelSize.Width} × {bitmap.PixelSize.Height}";
            }
            catch{info+="\n解像度：取得できません";}
        }
        else if(videos.Contains(ext))
        {
            try
            {
                var result=await VideoThumbnail(path,CancellationToken.None,Math.Clamp(prefs.VideoThumbnailPercent,0,100));
                result.Bitmap.Dispose();
                info+="\n動画時間："+(result.Duration>0?TimeSpan.FromMilliseconds(result.Duration).ToString(@"hh\:mm\:ss"):"取得できません");
            }
            catch{info+="\n動画時間：取得できません";}
        }
        var dialog=new Window{Title="ファイル情報",Width=560,Height=300,MinWidth=420,MinHeight=220,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var close=new Button{Content="閉じる",HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>dialog.Close();
        dialog.Content=new StackPanel{Margin=new Avalonia.Thickness(16),Spacing=12,Children={
            new TextBlock{Text=info,TextWrapping=Avalonia.Media.TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Top},
            close
        }};
        await dialog.ShowDialog(this);
    }
    async Task ShowFileActionError(string action,string reason)
    {
        var dialog=new Window{Title=action,Width=500,Height=200,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var close=new Button{Content="閉じる",HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>dialog.Close();
        dialog.Content=new StackPanel{Margin=new Avalonia.Thickness(16),Spacing=12,Children={
            new TextBlock{Text="操作に失敗しました："+reason,TextWrapping=Avalonia.Media.TextWrapping.Wrap},
            close
        }};
        await dialog.ShowDialog(this);
    }
}
