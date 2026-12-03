using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text.Json;
namespace CronoxWallpaperManager;
internal static class VideoDecode
{
    internal record VideoInfo(int Width,int Height,double Duration,double Fps,string Codec,string PixelFormat);
    private static string Locate(string tool){
        var vendor=Path.GetDirectoryName(CyberView.Exe)!;
        // Prefer a current user-installed decoder over the vendor's older bundled one.
        foreach(var dir in new[]{Storage.Resolve("tools")}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries)).Concat(new[]{Path.Combine(vendor,"bin"),vendor})){
            try{var path=Path.Combine(dir.Trim('"'),tool+".exe");if(File.Exists(path))return path;}catch(ArgumentException){}
        }
        var root=Path.Combine(vendor,"resources","app.asar.unpacked");if(Directory.Exists(root)){try{var found=Directory.EnumerateFiles(root,tool+".exe",SearchOption.AllDirectories).FirstOrDefault();if(found!=null)return found;}catch(IOException){}catch(UnauthorizedAccessException){}}
        throw new IOException("找不到 "+tool+"。请安装 FFmpeg（包含 ffprobe）或将工具放入软件 tools 目录。");
    }
    private static async Task<string> Run(string tool,IEnumerable<string> args,int seconds,CancellationToken ct,Action<string>? line=null){
        ct.ThrowIfCancellationRequested();var si=new ProcessStartInfo(Locate(tool)){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};foreach(var a in args)si.ArgumentList.Add(a);
        using var p=Process.Start(si)??throw new IOException("无法启动 "+tool);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(seconds));var token=timeout.Token;
        var stderr=p.StandardError.ReadToEndAsync();var stdout=new System.Text.StringBuilder();
        try{
            while(await p.StandardOutput.ReadLineAsync(token) is string text){if(line==null)stdout.AppendLine(text);else line(text);}
            await p.WaitForExitAsync(token);var errors=await stderr;
            if(p.ExitCode!=0||!string.IsNullOrWhiteSpace(errors))throw new IOException(tool+" 失败："+errors[..Math.Min(errors.Length,1200)]);
            return stdout.ToString();
        }catch(OperationCanceledException){try{if(!p.HasExited)p.Kill(true);await p.WaitForExitAsync();}catch(Exception ex){Storage.Log("Process cancellation: "+ex.Message);}ct.ThrowIfCancellationRequested();throw new IOException(tool+" 处理超时");}
        catch{try{if(!p.HasExited)p.Kill(true);await p.WaitForExitAsync();}catch{}throw;}
    }
    public static async Task<VideoInfo> Probe(string path,CancellationToken ct){
        var raw=await Run("ffprobe",new[]{"-v","error","-select_streams","v:0","-show_entries","stream=width,height,avg_frame_rate,codec_name,pix_fmt:format=duration","-of","json",path},30,ct);
        using var json=JsonDocument.Parse(raw);var root=json.RootElement;var stream=root.GetProperty("streams")[0];
        if(!double.TryParse(root.GetProperty("format").GetProperty("duration").GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var duration)||!double.IsFinite(duration)||duration<=0)throw new IOException("无法获取有效的视频时长");
        double fps=30;var rate=stream.GetProperty("avg_frame_rate").GetString()?.Split('/');if(rate?.Length==2&&double.TryParse(rate[0],NumberStyles.Float,CultureInfo.InvariantCulture,out var a)&&double.TryParse(rate[1],NumberStyles.Float,CultureInfo.InvariantCulture,out var b)&&b>0&&a>0)fps=a/b;
        return new(stream.GetProperty("width").GetInt32(),stream.GetProperty("height").GetInt32(),duration,fps,stream.GetProperty("codec_name").GetString()??"",stream.GetProperty("pix_fmt").GetString()??"");
    }
    public static async Task Check(string path,CancellationToken ct=default){
        await Run("ffmpeg",new[]{"-hide_banner","-nostdin","-v","error","-xerror","-i",path,"-map","0:v:0","-an","-f","null","-"},600,ct);Storage.Log("Decode validated: "+path);
    }
    public static async Task Thumbnail(string source,string target,CancellationToken ct){
        await Run("ffmpeg",new[]{"-y","-hide_banner","-nostdin","-v","error","-i",source,"-map","0:v:0","-frames:v","1","-vf","scale=480:-2","-threads","1","-update","1",target},60,ct);
    }
}
