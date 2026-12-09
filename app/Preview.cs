using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

public partial class MainWindow
{
    readonly HashSet<int> selected=new();
    readonly List<(Border Frame,TextBlock Mark)> cells=new();
    readonly Button clearSelection=new(){Content="選択解除",IsEnabled=false};
    int anchor=-1;
    HashSet<int>? beforeClick;
    int beforeAnchor=-1, lastClicked=-1;
    void ForgetClick(){beforeClick=null;lastClicked=-1;}
    void ResetSelection(){ForgetClick();selected.Clear();cells.Clear();cellPaths.Clear();removed.Clear();moving.Clear();anchor=-1;UpdateSelection();ClearPreview();}
    void UpdateSelection(){
        for(int i=0;i<cells.Count;i++){bool on=selected.Contains(i);cells[i].Frame.BorderBrush=on?Brushes.DodgerBlue:Brushes.Transparent;cells[i].Frame.BorderThickness=new Thickness(Math.Clamp(prefs.SelectionBorderWidth,2,12));cells[i].Mark.IsVisible=on;}
        counts.Text=$"初期 {cells.Count}　現在 {cells.Count-removed.Count}　移動 {removed.Count}　選択 {selected.Count}";
        clearSelection.IsEnabled=selected.Count>0;
    }
    void CommitClick(int index,bool shift){
        if(index>=cells.Count||removed.Contains(index)||moving.Contains(index))return;
        if(shift&&anchor>=0){for(int j=Math.Min(anchor,index);j<=Math.Max(anchor,index);j++)if(!removed.Contains(j)&&!moving.Contains(j))selected.Add(j);}
        else if(!selected.Add(index))selected.Remove(index);
        anchor=index;UpdateSelection();
    }
    Border Selectable(Control child,int index,string path){
        var mark=new TextBlock{Text="✓",Foreground=Brushes.White,Background=Brushes.DodgerBlue,FontSize=16,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,IsVisible=false,IsHitTestVisible=false};
        var grid=new Grid{Children={child,mark}};
        var frame=new Border{BorderThickness=new Thickness(6),BorderBrush=Brushes.Transparent,Background=Brushes.Transparent,Child=grid,VerticalAlignment=VerticalAlignment.Top};
        var contextMenu=new ContextMenu();
        contextMenu.Items.Add(FileAction("エクスプローラーで表示",()=>ShowInExplorer(path)));
        contextMenu.Items.Add(FileAction("既定のアプリで開く",()=>OpenInDefaultApp(path)));
        contextMenu.Items.Add(FileAction("ファイル名をコピー",()=>CopyText(Path.GetFileName(path))));
        contextMenu.Items.Add(FileAction("ファイルパスをコピー",()=>CopyText(path)));
        contextMenu.Items.Add(FileAction("ファイル情報",()=>ShowFileInformation(path)));
        frame.ContextMenu=contextMenu;
        cells.Add((frame,mark));cellPaths.Add(path);
        Point start=default;int[]? potential=null;
        frame.PointerPressed+=(_,e)=>{
            if(!e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed||moving.Contains(index)||removed.Contains(index))return;
            start=e.GetPosition(frame);potential=selected.Contains(index)?System.Linq.Enumerable.ToArray(selected):new[]{index};
            if(e.ClickCount>=2&&lastClicked==index&&beforeClick!=null){
                selected.Clear();selected.UnionWith(beforeClick);anchor=beforeAnchor;
                potential=null;ForgetClick();UpdateSelection();OpenPreview(path);e.Handled=true;return;
            }
            beforeClick=new HashSet<int>(selected);beforeAnchor=anchor;lastClicked=index;
            CommitClick(index,e.KeyModifiers.HasFlag(KeyModifiers.Shift));e.Handled=true;
        };
        frame.PointerReleased+=(_,_)=>potential=null;
        frame.PointerMoved+=async (_,e)=>{if(potential==null||!e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed)return;var p=e.GetPosition(frame);if(Math.Abs(p.X-start.X)<6&&Math.Abs(p.Y-start.Y)<6)return;dragIndices=potential;potential=null;if(beforeClick!=null){selected.Clear();selected.UnionWith(beforeClick);anchor=beforeAnchor;UpdateSelection();}ForgetClick();try{await DragDrop.DoDragDrop(e,new DataObject(),DragDropEffects.Move);}finally{dragIndices=null;}};
        return frame;
    }
    readonly Canvas previewCanvas=new(){ClipToBounds=true,Background=Brushes.Transparent};
    readonly Image previewImage=new(){Stretch=Stretch.Fill,IsHitTestVisible=false};
    readonly TextBlock previewInfo=new(){Text="画像をダブルクリック",VerticalAlignment=VerticalAlignment.Center};
    Bitmap? original;
    int previewVersion;
    double zoom=1,px,py;
    bool fit=true,dragging,previewPointerMoved;
    Point last,previewPressPoint;
    Control BuildPreview(){
        RenderOptions.SetBitmapInterpolationMode(previewImage,BitmapInterpolationMode.None);
        previewCanvas.Children.Add(previewImage);
        var fitButton=new Button{Content="全体表示"};var actual=new Button{Content="原寸"};
        fitButton.Click+=(_,_)=>FitPreview();
        actual.Click+=(_,_)=>{if(original==null)return;fit=false;zoom=1;CenterPreview();DrawPreview();};
        var bar=new WrapPanel{Children={fitButton,actual,previewInfo}};
        var dock=new DockPanel();DockPanel.SetDock(bar,Dock.Bottom);dock.Children.Add(bar);var vb=BuildVideoBar();DockPanel.SetDock(vb,Dock.Bottom);dock.Children.Add(vb);dock.Children.Add(previewCanvas);
        previewCanvas.SizeChanged+=(_,_)=>{if(fit)FitPreview();};
        previewCanvas.PointerWheelChanged+=(_,e)=>{
            if(original==null)return;
            var p=e.GetPosition(previewCanvas);double old=zoom;
            zoom=Math.Clamp(zoom*Math.Pow(1.2,e.Delta.Y),0.001,32);
            px=p.X-(p.X-px)*zoom/old;py=p.Y-(p.Y-py)*zoom/old;fit=false;DrawPreview();e.Handled=true;
        };
        previewCanvas.PointerPressed+=(_,e)=>{
            if(original==null||!e.GetCurrentPoint(previewCanvas).Properties.IsLeftButtonPressed)return;
            dragging=true;previewPointerMoved=false;previewPressPoint=last=e.GetPosition(previewCanvas);e.Pointer.Capture(previewCanvas);
        };
        previewCanvas.PointerMoved+=(_,e)=>{
            if(!dragging)return;
            var p=e.GetPosition(previewCanvas);
            if(!previewPointerMoved&&Math.Abs(p.X-previewPressPoint.X)<6&&Math.Abs(p.Y-previewPressPoint.Y)<6)return;
            previewPointerMoved=true;px+=p.X-last.X;py+=p.Y-last.Y;last=p;fit=false;DrawPreview();
        };
        previewCanvas.PointerReleased+=(_,e)=>{
            if(!dragging){e.Pointer.Capture(null);return;}
            bool click=!previewPointerMoved;dragging=false;e.Pointer.Capture(null);
            if(click&&activeVideo!=null)ToggleVideoPlayback();
        };
        previewCanvas.PointerCaptureLost+=(_,_)=>{dragging=false;previewPointerMoved=false;};
        return dock;
    }
    void ClearPreview(){previewPath=null;previewVersion++;StopVideo();previewImage.Source=null;original?.Dispose();original=null;previewInfo.Text="画像をダブルクリック";dragging=false;}
    async void OpenPreview(string path){
        ClearPreview();previewPath=path;int version=previewVersion;
        if(videos.Contains(Path.GetExtension(path))){OpenVideo(path,version);return;}
        previewInfo.Text="読み込み中";
        try{
            var b=await Task.Run(()=>{using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);return new Bitmap(stream);});
            if(version!=previewVersion){b.Dispose();return;}
            original=b;previewImage.Source=b;FitPreview();
        }catch(Exception){if(version==previewVersion){previewInfo.Text="画像を読み込めません："+Path.GetFileName(path);await ReportUnreadableMedia(path,"画像");}}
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
