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
    bool moveBusy;
    string? previewPath;
    string? lastDestination;
    int lastMoveCount;
    readonly Stack<List<(string Original,string Moved,string Source,long Length,DateTime Written)>> undoHistory=new();
    readonly Button undoButton=new(){Content="取り消し",IsEnabled=false};
    readonly Stack<(string Destination,DateTime Time)> undoLabels=new();
    readonly Button undoMenuButton=new(){Content="▼",IsEnabled=false};
    bool undoBusy;
    void ShowUndoHistory(){
        if(moveBusy||undoHistory.Count==0)return;
        var menu=new ContextMenu();
        var labels=undoLabels.ToArray();int i=0;
        foreach(var batch in undoHistory){
            var label=labels[i];
            var item=new MenuItem{Header=$"{label.Time:HH:mm:ss}　移動：{Path.GetFileName(label.Destination)}　{batch.Count}件",IsEnabled=i==0};
            item.Click+=(_,_)=>UndoLast();menu.Items.Add(item);i++;
        }
        menu.Open(undoMenuButton);
    }
    void UpdateUndoButton(){undoMenuButton.IsEnabled=undoButton.IsEnabled=!moveBusy&&undoHistory.Count>0;}
    async void UndoLast(){
        if(moveBusy||undoHistory.Count==0)return;
        moveBusy=true;undoBusy=true;UpdateUndoButton();
        previous.IsEnabled=false;next.IsEnabled=false;reload.IsEnabled=false;calendar.IsEnabled=false;
        var batch=undoHistory.Peek();var errors=new List<string>();int restored=0;bool refresh=false;
        try{
            foreach(var entry in batch.ToArray().Reverse()){
                try{
                    await Task.Run(()=>{
                        var info=new FileInfo(entry.Moved);
                        if(!info.Exists||info.Length!=entry.Length||info.LastWriteTimeUtc!=entry.Written)
                            throw new IOException("移動後にファイルが変更されたか、見つかりません");
                        MoveRules.Restore(entry.Moved,entry.Original,entry.Source);
                    });
                    batch.Remove(entry);restored++;
                    int i=cellPaths.FindIndex(p=>string.Equals(p,entry.Original,StringComparison.OrdinalIgnoreCase));
                    if(i>=0&&removed.Remove(i)){cells[i].Frame.IsVisible=true;cells[i].Frame.Opacity=1;cells[i].Frame.Background=Brushes.Transparent;}
                    else if(current>=0&&current<dates.Count&&string.Equals(Path.GetDirectoryName(entry.Original),dates[current].Path,StringComparison.OrdinalIgnoreCase))refresh=true;
                }catch(Exception ex){errors.Add(Path.GetFileName(entry.Original)+"："+ex.Message);}
            }
            if(batch.Count==0){undoHistory.Pop();undoLabels.Pop();}
            UpdateSelection();
        }finally{undoBusy=false;moveBusy=false;reload.IsEnabled=true;calendar.IsEnabled=true;UpdateDateBar();UpdateUndoButton();}
        if(refresh)ShowDate(current,true);
        status.Text="復元 "+restored+"件、失敗 "+errors.Count+"件";
        if(errors.Count>0){
            var w=new Window{Title="復元結果",Width=650,Height=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            w.Content=new ScrollViewer{Content=new TextBlock{Text=string.Join("\n",errors),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12)}};
            await w.ShowDialog(this);
        }
    }
    long scrollInputVersion;
    void RestoreMoveAnchor(int first,long version){
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
            if(version!=scrollInputVersion)return;
            int index=first-1;while(index>=0&&(removed.Contains(index)||moving.Contains(index)))index--;
            if(index<0){index=first;while(index<cells.Count&&(removed.Contains(index)||moving.Contains(index)))index++;}
            if(index>=cells.Count)return;
            var frame=cells[index].Frame;var p=frame.TranslatePoint(new Point(0,0),mediaScroll);if(p==null)return;
            double y=mediaScroll.Offset.Y+p.Value.Y+frame.Bounds.Height/2-mediaScroll.Viewport.Height/2;
            mediaScroll.Offset=new Vector(mediaScroll.Offset.X,Math.Clamp(y,0,Math.Max(0,mediaScroll.Extent.Height-mediaScroll.Viewport.Height)));
        },Avalonia.Threading.DispatcherPriority.Loaded);
    }
    async void QueueMove(string root,int[] indices){
        if(undoBusy)return;
        var batch=indices.Where(i=>i>=0&&i<cellPaths.Count&&!removed.Contains(i)&&!moving.Contains(i)).Distinct().ToArray();
        if(batch.Length==0)return;
        foreach(int i in batch){moving.Add(i);cells[i].Frame.Opacity=0.45;selected.Remove(i);}
        ForgetClick();UpdateSelection();moveQueue.Enqueue((root,batch));
        if(moveBusy)return;
        moveBusy=true;UpdateUndoButton();previous.IsEnabled=false;next.IsEnabled=false;reload.IsEnabled=false;calendar.IsEnabled=false;
        var errors=new List<string>();
        try{
            while(moveQueue.Count>0){
                var job=moveQueue.Dequeue();int success=0;long scrollVersion=scrollInputVersion;int firstMoved=int.MaxValue;var history=new List<(string Original,string Moved,string Source,long Length,DateTime Written)>();
                var collisions=await Task.Run(()=>job.Indices.Select(i=>{try{string p=cellPaths[i];return (Index:i,Source:p,Target:MoveRules.Target(p,job.Root,prefs.Source));}catch{return (Index:i,Source:cellPaths[i],Target:"");}}).Where(c=>File.Exists(c.Target)).ToList());
                HashSet<int> accepted;
                try{accepted=await CompareCollisions(collisions);}
                catch(Exception ex){
                    errors.Add("同名ファイルの比較に失敗しました："+ex.Message);
                    foreach(int i in job.Indices){moving.Remove(i);cells[i].Frame.Opacity=1;selected.Add(i);}
                    UpdateSelection();continue;
                }
                foreach(int i in job.Indices){
                    string file=cellPaths[i];
                    if(string.Equals(previewPath,file,StringComparison.OrdinalIgnoreCase))ClearPreview();
                    status.Text="移動中："+Path.GetFileName(file);
                    try{
                        await videoRelease;
                        var sw=System.Diagnostics.Stopwatch.StartNew();
                        if(collisions.Any(c=>c.Index==i)&&!accepted.Contains(i)){cells[i].Frame.Opacity=1;continue;}
                        var record=await Task.Run(()=>{
                            var info=new FileInfo(file);long length=info.Length;DateTime written=info.LastWriteTimeUtc;
                            string target=MoveRules.MoveOne(file,job.Root,prefs.Source,accepted.Contains(i));
                            return (Original:file,Moved:target,Source:prefs.Source,Length:length,Written:written);
                        });
                        history.Add(record);
                        RecordTiming("ファイル移動",sw.ElapsedMilliseconds);
                        removed.Add(i);cells[i].Frame.IsVisible=false;success++;firstMoved=Math.Min(firstMoved,i);
                    }catch(Exception ex){errors.Add(Path.GetFileName(file)+"："+ex.Message);cells[i].Frame.Opacity=1;cells[i].Frame.Background=Brushes.DarkRed;}
                    finally{moving.Remove(i);selected.Remove(i);UpdateSelection();}
                }
                if(success>0){undoHistory.Push(history);undoLabels.Push((job.Root,DateTime.Now));lastDestination=job.Root;lastMoveCount=success;UpdateDestinationHighlight();RestoreMoveAnchor(firstMoved,scrollVersion);}
            }
        }finally{moveBusy=false;reload.IsEnabled=true;calendar.IsEnabled=true;UpdateDateBar();UpdateUndoButton();}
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
