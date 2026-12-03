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
    public static async Task ConvertCompatible(string source,string target,VideoInfo info,Action<double?>? percent,CancellationToken ct){
        // 18 MB target leaves headroom for MP4 overhead and encoder variation.
        int kbps=(int)Math.Clamp(18_000_000*8/info.Duration/1000,16,5500);string partial=target+".partial.mp4";
        try{
            // Preserve the source frame rate up to 60 fps; H.264 High level 3.2 matches a verified official output.
            var fps=Math.Clamp(info.Fps,1,60).ToString("0.###",CultureInfo.InvariantCulture);
            for(int attempt=0;attempt<3;attempt++){
                ct.ThrowIfCancellationRequested();percent?.Invoke(0);
                await Run("ffmpeg",new[]{"-y","-hide_banner","-nostdin","-v","error","-xerror","-i",source,"-map","0:v:0","-vf","scale=1440:346:force_original_aspect_ratio=increase:force_divisible_by=2,crop=1440:346,setsar=1","-c:v","libx264","-profile:v","high","-level:v","3.2","-pix_fmt","yuv420p","-r",fps,"-preset","medium","-b:v",$"{kbps}k","-maxrate",$"{kbps}k","-bufsize",$"{kbps*2}k","-an","-movflags","+faststart","-progress","pipe:1","-nostats",partial},1800,ct,line=>{if(line.StartsWith("out_time_us=")&&long.TryParse(line[12..],out var us))percent?.Invoke(Math.Clamp(us/1e6/info.Duration*100,0,99));});
                if(new FileInfo(partial).Length<=20L*1024*1024)break;
                kbps=Math.Max(8,(int)(kbps*0.8));Storage.Log("Output exceeds size limit; retry at "+kbps+" kbps");
            }
            if(!Mp4Validation.IsValid(partial))throw new IOException("输出无效或超过 20 MiB，请缩短视频。");percent?.Invoke(null);
            await Check(partial,ct);var result=await Probe(partial,ct);if(result.Width!=1440||result.Height!=346||result.Codec!="h264"||result.PixelFormat!="yuv420p"||Math.Abs(result.Duration-info.Duration)>Math.Max(0.5,2/info.Fps))throw new IOException("输出分辨率或时长异常");
            ct.ThrowIfCancellationRequested();File.Move(partial,target,false);
        }finally{if(File.Exists(partial))File.Delete(partial);}
    }
    public static async Task Thumbnail(string source,string target,CancellationToken ct){
        await Run("ffmpeg",new[]{"-y","-hide_banner","-nostdin","-v","error","-i",source,"-map","0:v:0","-frames:v","1","-vf","scale=480:-2","-threads","1","-update","1",target},60,ct);
    }
}
