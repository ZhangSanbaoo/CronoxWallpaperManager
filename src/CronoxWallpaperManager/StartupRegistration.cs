using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Security.Principal;
namespace CronoxWallpaperManager;

// Interactive, per-user logon task; no stored password and no SYSTEM account.
internal static class StartupRegistration {
    private const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name="CronoxWallpaperManager";
    private const int NotFound=unchecked((int)0x80070002);
    private static string Exe=>Environment.ProcessPath??throw new IOException("Cannot determine executable path");
    private static string Sid { get { using var identity=WindowsIdentity.GetCurrent(); return identity.User?.Value??throw new IOException("Cannot determine user SID"); } }
    private static string TaskName=>Name+"-"+Sid;
    private static dynamic Folder(){
        var type=Type.GetTypeFromProgID("Schedule.Service",true)!;
        dynamic service=Activator.CreateInstance(type)!;
        service.Connect();return service.GetFolder("\\");
    }
    private static dynamic? Find(dynamic folder){try{return folder.GetTask(TaskName);}catch(Exception e) when(IsMissing(e)){return null;}}
    private static bool IsMissing(Exception e){for(Exception? x=e;x!=null;x=x.InnerException)if(x.HResult==NotFound)return true;return false;}
    private static bool IsCurrent(dynamic task){
        dynamic definition=task.Definition;
        if(!(bool)task.Enabled || (int)definition.Principal.RunLevel!=1 || (int)definition.Principal.LogonType!=3 || (int)definition.Actions.Count!=1 || (int)definition.Triggers.Count!=1)return false;
        dynamic action=definition.Actions.Item(1);dynamic trigger=definition.Triggers.Item(1);
        return (int)action.Type==0 && (int)trigger.Type==9 && (bool)trigger.Enabled && string.Equals((string)action.Path,Exe,StringComparison.OrdinalIgnoreCase) && (string)action.Arguments=="--autostart";
    }
    public static bool IsEnabled(){try{dynamic folder=Folder();dynamic? task=Find(folder);return task!=null&&IsCurrent(task);}catch(Exception ex){Storage.Log("Startup task query failed: "+ex.Message);return false;}}
    private static void RemoveLegacy(){using var k=Registry.CurrentUser.OpenSubKey(Key,true);k?.DeleteValue(Name,false);}
    public static void Set(bool enabled){
        dynamic folder=Folder();
        if(!enabled){if(Find(folder)!=null)folder.DeleteTask(TaskName,0);RemoveLegacy();return;}
        var type=Type.GetTypeFromProgID("Schedule.Service",true)!;dynamic service=Activator.CreateInstance(type)!;service.Connect();
        dynamic definition=service.NewTask(0);
        string sid=Sid;
        definition.RegistrationInfo.Description="Launch Cronox Wallpaper Manager with administrator privileges at user logon.";
        definition.Principal.UserId=sid;definition.Principal.LogonType=3;definition.Principal.RunLevel=1;
        definition.Settings.Enabled=true;definition.Settings.StartWhenAvailable=true;
        definition.Settings.DisallowStartIfOnBatteries=false;definition.Settings.StopIfGoingOnBatteries=false;
        definition.Settings.ExecutionTimeLimit="PT0S";definition.Settings.MultipleInstances=2;
        dynamic trigger=definition.Triggers.Create(9);trigger.UserId=sid;trigger.Enabled=true;
        dynamic action=definition.Actions.Create(0);action.Path=Exe;action.Arguments="--autostart";action.WorkingDirectory=Path.GetDirectoryName(Exe)!;
        dynamic registered=folder.RegisterTaskDefinition(TaskName,definition,6,sid,null,3,null);
        if(!IsCurrent(registered))throw new IOException("Elevated startup task verification failed.");
        // Remove the old Run value only after successful registration.
        RemoveLegacy();
    }
    public static void MigrateLegacy(bool savedEnabled){
        using var k=Registry.CurrentUser.OpenSubKey(Key);
        bool legacy=k?.GetValue(Name) is string;
        dynamic folder=Folder();dynamic? task=Find(folder);
        if(legacy){if(task==null || !IsCurrent(task))Set(true);else RemoveLegacy();}
        else if(savedEnabled && task is not null){dynamic existing=task!;if((bool)existing.Enabled && !IsCurrent(existing))Set(true);}
    }
}
