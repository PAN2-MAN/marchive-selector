using System;
using System.IO;
using System.Globalization;
internal static class MoveRules {
    static bool Inside(string path,string root){
        string p=Path.GetFullPath(path),r=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return string.Equals(p,r,StringComparison.OrdinalIgnoreCase)||p.StartsWith(r+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    static void CheckAncestors(string path){
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
            if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("リンク先への移動はできません");
    }
    public static string Target(string file,string root,string source){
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
        return target;
    }
    public static void Restore(string moved,string original,string source){
        if(!Inside(original,source)||Inside(moved,source))throw new IOException("復元先が不正です");
        if(!File.Exists(moved))throw new IOException("移動済みファイルが見つかりません");
        if(!Directory.Exists(source))throw new IOException("分類元が見つかりません");
        if(!string.Equals(Path.GetPathRoot(moved),Path.GetPathRoot(original),StringComparison.OrdinalIgnoreCase))throw new IOException("別ドライブへの復元は未対応です");
        CheckAncestors(Path.GetDirectoryName(moved)!);CheckAncestors(Path.GetDirectoryName(original)!);
        if((File.GetAttributes(moved)&FileAttributes.ReparsePoint)!=0)throw new IOException("リンクファイルは復元できません");
        if(File.Exists(original)||Directory.Exists(original))throw new IOException("復元先に同名ファイルが存在します");
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        CheckAncestors(Path.GetDirectoryName(original)!);
        File.Move(moved,original,false);
    }
    public static string MoveOne(string file,string root,string source,bool keepBoth=false){
        string target=Target(file,root,source),folder=Path.GetDirectoryName(target)!;
        if(keepBoth){string stem=Path.GetFileNameWithoutExtension(target),ext=Path.GetExtension(target);for(int n=1;File.Exists(target)||Directory.Exists(target);n++)target=Path.Combine(folder,stem+"-"+n.ToString("D2")+ext);}
        if(File.Exists(target)||Directory.Exists(target))throw new IOException("同名ファイルが存在します");
        Directory.CreateDirectory(folder);CheckAncestors(folder);
        File.Move(file,target,false);
        if(!File.Exists(target)||File.Exists(file))throw new IOException("移動結果を確認できません");
        return target;
    }
}
