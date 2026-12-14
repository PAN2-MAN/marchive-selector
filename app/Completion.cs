using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

public partial class MainWindow
{
    void BuildCompletionFooter(StackPanel rows,string path)
    {
        completionPath=path;
        completionButton=new Button{HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=42,Margin=new Thickness(4,12,4,8)};
        completionButton.Click+=async (_,_)=>await CompleteCurrentDay();
        rows.Children.Add(completionButton);
        UpdateCompletionFooter();
    }
    void UpdateCompletionFooter()
    {
        if(completionButton==null)return;
        bool done=current>=0&&current<dates.Count&&completedDates.Contains(ProgressRules.Key(dates[current].Date));
        bool empty=false;
        try{empty=Directory.Exists(completionPath)&&!Directory.EnumerateFileSystemEntries(completionPath).Any();}catch{}
        completionButton.Content=done?"確認完了を解除":empty?"フォルダを消去して翌日へ":"確認完了・翌日へ";
        completionButton.IsEnabled=!moveBusy&&Directory.Exists(completionPath);
    }
    async System.Threading.Tasks.Task<bool> ConfirmProgressAction(string title,string message,string accept)
    {
        var dialog=new Window{Title=title,Width=460,SizeToContent=SizeToContent.Height,MinHeight=180,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        bool result=false;
        var text=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(18)};
        var yes=new Button{Content=accept,MinWidth=100};var no=new Button{Content="キャンセル",MinWidth=100};
        yes.Click+=(_,_)=>{result=true;dialog.Close();};no.Click+=(_,_)=>dialog.Close();
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(12),Children={yes,no}};
        var layout=new Grid{RowDefinitions=new RowDefinitions("*,Auto")};layout.Children.Add(text);Grid.SetRow(buttons,1);layout.Children.Add(buttons);dialog.Content=layout;
        await dialog.ShowDialog(this);return result;
    }
    async System.Threading.Tasks.Task CompleteCurrentDay()
    {
        if(moveBusy||current<0||current>=dates.Count)return;
        string key=ProgressRules.Key(dates[current].Date);var day=dates[current];bool done=completedDates.Contains(key);
        if(done){completedDates.Remove(key);SaveProgress();UpdateCompletionFooter();UpdateDateBar();status.Text="確認完了を解除しました";return;}
        bool empty=false;try{empty=Directory.Exists(day.Path)&&!Directory.EnumerateFileSystemEntries(day.Path).Any();}catch{}
        bool deleteFolder=empty;
        if(selected.Count>0&&!await ConfirmProgressAction("確認完了","選択中のメディアが残っています。この日を確認完了にして次の日付へ進みますか？","確認完了"))return;
        if(deleteFolder)
        {
            if(!await ConfirmProgressAction("空フォルダの削除","この日付フォルダが空です。空であることを再確認して、このフォルダだけを削除して次の日付へ進みますか？","空フォルダを削除"))return;
            try
            {
                if(!Directory.Exists(day.Path)||(File.GetAttributes(day.Path)&FileAttributes.ReparsePoint)!=0||Directory.EnumerateFileSystemEntries(day.Path).Any())
                {status.Text="フォルダが空ではないため削除を中止しました";UpdateCompletionFooter();return;}
                Directory.Delete(day.Path,false);
            }
            catch(Exception ex){status.Text="空フォルダを削除できませんでした："+ex.Message;return;}
        }
        int next=ProgressRules.NextIndex(current,dates.Count,deleteFolder);
        MarkCompleted(key);
        if(deleteFolder)dates.RemoveAt(current);
        UpdateDateBar();
        if(next>=0&&next<dates.Count){completionButton=null;completionPath="";ShowDate(next);}
        else if(deleteFolder)
        {
            completionButton=null;completionPath="";current=-1;ClearMedia();
            status.Text="確認完了しました。次の日付フォルダはありません";UpdateDateBar();
        }
        else
        {
            UpdateCompletionFooter();
            status.Text="確認完了しました。次の日付フォルダはありません";UpdateDateBar();
        }
    }
    async System.Threading.Tasks.Task OpenCalendar()
    {
        if(moveBusy||dates.Count==0)return;
        DateTime month=current>=0&&current<dates.Count?dates[current].Date:DateTime.Today;
        var window=new DayCalendarWindow(dates.Select(x=>x.Date),viewedDates,completedDates,current>=0&&current<dates.Count?ProgressRules.Key(dates[current].Date):"",month);
        var picked=await window.ShowDialog<DateTime?>(this);
        if(picked is DateTime date){int i=dates.FindIndex(x=>x.Date==date.Date);if(i>=0)ShowDate(i);}
    }
}