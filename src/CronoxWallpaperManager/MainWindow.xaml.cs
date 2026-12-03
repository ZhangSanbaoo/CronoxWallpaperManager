using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;
namespace CronoxWallpaperManager;

public partial class MainWindow : Window
{
    private Settings settings=new();
    private readonly ObservableCollection<Wallpaper> library=new();
    private readonly CyberView cyber=new();
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    private ICollectionView? view;
    private Playlist? active;
    private Playlist? rotationPlaylist;
    private bool CurrentListOnly => ViewBox.SelectedIndex == 1;
    private bool loaded,busy,running,suppress,connected,rotationTick;
    private bool startupRestorePending=true, startupInProgress, exiting;
    private WF.NotifyIcon? tray;
    private System.Drawing.Icon? trayIcon;
    private DateTime next=DateTime.MaxValue;
    private string? playingId;
    private string? playingPath;
    private bool previewing,batchRunning,batchCancel,closeRequested;
    private CancellationTokenSource? operation;
    
    private DateTime logCheck=DateTime.UtcNow.AddHours(1);
    private void SetProgress(double? value){WorkProgress.IsIndeterminate=!value.HasValue;if(value.HasValue)WorkProgress.Value=value.Value;ProgressText.Text=value.HasValue?(L.English ? $"Current video: {value.Value:0}%" : $"当前视频：{value.Value:0}%"):L.Get("当前视频：处理中（等待实际进度）");}
    public MainWindow()
    {
        InitializeComponent();
        try{
            Storage.Init(); LogStore.Maintain(); settings=Storage.Load(); Storage.CleanOldPartials(); L.Set(settings.Language); settings.Language=L.Language;
            try{StartupRegistration.MigrateLegacy(settings.AutoStart);}catch(Exception ex){Storage.Log("Startup migration failed: "+ex.Message);}
            settings.Wallpapers??=new();settings.Playlists??=new();settings.LinkedFolders??=new();settings.IgnoredSources??=new();
            if(settings.Playlists.Count==0)settings.Playlists.Add(new());
            settings.Minutes=Math.Clamp(settings.Minutes,1,1440);
            var work=SystemParameters.WorkArea;
            var requestedWidth=double.IsFinite(settings.WindowWidth)?settings.WindowWidth:1180;
            var requestedHeight=double.IsFinite(settings.WindowHeight)?settings.WindowHeight:1070;
            // Scale down as a pair where possible, preserving the requested aspect ratio.
            var scale=Math.Min(1,Math.Min(work.Width/Math.Max(1,requestedWidth),work.Height/Math.Max(1,requestedHeight)));
            Width=Math.Clamp(requestedWidth*scale,MinWidth,Math.Max(MinWidth,work.Width));
            Height=Math.Clamp(requestedHeight*scale,MinHeight,Math.Max(MinHeight,work.Height));
            if(settings.WindowLeft is double left && settings.WindowTop is double top && double.IsFinite(left) && double.IsFinite(top) && left>=work.Left && top>=work.Top && left+Width<=work.Right && top+Height<=work.Bottom){WindowStartupLocation=WindowStartupLocation.Manual;Left=left;Top=top;}
            foreach(var w in settings.Wallpapers){library.Add(w);w.PropertyChanged+=WallpaperChanged;}
            Library.ItemsSource=library;view=CollectionViewSource.GetDefaultView(library);view.Filter=o=>o is Wallpaper w&&w.Name.Contains(SearchBox.Text,StringComparison.OrdinalIgnoreCase)&&(!CurrentListOnly||active?.Items.Contains(w.Id)==true);
            PlaylistBox.ItemsSource=settings.Playlists;PlaylistBox.SelectedItem=settings.Playlists.FirstOrDefault(p=>p.Name==settings.ActivePlaylist)??settings.Playlists[0];
            active=(Playlist?)PlaylistBox.SelectedItem;
            RotationBox.ItemsSource=settings.Playlists;
            rotationPlaylist=settings.Playlists.FirstOrDefault(p=>p.Name==settings.RotationPlaylist)??active;
            RotationBox.SelectedItem=rotationPlaylist;
            settings.RotationPlaylist=rotationPlaylist?.Name??"";
            ViewBox.SelectedIndex=settings.CurrentListOnly?1:0;
            MinutesBox.Text=settings.Minutes.ToString();ModeBox.SelectedIndex=settings.Random?1:0;
            loaded=true;SwitchPlaylist();Library.UnselectAll();UpdateControls();
            timer.Tick+=Timer_Tick;timer.Start();
            Loaded+=async (_,_)=>{CreateTray();if(settings.StartMinimized){WindowState=WindowState.Minimized;if(tray!=null)Hide();}await DiscoverFolders();await RestoreStartup();};
        }catch(Exception ex){MessageBox.Show(this,L.Get("无法载入配置或写入目录：\n")+L.Message(ex.Message)+L.Get("\n请把程序放在可写的文件夹中。"),"CWM",MessageBoxButton.OK,MessageBoxImage.Error);Close();}
    }
    private void Say(string message){ActivityText.Text=message;ActivityText.ToolTip=message;Storage.Log(message);}
    private void Save(){if(!loaded)return;settings.Wallpapers=library.ToList();if(WindowState==WindowState.Normal&&IsVisible){settings.WindowWidth=Width;settings.WindowHeight=Height;settings.WindowLeft=Left;settings.WindowTop=Top;}Storage.Save(settings);}
    private void SaveSafe(){try{Save();}catch(Exception ex){Say(L.Get("保存配置失败：")+L.Message(ex.Message));}}
    private void WallpaperChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(suppress||!loaded||e.PropertyName!=nameof(Wallpaper.Enabled)||sender is not Wallpaper w||active==null)return;
        if(w.Enabled){if(!active.Items.Contains(w.Id))active.Items.Add(w.Id);}else active.Items.RemoveAll(i=>i==w.Id);
        SaveSafe();UpdateCount();
    }
    private void UpdateCount(){
        LibraryCount.Text=(L.English ? $"{Library.Items.Count} / {library.Count} videos · {Library.SelectedItems.Count} selected" : $"{Library.Items.Count} / {library.Count} 个视频 · 已选中 {Library.SelectedItems.Count}");
        EmptyHint.Visibility=Library.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyHint.Text=CurrentListOnly?L.Get("此列表没有匹配的壁纸。切换到全部壁纸，选择视频后加入列表。"):L.Get("没有匹配的壁纸。导入视频或关联目录。");
        ListHeading.Text=CurrentListOnly?active?.DisplayName??L.Get("当前列表"):L.Get("全部壁纸");
        PlaylistCount.Text=(L.English ? $"Current playlist · {active?.Items.Count??0} items" : $"当前列表 · {active?.Items.Count??0} 项");
    }
    private void SwitchPlaylist()
    {
        if(active==null)return;
        suppress=true;
        try{
            active.Items=active.Items.Where(i=>library.Any(w=>w.Id==i)).Distinct().ToList();
            foreach(var w in library)w.Enabled=active.Items.Contains(w.Id);
            if(view is ListCollectionView orderedView){
                orderedView.CustomSort=CurrentListOnly?new PlaylistOrder(active.Items):null;
            }
            Library.UnselectAll();view?.Refresh();settings.ActivePlaylist=active.Name;settings.CurrentListOnly=CurrentListOnly;
        }finally{suppress=false;}
        SaveSafe();UpdateControls();
    }
    private sealed class PlaylistOrder : System.Collections.IComparer {
        private readonly Dictionary<string,int> order;
        public PlaylistOrder(List<string> ids){order=ids.Select((id,i)=>(id,i)).ToDictionary(x=>x.id,x=>x.i);}
        public int Compare(object? a,object? b){int Index(object? x)=>x is Wallpaper w&&order.TryGetValue(w.Id,out var n)?n:int.MaxValue;return Index(a).CompareTo(Index(b));}
    }
    private void View_Changed(object sender,SelectionChangedEventArgs e){if(loaded&&!suppress)SwitchPlaylist();}
    private void Rotation_Changed(object sender,SelectionChangedEventArgs e){if(!loaded||suppress)return;rotationPlaylist=RotationBox.SelectedItem as Playlist;settings.RotationPlaylist=rotationPlaylist?.Name??"";if(running)StopRotation();SaveSafe();UpdateControls();}
    private void RefreshPlaylistPickers(Playlist edit,Playlist? playback){
        suppress=true;try{PlaylistBox.Items.Refresh();RotationBox.Items.Refresh();PlaylistBox.SelectedItem=edit;RotationBox.SelectedItem=playback??edit;active=edit;rotationPlaylist=playback??edit;settings.RotationPlaylist=rotationPlaylist.Name;}finally{suppress=false;}
        SwitchPlaylist();
    }
    private void UpdateNext(){
        NextText.Visibility=settings.Random?Visibility.Collapsed:Visibility.Visible;
        if(settings.Random)return;
        var q=Queue();var idx=q.FindIndex(w=>w.Id==playingId);
        NextText.Text=q.Count==0?L.Get("下一个：—"):(L.English ? $"Up next: {q[(idx+1)%q.Count].Name}" : $"下一个：{q[(idx+1)%q.Count].Name}");
        NextText.ToolTip=NextText.Text;
    }
    private void UpdateControls()
    {
        foreach(var b in new[]{ConnectButton,LaunchButton,ImportButton,FolderButton,ScanButton,NewPlaylistButton,RemovePlaylistButton,UpButton,DownButton,RemoveButton,RenameButton})b.IsEnabled=!busy;
        RemovePlaylistButton.IsEnabled=!busy&&settings.Playlists.Count>1;PlaylistBox.IsEnabled=!busy;ViewBox.IsEnabled=!busy;RotationBox.IsEnabled=!busy&&!running;Library.IsEnabled=!busy;SearchBox.IsEnabled=!busy;
        int count=Library.SelectedItems.Count;bool chosen=count==1;
        foreach(var b in new[]{AllButton,InvertButton,ClearButton,AddToPlaylistButton,RemoveFromPlaylistButton})b.IsEnabled=!busy;
        RemoveButton.IsEnabled=!busy&&count>0;
        int position=chosen&&Library.SelectedItem is Wallpaper selected&&active!=null?active.Items.IndexOf(selected.Id):-1;
        UpButton.IsEnabled=!busy&&CurrentListOnly&&position>0;
        DownButton.IsEnabled=!busy&&CurrentListOnly&&position>=0&&position<(active?.Items.Count??0)-1;
        AddToPlaylistButton.IsEnabled=!busy&&count>0&&active!=null&&!CurrentListOnly;RemoveFromPlaylistButton.IsEnabled=!busy&&count>0&&CurrentListOnly;
        PlayButton.IsEnabled=chosen&&connected&&!busy;ConvertButton.IsEnabled=count>0&&connected&&!busy;PreviewButton.IsEnabled=ExternalPreviewButton.IsEnabled=chosen&&!busy;
        BatchButton.IsEnabled=connected&&!busy&&library.Any(w=>File.Exists(w.ResolvedSource)&&!Storage.IsReady(w));CancelBatchButton.IsEnabled=batchRunning&&!batchCancel;CancelCurrentButton.IsEnabled=operation!=null&&!operation.IsCancellationRequested;RenameButton.IsEnabled=chosen&&!busy&&Library.SelectedItems.Count==1;
        StartButton.IsEnabled=connected&&!busy&&!running&&Queue().Count>0;StopButton.IsEnabled=running;
        MinutesBox.IsEnabled=!busy;ModeBox.IsEnabled=!busy;
        WorkProgress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        if(!busy&&!batchRunning){ProgressText.Text="";WorkProgress.IsIndeterminate=true;}
        SettingsButton.IsEnabled=!busy&&!startupInProgress;
        ConnectButton.IsEnabled=LaunchButton.IsEnabled=!busy&&!startupInProgress;
        if(startupInProgress){foreach(var b in new[]{ImportButton,FolderButton,ScanButton,NewPlaylistButton,RemovePlaylistButton,UpButton,DownButton,RemoveButton,RenameButton,AllButton,InvertButton,ClearButton,AddToPlaylistButton,RemoveFromPlaylistButton,PlayButton,ConvertButton,BatchButton,StartButton,PreviewButton,ExternalPreviewButton})b.IsEnabled=false;Library.IsEnabled=SearchBox.IsEnabled=PlaylistBox.IsEnabled=ViewBox.IsEnabled=RotationBox.IsEnabled=ModeBox.IsEnabled=MinutesBox.IsEnabled=false;}
        UpdateCount();UpdateNext();
    }
    private void SetConnected(bool state,string? message=null)
    {
        connected=state;StatusDot.Fill=new SolidColorBrush(state?Color.FromRgb(88,191,133):Color.FromRgb(151,157,169));
        ConnectionText.Text=message??(state?L.Get("API 已连接"):L.Get("未连接"));ConnectionText.Foreground=new SolidColorBrush(state?Color.FromRgb(116,211,156):Color.FromRgb(169,177,191));
    }
    private async Task RefreshConnection(bool verbose,bool quiet=false)
    {
        if(busy)return;busy=true;UpdateControls();
        try{
            var result=await cyber.Status();SetConnected(true);
            playingPath=result?["path"]?.GetValue<string>();var match=FindPlaying();playingId=match?.Id;
            CurrentText.Text=match?.Name??result?["current"]?.GetValue<string>()??"—";
            Storage.PruneUnreferencedCaches(library,playingPath);
            Say(L.Get("CyberView API 已连接。官方库：")+(result?["count"]?.ToString()??"?")+L.Get(" 个；传输模式：")+(result?["mode"]?.ToString()??"?"));
        }catch(Exception ex){SetConnected(false);if(running)StopRotation();if(!quiet)Say(L.Get("无法连接 CyberView：")+L.Message(ex.Message));if(verbose)MessageBox.Show(this,L.Get("请确认 CyberView 已以调试模式运行。\n\n")+L.Message(ex.Message),L.Get("连接失败"),MessageBoxButton.OK,MessageBoxImage.Information);}
        finally{busy=false;UpdateControls();}
    }
    private async Task RestoreStartup()
    {
        if(!settings.AutoConnect)return;
        startupInProgress=true;UpdateControls();
        try{
            await EnsureCompatibilityMode(settings.AllowDebugLaunch);
            if(!connected&&!IsVisible)tray?.ShowBalloonTip(5000,L.Get("CWM 尚未连接"),ActivityText.Text,WF.ToolTipIcon.Warning);
            await RestorePlaybackOnce();
        }catch(Exception ex){Say(L.Get("启动恢复失败：")+L.Message(ex.Message));}finally{startupInProgress=false;UpdateControls();}
    }
    private static bool DebugPortPresent()=>System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==9222);
    private async Task WaitForDebugInterface(){
        var watch=Stopwatch.StartNew();
        while(watch.Elapsed<TimeSpan.FromSeconds(20)&&!connected){
            if(DebugPortPresent()){await RefreshConnection(false,true);if(connected)return;}
            await Task.Delay(350);
        }
        if(!connected)Say(DebugPortPresent()?L.T("9222 正在监听，但未能验证 CyberView 接口；未结束任何进程。","Port 9222 is listening, but the CyberView API could not be verified; no process was terminated."):L.T("CyberView 调试端口未在等待时间内启动。请查看日志。","CyberView debug port did not start in time. See the log."));
    }
    private async Task EnsureCompatibilityMode(bool allowLaunch){
        // Always inspect the listener and process arguments before attempting CDP.
        SetConnected(false);
        if(DebugPortPresent()){await RefreshConnection(false,true);if(!connected)await WaitForDebugInterface();return;}
        var state=CyberViewStartup.Inspect();
        if(state.Unknown){Say(L.T("无法确认 CyberView 进程身份或启动参数；未结束进程。请查看日志（可能存在权限差异）。","Unable to verify CyberView process identity or arguments; no process was terminated. See the log (permissions may differ)."));return;}
        if(state.Debug){Say(L.T("CyberView 调试模式正在启动…","CyberView debug mode is starting…"));await WaitForDebugInterface();return;}
        if(!allowLaunch){Say(state.Pids.Count>0?L.T("CyberView 正在普通模式运行，自动启动未启用。","CyberView is running in standard mode; automatic launch is disabled."):L.T("CyberView 未运行。","CyberView is not running."));return;}
        if(!File.Exists(CyberView.Exe)){Say(L.Get("未在默认安装位置找到 CyberView Portal。请安装官方软件。"));return;}
        if(state.Pids.Count>0){
            if(!settings.AllowGracefulRestart){Say(L.T("CyberView 正在普通模式运行，自动切换未授权。","CyberView is running in standard mode; automatic switching is not authorized."));return;}
            Say(L.T("正在关闭普通模式 CyberView…","Closing standard-mode CyberView…"));
            CyberViewStartup.Close(state.Pids,false);
            var watch=Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<1200){if(DebugPortPresent())break;if(CyberViewStartup.Inspect().Pids.Count==0)break;await Task.Delay(150);}
            if(DebugPortPresent()){await WaitForDebugInterface();return;}
            state=CyberViewStartup.Inspect();
            if(state.Debug){await WaitForDebugInterface();return;}
            if(state.Unknown){Say(L.T("无法确认剩余 CyberView 进程，已停止自动切换。","Cannot verify remaining CyberView processes; automatic switching stopped."));return;}
            CyberViewStartup.Close(state.Pids,true);
            watch.Restart();
            while(watch.ElapsedMilliseconds<6000){if(DebugPortPresent())break;state=CyberViewStartup.Inspect();if(state.Pids.Count==0||state.Unknown||state.Debug)break;await Task.Delay(200);}
        }
        if(DebugPortPresent()){await WaitForDebugInterface();return;}
        state=CyberViewStartup.Inspect();
        if(state.Debug){await WaitForDebugInterface();return;}
        if(state.Unknown||state.Pids.Count>0){Say(L.T("CyberView 进程未完全退出，已停止启动。请查看日志中的 PID、路径及权限错误。","CyberView processes have not fully exited; launch stopped. See PID, path and permission errors in the log."));return;}
        using var proc=Process.Start(new ProcessStartInfo(CyberView.Exe,"--remote-debugging-port=9222 --remote-debugging-address=127.0.0.1 --startupWithMinimize"){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(CyberView.Exe)!});
        Say(L.Get("正在启动 CyberView…"));await WaitForDebugInterface();
    }
    private async Task<bool> RecoverCyberView(CancellationToken ct){
        if(!settings.AutoRecoverCyberView)return false;
        try{
            ct.ThrowIfCancellationRequested();
            Say(L.T("正在恢复 CyberView…","Recovering CyberView…"));
            if(!await cyber.RestartPending(ct))return false;
            var status=await cyber.Status();SetConnected(true);return !await cyber.HasPending(ct);
        }catch(OperationCanceledException){return false;}catch(Exception ex){SetConnected(false);Storage.Log("Recovery failed: "+ex.Message);return false;}
    }
    private async Task RestorePlaybackOnce(){
        if(!connected||!startupRestorePending)return;
        startupRestorePending=false;
        if(!settings.RestorePlayback){settings.ResumeRotation=false;SaveSafe();return;}
        var resume=settings.ResumeRotation;
        var last=settings.LastWallpaperId;
        var w=library.FirstOrDefault(x=>x.Id==last&&File.Exists(x.ResolvedSource));
        if(!string.IsNullOrEmpty(last)&&w==null){settings.ResumeRotation=false;SaveSafe();Say(L.Get("上次壁纸已不存在，保留当前屏幕并停止自动恢复。请重新选择壁纸。"));return;}
        if(w!=null&&(playingId!=w.Id||!Storage.IsReady(w))){if(!await Execute(w,true))return;}
        if(resume&&Queue().Count>0){running=true;settings.ResumeRotation=true;next=DateTime.UtcNow.AddMinutes(settings.Minutes);SaveSafe();UpdateControls();}
    }
    private void CreateTray(){
        try{
            trayIcon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath??throw new IOException(L.Get("程序路径不可用")));
            var menu=MakeTrayMenu();
            tray=new WF.NotifyIcon{Icon=trayIcon??System.Drawing.SystemIcons.Application,Text="Cronox Wallpaper Manager",ContextMenuStrip=menu,Visible=true};tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(ShowMain);
        }catch(Exception ex){Storage.Log("Tray initialization: "+L.Message(ex.Message));}
    }
    private void ShowMain(){Show();WindowState=WindowState.Normal;Activate();}
    private Wallpaper? FindPlaying()=>string.IsNullOrEmpty(playingPath)?null:library.FirstOrDefault(w=>!string.IsNullOrEmpty(w.Cache)&&string.Equals(Storage.Resolve(w.Cache),playingPath,StringComparison.OrdinalIgnoreCase));
    private async void Connect_Click(object sender,RoutedEventArgs e){if(startupInProgress||busy)return;startupInProgress=true;UpdateControls();try{await EnsureCompatibilityMode(settings.AllowDebugLaunch);await RestorePlaybackOnce();}catch(Exception ex){Say(L.Get("启动失败：")+L.Message(ex.Message));}finally{startupInProgress=false;UpdateControls();}}
    private async void Launch_Click(object sender,RoutedEventArgs e)
    {
        if(busy||startupInProgress)return;
        if(!DebugPortPresent()&&MessageBox.Show(this,L.Get("将以本机调试模式启动 CyberView（127.0.0.1:9222）。调试端口无身份认证，其他本地程序也可能访问。仅在可信电脑上使用，结束轮播后可退出官方软件并正常启动。\n\n是否继续？"),L.Get("启用本地调试"),MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        startupInProgress=true;UpdateControls();try{await EnsureCompatibilityMode(true);await RestorePlaybackOnce();}catch(Exception ex){Say(L.Get("启动失败：")+L.Message(ex.Message));}finally{startupInProgress=false;UpdateControls();}
    }
    private async Task AddPaths(IEnumerable<string> paths,bool copy,bool explicitImport=false)
    {
        if(busy)return;busy=true;UpdateControls();int added=0,skipped=0;var oversized=new List<string>();
        try{
            foreach(var p in paths){
                try{
                    var full=Path.GetFullPath(p);if(!File.Exists(full)||!Path.GetExtension(full).Equals(".mp4",StringComparison.OrdinalIgnoreCase)){skipped++;continue;}
                    if(library.Any(w=>w.ResolvedSource.Equals(full,StringComparison.OrdinalIgnoreCase))){skipped++;continue;}
                    if(!explicitImport&&settings.IgnoredSources.Any(p=>string.Equals(Storage.Resolve(p),full,StringComparison.OrdinalIgnoreCase))){skipped++;continue;}
                    var length=new FileInfo(full).Length;if(length>Storage.MaxSourceBytes){skipped++;oversized.Add($"{Path.GetFileName(full)} ({length/1048576.0:F2} MiB)");continue;}
                    string source=full;
                    if(copy){var destination=Storage.Resolve(Path.Combine("wallpapers",Path.GetFileName(full)));
                        if(!string.Equals(full,destination,StringComparison.OrdinalIgnoreCase)){if(File.Exists(destination))destination=Storage.Resolve(Path.Combine("wallpapers",Path.GetFileNameWithoutExtension(full)+"-"+Guid.NewGuid().ToString("N")[..8]+".mp4"));await Task.Run(()=>{var partial=destination+"."+Guid.NewGuid().ToString("N")+".partial";try{File.Copy(full,partial,false);if(new FileInfo(partial).Length>Storage.MaxSourceBytes)throw new IOException("源视频超过 20 MiB");File.Move(partial,destination,false);}finally{if(File.Exists(partial))File.Delete(partial);}});}
                        source=Storage.Relative(destination);
                    }
                    bool managed=copy||string.Equals(Path.GetDirectoryName(full),Storage.Resolve("wallpapers"),StringComparison.OrdinalIgnoreCase);
                    if(managed&&Path.IsPathRooted(source))source=Storage.Relative(source);
                    var w=new Wallpaper{Source=source,Name=Path.GetFileNameWithoutExtension(full),Managed=managed,Enabled=false};
                    if(explicitImport)settings.IgnoredSources.RemoveAll(p=>string.Equals(Storage.Resolve(p),w.ResolvedSource,StringComparison.OrdinalIgnoreCase));
                    if(library.Any(q=>q.ResolvedSource.Equals(w.ResolvedSource,StringComparison.OrdinalIgnoreCase))){skipped++;continue;}
                    library.Add(w);w.PropertyChanged+=WallpaperChanged;added++;
                }catch(Exception ex){skipped++;Storage.Log("Import failed: "+L.Message(ex.Message));}
            }
            Save();Say((L.English ? $"Added {added} videos, skipped {skipped}. Videos are converted by CyberView on first use." : $"新增 {added} 个视频，跳过 {skipped} 个。首次播放时由华硕原生转换。") );
            if(oversized.Count>0){var details=L.T("源视频超过20 MiB，已跳过：","Source videos over 20 MiB skipped:")+"\n"+string.Join("\n",oversized);Storage.Log(details);Say(details);if(explicitImport)MessageBox.Show(this,details,"CWM");}
            Library.UnselectAll();
        }catch(Exception ex){Say(L.Get("导入失败：")+L.Message(ex.Message));}finally{busy=false;UpdateControls();}
    }
    private async void Import_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Title=L.Get("选择 MP4 视频"),Filter=L.Get("MP4 视频 (*.mp4)|*.mp4"),Multiselect=true};if(dialog.ShowDialog(this)==true)await AddPaths(dialog.FileNames,true,true);
    }
    private IEnumerable<string> ScanFolder(string path)
    {
        try{return Directory.EnumerateFiles(path,"*",SearchOption.TopDirectoryOnly).Where(p=>Path.GetExtension(p).Equals(".mp4",StringComparison.OrdinalIgnoreCase)).ToArray();}catch(Exception ex){Say(L.Get("无法读取目录：")+L.Message(ex.Message));return Array.Empty<string>();}
    }
    private async void Folder_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog{Title=L.Get("关联壁纸目录（扫描当前目录的 MP4，不复制）")};if(dialog.ShowDialog(this)==true){RememberFolder(dialog.FolderName);await AddPaths(ScanFolder(dialog.FolderName),false);SaveSafe();}
    }
    private void RememberFolder(string path){var full=Path.GetFullPath(path);if(!settings.LinkedFolders.Any(p=>string.Equals(p,full,StringComparison.OrdinalIgnoreCase)))settings.LinkedFolders.Add(full);}
    private async Task DiscoverFolders(){await AddPaths(ScanFolder(Storage.Resolve("wallpapers")).Concat(settings.LinkedFolders.Where(Directory.Exists).SelectMany(ScanFolder)),false);}
    private async void Scan_Click(object sender,RoutedEventArgs e)=>await DiscoverFolders();
    private void Window_DragOver(object sender,DragEventArgs e){e.Effects=!busy&&!startupInProgress&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;}
    private async void Window_Drop(object sender,DragEventArgs e){if(busy||startupInProgress||e.Data.GetData(DataFormats.FileDrop) is not string[] paths)return;e.Handled=true;await AddPaths(paths.Where(File.Exists),true,true);foreach(var folder in paths.Where(Directory.Exists))RememberFolder(folder);await AddPaths(paths.Where(Directory.Exists).SelectMany(ScanFolder),false);SaveSafe();}
    private void Search_Changed(object sender,TextChangedEventArgs e){if(!loaded)return;Library.UnselectAll();view?.Refresh();UpdateControls();}
    private void Playlist_Changed(object sender,SelectionChangedEventArgs e){if(!loaded||suppress)return;active=PlaylistBox.SelectedItem as Playlist;if(active!=null){SwitchPlaylist();}}
    private void NewPlaylist_Click(object sender,RoutedEventArgs e)
    {
        var input=new TextBox{Margin=new Thickness(0,8,0,12)};var panel=new StackPanel{Margin=new Thickness(16)};panel.Children.Add(new TextBlock{Text=L.Get("输入新播放列表名称")});panel.Children.Add(input);
        var ok=new Button{Content=L.Get("创建"),IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,Width=90};panel.Children.Add(ok);
        var dialog=new Window{Owner=this,Title=L.Get("新建播放列表"),Width=360,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel,Background=new SolidColorBrush(Color.FromRgb(26,29,36)),Foreground=Brushes.White};ok.Click+=(_,_)=>dialog.DialogResult=true;
        if(dialog.ShowDialog()!=true)return;string name=input.Text.Trim();if(name.Length==0||settings.Playlists.Any(p=>p.Name.Equals(name,StringComparison.OrdinalIgnoreCase))){Say(L.Get("播放列表名称为空或已存在。"));return;}
        var p=new Playlist{Name=name};settings.Playlists.Add(p);RefreshPlaylistPickers(p,rotationPlaylist);ViewBox.SelectedIndex=1;SaveSafe();
    }
    private void RemovePlaylist_Click(object sender,RoutedEventArgs e)
    {
        if(active==null||settings.Playlists.Count<=1){Say(L.Get("至少保留一个播放列表。"));return;}
        if(MessageBox.Show(this,L.Get("删除此播放列表？不会删除任何视频。"),L.Get("删除列表"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var removed=active;if(ReferenceEquals(rotationPlaylist,removed))StopRotation();settings.Playlists.Remove(removed);RefreshPlaylistPickers(settings.Playlists[0],ReferenceEquals(rotationPlaylist,removed)?settings.Playlists[0]:rotationPlaylist);
    }
    private void MoveSelected(int direction)
    {
        if(active==null||!CurrentListOnly||Library.SelectedItems.Count!=1||Library.SelectedItem is not Wallpaper w)return;int i=active.Items.IndexOf(w.Id),j=i+direction;if(i<0||j<0||j>=active.Items.Count)return;
        (active.Items[i],active.Items[j])=(active.Items[j],active.Items[i]);SwitchPlaylist();Library.SelectedItem=w;Library.ScrollIntoView(w);
    }
    private void Up_Click(object sender,RoutedEventArgs e)=>MoveSelected(-1);
    private void Down_Click(object sender,RoutedEventArgs e)=>MoveSelected(1);
    private void All_Click(object sender,RoutedEventArgs e){if(!busy)Library.SelectAll();}
    private void Invert_Click(object sender,RoutedEventArgs e){if(busy)return;var old=Library.SelectedItems.OfType<Wallpaper>().ToHashSet();var visible=Library.Items.OfType<Wallpaper>().ToList();Library.UnselectAll();foreach(var w in visible)if(!old.Contains(w))Library.SelectedItems.Add(w);}
    private void Clear_Click(object sender,RoutedEventArgs e){if(!busy)Library.UnselectAll();}
    private void AddToPlaylist_Click(object sender,RoutedEventArgs e){if(busy||active==null)return;var selected=Library.SelectedItems.OfType<Wallpaper>().ToList();suppress=true;try{foreach(var w in selected){if(!active.Items.Contains(w.Id))active.Items.Add(w.Id);w.Enabled=true;}}finally{suppress=false;}SwitchPlaylist();}
    private void RemoveFromPlaylist_Click(object sender,RoutedEventArgs e){if(busy||active==null)return;var selected=Library.SelectedItems.OfType<Wallpaper>().ToList();suppress=true;try{foreach(var w in selected){active.Items.RemoveAll(id=>id==w.Id);w.Enabled=false;}}finally{suppress=false;}SwitchPlaylist();}
    private void Remove_Click(object sender,RoutedEventArgs e)
    {
        if(busy)return;var selected=Library.SelectedItems.OfType<Wallpaper>().ToList();if(selected.Count==0)return;
        if(MessageBox.Show(this,(L.English ? $"Remove {selected.Count} selected videos from the CWM library?\nSource and cache files are retained; rescanning will ignore these entries." : $"从 CWM 媒体库移除选中的 {selected.Count} 个视频？\n原始文件及缓存均不会删除；重新扫描会忽略这些记录。"),L.Get("批量移除"),MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        StopRotation();StopPreview();foreach(var w in selected){if(!settings.IgnoredSources.Contains(w.Source))settings.IgnoredSources.Add(w.Source);w.PropertyChanged-=WallpaperChanged;library.Remove(w);foreach(var p in settings.Playlists)p.Items.RemoveAll(i=>i==w.Id);}Library.UnselectAll();SaveSafe();UpdateControls();Say((L.English ? $"Removed {selected.Count} entries. Source files retained." : $"已移除 {selected.Count} 个记录，未删除源文件。"));
    }
    private void StopPreview(){if(PreviewVideo==null)return;PreviewVideo.Stop();PreviewVideo.Source=null;PreviewVideo.Visibility=Visibility.Collapsed;previewing=false;PreviewButton.Content=L.Get("视频预览");}
    private void Library_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(!loaded)return;StopPreview();PreviewImage.Source=null;
        if(Library.SelectedItems.Count==1&&Library.SelectedItem is Wallpaper w){SelectedName.Text=w.Name;SelectedPath.Text=w.ResolvedSource;SelectedPath.ToolTip=w.ResolvedSource;LoadPreview(w);}
        else{SelectedName.Text=Library.SelectedItems.Count>1?(L.English ? $"{Library.SelectedItems.Count} videos selected" : $"已选中 {Library.SelectedItems.Count} 个视频"):L.Get("选择一个视频");SelectedPath.Text=L.Get("本地媒体库与外部路径均受支持");}
        UpdateControls();
    }
    private void LoadPreview(Wallpaper w){try{PreviewImage.Source=null;if(File.Exists(w.ResolvedThumb)){using var f=File.OpenRead(w.ResolvedThumb);var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=f;b.EndInit();b.Freeze();PreviewImage.Source=b;}}catch(Exception ex){Storage.Log("Preview image: "+L.Message(ex.Message));}}
    private void Preview_Click(object sender,RoutedEventArgs e)
    {
        if(busy||Library.SelectedItems.Count!=1)return;
        if(previewing){StopPreview();return;}if(Library.SelectedItem is not Wallpaper w)return;
        var path=Storage.IsReady(w)?Storage.Resolve(w.Cache):w.ResolvedSource;if(!File.Exists(path)){Say(L.Get("视频文件不存在。"));return;}
        try{PreviewVideo.Source=new Uri(path);PreviewVideo.Visibility=Visibility.Visible;PreviewVideo.Play();previewing=true;PreviewButton.Content=L.Get("停止预览");}catch(Exception ex){StopPreview();Say(L.Get("本地预览失败：")+L.Message(ex.Message));}
    }
    private void Preview_Ended(object sender,RoutedEventArgs e){if(previewing){PreviewVideo.Position=TimeSpan.Zero;PreviewVideo.Play();}}
    private void Preview_Failed(object sender,ExceptionRoutedEventArgs e){StopPreview();Say(L.Get("Windows 本地预览失败：")+L.Message(e.ErrorException.Message)+L.Get("；可点击外部播放检查视频。"));}
    private void ExternalPreview_Click(object sender,RoutedEventArgs e){if(busy||Library.SelectedItems.Count!=1||Library.SelectedItem is not Wallpaper w)return;try{var path=Storage.IsReady(w)?Storage.Resolve(w.Cache):w.ResolvedSource;if(!File.Exists(path))throw new IOException(L.Get("视频文件不存在"));Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}catch(Exception ex){Say(L.Get("外部播放失败：")+L.Message(ex.Message));}}
    private async Task<bool> Execute(Wallpaper w,bool play,bool rotation=false)
    {
        if(busy)return false;busy=true;operation=new();var ct=operation.Token;StopPreview();UpdateControls();
        try{
            w.Failure="";w.Refresh();
            if(!rotation&&await cyber.HasPending(ct)&&!await RecoverCyberView(ct))throw new IOException(L.T("上次华硕任务状态未知，操作已暂停。","Previous ASUS task unresolved; operation paused."));
            Say((L.English ? $"Processing: {w.Name}" : $"正在处理：{w.Name}"));await cyber.Prepare(w,m=>Say(L.Message(m)),Save,SetProgress,ct);w.Refresh();if(ReferenceEquals(Library.SelectedItem,w))LoadPreview(w);
            if(play){startupRestorePending=false;SetProgress(null);Say(L.Get("正在通过 USB 传输并应用：")+w.Name);await cyber.Play(w,ct);playingId=w.Id;playingPath=Storage.Resolve(w.Cache);settings.LastWallpaperId=w.Id;SaveSafe();CurrentText.Text=w.Name;Storage.PruneUnreferencedCaches(library,playingPath);Say(L.Get("官方接口已确认切换成功：")+w.Name+L.Get("。请以实际小屏显示为准。"));}
            else Say(L.Get("已转换并缓存：")+w.Name);
            if(running)next=DateTime.UtcNow.AddMinutes(settings.Minutes);
            return true;
        }catch(OperationCanceledException){StopRotation();Say(L.Get("已取消本软件操作。若正在执行华硕任务，请完全退出并重启 CyberView 后再试。"));return false;}catch(Exception ex){w.Failure=L.Message(ex.Message);w.Refresh();if(rotation){Say(w.Failure);return false;}StopRotation();Say(L.Get("操作失败，轮播已停止：")+L.Message(ex.Message)+L.Get("。已保留源文件；若官方临时记录未清理，请检查官方媒体库。若华硕任务状态不明，请完全重启 CyberView 后再试。"));return false;}
        finally{EndOperation();}
    }
    private async void Play_Click(object sender,RoutedEventArgs e){if(Library.SelectedItems.Count==1&&Library.SelectedItem is Wallpaper w)await Execute(w,true);}
    private async void Convert_Click(object sender,RoutedEventArgs e)=>await BatchConvert(Library.SelectedItems.OfType<Wallpaper>().ToList());
    private async void Batch_Click(object sender,RoutedEventArgs e)=>await BatchConvert(library.Where(w=>File.Exists(w.ResolvedSource)&&!Storage.IsReady(w)).ToList());
    private void CancelBatch_Click(object sender,RoutedEventArgs e){batchCancel=true;CancelBatchButton.IsEnabled=false;Say(L.Get("当前转换完成后停止队列。"));}
    private void CancelCurrent_Click(object sender,RoutedEventArgs e){batchCancel=true;StopRotation();operation?.Cancel();UpdateControls();Say(L.Get("已请求立即取消；华硕后台任务可能仍在运行，需确认结束。"));}
    private void EndOperation(){operation?.Dispose();operation=null;busy=false;UpdateControls();if(closeRequested)Dispatcher.BeginInvoke(new Action(Close));}
    private async Task BatchConvert(List<Wallpaper> items){
        if(busy||items.Count==0)return;
        StopRotation();StopPreview();busy=true;batchRunning=true;batchCancel=false;operation=new();var ct=operation.Token;UpdateControls();
        BatchProgress.Visibility=Visibility.Visible;BatchProgress.Value=0;int done=0,failed=0;var failures=new List<Wallpaper>();bool recoveryUsed=false;List<Wallpaper>? retryItems=null;
        try{
            if(await cyber.HasPending(ct)){
                if(!await RecoverCyberView(ct)){Say(L.T("上次华硕任务状态未知，队列未启动。","Previous ASUS task is unresolved; queue not started."));return;}
                recoveryUsed=true;
            }
            foreach(var w in items){
                if(batchCancel||ct.IsCancellationRequested)break;
                try{w.Failure="";w.Refresh();SetProgress(null);Say($"[{done+failed+1}/{items.Count}] {w.Name}");await cyber.Prepare(w,m=>Say($"[{done+failed+1}/{items.Count}] {w.Name} · {L.Message(m)}"),Save,SetProgress,ct);w.Refresh();if(ReferenceEquals(Library.SelectedItem,w))LoadPreview(w);}
                catch(OperationCanceledException){break;}catch(Exception ex){failed++;Storage.Log($"Batch error {w.Name}: {ex}");Say((L.English ? $"Conversion failed: {w.Name} · {L.Message(ex.Message)}" : $"转换失败：{w.Name} · {L.Message(ex.Message)}"));w.Failure=L.Message(ex.Message);w.Refresh();failures.Add(w);if(!ct.IsCancellationRequested&&await cyber.HasPending(CancellationToken.None)){if(recoveryUsed||batchCancel||ct.IsCancellationRequested||!await RecoverCyberView(ct))break;recoveryUsed=true;}BatchProgress.Value=100.0*(done+failed)/items.Count;continue;}
                done++;BatchProgress.Value=100.0*(done+failed)/items.Count;
            }
            if(failed==0)Say(L.English ? $"{(ct.IsCancellationRequested?"Canceled":batchCancel?"Stopped":"Batch finished")}: {done}/{items.Count} succeeded, {items.Count-done} pending." : $"{(ct.IsCancellationRequested?"已取消":batchCancel?"已停止":"批量转换结束")}：成功 {done}/{items.Count}，未处理 {items.Count-done}。");
            else {var summary=L.T($"成功 {done}，失败 {failed}，未处理 {items.Count-done-failed}",$"Succeeded {done}, failed {failed}, pending {items.Count-done-failed}");Say(summary);if(!closeRequested&&IsVisible){var text=summary+"\n\n"+string.Join("\n",failures.Select(w=>w.Name+": "+w.Failure));if(ct.IsCancellationRequested||batchCancel){MessageBox.Show(this,text,L.T("批量转换结果","Batch results"));}else if(MessageBox.Show(this,text+"\n\n"+L.T("是否仅重试失败项？","Retry failed items only?"),L.T("批量转换结果","Batch results"),MessageBoxButton.YesNo)==MessageBoxResult.Yes){retryItems=failures.ToList();}}}
        }catch(OperationCanceledException){Say(L.T("队列已取消。","Queue canceled."));}catch(Exception ex){Say(L.Message(ex.Message));}finally{batchRunning=false;EndOperation();ProgressText.Text=(L.English ? $"Queue: {done}/{items.Count} completed · {failed} failed · {items.Count-done-failed} pending" : $"队列：完成 {done}/{items.Count} · 失败 {failed} · 未处理 {items.Count-done-failed}");}
        if(retryItems is not null&&!busy&&!closeRequested)await BatchConvert(retryItems);
    }
    private void Rename_Click(object sender,RoutedEventArgs e){
        if(busy||Library.SelectedItems.Count!=1||Library.SelectedItem is not Wallpaper w)return;
        var input=new TextBox{Text=w.Name,Margin=new Thickness(0,10,0,12)};
        var panel=new StackPanel{Margin=new Thickness(20)};panel.Children.Add(new TextBlock{Text=L.Get("修改壁纸显示名称（不更改原始文件）")});panel.Children.Add(input);
        var ok=new Button{Content=L.Get("保存"),IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,Width=90};panel.Children.Add(ok);
        var dialog=new Window{Owner=this,Title=L.Get("壁纸重命名"),Width=420,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel,Background=new SolidColorBrush(Color.FromRgb(26,29,36)),Foreground=Brushes.White};ok.Click+=(_,_)=>dialog.DialogResult=true;dialog.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};
        if(dialog.ShowDialog()!=true)return;var name=input.Text.Trim();if(name.Length==0||name.Length>150){Say(L.Get("名称必须为 1–150 字符。"));return;}
        w.Name=name;w.Notify(nameof(Wallpaper.Name));SaveSafe();view?.Refresh();SelectedName.Text=name;if(w.Id==playingId)CurrentText.Text=name;UpdateNext();Say(L.Get("已更新显示名称。"));
    }
    private void Options_Changed(object sender,RoutedEventArgs e){if(!loaded)return;if(int.TryParse(MinutesBox.Text,out var m)&&m>=1&&m<=1440)settings.Minutes=m;settings.Random=ModeBox.SelectedIndex==1;SaveSafe();if(running&&!busy)next=DateTime.UtcNow.AddMinutes(settings.Minutes);UpdateNext();}
    private List<Wallpaper> Queue()=>rotationPlaylist?.Items.Select(id=>library.FirstOrDefault(w=>w.Id==id)).OfType<Wallpaper>().Where(w=>File.Exists(w.ResolvedSource)).ToList()??new();
    private async void Start_Click(object sender,RoutedEventArgs e)
    {
        if(!int.TryParse(MinutesBox.Text,out var m)||m<1||m>1440){Say(L.Get("切换间隔必须为 1–1440 分钟。"));return;}
        settings.Minutes=m;settings.Random=ModeBox.SelectedIndex==1;SaveSafe();
        if(Queue().Count==0){Say(L.Get("请选择非空的轮播列表。可在全部壁纸中选择视频后加入列表。"));return;}
        startupRestorePending=false;running=true;settings.ResumeRotation=true;SaveSafe();next=DateTime.UtcNow;UpdateControls();await NextWallpaper();
    }
    private async Task NextWallpaper()
    {
        if(!running||busy||rotationTick)return;rotationTick=true;try{var q=Queue();if(q.Count==0){StopRotation();Say(L.Get("当前列表没有可播放文件。"));return;}
        int idx=q.FindIndex(w=>w.Id==playingId);Wallpaper w;
        if(settings.Random&&q.Count>1){var available=q.Where(item=>item.Id!=playingId).ToArray();w=available[Random.Shared.Next(available.Length)];}
        else w=q[(idx+1)%q.Count];
        if(q.Count==1&&w.Id==playingId&&Storage.IsReady(w)){next=DateTime.UtcNow.AddMinutes(settings.Minutes);return;}
        var candidates=settings.Random?q.Where(x=>x.Id!=playingId).OrderBy(_=>Random.Shared.Next()).ToList():Enumerable.Range(1,q.Count).Select(i=>q[(idx+i)%q.Count]).ToList();
        if(candidates.Count==0)candidates.Add(w);
        bool recovered=false;
        foreach(var candidate in candidates){
            if(!running)return;
            if(await Execute(candidate,true,true))return;
            if(!running)return;
            busy=true;UpdateControls();try{
                if(await cyber.HasPending(CancellationToken.None)){
                    if(recovered||!running||!await RecoverCyberView(CancellationToken.None))break;
                    recovered=true;
                }
            }finally{busy=false;UpdateControls();}
        }
        StopRotation();Say(L.T("轮播暂停：没有可安全播放的壁纸。","Rotation paused: no safely playable wallpaper."));
        }finally{rotationTick=false;}
    }
    private async void Timer_Tick(object? sender,EventArgs e)
    {
        if(DateTime.UtcNow>=logCheck){logCheck=DateTime.UtcNow.AddHours(1);LogStore.Maintain();}
        if(!running){CountdownText.Text="--:--";return;}
        if(busy){CountdownText.Text=L.Get("处理中");return;}
        var left=next-DateTime.UtcNow;if(left<=TimeSpan.Zero){CountdownText.Text="00:00";await NextWallpaper();}else CountdownText.Text=$"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
    }
    private void StopRotation(){running=false;settings.ResumeRotation=false;SaveSafe();next=DateTime.MaxValue;CountdownText.Text="--:--";UpdateControls();}
    private void Stop_Click(object sender,RoutedEventArgs e){StopRotation();Say(busy?L.Get("停止后续轮播；当前传输仍会完成。"):L.Get("轮播已停止。"));}
    private void OpenLibrary_Click(object sender,RoutedEventArgs e)=>OpenDir("wallpapers");
    private void OpenLogs_Click(object sender,RoutedEventArgs e)=>OpenDir("logs");
    private void OpenDir(string path){try{Process.Start(new ProcessStartInfo(Storage.Resolve(path)){UseShellExecute=true});}catch(Exception ex){Say(L.Message(ex.Message));}}
    private void Window_Closing(object? sender,CancelEventArgs e){if(!exiting&&settings.MinimizeToTrayOnClose&&tray!=null){e.Cancel=true;SaveSafe();Hide();return;}if(startupInProgress&&!busy){e.Cancel=true;exiting=false;Say(L.Get("正在连接 CyberView，请稍后退出。"));return;}if(busy){e.Cancel=true;if(operation!=null&&MessageBox.Show(this,L.Get("取消当前任务并关闭？华硕后台任务可能仍在运行，需要重启官方软件。"),"CWM",MessageBoxButton.YesNo)==MessageBoxResult.Yes){closeRequested=true;exiting=true;batchCancel=true;operation.Cancel();}else{exiting=false;if(operation==null)Say(L.Get("正在完成文件或连接操作，请稍后关闭。"));}return;}timer.Stop();StopPreview();if(!startupRestorePending)settings.ResumeRotation=running;SaveSafe();if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Dispose();}trayIcon?.Dispose();}
}
