using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace CronoxWallpaperManager;

// Windows process inspection. Unknown identity or command line fails closed.
internal static class CyberViewStartup
{
    internal sealed record Snapshot(List<int> Pids,bool Debug,bool Unknown);
    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString { public ushort Length,MaximumLength; public IntPtr Buffer; }
    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process,int infoClass,IntPtr buffer,int length,out int returned);
    private static string Arguments(Process p){
        const int ProcessCommandLineInformation=60;
        NtQueryInformationProcess(p.Handle,ProcessCommandLineInformation,IntPtr.Zero,0,out int size);
        if(size<Marshal.SizeOf<UnicodeString>()||size>1024*1024)throw new IOException("Cannot query process command line size: "+size);
        var buffer=Marshal.AllocHGlobal(size);
        try{
            int status=NtQueryInformationProcess(p.Handle,ProcessCommandLineInformation,buffer,size,out _);
            if(status!=0)throw new IOException($"Command line query failed: 0x{status:X8}");
            var data=Marshal.PtrToStructure<UnicodeString>(buffer);
            long offset=data.Buffer.ToInt64()-buffer.ToInt64();
            if(offset<0||offset+data.Length>size||data.Length%2!=0)throw new IOException("Invalid command line buffer");
            return Marshal.PtrToStringUni(data.Buffer,data.Length/2)??throw new IOException("Empty command line");
        }finally{Marshal.FreeHGlobal(buffer);}
    }
    private static bool DebugArguments(string args)=>Regex.IsMatch(args,@"(?:^|\s|""|')--remote-debugging-(?:port|pipe)(?:[=\s""']|$)",RegexOptions.IgnoreCase);
    private static bool IsInstalled(Process p,int session)=>p.SessionId==session&&string.Equals(Path.GetFullPath(p.MainModule?.FileName??throw new IOException("No executable path")),Path.GetFullPath(CyberView.Exe),StringComparison.OrdinalIgnoreCase);
    internal static Snapshot Inspect(){
        using var self=Process.GetCurrentProcess();int session=self.SessionId;
        var ids=new List<int>();bool debug=false,unknown=false;
        foreach(var p in Process.GetProcessesByName("ASUS CyberView Portal"))using(p){
            try{
                if(p.HasExited||p.SessionId!=session)continue;
                if(!IsInstalled(p,session)){unknown=true;Storage.Log($"CyberView PID {p.Id}: unexpected executable path");continue;}
                ids.Add(p.Id);var args=Arguments(p);if(string.IsNullOrWhiteSpace(args))throw new IOException("Empty process command line");
                debug|=DebugArguments(args);
            }catch(Exception ex){try{if(p.HasExited)continue;}catch{}unknown=true;Storage.Log($"CyberView PID {p.Id}: inspection failed: {ex.Message}");}
        }
        return new(ids,debug,unknown);
    }
    internal static void ClosePending(IEnumerable<int> ids){
        using var self=Process.GetCurrentProcess();int session=self.SessionId;
        foreach(int id in ids){try{using var p=Process.GetProcessById(id);if(!p.HasExited&&IsInstalled(p,session))p.Kill();}catch(ArgumentException){}catch(Exception ex){Storage.Log($"Recovery PID {id}: {ex.Message}");}}
    }
    internal static void Close(IEnumerable<int> ids,bool force){
        using var self=Process.GetCurrentProcess();int session=self.SessionId;
        foreach(int id in ids){
            try{
                // Recheck identity, arguments and listener immediately before each action.
                if(System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==9222))return;
                using var p=Process.GetProcessById(id);
                if(p.HasExited||!IsInstalled(p,session)||DebugArguments(Arguments(p)))continue;
                if(force){p.Kill();Storage.Log($"Terminated standard CyberView PID {id}");}
                else if(p.MainWindowHandle!=IntPtr.Zero)p.CloseMainWindow();
            }catch(ArgumentException){}catch(Exception ex){Storage.Log($"CyberView PID {id}: close/terminate failed: {ex.Message}");}
        }
    }
}
