using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Diagnostics;
using Microsoft.Win32;

internal static class Home {
    static readonly string PF=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static readonly string Core=Route.Core;
    static readonly string Sys=Path.Combine(PF,"ProxiFyre");
    static readonly string Profile=Path.Combine(Sys,"app-config.json");
    static readonly string Engine=Path.Combine(Sys,"ProxiFyre.exe");
    static readonly string Dir=Route.Folder;

    static readonly string Helper=Route.Helper;
    internal static readonly string Launcher=Upgrade.Target;
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Chat="ChatGPTProxyLauncher",RouteKey="ChatGPTDesktopRoute",Service="ProxiFyreService";
    internal static bool Admin {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
    internal static byte[] Bytes(string name){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var b=new MemoryStream()){s.CopyTo(b);return b.ToArray();}
    }
    internal static bool SameProfile(string json){return ManagedProxy.Classify(json)==Policy.Ready;}
    internal static bool BlockedHosts(string text){
        foreach(string raw in text.Split('\n')){
            string[] words=Regex.Split(raw.Split('#')[0].Trim(),@"\s+");
            if(words.Skip(1).Any(w=>w.TrimEnd('.').Equals("chatgpt.com",StringComparison.OrdinalIgnoreCase)))return true;
        }
        return false;
    }
    internal static bool OldStartup(string cmd) {
        return Regex.IsMatch(cmd??"","^\"[A-Z]:\\\\[^\"\\r\\n]*\\\\ChatGPT代理启动器(?:-v(?:[2-8]|5\\.1))?\\.exe\" --startup$",RegexOptions.IgnoreCase);
    }
    static string CurrentRun(string name){
        using(var k=Registry.CurrentUser.OpenSubKey(Run))return k==null?null:k.GetValue(name) as string;
    }
    internal static bool RuntimePresent(){
        Version v;
        var ver=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64","Version","") as string;
        if(!Version.TryParse((ver??"").TrimStart('v','V'),out v) || v<new Version(14,44,35211,0))return false;
        foreach(string file in new[]{"vcruntime140.dll","msvcp140.dll","msvcp140_atomic_wait.dll","vcruntime140_1.dll"}){
            var f=Path.Combine(Environment.SystemDirectory,file);
            if(!File.Exists(f))return false;
            var info=FileVersionInfo.GetVersionInfo(f);
            if(new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart)<new Version(14,44,35211,0))return false;
        }
        return true;
    }
    static bool Driver(){
        using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\NDISRD")){
            if(key==null)return false;
        }
        string path=Path.Combine(Environment.SystemDirectory,@"drivers\ndisrd.sys");
        if(!File.Exists(path))throw new IOException("已有驱动文件不完整。请先修复 Windows Packet Filter。");
        var info=FileVersionInfo.GetVersionInfo(path);
        var v=new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart);
        if(v<new Version(3,6,1,0)||v>=new Version(4,0))throw new IOException("已装的 Windows Packet Filter 版本不兼容，未替换。");
        return true;
    }
    static bool EnginePresent(){
        using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service)){
            if(key==null)return false;
            string path=(key.GetValue("ImagePath") as string??"").Trim().Trim('"');
            if(!String.Equals(path,Engine,StringComparison.OrdinalIgnoreCase)||!File.Exists(Engine)||
              !Regex.IsMatch(FileVersionInfo.GetVersionInfo(Engine).FileVersion??"",@"^2\.10\.1(\.0)?$"))
                throw new IOException("电脑上有其他版本的 ProxiFyre，已保留原配置。");
        }
        return true;
    }
    static void CheckProfile(){ManagedProxy.ValidatePath();}
    static bool Ours(string path,string resource){
        if(!File.Exists(path)||new FileInfo(path).Length>=500000)return false;
        var data=File.ReadAllBytes(path);
        if(data.SequenceEqual(Bytes(resource)))return true;
        // Accept known v8 payloads only. Self-updates leave the helper and notice in place.
        using(var hash=SHA256.Create()){
            var digest=BitConverter.ToString(hash.ComputeHash(data)).Replace("-","");
            return (resource=="Launcher.exe"&&digest=="AFE6FB19A1E23E018186EAE0A97B32B0D5D77ED3BC08591020257F766DA1D5E8")
                || (resource=="Helper.exe"&&digest=="6762F619AABDCAB18A99B6120225294E227731C099660B023D86B432CB452396")
                || (resource=="Launcher.exe"&&digest=="E9C35C6B54D6D73AEEBC0225E5E5CC227891ABBB5C5EF0F9DBC90C843DBB28EB")
                || (resource=="Helper.exe"&&digest=="DBABBA0CFF266ADFDB6374715948445FFDEE028D92434D64041B94C46558480F")
                || (resource=="Launcher.exe"&&digest=="3C2E0B2A31CC629BA8EAB8B6EB6DCAB5DFDBE6520DEFAA599FB2A93468127D68")
                || (resource=="Helper.exe"&&digest=="84D9AD3E5CA8BC39B704681FD649728181661774E94198C0AB9FB6AC7EA7891B")
                || (resource=="NOTICE.txt"&&digest=="3EA67A6A7439B38ACE4D3059A0E8AC11D60DF96A94273735B1DA4B1E8692A1E1")
                || (resource=="Launcher.exe"&&digest=="F17CC2E17881626E554262E8FD9815E8BEF50031A66A4359A3E56C0284ECC11C")
                || (resource=="Helper.exe"&&digest=="7EC8F05E10ED46C60210F5391A6164F2C20E14797B797D7785265C7317D48BF0")
                || (resource=="NOTICE.txt"&&digest=="C2D5105A7306328ECE7D0BBBAAE1AA8B007547E1CBAE12D94CB7ABAE77533D92")
                || (resource=="NOTICE.txt"&&digest=="6E9DAE1C26F1A06D31A6B7734D5F53D9B08E47ACE6BEEF96F9AC282C0EE89A47")
                || (resource=="NOTICE.txt"&&digest=="90D59DBE295CE98455A99AA0BAFF97E78ACCBC2A87D2BAC5F3A390443D2ABDE3");
        }
    }
    static void CheckFile(string path,string resource){
        if(File.Exists(path)&&!Ours(path,resource))throw new IOException("已有不同文件，未覆盖。\n"+path);
    }
    internal static void Extract(string path,string resource) {
        CheckFile(path,resource);
        if(!File.Exists(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
            var bytes=Bytes(resource);f.Write(bytes,0,bytes.Length);
        }else if(resource=="Launcher.exe"||resource=="NOTICE.txt"){
            var bytes=Bytes(resource);
            var previous=File.ReadAllBytes(path);
            if(previous.SequenceEqual(bytes))return;
            if(resource=="Launcher.exe"){
                Mutex existing;
                if(String.Equals(path,Launcher,StringComparison.OrdinalIgnoreCase)&&Mutex.TryOpenExisting(Upgrade.Gate,out existing)){
                    existing.Dispose();
                    throw new IOException("请先右键托盘图标，选择“退出启动器”再重试。无需关闭 GPT。");
                }
            }
            Upgrade.Replace(path,bytes,Upgrade.Digest(previous),delegate{});
        }
    }
    internal static void CheckPort(bool busy,bool own){
        if(busy&&!own)throw new IOException("31105 端口已被占用，未关闭其他程序。");
    }
    static int Wait(string exe,string args,string cwd,int ms){
        using(var proc=Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true})){
            if(!proc.WaitForExit(ms))throw new IOException("等待组件启动超时。请稍后重试。");return proc.ExitCode;
        }
    }
    static bool Running(){
        if(!EnginePresent())return false;
        using(var s=new ServiceController(Service))return s.Status==ServiceControllerStatus.Running;
    }
    static bool CoreValid(string path){
        using(var fs=File.OpenRead(path))using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","")=="C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27";
    }
    internal static void ExtractCore(string path){
        if(File.Exists(path)){
            if(!CoreValid(path))throw new IOException("已存在不同的转发组件，未覆盖。\n"+path);
            return;
        }
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var file=Artifact.Core.Open())
            using(var archive=new ZipArchive(file,ZipArchiveMode.Read)){
                var entry=archive.GetEntry("mihomo-windows-amd64-compatible.exe");
                if(entry==null||entry.Length!=61241856)throw new IOException("转发组件缺失或损坏。");
                using(var input=entry.Open())using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    input.CopyTo(output);
            }
            if(!CoreValid(temp))throw new IOException("转发组件校验失败，请重新获取安装程序。");
            File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string OldRoute{get{return "\""+Path.Combine(Settings.Folder,@"DesktopRoute\ChatGPTDesktopRoute.exe")+"\"";}}
    static bool OldRegistration(string cmd){
        return String.Equals(cmd,OldRoute,StringComparison.OrdinalIgnoreCase)||
            String.Equals(cmd,"\""+Path.Combine(Settings.Folder,@"Route7\ChatGPTDesktopRoute7.exe")+"\"",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool LegacyActive(){
        return OldRegistration(CurrentRun(RouteKey))&&Running()&&File.Exists(Profile)&&SameProfile(File.ReadAllText(Profile))&&Route.Listening();
    }
    internal static void Preflight(){
        if(!Environment.Is64BitOperatingSystem||Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")!="AMD64")
            throw new IOException("需要 Windows x64。");
        if(Admin)throw new IOException("请用普通方式双击安装程序。系统会在安装驱动时请求管理员权限。");
        if(File.Exists(Path.Combine(Settings.Folder,"remote.enabled"))||
           BlockedHosts(File.ReadAllText(Path.Combine(Environment.SystemDirectory,@"drivers\etc\hosts"))))
            throw new IOException("检测到旧域名映射。请在 v5 取消“远程连接（免 TUN）”，等到显示“未启用”后退出旧版。");
        foreach(string name in new[]{"ChatGPT代理启动器","ChatGPT代理启动器-v2","ChatGPT代理启动器-v3","ChatGPT代理启动器-v4","ChatGPT代理启动器-v5","ChatGPT代理启动器-v5.1"}){
            if(Process.GetProcessesByName(name).Length>0)throw new IOException("请右键旧版托盘图标，点“退出启动器”，再重试。");
        }
        string found=Desktop.Find();
        if(found==null||found.IndexOf(@"\Microsoft\WindowsApps\",StringComparison.OrdinalIgnoreCase)<0)
            throw new IOException("请安装商店版 ChatGPT 桌面端，并确认已启用 chatgpt-desktop.exe 执行别名。");
        CheckProfile();Driver();EnginePresent();
        CheckFile(Helper,"Helper.exe");CheckFile(Launcher,"Launcher.exe");
        var old=CurrentRun(Chat);
        if(old!=null&&!OldStartup(old))throw new IOException("启动项已被其他程序占用，未覆盖。");
        var oldRoute=CurrentRun(RouteKey);
        if(oldRoute!=null&&!OldRegistration(oldRoute)&&!String.Equals(oldRoute,"\""+Helper+"\"",StringComparison.OrdinalIgnoreCase))throw new IOException("已有其他分流启动项，未覆盖。");
        bool busy=!Route.Free();
        CheckPort(busy,busy&&(Route.Ready(Settings.Saved())||LegacyActive()));
    }
    static void SetRun(string name,string value){
        using(var key=Registry.CurrentUser.CreateSubKey(Run)){key.SetValue(name,value,RegistryValueKind.String);}
    }
    static void ShortCut(){
        string folder=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if(!Directory.Exists(folder))return;
        string shortcut=Path.Combine(folder,"ChatGPT 代理启动器 v8.lnk");
        if(File.Exists(shortcut))return;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic s=shell.CreateShortcut(shortcut);s.TargetPath=Launcher;s.WorkingDirectory=Settings.Folder;s.Save();
    }
    static void Start(string path,string args){
        using(var p=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path),CreateNoWindow=true})){}
    }
    static void Clean(string folder) {
        foreach(var item in new[]{Artifact.Runtime,Artifact.Filter,Artifact.Engine}){
            try{File.Delete(Path.Combine(folder,item.Name));}catch{}
        }
        try{Directory.Delete(folder,false);}catch{}
    }
    internal static int SystemInstall(){
        if(!Admin)return 12;
        CheckProfile();
        bool present=EnginePresent();
        if(!Route.Listening())throw new IOException("分流端口未就绪。");
        string stage=Path.Combine(PF,"ChatGPT-Setup-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(stage))return 13;
        Directory.CreateDirectory(stage);
        try{
            if(!RuntimePresent())Artifact.Runtime.Install(stage);
            if(!Driver())Artifact.Filter.Install(stage);
            if(!Driver())throw new IOException("驱动尚未就绪。请重启后重新安装。");
            if(!present)Artifact.Engine.Install(stage);
            if(!EnginePresent())throw new IOException("未找到 ProxiFyre 服务。");
            ManagedProxy.Configure(false);
            return 0;
        }finally{Clean(stage);}
    }

    internal static bool Install(Action<string> message,bool autoLauncher,bool autoChat){
        message("正在检查安装环境…");
        Preflight();
        bool legacy=LegacyActive();
        Directory.CreateDirectory(Dir);
        message("正在获取并校验本机转发组件…");
        ExtractCore(Core);
        Extract(Helper,"Helper.exe");
        Extract(Launcher,"Launcher.exe");
        foreach(string file in new[]{"mihomo.LICENSE.txt","ndisapi.LICENSE.txt","proxifyre.LICENSE.txt","NOTICE.txt"})
            Extract(Path.Combine(Dir,file),file);
        if(!legacy){
            message("正在启动本机分流…");
            if(!Route.Ready(Settings.Saved())){
                Route.Start();
                for(int i=0;i<80&&!Route.Ready(Settings.Saved());i++)Thread.Sleep(200);
                if(!Route.Ready(Settings.Saved()))throw new IOException("本机分流未启动。请检查组件是否完整，稍后重试。");
            }
        }
        if(!ManagedProxy.Read().Online||!ManagedProxy.Read().Automatic){
            message("请确认管理员提示，正在获取并安装缺少的系统组件…");
            var info=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--system"){
                Verb="runas",UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory};
            using(var admin=Process.Start(info)){
                admin.WaitForExit();if(admin.ExitCode!=0)throw new IOException("系统组件安装未完成。请按提示处理后重试。");
            }
        }
        if(!Running()||!File.Exists(Profile)||!SameProfile(File.ReadAllText(Profile)))throw new IOException("分流服务未就绪，请重试。");
        message("正在保存登录设置…");
        SetRun(RouteKey,"\""+Helper+"\"");
        if(autoLauncher)SetRun(Chat,"\""+Launcher+"\" --startup");
        else if(OldStartup(CurrentRun(Chat))){
            using(var key=Registry.CurrentUser.OpenSubKey(Run,true))if(key!=null)key.DeleteValue(Chat,false);
        }
        var prefs=Preferences.Load();
        prefs.AutoChat=autoLauncher&&autoChat;
        prefs.Save();
        try{ShortCut();}catch{}
        return legacy;
    }
    internal static bool ExistingStartup{get{return OldStartup(CurrentRun(Chat));}}
    internal static void Open(bool tray=false){Start(Launcher,tray?"--tray":"");}
}
