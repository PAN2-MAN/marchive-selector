using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

public partial class MainWindow
{
    readonly HashSet<int> selected=new();
    readonly List<(Border Frame,TextBlock Mark)> cells=new();
    readonly Button clearSelection=new(){Content="選択解除",IsEnabled=false};
    int anchor=-1;
    DispatcherTimer? clickTimer;
    [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
    void ResetSelection(){clickTimer?.Stop();selected.Clear();cells.Clear();anchor=-1;UpdateSelection();ClearPreview();}
    void UpdateSelection(){
        for(int i=0;i<cells.Count;i++){bool on=selected.Contains(i);cells[i].Frame.BorderBrush=on?Brushes.DodgerBlue:Brushes.Transparent;cells[i].Mark.IsVisible=on;}
        counts.Text=$"初期 {cells.Count}　現在 {cells.Count}　移動 0　選択 {selected.Count}";
        clearSelection.IsEnabled=selected.Count>0;
    }
    void CommitClick(int index,bool shift){
        if(index>=cells.Count)return;
        if(shift&&anchor>=0){for(int j=Math.Min(anchor,index);j<=Math.Max(anchor,index);j++)selected.Add(j);}
        else if(!selected.Add(index))selected.Remove(index);
        anchor=index;UpdateSelection();
    }
    Border Selectable(Control child,int index,string path){
        var mark=new TextBlock{Text="✓",Foreground=Brushes.White,Background=Brushes.DodgerBlue,FontSize=16,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,IsVisible=false,IsHitTestVisible=false};
        var grid=new Grid{Children={child,mark}};
        var frame=new Border{BorderThickness=new Thickness(6),BorderBrush=Brushes.Transparent,Background=Brushes.Transparent,Child=grid,VerticalAlignment=VerticalAlignment.Top};
        cells.Add((frame,mark));
        frame.PointerPressed+=(_,e)=>{
            if(!e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed)return;
            if(e.ClickCount==2){clickTimer?.Stop();OpenPreview(path);e.Handled=true;return;}
            if(e.ClickCount!=1)return;
            if(clickTimer?.IsEnabled==true){clickTimer.Stop();pendingClick?.Invoke();}
            bool shift=e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            pendingClick=()=>CommitClick(index,shift);
            clickTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(GetDoubleClickTime()+20)};
            clickTimer.Tick+=(_,_)=>{clickTimer.Stop();pendingClick?.Invoke();pendingClick=null;};
            clickTimer.Start();e.Handled=true;
        };
        return frame;
    }
    Action? pendingClick;
    readonly Canvas previewCanvas=new(){ClipToBounds=true,Background=Brushes.Transparent};
    readonly Image previewImage=new(){Stretch=Stretch.Fill,IsHitTestVisible=false};
    readonly TextBlock previewInfo=new(){Text="画像をダブルクリック",VerticalAlignment=VerticalAlignment.Center};
    Bitmap? original;
    int previewVersion;
    double zoom=1,px,py;
    bool fit=true,dragging;
    Point last;
    Control BuildPreview(){
        RenderOptions.SetBitmapInterpolationMode(previewImage,BitmapInterpolationMode.None);
        previewCanvas.Children.Add(previewImage);
        var fitButton=new Button{Content="全体表示"};var actual=new Button{Content="原寸"};
        fitButton.Click+=(_,_)=>FitPreview();
        actual.Click+=(_,_)=>{if(original==null)return;fit=false;zoom=1;CenterPreview();DrawPreview();};
        var bar=new WrapPanel{Children={fitButton,actual,previewInfo}};
        var dock=new DockPanel();DockPanel.SetDock(bar,Dock.Bottom);dock.Children.Add(bar);dock.Children.Add(previewCanvas);
        previewCanvas.SizeChanged+=(_,_)=>{if(fit)FitPreview();};
        previewCanvas.PointerWheelChanged+=(_,e)=>{
            if(original==null)return;
            var p=e.GetPosition(previewCanvas);double old=zoom;
            zoom=Math.Clamp(zoom*Math.Pow(1.2,e.Delta.Y),0.001,32);
            px=p.X-(p.X-px)*zoom/old;py=p.Y-(p.Y-py)*zoom/old;fit=false;DrawPreview();e.Handled=true;
        };
        previewCanvas.PointerPressed+=(_,e)=>{if(original==null||!e.GetCurrentPoint(previewCanvas).Properties.IsLeftButtonPressed)return;dragging=true;last=e.GetPosition(previewCanvas);e.Pointer.Capture(previewCanvas);};
        previewCanvas.PointerMoved+=(_,e)=>{if(!dragging)return;var p=e.GetPosition(previewCanvas);px+=p.X-last.X;py+=p.Y-last.Y;last=p;fit=false;DrawPreview();};
        previewCanvas.PointerReleased+=(_,e)=>{dragging=false;e.Pointer.Capture(null);};
        previewCanvas.PointerCaptureLost+=(_,_)=>dragging=false;
        return dock;
    }
    void ClearPreview(){previewVersion++;previewImage.Source=null;original?.Dispose();original=null;previewInfo.Text="画像をダブルクリック";dragging=false;}
    async void OpenPreview(string path){
        ClearPreview();int version=previewVersion;
        if(videos.Contains(Path.GetExtension(path))){previewInfo.Text="動画プレビューは未実装";return;}
        previewInfo.Text="読み込み中";
        try{
            var b=await Task.Run(()=>{using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);return new Bitmap(stream);});
            if(version!=previewVersion){b.Dispose();return;}
            original=b;previewImage.Source=b;FitPreview();
        }catch(Exception){if(version==previewVersion)previewInfo.Text="画像を読み込めません："+Path.GetFileName(path);}
    }
    void FitPreview(){
        if(original==null)return;
        fit=true;zoom=Math.Min(32,Math.Min(previewCanvas.Bounds.Width/original.PixelSize.Width,previewCanvas.Bounds.Height/original.PixelSize.Height));
        if(zoom<=0)zoom=0.001;CenterPreview();DrawPreview();
    }
    void CenterPreview(){if(original==null)return;px=(previewCanvas.Bounds.Width-original.PixelSize.Width*zoom)/2;py=(previewCanvas.Bounds.Height-original.PixelSize.Height*zoom)/2;}
    void DrawPreview(){
        if(original==null)return;
        previewImage.Width=original.PixelSize.Width*zoom;previewImage.Height=original.PixelSize.Height*zoom;
        Canvas.SetLeft(previewImage,px);Canvas.SetTop(previewImage,py);
        previewInfo.Text=$"{original.PixelSize.Width} × {original.PixelSize.Height}　{zoom*100:0.#}%";
    }
}
