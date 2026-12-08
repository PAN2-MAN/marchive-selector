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
    static bool Inside(string path,string root){
        string p=Path.GetFullPath(path),r=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return string.Equals(p,r,StringComparison.OrdinalIgnoreCase)||p.StartsWith(r+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    static void CheckAncestors(string path){
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
            if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("リンク先への移動はできません");
    }
    static string MoveOne(string file,string root,string source){
        if(!File.Exists(file))throw new IOException("元ファイルが見つかりません");
        if(!Directory.Exists(root))throw new IOException("分類先が見つかりません");
        if(!Inside(file,source)||Inside(root,source)||Inside(source,root))throw new IOException("分類元と分類先が重複しています");
        if(!string.Equals(Path.GetPathRoot(file),Path.GetPathRoot(root),StringComparison.OrdinalIgnoreCase))throw new IOException("別ドライブへの移動は現在未対応です");
        CheckAncestors(Path.GetDirectoryName(file)!);CheckAncestors(root);
        if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("リンクファイルは移動できません");
        string name=Path.GetFileName(file),stem=Path.GetFileNameWithoutExtension(file),leaf;
        if(name.Length>=8&&DateTime.TryParseExact(name.Substring(0,8),"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))leaf=date.ToString(@"yyyy\\MM\\dd",CultureInfo.InvariantCulture);
        else if(name.StartsWith("1500x500",StringComparison.Ordinal))leaf="header";
        else if(stem.EndsWith("400x400",StringComparison.Ordinal))leaf="icon";
        else {var created=File.GetCreationTime(file);if(created.Year<1602)throw new IOException("作成日時を取得できません");leaf=created.ToString(@"yyyy\\MM\\dd",CultureInfo.InvariantCulture);}
        string folder=Path.Combine(root,leaf),target=Path.Combine(folder,name);
        CheckAncestors(folder);
        if(File.Exists(target)||Directory.Exists(target))throw new IOException("同名ファイルが存在します");
        Directory.CreateDirectory(folder);CheckAncestors(folder);
        File.Move(file,target,false);
        if(!File.Exists(target)||File.Exists(file))throw new IOException("移動結果を確認できません");
        return target;
    }
    async void QueueMove(string root,int[] indices){
        var batch=indices.Where(i=>i>=0&&i<cellPaths.Count&&!removed.Contains(i)&&!moving.Contains(i)).Distinct().ToArray();
        if(batch.Length==0)return;
        foreach(int i in batch){moving.Add(i);cells[i].Frame.Opacity=0.45;selected.Remove(i);}
        ForgetClick();UpdateSelection();moveQueue.Enqueue((root,batch));
        if(moveBusy)return;
        moveBusy=true;previous.IsEnabled=false;next.IsEnabled=false;reload.IsEnabled=false;calendar.IsEnabled=false;
        var errors=new List<string>();
        try{
            while(moveQueue.Count>0){
                var job=moveQueue.Dequeue();int success=0;
                foreach(int i in job.Indices){
                    string file=cellPaths[i];
                    if(string.Equals(previewPath,file,StringComparison.OrdinalIgnoreCase))ClearPreview();
                    await videoRelease;
                    status.Text="移動中："+Path.GetFileName(file);
                    try{
                        await Task.Run(()=>MoveOne(file,job.Root,prefs.Source));
                        removed.Add(i);cells[i].Frame.IsVisible=false;success++;
                    }catch(Exception ex){errors.Add(Path.GetFileName(file)+"："+ex.Message);cells[i].Frame.Opacity=1;cells[i].Frame.Background=Brushes.DarkRed;}
                    finally{moving.Remove(i);selected.Remove(i);UpdateSelection();}
                }
                if(success>0){lastDestination=job.Root;lastMoveCount=success;UpdateDestinationHighlight();}
            }
        }finally{moveBusy=false;reload.IsEnabled=true;calendar.IsEnabled=true;UpdateDateBar();}
        status.Text=errors.Count==0?"移動完了":"移動失敗 "+errors.Count+"件";
        if(errors.Count>0){
            var w=new Window{Title="移動結果",Width=650,Height=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            w.Content=new ScrollViewer{Content=new TextBlock{Text=string.Join("\n",errors),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12)}};
            await w.ShowDialog(this);
        }
    }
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
