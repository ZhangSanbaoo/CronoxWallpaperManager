using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media.Imaging;
namespace CronoxWallpaperManager;

public sealed class CyberView
{
    private static readonly HttpClient Http = new(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false }) { Timeout=TimeSpan.FromSeconds(5) };
    public static readonly string Exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"ASUS CyberView Portal","ASUS CyberView Portal.exe");
    private readonly SemaphoreSlim gate=new(1,1);
    private static string J(object? o)=>JsonSerializer.Serialize(o);
    private static string S(JsonNode? j,string key)=>j?[key]?.GetValue<string>()??"";
    private static async Task<Uri> Target(CancellationToken ct)
    {
        if(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep=>ep.Port==9222&&!IPAddress.IsLoopback(ep.Address)))throw new IOException("9222 调试端口未限制在本机，请退出并重新以安全的调试参数启动。");
        var version=JsonNode.Parse(await Http.GetStringAsync("http://127.0.0.1:9222/json/version",ct));
        if(!S(version,"User-Agent").Contains("asus_cyberview_portal/1.0.5 ",StringComparison.OrdinalIgnoreCase))throw new IOException("当前测试版仅支持已验证的 CyberView Portal 1.0.5。");
        var json=JsonNode.Parse(await Http.GetStringAsync("http://127.0.0.1:9222/json/list",ct)) as JsonArray??throw new IOException("无效的调试接口响应");
        foreach(var t in json){
            if(S(t,"type")!="page")continue;
            if(!Uri.TryCreate(S(t,"url"),UriKind.Absolute,out var page)||!page.IsFile)continue;
            if(!page.LocalPath.Replace('\\','/').EndsWith("/ASUS CyberView Portal/resources/app.asar/out/renderer/index.html",StringComparison.OrdinalIgnoreCase))continue;
            if(Uri.TryCreate(S(t,"webSocketDebuggerUrl"),UriKind.Absolute,out var ws)&&ws.Scheme=="ws"&&ws.Host=="127.0.0.1"&&ws.Port==9222&&ws.AbsolutePath.StartsWith("/devtools/page/",StringComparison.Ordinal))return ws;
        }
        throw new IOException("未找到 CyberView 主页面，请通过调试模式启动官方软件。");
    }
    public async Task<JsonNode?> Evaluate(string expression,int seconds=180,CancellationToken cancellation=default)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);timeout.CancelAfter(TimeSpan.FromSeconds(seconds));var ct=timeout.Token;
        await gate.WaitAsync(ct);
        try{
            using var ws=new ClientWebSocket();ws.Options.Proxy=new WebProxy();
            await ws.ConnectAsync(await Target(ct),ct);
            var body=Encoding.UTF8.GetBytes(J(new{id=1,method="Runtime.evaluate",@params=new{expression,awaitPromise=true,returnByValue=true}}));
            await ws.SendAsync(new ArraySegment<byte>(body),WebSocketMessageType.Text,true,ct);
            var buf=new byte[65536];
            while(true){using var stream=new MemoryStream();WebSocketReceiveResult r;do{r=await ws.ReceiveAsync(new ArraySegment<byte>(buf),ct);if(r.MessageType==WebSocketMessageType.Close)throw new IOException("调试连接已关闭");stream.Write(buf,0,r.Count);if(stream.Length>16*1024*1024)throw new IOException("响应过大");}while(!r.EndOfMessage);
                var root=JsonNode.Parse(stream.ToArray());if(root?["id"]?.GetValue<int>()!=1)continue;
                if(root["error"]!=null)throw new IOException(root["error"]!.ToJsonString());
                var result=root["result"]!;if(result["exceptionDetails"]!=null)throw new IOException(result["exceptionDetails"]!.ToJsonString());
                return result["result"]?["value"]?.DeepClone();
            }
        }catch(OperationCanceledException) when(!cancellation.IsCancellationRequested){throw new TimeoutException("CyberView 调试调用超时；若已提交原生任务，必须先重启官方软件。");}finally{gate.Release();}
    }
    public Task<JsonNode?> Status()=>Evaluate("(async()=>{const a=window.chassisScreen;if(!a)throw Error('chassisScreen API unavailable');const m=await a.media();const c=await a.getCurrentBg();return {count:m.length,current:c?.name||'',path:c?.path||'',mode:await a.transportMode()};})()",15);
    // A cancelled CDP wait does not cancel the vendor's native worker. Persist a
    // barrier across CWM restarts; only a new CyberView browser instance clears it.
    private static string Barrier => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CronoxWallpaperManager","native-pending.txt");
    private static async Task<string> BrowserId(CancellationToken ct){
        await Target(ct);
        var v=JsonNode.Parse(await Http.GetStringAsync("http://127.0.0.1:9222/json/version",ct));
        var id=S(v,"webSocketDebuggerUrl");if(string.IsNullOrWhiteSpace(id))throw new IOException("无法识别 CyberView 实例");return id;
    }
    private static async Task EnsureIdle(CancellationToken ct){
        if(!File.Exists(Barrier))return;
        var previous=File.ReadAllText(Barrier);var current=await BrowserId(ct);
        if(previous==current)throw new IOException("上次华硕任务状态未确认。请从托盘完全退出 CyberView，再以调试模式启动并连接；不要直接重试。");
        File.Delete(Barrier);
    }
    private static async Task MarkPending(CancellationToken ct){
        await EnsureIdle(ct);var id=await BrowserId(ct);Directory.CreateDirectory(Path.GetDirectoryName(Barrier)!);File.WriteAllText(Barrier,id);
    }
    public async Task Prepare(Wallpaper w,Action<string> progress,Action persist,Action<double?>? percent=null,CancellationToken ct=default)
    {
        ct.ThrowIfCancellationRequested();
        if(Storage.IsReady(w)){try{var cached=Storage.Resolve(w.Cache);await VideoDecode.Check(cached,ct);var cachedInfo=await VideoDecode.Probe(cached,ct);if(cachedInfo.Width!=1440||cachedInfo.Height!=346||cachedInfo.Codec!="h264"||cachedInfo.PixelFormat!="yuv420p")throw new IOException("旧缓存尺寸异常");percent?.Invoke(100);return;}catch(OperationCanceledException){throw;}catch(Exception ex){Storage.Log("Invalid previous cache: "+ex.Message);w.Cache="";persist();w.Refresh();}}
        var source=w.ResolvedSource;var sourceInfo=new FileInfo(source);
        if(!sourceInfo.Exists)throw new FileNotFoundException("源视频不存在",source);
        if(sourceInfo.Length>Storage.MaxSourceBytes)throw new IOException("源视频超过 20 MiB");
        if(sourceInfo.Length==0)throw new IOException("源视频为空");
        long size=sourceInfo.Length,ticks=sourceInfo.LastWriteTimeUtc.Ticks;
        percent?.Invoke(null);progress("正在完整解码检查源视频…");
        await VideoDecode.Check(source,ct);
        var info=await VideoDecode.Probe(source,ct);
        string cacheRel="cache/CWM_"+Guid.NewGuid().ToString("N")[..16]+".mp4",cachePath=Storage.Resolve(cacheRel);
        string thumbPath=Storage.Resolve("cache/thumbs/"+Guid.NewGuid().ToString("N")+".png");
        string? original=null;bool committed=false;
        try{
            {
                await EnsureIdle(ct);
                // Follow the official renderer: frame-based centered crop, full duration uses 0,0.
                progress("获取华硕预览帧与视频信息…");
                var meta=await Evaluate($"(async()=>{{const p={J(source)};const info=await window.media.mediaInfoGet(p);const frame=await window.media.mediaFrameGet(p);return {{info,frame}};}})()",120,ct);
                string frame=S(meta,"frame");int width,height;
                using(var fs=File.OpenRead(frame)){var image=BitmapDecoder.Create(fs,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];width=image.PixelWidth;height=image.PixelHeight;}
                if(width!=info.Width||height!=info.Height){throw new IOException("华硕预览帧与实际视频尺寸不同，无法安全裁剪。");}
                const double ratio=320.0/77.0;int cw=width,ch=height;if(width/(double)height>ratio)cw=(int)Math.Floor(height*ratio);else ch=(int)Math.Floor(width/ratio);
                cw&=~1;ch&=~1;int x=((width-cw)/2)&~1,y=((height-ch)/2)&~1;if(cw<2||ch<2){throw new IOException("裁剪尺寸无效");}
                Storage.Log($"Native input: {source}; {width}x{height}; duration={info.Duration}; crop={x},{y},{cw},{ch}; output=1440x346; start=0,end=0");
                progress("华硕原生转换…");
                // Run asynchronously in renderer so polling is not blocked by the CDP gate.
                sourceInfo.Refresh();if(!sourceInfo.Exists||sourceInfo.Length!=size||sourceInfo.LastWriteTimeUtc.Ticks!=ticks||sourceInfo.Length>Storage.MaxSourceBytes)throw new IOException("转换期间源视频已变化");
                await MarkPending(ct);
                var job=Guid.NewGuid().ToString("N");var key=J(job);
                await Evaluate($@"(async()=>{{const a=window.chassisScreen;window.__cwmJobs??={{}};const j=window.__cwmJobs[{key}]={{events:[],state:'running'}};const b=await a.media();if(!window.__cwmListener){{window.__cwmListener=true;a.mediaOnFileHandleProcessProgress((t,e,i,v,n)=>{{const q=window.__cwmJobs?.[window.__cwmActive];if(q){{q.events.push({{t:String(t??''),error:e?String(e):'',path:String(i??''),value:Number(v),n:String(n??'')}});if(q.events.length>512)q.events.shift();}}}});}}window.__cwmActive={key};a.mediaVideoAdd({J(source)},{{x:{x},y:{y}}},{cw},{ch},'320:77',1440,346,0,0).then(async r=>{{const c=await a.media(),m=r?.media;j.media=m;j.session=String(r?.session??'');j.owned=!!m&&!b.some(q=>q.path===m.path)&&c.some(q=>q.path===m.path);j.state='returned';}}).catch(e=>{{j.error=String(e);j.state='failed';}});return true;}})()",30,ct);
                var elapsed=System.Diagnostics.Stopwatch.StartNew();double last=0;var lastChange=elapsed.Elapsed;bool terminal=false;int loggedBucket=-1;
                while(elapsed.Elapsed<TimeSpan.FromMinutes(10)){
                    ct.ThrowIfCancellationRequested();
                    var raw=await Evaluate($"window.__cwmJobs?.[{key}]",15,ct);
                    if(raw==null)throw new IOException("华硕页面已重载，转换状态未知");
                    if(S(raw,"state")=="failed")throw new IOException("华硕转换失败："+S(raw,"error"));
                    var m=raw["media"];string candidate=S(m,"path"),session=S(raw,"session"),callbackError="";
                    if(raw["events"] is JsonArray events)foreach(var ev in events){
                        string path=S(ev,"path").Replace('/','\\');bool match=(!string.IsNullOrEmpty(candidate)&&string.Equals(path,candidate,StringComparison.OrdinalIgnoreCase))||string.Equals(path,source,StringComparison.OrdinalIgnoreCase)||(!string.IsNullOrEmpty(session)&&(S(ev,"t")==session||S(ev,"n")==session));
                        if(!match)continue;if(!string.IsNullOrEmpty(S(ev,"error")))callbackError=S(ev,"error");
                        if(ev?["value"] is JsonValue value&&value.TryGetValue<double>(out var number)&&double.IsFinite(number)&&number>last){last=number;lastChange=elapsed.Elapsed;if((int)(number/10)>loggedBucket){loggedBucket=(int)(number/10);Storage.Log($"Native progress: {job}; session={session}; path={path}; progress={number}");}}
                    }
                    percent?.Invoke(last>0?Math.Min(last,99):null);
                    if(S(raw,"state")=="returned"){
                        bool completed=raw["events"] is JsonArray finalEvents&&finalEvents.Any(ev=>{
                            bool ownPath=!string.IsNullOrEmpty(candidate)&&string.Equals(S(ev,"path").Replace('/','\\'),candidate.Replace('/','\\'),StringComparison.OrdinalIgnoreCase);
                            bool ownSession=!string.IsNullOrEmpty(session)&&(S(ev,"t")==session||S(ev,"n")==session);
                            return (ownPath||ownSession)&&string.IsNullOrEmpty(S(ev,"error"))&&ev?["value"] is JsonValue v&&v.TryGetValue<double>(out var number)&&number>=100;
                        });
                        if(completed){
                            // Worker completion is independent of media ownership and cache validation.
                            terminal=true;File.Delete(Barrier);
                            if(!string.IsNullOrEmpty(callbackError))throw new IOException("华硕转换回调错误："+callbackError);
                            if(raw["owned"]?.GetValue<bool>()!=true||string.IsNullOrEmpty(candidate))throw new IOException("无法确认临时媒体所有权");
                            var expected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"asus_cyberview_portal","LCM GR","media");
                            if(!string.Equals(Path.GetDirectoryName(Path.GetFullPath(candidate)),expected,StringComparison.OrdinalIgnoreCase)||!Path.GetExtension(candidate).Equals(".mp4",StringComparison.OrdinalIgnoreCase))throw new IOException("临时媒体路径异常");
                            original=candidate;break;
                        }
                    }
                    if(!string.IsNullOrEmpty(callbackError))throw new IOException("华硕转换回调错误："+callbackError);
                    if(elapsed.Elapsed-lastChange>TimeSpan.FromSeconds(90))throw new IOException("华硕转换进度 90 秒无变化；后台状态未知，请重启 CyberView 后再试。");
                    await Task.Delay(500,ct);
                }
                if(!terminal||original==null)throw new IOException("未收到华硕完成回调，禁止启动下一项原生任务。");
                // A terminal callback has been seen; still require a valid stable file.
                await Mp4Validation.CopyWhenComplete(original,cachePath,progress,()=>Task.FromResult(true),ct);
                await Evaluate($"(()=>{{if(window.__cwmActive==={key})window.__cwmActive=null;delete window.__cwmJobs[{key}];return true;}})()",15,ct);
                await VideoDecode.Check(cachePath,ct);
                var outputInfo=await VideoDecode.Probe(cachePath,ct);if(outputInfo.Width!=1440||outputInfo.Height!=346||outputInfo.Codec!="h264"||outputInfo.PixelFormat!="yuv420p"||Math.Abs(outputInfo.Duration-info.Duration)>Math.Max(0.5,2/info.Fps))throw new IOException("官方转换结果尺寸或时长异常");
            }
            await VideoDecode.Thumbnail(cachePath,thumbPath,ct);
            sourceInfo.Refresh();if(sourceInfo.Length!=size||sourceInfo.LastWriteTimeUtc.Ticks!=ticks)throw new IOException("转换期间源视频已变化");
            ct.ThrowIfCancellationRequested();
            var oldEngine=w.CacheEngine;var oldCache=w.Cache;var oldThumb=w.Thumb;var oldLength=w.SourceLength;var oldTicks=w.SourceTicks;
            w.CacheEngine=Storage.NativeEngine;w.Cache=cacheRel;w.Thumb=Storage.Relative(thumbPath);w.SourceLength=size;w.SourceTicks=ticks;
            try{persist();committed=true;}catch{w.CacheEngine=oldEngine;w.Cache=oldCache;w.Thumb=oldThumb;w.SourceLength=oldLength;w.SourceTicks=oldTicks;w.Refresh();throw;}w.Refresh();
            if(original!=null){
                progress("清理本次生成的官方临时媒体…");
                try{await MarkPending(ct);var deleted=await Evaluate($@"(async()=>{{const a=window.chassisScreen,p={J(original)};const b=await a.media(),c=await a.getCurrentBg();if(!b.some(m=>m.path===p)||c?.path===p)return false;await a.mediaDelete(p);return !(await a.media()).some(m=>m.path===p);}})()",30,ct);File.Delete(Barrier);if(deleted?.GetValue<bool>()!=true)Storage.Log("Temporary vendor record preserved: "+original);}
                catch(Exception ex){Storage.Log("Cleanup not confirmed: "+original+" "+ex.Message);}
            }
            ct.ThrowIfCancellationRequested();percent?.Invoke(100);progress("转换完成，缓存已验证。");
        }finally{if(!committed){foreach(var path in new[]{cachePath,thumbPath})try{File.Delete(path);}catch{}}}
    }
    public async Task<bool> RestartPending(CancellationToken ct){
        if(!File.Exists(Barrier))return true;
        var previous=File.ReadAllText(Barrier);
        if(await BrowserId(ct)!=previous){await EnsureIdle(ct);return true;}
        var snapshot=CyberViewStartup.Inspect();
        if(snapshot.Unknown||!snapshot.Debug||snapshot.Pids.Count==0)return false;
        ct.ThrowIfCancellationRequested();
        CyberViewStartup.ClosePending(snapshot.Pids);
        var watch=System.Diagnostics.Stopwatch.StartNew();
        while(watch.Elapsed<TimeSpan.FromSeconds(10)){
            ct.ThrowIfCancellationRequested();var state=CyberViewStartup.Inspect();
            if(state.Unknown)return false;
            if(state.Pids.Count==0&&!System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==9222))break;
            await Task.Delay(250,ct);
        }
        var remaining=CyberViewStartup.Inspect();
        if(remaining.Unknown||remaining.Pids.Count!=0||System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==9222))return false;
        ct.ThrowIfCancellationRequested();
        using var proc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Exe,"--remote-debugging-port=9222 --remote-debugging-address=127.0.0.1 --startupWithMinimize"){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(Exe)!});
        watch.Restart();
        while(watch.Elapsed<TimeSpan.FromSeconds(25)){
            ct.ThrowIfCancellationRequested();
            try{if(await BrowserId(ct)!=previous){await Status();await EnsureIdle(ct);return true;}}catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}catch{}
            await Task.Delay(500,ct);
        }
        return false;
    }
    public async Task<bool> HasPending(CancellationToken ct){if(!File.Exists(Barrier))return false;try{await EnsureIdle(ct);return false;}catch(OperationCanceledException){throw;}catch{return true;}}
    public async Task Play(Wallpaper w,CancellationToken ct=default)
    {
        await EnsureIdle(ct);
        if(!Storage.IsReady(w))throw new IOException("视频未转换或源文件已修改");
        var path=Storage.Resolve(w.Cache);var name=Path.GetFileName(path);
        var media=new{type="MP4",path,ratio="320:77",name,thumb="",width=1440,height=346};
        Storage.Log($"Applying {path} ({new FileInfo(path).Length} bytes)");
        await MarkPending(ct);
        var result=await Evaluate($@"(async()=>{{const a=window.chassisScreen,m={J(media)};const before=await a.getCurrentBg();if(before?.path===m.path)return {{ok:true,current:before.name,path:before.path,unchanged:true}};const r=await a.changeBg(m);const c=await a.getCurrentBg();return {{ok:r===true&&c?.path===m.path,current:c?.name,result:r,path:c?.path}};}})()",300,ct);
        File.Delete(Barrier);
        Storage.Log("Playback response: "+result?.ToJsonString());
        if(result?["ok"]?.GetValue<bool>()!=true)throw new IOException("播放接口未确认成功："+result?.ToJsonString());
    }
}
