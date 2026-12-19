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
using Avalonia.Threading;

public partial class MainWindow {
    readonly List<string> cellPaths=new();
    readonly HashSet<int> removed=new(), moving=new();
    readonly Queue<(string Root,int[] Indices)> moveQueue=new();
    bool moveBusy;
    string? previewPath;
    string? lastDestination;
    int lastMoveCount;
    async void QueueMove(string root,int[] indices){
        var batch=indices.Where(i=>i>=0&&i<cellPaths.Count&&!removed.Contains(i)&&!moving.Contains(i)).Distinct().ToArray();
        if(batch.Length==0)return;
        foreach(int i in batch){moving.Add(i);cells[i].Frame.Opacity=0.45;selected.Remove(i);}
        ForgetClick();UpdateSelection();moveQueue.Enqueue((root,batch));
        if(moveBusy)return;
        moveBusy=true;previous.IsEnabled=false;next.IsEnabled=false;reload.IsEnabled=false;calendar.IsEnabled=false;UpdateCompletionFooter();
        var errors=new List<string>();
        try{
            while(moveQueue.Count>0){
                var job=moveQueue.Dequeue();int success=0;var successfulIndices=new List<int>();int interactionAtStart=mediaInteractionVersion;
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
                        await Task.Run(()=>MoveRules.MoveOne(file,job.Root,prefs.Source,accepted.Contains(i)));
                        RecordTiming("ファイル移動",sw.ElapsedMilliseconds);
                        removed.Add(i);cells[i].Frame.IsVisible=false;success++;successfulIndices.Add(i);
                    }catch(Exception ex){errors.Add(Path.GetFileName(file)+"："+ex.Message);cells[i].Frame.Opacity=1;cells[i].Frame.Background=Brushes.DarkRed;}
                    finally{moving.Remove(i);selected.Remove(i);UpdateSelection();}
                }
                if(success>0){
                    lastDestination=job.Root;lastMoveCount=success;UpdateDestinationHighlight();
                    if(mediaInteractionVersion==interactionAtStart){
                        int firstMoved=successfulIndices.Min();
                        int anchorIndex=MoveRules.ScrollAnchorIndex(firstMoved,cellPaths.Count,removed,moving);
                        if(anchorIndex>=0)await Dispatcher.UIThread.InvokeAsync(()=>CenterMediaItem(anchorIndex),DispatcherPriority.Render);
                    }
                }
            }
        }finally{moveBusy=false;reload.IsEnabled=true;calendar.IsEnabled=true;UpdateDateBar();UpdateCompletionFooter();}
        UpdateCompletionFooter();
        status.Text=errors.Count==0?"移動完了":"移動失敗 "+errors.Count+"件";
        if(errors.Count>0){
            var w=new Window{Title="移動結果",Width=650,Height=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            w.Content=new ScrollViewer{Content=new TextBlock{Text=string.Join("\n",errors),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12)}};
            await w.ShowDialog(this);
        }
    }
    void CenterMediaItem(int index){
        if(index<0||index>=cells.Count||removed.Contains(index)||moving.Contains(index))return;
        var frame=cells[index].Frame;
        if(!frame.IsVisible)return;
        var point=frame.TranslatePoint(new Point(0,frame.Bounds.Height/2),mediaScroll);
        if(point is not Point center)return;
        double target=mediaScroll.Offset.Y+center.Y-mediaScroll.Viewport.Height/2;
        double max=Math.Max(0,mediaScroll.Extent.Height-mediaScroll.Viewport.Height);
        mediaScroll.Offset=new Vector(mediaScroll.Offset.X,Math.Clamp(target,0,max));
    }
    void RecordTiming(string operation,long ms){var folder=data;_ = Task.Run(()=>{try{lock(timingLock){Directory.CreateDirectory(folder);File.AppendAllText(Path.Combine(folder,"performance.log"),$"{DateTime.Now:O} {operation} {ms} ms\n");}}catch{}});}
    readonly object timingLock=new();
    int[]? dragIndices;
    void WireDrop(Border tile,string root,bool exists){
        System.Threading.CancellationTokenSource? pendingClick=null;
        tile.PointerPressed+=async (_,e)=>{
            if(!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)return;
            pendingClick?.Cancel();
            if(e.ClickCount>=2){
                try{
                    if(!Directory.Exists(root))throw new DirectoryNotFoundException("分類先フォルダが見つかりません："+root);
                    var start=new System.Diagnostics.ProcessStartInfo("explorer.exe"){UseShellExecute=false};
                    start.ArgumentList.Add(root);
                    System.Diagnostics.Process.Start(start);
                }catch(Exception ex){await ShowFileActionError("分類先を開く",ex.Message);}
                return;
            }
            if(!exists||selected.Count==0)return;
            var indices=selected.ToArray();
            var delay=TopLevel.GetTopLevel(tile)?.PlatformSettings?.GetDoubleTapTime(e.Pointer.Type)??TimeSpan.FromMilliseconds(500);
            using var cancel=new System.Threading.CancellationTokenSource();
            pendingClick=cancel;
            try{
                await Task.Delay(delay+TimeSpan.FromMilliseconds(30),cancel.Token);
                if(!cancel.IsCancellationRequested&&TopLevel.GetTopLevel(tile)!=null&&selected.SetEquals(indices))
                    QueueMove(root,indices);
            }catch(OperationCanceledException){}
            finally{if(ReferenceEquals(pendingClick,cancel))pendingClick=null;}
        };
        if(!exists)return;
        DragDrop.SetAllowDrop(tile,true);
        tile.AddHandler(DragDrop.DragOverEvent,(_,e)=>{e.DragEffects=dragIndices!=null?DragDropEffects.Move:DragDropEffects.None;if(dragIndices!=null)tile.BorderBrush=Brushes.DodgerBlue;});
        tile.AddHandler(DragDrop.DragLeaveEvent,(_,_)=>tile.BorderBrush=lastDestination==root?Brushes.LimeGreen:Brushes.Gray);
        tile.AddHandler(DragDrop.DropEvent,(_,e)=>{if(dragIndices is int[] ids){e.Handled=true;QueueMove(root,ids);}tile.BorderBrush=lastDestination==root?Brushes.LimeGreen:Brushes.Gray;});
    }
}
