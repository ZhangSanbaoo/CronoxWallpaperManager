using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.IO;
namespace CronoxWallpaperManager;

public sealed class Wallpaper : INotifyPropertyChanged
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Source { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Managed { get; set; }
    private bool enabled = false;
    public bool Enabled { get => enabled; set { enabled=value; Notify(); Notify(nameof(Origin)); } }
    public string Cache { get; set; } = "";
    public string Thumb { get; set; } = "";
    public long SourceLength { get; set; }
    public long SourceTicks { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string ResolvedSource => Storage.Resolve(Source);
    [System.Text.Json.Serialization.JsonIgnore] public string ResolvedThumb => string.IsNullOrEmpty(Thumb) ? "" : Storage.Resolve(Thumb);
    [System.Text.Json.Serialization.JsonIgnore] public string State => !File.Exists(ResolvedSource) ? L.Get("文件缺失") : Storage.IsReady(this) ? L.Get("已转换") : L.Get("待转换");
    [System.Text.Json.Serialization.JsonIgnore] public string Origin => (Managed ? L.Get("本地库") : L.Get("外部目录"));
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Notify([CallerMemberName] string? p=null) => PropertyChanged?.Invoke(this,new(p));
    public void Refresh() { Notify(nameof(State)); Notify(nameof(ResolvedThumb)); Notify(nameof(Origin)); }
}
public sealed class Playlist : INotifyPropertyChanged {
    public string Name { get; set; }="默认";
    public List<string> Items { get; set; }=new();
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayName=>Name=="默认"?L.T("默认","Default"):Name;
    public event PropertyChangedEventHandler? PropertyChanged;
    public void RefreshLanguage()=>PropertyChanged?.Invoke(this,new(nameof(DisplayName)));
    public override string ToString()=>DisplayName;
}
public sealed class Settings
{
    public int Version { get; set; }=1;
    public bool AutoStart { get; set; }
    public bool AllowDebugLaunch { get; set; }
    public bool AutoConnect { get; set; }=true;
    public bool StartMinimized { get; set; }
    public bool MinimizeToTrayOnClose { get; set; }
    public bool AllowGracefulRestart { get; set; }
    public string Language { get; set; }="";
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double WindowWidth { get; set; }=1180;
    public double WindowHeight { get; set; }=1070;
    public bool RestorePlayback { get; set; }=true;
    public bool ResumeRotation { get; set; }
    public bool CurrentListOnly { get; set; }
    public string LastWallpaperId { get; set; }="";
    public int Minutes { get; set; }=5;
    public bool Random { get; set; }
    public string ActivePlaylist { get; set; }="默认";
    public string RotationPlaylist { get; set; }="";
    public List<Wallpaper> Wallpapers { get; set; }=new();
    public List<string> LinkedFolders { get; set; }=new();
    public List<string> IgnoredSources { get; set; }=new();
    public List<Playlist> Playlists { get; set; }=new(){new()};
}
public static class Storage
{
    public static readonly string Root=AppContext.BaseDirectory;
    public static string Resolve(string path)=>Path.IsPathRooted(path)?path:Path.GetFullPath(Path.Combine(Root,path));
    public static string Relative(string path)=>Path.GetRelativePath(Root,path);
    public static string Config=>Path.Combine(Root,"config.json");
    public static void Init(){foreach(var dir in new[]{"wallpapers","cache","cache/thumbs","logs"})Directory.CreateDirectory(Resolve(dir));}
    public static Settings Load(){ if(!File.Exists(Config))return new(); return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Config),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??new(); }
    public static void Save(Settings s){var tmp=Config+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(s,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,Config,true);}
    public static bool IsReady(Wallpaper w){try{var f=new FileInfo(w.ResolvedSource);return f.Exists && !string.IsNullOrEmpty(w.Cache)&&File.Exists(Resolve(w.Cache))&&Mp4Validation.IsValid(Resolve(w.Cache))&&f.Length==w.SourceLength&&f.LastWriteTimeUtc.Ticks==w.SourceTicks;}catch{return false;}}
    public static void Log(string text){try{File.AppendAllText(Resolve("logs/cwm.log"),$"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");}catch{}}
}
