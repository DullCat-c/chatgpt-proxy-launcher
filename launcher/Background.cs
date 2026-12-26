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
    readonly CheckSchedule forecasts=new CheckSchedule(),versions=new CheckSchedule();
    CheckBox alerts,updates;
    Button forecastButton,updateButton;
    TiboNotice preview;
    Release available;
    bool updating;
    int alertGeneration,updateGeneration;

    void BindWatches(){
        alerts=Get<CheckBox>("ResetAlerts");updates=Get<CheckBox>("CheckUpdates");
        forecastButton=Get<Button>("Forecast");updateButton=Get<Button>("Update");
        forecastButton.Click+=(o,e)=>{
            if(preview==null){PollForecast(true);return;}
            try{Process.Start(new ProcessStartInfo(preview.Url){UseShellExecute=true});}
            catch{Say("无法打开原帖。",-1);}
        };
        updateButton.Click+=(o,e)=>{
            if(available==null)PollVersion(true);else InstallRelease();
        };
        alerts.Click+=(o,e)=>{
            SaveOptions(alerts);alertGeneration++;preview=null;
            forecastButton.Content="检查预告";
            forecastButton.ToolTip="查看 Tibo 是否发布重置预告";
            if(alerts.IsChecked==true)PollForecast(true);
        };
        updates.Click+=(o,e)=>{
            SaveOptions(updates);updateGeneration++;
            if(updates.IsChecked==true)PollVersion(true);
        };
        watches.Tick+=(o,e)=>{
            watches.Interval=TimeSpan.FromMinutes(1);
            if(alerts.IsChecked==true)PollForecast(false);
            if(updates.IsChecked==true)PollVersion(false);
        };
    }
    void StartWatches(){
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
            });
        }catch{Say("通知未能保存，请检查文件权限。");}
    }
    static string CheckedAt(){return DateTime.Now.ToString("HH:mm");}
    static void RetryIfStarting(CheckSchedule schedule){
        try{
            var s=Settings.Saved();
            if(s!=null&&!Route.Ready(s))schedule.RetryWhenReady();
        }catch{}
    }
    async void PollForecast(bool manual){
        if(quitting||!forecasts.Begin(DateTimeOffset.UtcNow,manual))return;
        int generation=alertGeneration;
        forecastButton.IsEnabled=false;
        try{
            var notice=await Task.Run(()=>TiboNotice.Fetch());
            if(quitting||generation!=alertGeneration)return;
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
            RetryIfStarting(forecasts);
            preview=null;
            forecastButton.Content="重查预告";
            forecastButton.ToolTip=CheckedAt()+" 检查失败，数据未更新";
            if(manual)Say("预告来源不可用或已过期，请稍后重试。",-1);
        }finally{forecasts.End();forecastButton.IsEnabled=true;}
    }
    async void PollVersion(bool manual){
        if(quitting||updating||!versions.Begin(DateTimeOffset.UtcNow,manual))return;
        int generation=updateGeneration;
        updateButton.IsEnabled=false;
        try{
            var release=await Task.Run(()=>Release.Fetch());
            if(quitting||generation!=updateGeneration)return;
            available=release;
            updateButton.Content=release==null?"检查更新":"更新至 "+release.Tag;
            updateButton.ToolTip=CheckedAt()+(release==null?" 已是最新版":" 发现新版本，点击更新启动器");
            if(release==null){
                if(manual)Say("当前 v"+Upgrade.VersionText+" 已是最新版。",1);
            }else if(updates.IsChecked==true)
                NotifyOnce("last-update.txt",release.Tag,"启动器有新版本 "+release.Tag,"打开启动器，点击更新。无需关闭 GPT。");
        }catch{
            if(quitting||generation!=updateGeneration)return;
            RetryIfStarting(versions);
            updateButton.ToolTip=CheckedAt()+" 无法读取 GitHub 版本，请重试";
            if(manual)Say("无法检查更新，请检查 GitHub 连接。",-1);
        }finally{versions.End();updateButton.IsEnabled=true;}
    }
    async void InstallRelease(){
        if(available==null||busy||boot!=null||quitting||updating)return;
        var release=available;
        if(MessageBox.Show(window,"从 GitHub 下载并更新至 "+release.Tag+"？\n只重启启动器，GPT 继续运行。未保存的输入将丢失。",
                "更新启动器",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        busy=updating=true;Lock(true);updateButton.IsEnabled=false;
        Say("正在下载并校验 "+release.Tag+"…");
        try{
            string file=await Task.Run(()=>release.Stage());
            if(quitting)return;
            release.Start(file);
            Quit();
        }catch(InvalidDataException){Say("更新包校验失败，未安装。",-1);}
        catch(Exception){Say("更新失败，已保留当前版本。请检查网络或手动安装。",-1);}
        finally{
            busy=updating=false;
            if(!quitting){updateButton.IsEnabled=true;Lock(false);Refresh();}
        }
    }
}
