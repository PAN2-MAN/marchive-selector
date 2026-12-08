using System;
using System.IO;

internal static class RecycleRules {
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct RecycleInfo {
        public uint Size;
        public long Bytes;
        public long Items;
    }
    [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string root,ref RecycleInfo info);
    public static (long Bytes,long Items) Query(string file,string allowedRoot){
        Validate(file,allowedRoot);
        var info=new RecycleInfo{Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf<RecycleInfo>()};
        int hr=SHQueryRecycleBin(Path.GetPathRoot(Path.GetFullPath(file))!,ref info);
        if(hr!=0)throw new IOException("ごみ箱の状態を取得できません："+hr.ToString("X8"));
        return (info.Bytes,info.Items);
    }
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
