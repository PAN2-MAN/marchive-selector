using System;
using System.IO;

internal static class RecycleRules {
    // Read-only preflight. Passing these checks does not guarantee shell recycling.
    public static void Validate(string file,string allowedRoot){
        if(!OperatingSystem.IsWindows())throw new IOException("Windows以外ではごみ箱を利用できません");
        string path=Path.GetFullPath(file);
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(allowedRoot));
        if(!path.StartsWith(root.EndsWith(Path.DirectorySeparatorChar)?root:root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("許可されたフォルダの外にあるファイルです");
        if(!File.Exists(path))throw new IOException("対象ファイルが見つかりません");
        var drive=new DriveInfo(Path.GetPathRoot(path)!);
        if(!drive.IsReady||drive.DriveType!=DriveType.Fixed)throw new IOException("固定ローカルドライブ以外はごみ箱操作の対象外です");
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("リンクファイルは対象外です");
        for(var d=new DirectoryInfo(Path.GetDirectoryName(path)!);d!=null;d=d.Parent)
            if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("リンクを経由するフォルダは対象外です");
    }
}
