using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

public sealed class DayCalendarWindow : Window
{
    readonly HashSet<string> existing;
    readonly HashSet<string> viewed;
    readonly HashSet<string> completed;
    readonly string current;
    DateTime month;
    readonly Grid days=new();
    readonly TextBlock title=new(){FontSize=18,VerticalAlignment=VerticalAlignment.Center};
    public DayCalendarWindow(IEnumerable<DateTime> available,IEnumerable<string> viewedDates,IEnumerable<string> completedDates,string currentDay,DateTime initialMonth)
    {
        Title="日付カレンダー";Width=430;Height=480;MinWidth=400;MinHeight=440;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        existing=available.Select(ProgressRules.Key).ToHashSet(StringComparer.Ordinal);
        viewed=viewedDates.ToHashSet(StringComparer.Ordinal);completed=completedDates.ToHashSet(StringComparer.Ordinal);
        current=currentDay;month=new DateTime(initialMonth.Year,initialMonth.Month,1);
        var header=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*,Auto"),Margin=new Thickness(12)};
        var prev=new Button{Content="‹",Width=42};var next=new Button{Content="›",Width=42};
        prev.Click+=(_,_)=>{month=month.AddMonths(-1);Render();};next.Click+=(_,_)=>{month=month.AddMonths(1);Render();};
        header.Children.Add(prev);Grid.SetColumn(title,1);header.Children.Add(title);Grid.SetColumn(next,2);header.Children.Add(next);
        var weekdays=new Grid{ColumnDefinitions=new ColumnDefinitions("*,*,*,*,*,*,*"),Margin=new Thickness(8,0)};
        string[] labels={"月","火","水","木","金","土","日"};
        for(int i=0;i<labels.Length;i++){var t=new TextBlock{Text=labels[i],HorizontalAlignment=HorizontalAlignment.Center,Foreground=Brushes.LightGray};Grid.SetColumn(t,i);weekdays.Children.Add(t);}
        days.ColumnDefinitions=new ColumnDefinitions("*,*,*,*,*,*,*");for(int i=0;i<6;i++)days.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        var legend=new TextBlock{Text="● 完了　▲ 途中　■ 現在　■ 未確認　■ フォルダなし",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12),Foreground=Brushes.Gainsboro};
        var root=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto")};root.Children.Add(header);Grid.SetRow(weekdays,1);root.Children.Add(weekdays);Grid.SetRow(days,2);root.Children.Add(days);Grid.SetRow(legend,3);root.Children.Add(legend);Content=root;Render();
    }
    void Render()
    {
        title.Text=month.ToString("yyyy年 M月",CultureInfo.GetCultureInfo("ja-JP"));days.Children.Clear();
        int offset=((int)month.DayOfWeek+6)%7,count=DateTime.DaysInMonth(month.Year,month.Month);
        for(int day=1;day<=count;day++)
        {
            var date=new DateTime(month.Year,month.Month,day);string key=ProgressRules.Key(date);
            bool has=existing.Contains(key),isCurrent=key==current,isDone=completed.Contains(key),wasViewed=viewed.Contains(key);
            var state=ProgressRules.Status(has,isCurrent,isDone,wasViewed);
            (string Symbol, IBrush Brush) marker=state switch{DayProgress.Completed=>("●",Brushes.LimeGreen),DayProgress.Partial=>("▲",Brushes.Gold),DayProgress.Current=>("■",Brushes.DodgerBlue),DayProgress.Unchecked=>("■",Brushes.Gray),_=>("■",new SolidColorBrush(Color.Parse("#454545")))};
            var content=new StackPanel{Spacing=0,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Children={new TextBlock{Text=marker.Symbol,Foreground=marker.Brush,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center},new TextBlock{Text=day.ToString(CultureInfo.InvariantCulture),HorizontalAlignment=HorizontalAlignment.Center}}};
            var button=new Button{Content=content,Margin=new Thickness(2),Padding=new Thickness(1),IsEnabled=has,BorderThickness=isCurrent?new Thickness(2):new Thickness(1),BorderBrush=isCurrent?Brushes.DodgerBlue:Brushes.DimGray,Tag=date};
            button.Click+=(_,_)=>Close((DateTime)button.Tag!);
            int index=offset+day-1;Grid.SetColumn(button,index%7);Grid.SetRow(button,index/7);days.Children.Add(button);
        }
    }
}