using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

public partial class MainWindow
{
    readonly ScrollViewer mediaScroll = new() { HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    readonly Button previous = new(){Content="前日"}, next = new(){Content="翌日"}, reload = new(){Content="再読込"};
    readonly CalendarDatePicker calendar = new();
    readonly TextBlock counts = new(){Text="初期 0　現在 0　移動 0　選択 0",VerticalAlignment=VerticalAlignment.Center};
    List<(DateTime Date,string Path)> dates = new();
    int current=-1;
    bool settingDate;
    CancellationTokenSource? loadCancel;
    int scanVersion;
    int reloadMovedCount;
    bool scanningDates;
    readonly List<Bitmap> bitmaps=new();
    readonly Dictionary<string,(long Length,long Modified,Bitmap Bitmap,long Duration)> thumbnails=new(StringComparer.OrdinalIgnoreCase);
    void ClearThumbnails(){foreach(var entry in thumbnails.Values)entry.Bitmap.Dispose();thumbnails.Clear();}
    static readonly HashSet<string> images=new(StringComparer.OrdinalIgnoreCase){".jpg",".jpeg",".jfif",".png",".gif",".webp",".bmp",".tif",".tiff",".heic",".heif",".avif"};
    static readonly HashSet<string> videos=new(StringComparer.OrdinalIgnoreCase){".mp4",".mov",".webm",".avi",".mkv",".m4v",".wmv",".mpeg",".mpg"};
    void BuildDateBar(StackPanel bar){
        mediaScroll.AddHandler(Avalonia.Input.InputElement.PointerWheelChangedEvent,(_,e)=>{manualScrollVersion++;if(prefs.ScrollPercent==100)return;var offset=mediaScroll.Offset;mediaScroll.Offset=new Vector(offset.X,Math.Clamp(offset.Y-e.Delta.Y*48*Math.Clamp(prefs.ScrollPercent,25,500)/100.0,0,Math.Max(0,mediaScroll.Extent.Height-mediaScroll.Viewport.Height)));e.Handled=true;},Avalonia.Interactivity.RoutingStrategies.Tunnel);
        mediaScroll.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent,(_,e)=>{if(e.Source is Avalonia.Visual v){for(var node=v;node!=null;node=Avalonia.VisualTree.VisualExtensions.GetVisualParent(node)){if(node is Avalonia.Controls.Primitives.ScrollBar){manualScrollVersion++;break;}}}},Avalonia.Interactivity.RoutingStrategies.Tunnel);
        mediaScroll.AddHandler(Avalonia.Input.InputElement.KeyDownEvent,(_,e)=>{if(e.Key is Avalonia.Input.Key.Up or Avalonia.Input.Key.Down or Avalonia.Input.Key.PageUp or Avalonia.Input.Key.PageDown or Avalonia.Input.Key.Home or Avalonia.Input.Key.End)manualScrollVersion++;},Avalonia.Interactivity.RoutingStrategies.Tunnel);
        bar.Children.Add(previous);bar.Children.Add(calendar);bar.Children.Add(next);bar.Children.Add(reload);bar.Children.Add(counts);
        bar.Children.Add(clearSelection);clearSelection.Click+=(_,_)=>{ForgetClick();selected.Clear();anchor=-1;UpdateSelection();};bar.Children.Add(undoButton);undoButton.Click+=(_,_)=>UndoLast();
        previous.Click+=(_,_)=>ShowDate(current-1);next.Click+=(_,_)=>ShowDate(current+1);reload.Click+=(_,_)=>ReloadDates(true);
        calendar.SelectedDateChanged+=(_,_)=>{
            if(moveBusy||settingDate||calendar.SelectedDate is not DateTime d)return;
            int i=dates.FindIndex(x=>x.Date==d.Date);
            if(i>=0)ShowDate(i);else {status.Text="指定日の日付フォルダはありません";UpdateDateBar();}
        };
        UpdateDateBar();
    }
    void UpdateDateBar(){
        previous.IsEnabled=current>0;next.IsEnabled=current>=0&&current<dates.Count-1;
        settingDate=true;calendar.SelectedDate=current>=0&&current<dates.Count?dates[current].Date:null;settingDate=false;UpdateUndo();
    }
    static bool IsLink(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0;
    async void ReloadDates(bool preserve=false){
        if(moveBusy)return;
        var saved=preserve&&current>=0&&current<dates.Count?CaptureReloadState():null;
        int version=++scanVersion;loadCancel?.Cancel();string source=prefs.Source;
        scanningDates=true;reload.IsEnabled=false;dates.Clear();current=-1;ClearMedia(saved!=null);UpdateDateBar();
        if(string.IsNullOrEmpty(source)){scanningDates=false;reload.IsEnabled=true;dates.Clear();current=-1;ClearMedia();UpdateDateBar();status.Text="環境設定で分類元を登録してください";return;}
        status.Text="日付フォルダを確認中";
        try{
            var found=await Task.Run(()=>{
                var result=new List<(DateTime Date,string Path)>();
                if(!Directory.Exists(source))throw new DirectoryNotFoundException("分類元が見つかりません");
                foreach(var y in Directory.EnumerateDirectories(source)){
                    string ys=Path.GetFileName(y);if(ys.Length!=4||!int.TryParse(ys,out _)||IsLink(y))continue;
                    foreach(var m in Directory.EnumerateDirectories(y)){
                        string ms=Path.GetFileName(m);if(ms.Length!=2||!int.TryParse(ms,out _)||IsLink(m))continue;
                        foreach(var d in Directory.EnumerateDirectories(m)){
                            string ds=Path.GetFileName(d);if(ds.Length!=2||IsLink(d))continue;
                            if(DateTime.TryParseExact(ys+ms+ds,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))result.Add((date,d));
                        }
                    }
                }
                return result.OrderBy(x=>x.Date).ToList();
            });
            if(version!=scanVersion)return;
            dates=found;
            scanningDates=false;reload.IsEnabled=true;
            if(dates.Count==0){current=-1;ClearMedia();UpdateDateBar();status.Text="日付フォルダがありません";return;}
            int i=dates.FindIndex(x=>x.Date.ToString("yyyyMMdd",CultureInfo.InvariantCulture)==prefs.Date);
            ShowDate(i<0?0:i,saved);
        }catch(Exception ex){if(version==scanVersion){ClearThumbnails();status.Text="日付フォルダの確認に失敗しました："+ex.Message;}}finally{if(version==scanVersion){scanningDates=false;reload.IsEnabled=true;UpdateUndo();}}
    }
    sealed record ReloadState(string Day,HashSet<string> Selected,string? Anchor,string? Preview,double Offset,long ScrollVersion,int Moved,PreviewRestore? PreviewState,string? ScrollPath,double ScrollY);
    (string? Path,double Y) CaptureScrollAnchor(){for(int i=0;i<cells.Count;i++){if(removed.Contains(i))continue;var frame=cells[i].Frame;var point=frame.TranslatePoint(new Point(0,0),mediaScroll);if(point is Point p&&p.Y+frame.Bounds.Height>0&&p.Y<mediaScroll.Viewport.Height)return(cellPaths[i],p.Y);}return(null,0);}
    ReloadState CaptureReloadState(){var scroll=CaptureScrollAnchor();return new(dates[current].Path,new HashSet<string>(selected.Where(i=>i>=0&&i<cellPaths.Count).Select(i=>cellPaths[i]),StringComparer.OrdinalIgnoreCase),anchor>=0&&anchor<cellPaths.Count?cellPaths[anchor]:null,previewPath,mediaScroll.Offset.Y,manualScrollVersion,reloadMovedCount+removed.Count,previewPath!=null?CapturePreview():null,scroll.Path,scroll.Y);}
    void ClearMedia(bool retainThumbnails=false){
        reloadMovedCount=0;ResetSelection();mediaScroll.Content=null;bitmaps.Clear();if(!retainThumbnails)ClearThumbnails();
        counts.Text="初期 0　現在 0　移動 0　選択 0";
    }
    async void ShowDate(int index,ReloadState? saved=null){
        if(moveBusy||scanningDates||index<0||index>=dates.Count)return;
        loadCancel?.Cancel();var cts=new CancellationTokenSource();loadCancel=cts;var token=cts.Token;
        current=index;var day=dates[index];if(saved!=null&&!StringComparer.OrdinalIgnoreCase.Equals(saved.Day,day.Path))saved=null;prefs.Date=day.Date.ToString("yyyyMMdd",CultureInfo.InvariantCulture);Schedule();UpdateDateBar();ClearMedia(saved!=null);reloadMovedCount=saved?.Moved??0;
        status.Text="メディア一覧を読み込み中";
        try{
            var files=await Task.Run(()=>Directory.EnumerateFiles(day.Path).Where(p=>images.Contains(Path.GetExtension(p))||videos.Contains(Path.GetExtension(p))).OrderBy(p=>Path.GetFileName(p),StringComparer.OrdinalIgnoreCase).ToArray(),token);
            if(token.IsCancellationRequested)return;
            foreach(var stale in thumbnails.Keys.Where(p=>!files.Contains(p,StringComparer.OrdinalIgnoreCase)).ToArray()){thumbnails[stale].Bitmap.Dispose();thumbnails.Remove(stale);}
            counts.Text=$"初期 {files.Length}　現在 {files.Length}　移動 0　選択 0";
            var rows=new StackPanel{Spacing=4,Margin=new Thickness(4)};
            mediaScroll.Content=rows;mediaScroll.Offset=new Vector(0,0);
            int columns=Math.Clamp(prefs.Columns,1,5);
            var pending=new List<(string Path,Image Image,TextBlock Label)>();
            for(int i=0;i<files.Length;i+=columns){
                var row=new Grid();
                for(int c=0;c<columns;c++)row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                for(int c=0;c<columns&&i+c<files.Length;c++){
                    string path=files[i+c];var label=new TextBlock{Text=Path.GetFileName(path),TextWrapping=TextWrapping.Wrap,FontSize=12};
                    var image=new Image{Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Stretch};
                    var cell=new StackPanel{Margin=new Thickness(2),Children={image,label}};
                    var frame=Selectable(cell,i+c,path);Grid.SetColumn(frame,c);row.Children.Add(frame);
                    if(videos.Contains(Path.GetExtension(path)))label.Text="▶ 動画\n"+label.Text;
                    pending.Add((path,image,label));
                }
                rows.Children.Add(row);
            }
            if(saved!=null){var restored=ReloadSelection.Restore(cellPaths,saved.Selected,saved.Anchor,saved.Preview);selected.UnionWith(restored.Selected);anchor=restored.Anchor;if(restored.Preview!=null)OpenPreview(restored.Preview,saved.PreviewState);}
            UpdateSelection();status.Text=$"{files.Length}件：画像サムネイル生成中";
            foreach(var item in pending){
                if(token.IsCancellationRequested)return;
                Bitmap? bitmap=null;
                try{
                    bool isVideo=videos.Contains(Path.GetExtension(item.Path));long duration=0;
                    var info=new FileInfo(item.Path);long length=info.Length,modified=info.LastWriteTimeUtc.Ticks;
                    if(thumbnails.TryGetValue(item.Path,out var cached)&&ReloadSelection.SameThumbnail(cached.Length,cached.Modified,length,modified)){bitmap=cached.Bitmap;duration=cached.Duration;}
                    else {if(thumbnails.Remove(item.Path,out var old))old.Bitmap.Dispose();
                    if(isVideo){var result=await VideoThumbnail(item.Path,token);bitmap=result.Bitmap;duration=result.Duration;}
                    else bitmap=await Task.Run(()=>{using var stream=new FileStream(item.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);return Bitmap.DecodeToWidth(stream,1024);},token);
                    if(token.IsCancellationRequested){bitmap.Dispose();return;}
                    if(!File.Exists(item.Path)){bitmap.Dispose();continue;}
                    thumbnails[item.Path]=(length,modified,bitmap,duration);}
                    if(token.IsCancellationRequested)return;
                    bitmaps.Add(bitmap);item.Image.Source=bitmap;item.Label.IsVisible=isVideo;if(isVideo)item.Label.Text="▶ "+(duration>0?TimeSpan.FromMilliseconds(duration).ToString(@"hh\:mm\:ss"):"時間不明");
                }catch(OperationCanceledException){return;}
                catch{if(!token.IsCancellationRequested)item.Label.Text="メディアを読み込めません\n"+Path.GetFileName(item.Path);}
            }
            if(saved!=null&&!token.IsCancellationRequested&&saved.ScrollVersion==manualScrollVersion){var restore=saved;Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(!token.IsCancellationRequested&&restore.ScrollVersion==manualScrollVersion&&ReferenceEquals(mediaScroll.Content,rows)){double target=restore.Offset;int index=cellPaths.FindIndex(p=>StringComparer.OrdinalIgnoreCase.Equals(p,restore.ScrollPath));if(index>=0&&!removed.Contains(index)&&cells[index].Frame.TranslatePoint(new Point(0,0),mediaScroll) is Point point)target=mediaScroll.Offset.Y+point.Y-restore.ScrollY;mediaScroll.Offset=new Vector(0,Math.Clamp(target,0,Math.Max(0,mediaScroll.Extent.Height-mediaScroll.Viewport.Height)));}},Avalonia.Threading.DispatcherPriority.Background);}
            if(!token.IsCancellationRequested&&!moveBusy)status.Text=$"{files.Length-removed.Count}件：一覧表示完了";
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!token.IsCancellationRequested)status.Text="一覧の読み込みに失敗しました："+ex.Message;}
    }
}
