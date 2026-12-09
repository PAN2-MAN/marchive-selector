using System;
using System.Collections.Generic;
public static class ReloadSelection {
 public static bool SameThumbnail(long oldLength,long oldModified,long length,long modified)=>oldLength==length&&oldModified==modified;
 public static (List<int> Selected,int Anchor,string? Preview) Restore(IReadOnlyList<string> paths,HashSet<string> selected,string? anchor,string? preview){var indices=new List<int>();int a=-1;string? p=null;for(int i=0;i<paths.Count;i++){if(selected.Contains(paths[i]))indices.Add(i);if(StringComparer.OrdinalIgnoreCase.Equals(anchor,paths[i]))a=i;if(StringComparer.OrdinalIgnoreCase.Equals(preview,paths[i]))p=paths[i];}return(indices,a,p);}
}
