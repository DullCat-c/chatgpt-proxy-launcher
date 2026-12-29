using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

internal partial class Launcher {
    readonly DispatcherTimer watches=new DispatcherTimer();
    readonly CheckSchedule forecasts=new CheckSchedule(TimeSpan.FromMinutes(5));
    readonly CheckSchedule versions=new CheckSchedule(TimeSpan.FromHours(1));
    internal Func<TiboNotice> readForecast=TiboNotice.Fetch;
    internal Func<Release> readVersion=Release.Fetch;
    internal Func<Release,string> downloadUpdate=release=>release.Stage();
    internal Action<Release,string,bool> applyUpdate=(release,path,trayMode)=>release.Start(path,trayMode);
    CheckBox alerts,updates;
    Button forecastButton,updateButton;
    TiboNotice preview;
    Release available;
    string stagedFile;
    DateTimeOffset keepNotificationUntil;
    int alertGeneration,updateGeneration;

    void BindWatches(){
        alerts=Get<CheckBox>("ResetAlerts");updates=Get<CheckBox>("CheckUpdates");
        forecastButton=Get<Button>("Forecast");updateButton=Get<Button>("Update");
        forecastButton.Click+=(o,e)=>{
            if(preview==null){PollForecast(true);return;}
            try{Process.Start(new ProcessStartInfo(preview.Url){UseShellExecute=true});}
            catch{Say("无法打开原帖。",-1);}
        };
        updateButton.Click+=(o,e)=>PollVersion(true,available!=null);
        alerts.Click+=(o,e)=>{
            SaveOptions(alerts);alertGeneration++;preview=null;
            forecastButton.Content="检查预告";
            forecastButton.ToolTip="查看 Tibo 是否发布重置预告";
            if(alerts.IsChecked==true)PollForecast(true);
        };
        updates.Click+=(o,e)=>{
            SaveOptions(updates);updateGeneration++;
            if(updates.IsChecked==true){PollVersion(true);return;}
            stagedFile=null;
            ShowVersion();
        };
        watches.Tick+=(o,e)=>CheckNow();
    }
    void CheckNow(){
        if(alerts.IsChecked==true)PollForecast(false);
        if(stagedFile!=null)ApplyPending();
        else if(updates.IsChecked==true)PollVersion(false);
    }
    internal void StartWatches(){
        CheckNow();
        watches.Interval=TimeSpan.FromSeconds(5);
        watches.Start();
        // Remove only completed setup downloads previously staged by this launcher.
        Task.Run(()=>{
            try{
                var dir=Path.Combine(Settings.Folder,"updates");
                if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
                foreach(string path in Directory.GetFiles(dir,"*.exe")){
                    Guid id;
                    if(Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out id)
                       &&File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddDays(-1)
                       &&System.Reflection.AssemblyName.GetAssemblyName(path).Name=="ChatGPT-Proxy-Setup-x64")
                        File.Delete(path);
                }
            }catch{}
        });
    }
    void NotifyOnce(string file,string key,string title,string body){
        if(tray==null||quitting)return;
        try{
            NotificationState.Once(Path.Combine(Settings.Folder,file),key,()=>{
                tray.ShowBalloonTip(10000,title,body,Forms.ToolTipIcon.Info);
                keepNotificationUntil=DateTimeOffset.UtcNow.AddSeconds(15);
            });
        }catch{Say("通知未能保存，请检查文件权限。");}
    }
    static string CheckedAt(){return DateTime.Now.ToString("HH:mm");}
    async void PollForecast(bool manual){
        if(quitting||!forecasts.Begin(DateTimeOffset.UtcNow,manual))return;
        int generation=alertGeneration;
        bool success=false;
        forecastButton.IsEnabled=false;
        try{
            var notice=await Task.Run(readForecast);
            if(quitting||generation!=alertGeneration)return;
            success=true;
            preview=notice;
            if(notice==null){
                forecastButton.Content="检查预告";
                forecastButton.ToolTip=CheckedAt()+" 检查过，暂无新预告";
                if(manual)Say("暂无重置预告。",1);
                return;
            }
            forecastButton.Content="查看预告 ↗";
            string detail=notice.Published.ToLocalTime().ToString("MM-dd HH:mm")+" · "+notice.Text;
            forecastButton.ToolTip=detail;
            if(manual)Say("Tibo 已发布重置预告，点“查看预告”打开原帖。",1);
            if(alerts.IsChecked==true)
                NotifyOnce("last-reset.txt",notice.Id,"Tibo · Codex 额度重置预告",detail);
        }catch{
            if(quitting||generation!=alertGeneration)return;
            preview=null;
            forecastButton.Content="重查预告";
            forecastButton.ToolTip=CheckedAt()+" 检查失败，未获取预告";
            if(manual)Say("预告来源不可用或已过期，请稍后重试。",-1);
        }finally{
            forecasts.End(success,DateTimeOffset.UtcNow);
            forecastButton.IsEnabled=true;
            ApplyPending();
        }
    }
    void ShowVersion(){
        updateButton.Content=available==null?"检查更新":"更新至 "+available.Tag;
        updateButton.ToolTip=available==null?"检查 GitHub 正式版":"下载并安装新版，仅重启启动器";
        updateButton.IsEnabled=!versions.Active;
    }
    async void PollVersion(bool manual,bool installKnown=false){
        if(quitting||stagedFile!=null||!versions.Begin(DateTimeOffset.UtcNow,manual))return;
        int generation=updateGeneration;
        bool success=false,downloading=false;
        updateButton.IsEnabled=false;
        updateButton.Content="检查更新中…";
        try{
            var release=installKnown?available:await Task.Run(readVersion);
            if(quitting||generation!=updateGeneration)return;
            available=release;
            ShowVersion();
            if(release==null){
                success=true;
                updateButton.ToolTip=CheckedAt()+" 已是最新版";
                if(manual)Say("当前 v"+Upgrade.VersionText+" 已是最新版。",1);
                return;
            }
            if(updates.IsChecked!=true&&!installKnown){
                success=true;
                Say("发现 "+release.Tag+"，点击更新。",1);
                return;
            }
            downloading=true;
            updateButton.Content="正在下载 "+release.Tag;
            updateButton.ToolTip="下载并校验后自动安装";
            string file=await Task.Run(()=>downloadUpdate(release));
            if(quitting||generation!=updateGeneration)return;
            stagedFile=file;
            success=true;
        }catch(Exception ex){
            if(quitting||generation!=updateGeneration)return;
            ShowVersion();
            if(downloading)UpdateFailed(ex);
            else{
                updateButton.ToolTip=CheckedAt()+" 无法读取 GitHub 版本";
                if(manual)Say("无法检查更新，请检查 GitHub 连接。",-1);
            }
        }finally{
            versions.End(success,DateTimeOffset.UtcNow);
            updateButton.IsEnabled=stagedFile==null;
            if(generation!=updateGeneration)ShowVersion();
            ApplyPending();
        }
    }
    bool UnsavedProxy(){
        var saved=Settings.Saved();
        if(saved==null)return host.Text!="127.0.0.1"||port.Text!=""||http.IsChecked!=true;
        try{
            return saved.Url!=new Settings(https.IsChecked==true?"https":socks.IsChecked==true?"socks5":"http",
                host.Text,port.Text).Url;
        }catch(FormatException){return true;}
    }
    void ApplyPending(){
        if(stagedFile==null||quitting)return;
        // Never interrupt a sign-in launch, a tray notification, or edits to the proxy.
        updateButton.Content="等待安装 "+available.Tag;
        if(busy||boot!=null||forecasts.Active||DateTimeOffset.UtcNow<keepNotificationUntil)return;
        if(UnsavedProxy()){
            updateButton.Content="保存配置后更新";
            return;
        }
        var file=stagedFile;
        stagedFile=null;
        try{
            applyUpdate(available,file,!window.IsVisible||window.WindowState==WindowState.Minimized);
            Quit();
        }catch(Exception ex){
            ShowVersion();
            UpdateFailed(ex);
        }
    }
    void UpdateFailed(Exception ex){
        string message=ex is InvalidDataException?"更新包校验失败，未安装。":"更新失败，已保留当前版本。";
        updateButton.ToolTip=message;
        if(window.IsVisible&&!busy&&boot==null)Say(message,-1);
        else NotifyOnce("last-update.txt",available.Tag+"-failed","启动器更新失败",message);
    }
}
