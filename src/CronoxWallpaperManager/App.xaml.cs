using System.Windows;
namespace CronoxWallpaperManager;
public partial class App : Application
{
    private Mutex? instance;
    private bool owns;
    protected override void OnStartup(StartupEventArgs e)
    {
        try{L.Set(Storage.Load().Language);}catch{L.Set(null);}
        instance=new Mutex(true,@"Local\CronoxWallpaperManager-v01",out owns);
        if(!owns){MessageBox.Show(L.T("Cronox Wallpaper Manager 已运行。为避免重复转换及并发控制，只允许一个实例。","Cronox Wallpaper Manager is already running. Only one instance is allowed to avoid duplicate conversions and concurrent device control."),"CWM");Shutdown();return;}
        base.OnStartup(e);
    }
    protected override void OnExit(ExitEventArgs e){if(owns)instance?.ReleaseMutex();instance?.Dispose();base.OnExit(e);}
}
