namespace CronoxWallpaperManager;

internal static class LogStore
{
    private const long Limit=5L*1024*1024;
    private static readonly object Sync=new();
    private static string FileAt(int i)=>Storage.Resolve(i==0?"logs/cwm.log":$"logs/cwm.{i}.log");
    public static void Maintain(){lock(Sync){try{MaintainCore();}catch{}}}
    private static void MaintainCore(){
        var cutoff=DateTime.UtcNow.AddDays(-7);
        for(int i=0;i<=4;i++){var f=new FileInfo(FileAt(i));if(f.Exists&&(f.LastWriteTimeUtc<cutoff||f.Length>Limit))f.Delete();}
    }
    public static void Clear(){lock(Sync){for(int i=0;i<=4;i++)File.Delete(FileAt(i));}}
    public static void Write(string text){lock(Sync){try{
        Directory.CreateDirectory(Storage.Resolve("logs"));
        // Cap a single pathological diagnostic and rotate before exceeding 5 MiB.
        if(text.Length>65536)text=text[..65536]+" [truncated]";
        var bytes=System.Text.Encoding.UTF8.GetBytes($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
        var current=new FileInfo(FileAt(0));
        if(current.Exists&&(current.Length+bytes.Length>Limit||current.LastWriteTimeUtc.Date!=DateTime.UtcNow.Date)){
            if(current.Length>Limit)current.Delete();else{
                File.Delete(FileAt(4));for(int i=3;i>=0;i--)if(File.Exists(FileAt(i)))File.Move(FileAt(i),FileAt(i+1),true);
            }
            MaintainCore();
        }
        using var stream=new FileStream(FileAt(0),FileMode.Append,FileAccess.Write,FileShare.Read);stream.Write(bytes);
    }catch{}}}
}
