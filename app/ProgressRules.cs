using System;
using System.Globalization;
public enum DayProgress { Missing, Unchecked, Partial, Current, Completed }
public static class ProgressRules
{
    public static string Key(DateTime date)=>date.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
    public static bool IsDayKey(string value)=>DateTime.TryParseExact(value,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _);
    public static DayProgress Status(bool folderExists,bool current,bool completed,bool viewed)
    {
        if(completed)return DayProgress.Completed;
        if(!folderExists)return DayProgress.Missing;
        if(current)return DayProgress.Current;
        return viewed?DayProgress.Partial:DayProgress.Unchecked;
    }
    public static int NextIndex(int current,int count,bool removeCurrent)
    {
        int next=removeCurrent?current:current+1;
        return next>=0&&next<count?next:-1;
    }
}