using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

public partial class MainWindow {
    readonly List<string> cellPaths=new();
    readonly HashSet<int> removed=new(), moving=new();
    readonly Queue<(string Root,int[] Indices)> moveQueue=new();
    bool moveBusy,undoBusy;
    readonly Button undoButton=new(){Content="取り消し",IsEnabled=false};
    readonly Stack<List<UndoEntry>> undoHistory=new();
    sealed record UndoEntry(string Original,string Moved,string Source,string Destination,long Length,long Modified);
    void UpdateUndo()=>undoButton.IsEnabled=!moveBusy&&!scanningDates&&undoHistory.Count>0;
    async void UndoLast(){
        if(moveBusy||scanningDates||undoHistory.Count==0)return;
        var group=undoHistory.Peek();var errors=new List<string>();int restored=0;undoBusy=moveBusy=true;UpdateUndo();reload.IsEnabled=calendar.IsEnabled=previous.IsEnabled=next.IsEnabled=false;
        try{for(int i=group.Count-1;i>=0;i--){var entry=group[i];try{if(!StringComparer.OrdinalIgnoreCase.Equals(entry.Source,prefs.Source))throw new IOException("分類元が変更されています");await Task.Run(()=>{var info=new FileInfo(entry.Moved);if(info.Length!=entry.Length||info.LastWriteTimeUtc.Ticks!=entry.Modified)throw new IOException("移動先ファイルが変更されています");MoveRules.UndoOne(entry.Original,entry.Moved,entry.Source,entry.Destination);});group.RemoveAt(i);restored++;}catch(Exception ex){errors.Add(Path.GetFileName(entry.Original)+"："+ex.Message);}}if(group.Count==0)undoHistory.Pop();}finally{undoBusy=moveBusy=false;reload.IsEnabled=calendar.IsEnabled=true;UpdateDateBar();UpdateUndo();}
        if(restored>0)ReloadDates(true);if(errors.Count>0){var w=new Window{Title="取り消し結果",Width=650,Height=400};w.Content=new ScrollViewer{Content=new TextBlock{Text=string.Join("\\n",errors),TextWrapping=TextWrapping.Wrap}};await w.ShowDialog(this);}
    }
    string? previewPath;
    string? lastDestination;
    int lastMoveCount;
    long manualScrollVersion;
    void CenterAfterMove(int index,long version,object? content){
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
            if(version!=manualScrollVersion||!ReferenceEquals(content,mediaScroll.Content)||index<0||index>=cells.Count||removed.Contains(index)||moving.Contains(index))return;
            var frame=cells[index].Frame;
            var point=frame.TranslatePoint(new Point(0,frame.Bounds.Height/2),mediaScroll);
            if(point is not Point center)return;
            var offset=mediaScroll.Offset;
            mediaScroll.Offset=new Vector(offset.X,Math.Clamp(offset.Y+center.Y-mediaScroll.Viewport.Height/2,0,Math.Max(0,mediaScroll.Extent.Height-mediaScroll.Viewport.Height)));
        },Avalonia.Threading.DispatcherPriority.Background);
    }
    async void QueueMove(string root,int[] indices){
        if(undoBusy||scanningDates)return;
        var batch=indices.Where(i=>i>=0&&i<cellPaths.Count&&!removed.Contains(i)&&!moving.Contains(i)).Distinct().ToArray();
        if(batch.Length==0)return;
        foreach(int i in batch){moving.Add(i);cells[i].Frame.Opacity=0.45;selected.Remove(i);}
        ForgetClick();UpdateSelection();moveQueue.Enqueue((root,batch));
        if(moveBusy)return;
        moveBusy=true;UpdateUndo();previous.IsEnabled=false;next.IsEnabled=false;reload.IsEnabled=false;calendar.IsEnabled=false;
        var errors=new List<string>();
        long scrollVersion=manualScrollVersion;var scrollContent=mediaScroll.Content;int highestMoved=-1;
        try{
            while(moveQueue.Count>0){
                var job=moveQueue.Dequeue();int success=0;var history=new List<UndoEntry>();
                var collisions=await Task.Run(()=>job.Indices.Select(i=>{try{string p=cellPaths[i];return (Index:i,Source:p,Target:MoveRules.Target(p,job.Root,prefs.Source));}catch{return (Index:i,Source:cellPaths[i],Target:"");}}).Where(c=>File.Exists(c.Target)).ToList());
                var accepted=await CompareCollisions(collisions);
                foreach(int i in job.Indices){
                    string file=cellPaths[i];
                    if(string.Equals(previewPath,file,StringComparison.OrdinalIgnoreCase))ClearPreview();
                    status.Text="移動中："+Path.GetFileName(file);
                    try{
                        await videoRelease;
                        var sw=System.Diagnostics.Stopwatch.StartNew();
                        if(collisions.Any(c=>c.Index==i)&&!accepted.Contains(i)){cells[i].Frame.Opacity=1;continue;}
                        var source=prefs.Source;var entry=await Task.Run(()=>{var info=new FileInfo(file);long length=info.Length,modified=info.LastWriteTimeUtc.Ticks;var target=MoveRules.MoveOne(file,job.Root,source,accepted.Contains(i));return new UndoEntry(file,target,source,job.Root,length,modified);});history.Add(entry);
                        RecordTiming("ファイル移動",sw.ElapsedMilliseconds);
                        removed.Add(i);cells[i].Frame.IsVisible=false;success++;highestMoved=Math.Max(highestMoved,i);
                    }catch(Exception ex){errors.Add(Path.GetFileName(file)+"："+ex.Message);cells[i].Frame.Opacity=1;cells[i].Frame.Background=Brushes.DarkRed;}
                    finally{moving.Remove(i);selected.Remove(i);UpdateSelection();}
                }
                if(history.Count>0)undoHistory.Push(history);
                if(success>0){lastDestination=job.Root;lastMoveCount=success;UpdateDestinationHighlight();}
            }
        }finally{moveBusy=false;reload.IsEnabled=true;calendar.IsEnabled=true;UpdateDateBar();UpdateUndo();}
        if(highestMoved>=0)CenterAfterMove(ScrollAnchor.Find(cells.Count,highestMoved,i=>removed.Contains(i)||moving.Contains(i)),scrollVersion,scrollContent);
        status.Text=errors.Count==0?"移動完了":"移動失敗 "+errors.Count+"件";
        if(errors.Count>0){
            var w=new Window{Title="移動結果",Width=650,Height=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            w.Content=new ScrollViewer{Content=new TextBlock{Text=string.Join("\n",errors),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12)}};
            await w.ShowDialog(this);
        }
    }
    void RecordTiming(string operation,long ms){var folder=data;_ = Task.Run(()=>{try{lock(timingLock){Directory.CreateDirectory(folder);File.AppendAllText(Path.Combine(folder,"performance.log"),$"{DateTime.Now:O} {operation} {ms} ms\n");}}catch{}});}
    readonly object timingLock=new();
    int[]? dragIndices;
    void WireDrop(Border tile,string root,bool exists){
        if(!exists)return;
        DragDrop.SetAllowDrop(tile,true);
        tile.AddHandler(DragDrop.DragOverEvent,(_,e)=>{e.DragEffects=dragIndices!=null?DragDropEffects.Move:DragDropEffects.None;if(dragIndices!=null)tile.BorderBrush=Brushes.DodgerBlue;});
        tile.AddHandler(DragDrop.DragLeaveEvent,(_,e)=>tile.BorderBrush=lastDestination==root?Brushes.LimeGreen:Brushes.Gray);
        tile.AddHandler(DragDrop.DropEvent,(_,e)=>{if(dragIndices is int[] ids){e.Handled=true;QueueMove(root,ids);}tile.BorderBrush=lastDestination==root?Brushes.LimeGreen:Brushes.Gray;});
        tile.PointerPressed+=(_,e)=>{if(e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)QueueMove(root,selected.ToArray());};
    }
}
