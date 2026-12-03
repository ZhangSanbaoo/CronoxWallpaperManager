using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;
using WF = System.Windows.Forms;
namespace CronoxWallpaperManager;

public partial class MainWindow
{
    private static Brush Paint(string value)=>(Brush)new BrushConverter().ConvertFromString(value)!;
    private static TextBlock Txt(string value,double size=13,bool bold=false, bool muted=false)=>new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=Paint(muted?"#9CA5B4":"#F1F3F5"),TextWrapping=TextWrapping.Wrap};
    private static void Localize(DependencyObject target,DependencyProperty property,string zh,string en,List<Action> refresh){void Set()=>target.SetValue(property,L.T(zh,en));refresh.Add(Set);Set();}
    private WF.ContextMenuStrip MakeTrayMenu(){
        var menu=new WF.ContextMenuStrip();
        menu.Items.Add(L.Get("打开 CWM"),null,(_,_)=>Dispatcher.Invoke(ShowMain));
        menu.Items.Add(L.Get("停止轮播"),null,(_,_)=>Dispatcher.Invoke(()=>{StopRotation();Say(L.Get("轮播已停止。"));}));
        menu.Items.Add(L.Get("退出 CWM"),null,(_,_)=>Dispatcher.Invoke(()=>{exiting=true;Close();}));
        return menu;
    }
    private void ChangeLanguage(string language){
        L.Set(language);foreach(var w in library)w.Refresh();foreach(var playlist in settings.Playlists)playlist.RefreshLanguage();
        SetConnected(connected);UpdateCount();UpdateNext();
        if(Library.SelectedItems.Count!=1){SelectedName.Text=Library.SelectedItems.Count>1?L.T($"已选中 {Library.SelectedItems.Count} 个视频",$"{Library.SelectedItems.Count} videos selected"):L.Get("选择一个视频");SelectedPath.Text=L.Get("本地媒体库与外部路径均受支持");}
        PreviewButton.Content=L.Get(previewing?"停止预览":"视频预览");
        if(!busy){ActivityText.Text=L.Get("等待操作");ActivityText.ToolTip=null;ProgressText.Text="";}
        if(tray!=null){var old=tray.ContextMenuStrip;tray.ContextMenuStrip=MakeTrayMenu();old?.Dispose();}
    }
    private Window NewDialog(string title,double width,double height=0){
        var work=SystemParameters.WorkArea;
        var w=new Window{Owner=this,Title=title,Width=Math.Min(width,work.Width),MaxHeight=work.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,Background=Paint("#191C22"),Foreground=Paint("#F1F3F5"),FontFamily=FontFamily,FontSize=13,ShowInTaskbar=false,UseLayoutRounding=true,SnapsToDevicePixels=true};
        if(height>0)w.Height=Math.Min(height,work.Height);else w.SizeToContent=SizeToContent.Height;
        return w;
    }
    private static void Rule(Panel panel){panel.Children.Add(new Border{Height=1,Background=Paint("#30343D"),Margin=new Thickness(0,13,0,13)});}
    private static Button DialogButton(string content,bool primary=false){var b=new Button{Content=content,Width=96,Height=36,Margin=new Thickness(0),IsDefault=primary};if(primary)b.SetResourceReference(FrameworkElement.StyleProperty,"Primary");return b;}
    private void Settings_Click(object sender,RoutedEventArgs e){
        var oldLanguage=L.Language;var refresh=new List<Action>();
        var dialog=NewDialog(L.Get("软件设置"),570,740);var outer=new Grid{Margin=new Thickness(24)};dialog.Content=outer;
        outer.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});outer.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});outer.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var header=Txt("",23,true);Localize(header,TextBlock.TextProperty,"软件设置","Settings",refresh);header.Margin=new Thickness(0,0,0,16);outer.Children.Add(header);
        var panel=new StackPanel{Margin=new Thickness(0,0,10,0)};var scroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Grid.SetRow(scroll,1);outer.Children.Add(scroll);
        void Section(string zh,string en){var heading=Txt("",12,true,true);Localize(heading,TextBlock.TextProperty,zh,en,refresh);heading.Margin=new Thickness(0,0,0,6);panel.Children.Add(heading);}
        Grid Row(){var g=new Grid{Margin=new Thickness(0,8,0,8)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});panel.Children.Add(g);return g;}
        StackPanel Description(Grid row,string zh,string en,string zd,string ed,bool globe=false){var left=new StackPanel{Margin=new Thickness(0,0,18,0),VerticalAlignment=VerticalAlignment.Center};row.Children.Add(left);var title=Txt("",14,true);Localize(title,TextBlock.TextProperty,zh,en,refresh);if(globe){var horizontal=new StackPanel{Orientation=Orientation.Horizontal};horizontal.Children.Add(title);var symbol=new ShapePath{Data=Geometry.Parse("M 8,1 A 7,7 0 1 0 8,15 A 7,7 0 1 0 8,1 M 1,8 L 15,8 M 8,1 C 3,5 3,11 8,15 M 8,1 C 13,5 13,11 8,15"),Stroke=Paint("#AEB7C4"),StrokeThickness=1.15,Stretch=Stretch.Uniform,Width=16,Height=16,Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center};horizontal.Children.Add(symbol);left.Children.Add(horizontal);}else left.Children.Add(title);var desc=Txt("",12,false,true);Localize(desc,TextBlock.TextProperty,zd,ed,refresh);desc.Margin=new Thickness(0,3,0,0);left.Children.Add(desc);return left;}
        ToggleButton Option(string zh,string en,string zd,string ed,bool value){var row=Row();Description(row,zh,en,zd,ed);var toggle=new ToggleButton{IsChecked=value,Width=42,Height=24,VerticalAlignment=VerticalAlignment.Center,Cursor=System.Windows.Input.Cursors.Hand};toggle.SetResourceReference(FrameworkElement.StyleProperty,"SettingSwitch");Localize(toggle,System.Windows.Automation.AutomationProperties.NameProperty,zh,en,refresh);Grid.SetColumn(toggle,1);row.Children.Add(toggle);return toggle;}
        Section("常规","General");var langRow=Row();Description(langRow,"界面语言","Language","选择软件显示语言","Choose your display language",true);
        var lang=new ComboBox{Width=138,VerticalAlignment=VerticalAlignment.Center,ItemsSource=new[]{"简体中文","English"},SelectedIndex=L.English?1:0};Grid.SetColumn(lang,1);langRow.Children.Add(lang);
        Rule(panel);Section("启动与运行","Startup & behavior");
        var initialStartup=StartupRegistration.IsEnabled();
        var startup=Option("开机自动启动","Launch at startup","登录 Windows 后以管理员权限自动启动 CWM","Launch CWM as administrator when signing in to Windows",initialStartup);
        var minimized=Option("启动时最小化至托盘","Start minimized","启动后直接进入系统托盘","Start in the system tray",settings.StartMinimized);
        var closeToTray=Option("关闭窗口时后台运行","Minimize to tray on close","关闭窗口后仍保持轮播","Keep rotation running when the window closes",settings.MinimizeToTrayOnClose);
        var restore=Option("恢复上次播放状态","Restore playback state","恢复壁纸、播放列表、模式及轮播状态","Restore wallpaper, playlist, mode and rotation state",settings.RestorePlayback);
        Rule(panel);Section("CyberView 连接","CyberView connection");
        var connect=Option("自动连接 CyberView","Auto-connect to CyberView","启动时检测本机控制接口","Detect the local control interface at startup",settings.AutoConnect);
        var launch=Option("自动启动兼容模式","Launch in compatibility mode","CyberView 未运行时自动启动本机调试模式","Launch local debugging mode when CyberView is not running",settings.AllowDebugLaunch);
        var restart=Option("自动切换 CyberView 至兼容模式","Automatically switch CyberView to compatibility mode","普通模式无法正常退出时结束其进程并重新启动","Terminate standard mode if graceful exit fails, then relaunch",settings.AllowGracefulRestart);
        var recover=Option("自动恢复 CyberView 异常","Automatically recover CyberView","仅在后台任务状态不明时重启已验证的官方进程，可能中断官方任务","Restart verified vendor processes only when a pending task is uncertain; may interrupt vendor tasks",settings.AutoRecoverCyberView);
        var warning=Txt("",11,false,true);Localize(warning,TextBlock.TextProperty,"调试端口仅限本机，但没有身份验证。自动切换可能中断官方软件正在处理的任务，请勿同时使用官方转换功能。CWM 不修改华硕计划任务。","The debug port is local but unauthenticated. Automatic switching may interrupt vendor tasks. Do not run vendor conversions concurrently. CWM does not modify ASUS scheduled tasks.",refresh);warning.Margin=new Thickness(0,6,0,6);panel.Children.Add(warning);
        Rule(panel);Section("日志管理","Logging");
        var retention=Txt("",12,false,true);Localize(retention,TextBlock.TextProperty,"每小时检查，保留最多7天 / 25 MiB。仅管理 CWM 日志。","Checked hourly; up to 7 days / 25 MiB. Only CWM logs are managed.",refresh);panel.Children.Add(retention);
        var logButtons=new UniformGrid{Columns=2,Margin=new Thickness(0,8,0,0)};panel.Children.Add(logButtons);
        var openLog=new Button{Height=36,Margin=new Thickness(0,0,4,0)};Localize(openLog,ContentControl.ContentProperty,"打开日志目录","Open logs",refresh);openLog.Click+=(_,_)=>OpenDir("logs");logButtons.Children.Add(openLog);
        var clearLog=new Button{Height=36,Margin=new Thickness(4,0,0,0)};Localize(clearLog,ContentControl.ContentProperty,"清理日志","Clear logs",refresh);clearLog.Click+=(_,_)=>{if(MessageBox.Show(dialog,L.T("清除 CWM 日志？","Clear CWM logs?"),"CWM",MessageBoxButton.YesNo)==MessageBoxResult.Yes){try{LogStore.Clear();}catch(Exception ex){MessageBox.Show(dialog,ex.Message,"CWM");}}};logButtons.Children.Add(clearLog);
        var footer=new Grid{Margin=new Thickness(0,16,0,0)};Grid.SetRow(footer,2);outer.Children.Add(footer);footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});footer.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});footer.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var cancel=DialogButton(L.Get("取消"));cancel.IsCancel=true;cancel.Margin=new Thickness(0,0,8,0);Grid.SetColumn(cancel,1);footer.Children.Add(cancel);
        var ok=DialogButton(L.Get("保存"),true);Grid.SetColumn(ok,2);footer.Children.Add(ok);
        Localize(cancel,ContentControl.ContentProperty,"取消","Cancel",refresh);Localize(ok,ContentControl.ContentProperty,"保存","Save",refresh);Localize(dialog,TitleProperty,"软件设置","Settings",refresh);
        lang.SelectionChanged+=(_,_)=>{if(lang.SelectedIndex<0)return;ChangeLanguage(lang.SelectedIndex==1?"en":"zh");foreach(var update in refresh)update();};
        ok.Click+=(_,_)=>{
            bool changedStartup=(startup.IsChecked==true)!=initialStartup;
            var previous=(settings.AutoStart,settings.StartMinimized,settings.MinimizeToTrayOnClose,settings.AllowGracefulRestart,settings.AutoConnect,settings.AllowDebugLaunch,settings.RestorePlayback,settings.Language,settings.AutoRecoverCyberView);
            try{
                if(changedStartup)StartupRegistration.Set(startup.IsChecked==true);
                settings.AutoStart=startup.IsChecked==true;settings.StartMinimized=minimized.IsChecked==true;settings.MinimizeToTrayOnClose=closeToTray.IsChecked==true;settings.AllowGracefulRestart=restart.IsChecked==true;settings.AutoConnect=connect.IsChecked==true;settings.AllowDebugLaunch=launch.IsChecked==true;settings.RestorePlayback=restore.IsChecked==true;settings.Language=L.Language;settings.AutoRecoverCyberView=recover.IsChecked==true;
                Save();dialog.DialogResult=true;
            }catch(Exception ex){
                (settings.AutoStart,settings.StartMinimized,settings.MinimizeToTrayOnClose,settings.AllowGracefulRestart,settings.AutoConnect,settings.AllowDebugLaunch,settings.RestorePlayback,settings.Language,settings.AutoRecoverCyberView)=previous;
                var detail=L.Message(ex.Message);
                if(changedStartup){try{StartupRegistration.Set(initialStartup);}catch(Exception rollback){detail+="\n"+L.Message(rollback.Message);}}
                System.Windows.MessageBox.Show(dialog,L.Get("保存配置失败：")+detail,L.Get("软件设置"),MessageBoxButton.OK,MessageBoxImage.Error);
            }
        };
        // Suspend the timer while editing; modal WPF dialogs otherwise continue pumping timer events.
        timer.Stop();try{if(dialog.ShowDialog()!=true){ChangeLanguage(oldLanguage);settings.Language=oldLanguage;}else Say(L.Get("设置已保存。"));}finally{timer.Start();}
    }
    private void About_Click(object sender,RoutedEventArgs e){
        var dialog=NewDialog(L.Get("关于"),460);var panel=new StackPanel{Margin=new Thickness(24)};dialog.Content=panel;
        var header=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(header);
        var logo=new Border{Background=Paint("#B93645"),CornerRadius=new CornerRadius(9),Width=52,Height=52,Margin=new Thickness(0,0,13,0)};logo.Child=new Viewbox{Width=38,Height=38,Child=new ShapePath{Data=Geometry.Parse("M 5,10 L 43,10 43,33 5,33 Z M 10,25 L 17,17 23,23 30,16 38,25 M 24,33 L 24,39 M 16,39 L 32,39"),Stroke=Brushes.White,StrokeThickness=2.5,StrokeLineJoin=PenLineJoin.Round}};header.Children.Add(logo);
        var titles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};titles.Children.Add(Txt("Cronox Wallpaper Manager",18,true));titles.Children.Add(Txt("Version 0.1.6 · GR801",12,false,true));header.Children.Add(titles);
        Rule(panel);
        void Line(string key,string value){var g=new Grid{Margin=new Thickness(0,5,0,5)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});g.Children.Add(Txt(key,12,false,true));var v=Txt(value);v.TextAlignment=TextAlignment.Right;v.Margin=new Thickness(12,0,0,0);Grid.SetColumn(v,1);g.Children.Add(v);panel.Children.Add(g);}
        Line(L.T("作者","Author"),L.T("张三包","Zhang Sanbao"));Line(L.T("开源协议","License"),"MIT License");Line(L.T("支持设备","Device"),"ROG Cronox GR801");Line("CyberView Portal","1.0.5");Line(L.T("技术框架","Stack"),".NET 8 / WPF / FFmpeg");var homepage = Txt("");
        homepage.Margin = new Thickness(0,8,0,0);
        homepage.Inlines.Add(new System.Windows.Documents.Run(L.T("项目主页：","Project homepage: ")));
        const string projectUrl = "https://github.com/ZhangSanbaoo/CronoxWallpaperManager";
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(projectUrl)){NavigateUri=new Uri(projectUrl),Foreground=Paint("#8DBDFF")};
        link.RequestNavigate += (_,args)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(projectUrl){UseShellExecute=true});}catch(Exception ex){System.Windows.MessageBox.Show(dialog,ex.Message,L.Get("关于"));}args.Handled=true;};
        homepage.Inlines.Add(link);panel.Children.Add(homepage);
        Rule(panel);panel.Children.Add(Txt(L.T("Copyright © 2026 张三包","Copyright © 2026 Zhang Sanbao"),12,false,true));var notice=Txt(L.T("本软件为非官方开源项目，与 ASUS / ROG 无隶属关系。第三方组件遵循各自许可证。","Unofficial open-source project, not affiliated with ASUS / ROG. Third-party components retain their own licenses."),11,false,true);notice.Margin=new Thickness(0,6,0,14);panel.Children.Add(notice);var close=DialogButton(L.Get("关闭"),true);close.IsCancel=true;close.HorizontalAlignment=HorizontalAlignment.Right;panel.Children.Add(close);close.Click+=(_,_)=>dialog.DialogResult=true;dialog.ShowDialog();
    }
}
