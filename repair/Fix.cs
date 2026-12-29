using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

internal enum Mode { Blocked, Start, Switch, Refresh, Ready }
internal class Result {
    public Mode Mode;
    public string Label,Title,Detail;
    public Result(Mode mode,string label,string title,string detail){
        Mode=mode;Label=label;Title=title;Detail=detail;
    }
}

internal static class Fix {
    const string Hash7="5F75D096988476011E901C387863EA2609E32E1583809FC21D696FD5970BCA04";
    const string Hash8="6762F619AABDCAB18A99B6120225294E227731C099660B023D86B432CB452396";
    const string CoreHash="C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27";
    static readonly string Folder7=Path.Combine(Settings.Folder,"Route7");
    static readonly string Core7=Path.Combine(Folder7,"ChatGPT-Route-Core.exe");
    static readonly string Helper7=Path.Combine(Folder7,"ChatGPTDesktopRoute7.exe");
    static readonly string Info7=Path.Combine(Folder7,"active.txt");
    static readonly string Endpoint="127.0.0.1:"+Route.Port;
    const string Login="请先保存工作，再注销 Windows 并重新登录。仅靠远程连接时，请等到能在电脑前操作。";

    static bool Valid(string file,string expected){
        if(!File.Exists(file))return false;
        foreach(var path in new[]{Settings.Folder,Path.GetDirectoryName(file),file})
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using(var data=File.OpenRead(file))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","")==expected;
    }
    static bool Installed(){
#if SANDBOX
        return true;
#else
        string cmd=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run","ChatGPTDesktopRoute",null) as string;
        return String.Equals(cmd,"\""+Route.Helper+"\"",StringComparison.OrdinalIgnoreCase);
#endif
    }
    static bool Matches(Process p,string exe){
        try{
            using(var self=Process.GetCurrentProcess())
                return p.SessionId==self.SessionId&&!p.HasExited&&String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    static string Owner(int id){
        try{using(var p=Process.GetProcessById(id))return p.ProcessName+"（PID "+id+"）";}
        catch{return "PID "+id;}
    }
    static bool OldCommand(int id){
        // Verify the exact private config. WMI must also be usable by v8 before switching.
        using(var q=new ManagementObjectSearcher("SELECT ProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE ProcessId="+id))
        using(var rows=q.Get()){
            foreach(ManagementObject row in rows)using(row){
                string cmd=row["CommandLine"] as string??"";
                var args=" -d \""+Folder7+"\" -f \""+Path.Combine(Folder7,"desktop.yaml")+"\"";
                if(String.Equals(row["ExecutablePath"] as string,Core7,StringComparison.OrdinalIgnoreCase)
                   &&cmd.EndsWith(args,StringComparison.OrdinalIgnoreCase))return true;
            }
        }
        return false;
    }
    static bool WatcherRunning(){
        bool ok=false;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Route.Helper)))
            using(p)if(Matches(p,Route.Helper))ok=true;
        return ok;
    }
    // Read just the local listeners. Active client connections to the relay are irrelevant.
    sealed class Listeners {
        public readonly HashSet<int> Ids=new HashSet<int>();
        public bool Tcp,Udp;
        public bool Only(int id){return Tcp&&Udp&&Ids.Count==1&&Ids.Contains(id);}
        internal static Listeners Read(){
            var state=new Listeners();
            var command=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"netstat.exe"),"-ano"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
            };
            using(var p=Process.Start(command)){
                var result=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(5000)||p.ExitCode!=0||!result.Wait(1000))throw new IOException("无法读取端口状态。");
                foreach(string line in result.Result.Split('\n')){
                    var parts=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                    if(parts.Length<4||!parts[1].EndsWith(":"+Route.Port,StringComparison.Ordinal))continue;
                    int id;
                    if(!int.TryParse(parts[parts.Length-1],out id))continue;
                    if(parts[0]=="TCP"&&parts.Length==5&&parts[3]=="LISTENING"){
                        if(parts[1]==Endpoint)state.Tcp=true;
                    }else if(parts[0]=="UDP"&&parts.Length==4){
                        if(parts[1]==Endpoint)state.Udp=true;
                    }else continue;
                    state.Ids.Add(id);
                }
            }
            return state;
        }
    }
    // The marker alone is not authority to end a process. Pin both process handles,
    // check the current logon session, paths, binaries and actual TCP/UDP ownership.
    static bool Legacy(Listeners owned,bool stop){
        if(!File.Exists(Info7))return false;
        var data=File.ReadAllLines(Info7);
        int core,watch;
        if(data.Length!=3 || !int.TryParse(data[1],out core)|| !int.TryParse(data[2],out watch)
          || !owned.Only(core)||!Valid(Helper7,Hash7)||!Valid(Core7,CoreHash))return false;
        try{
            using(var h=Process.GetProcessById(watch))
            using(var c=Process.GetProcessById(core)){
                if(h.Handle==IntPtr.Zero || c.Handle==IntPtr.Zero || !Matches(h,Helper7)||!Matches(c,Core7)||!OldCommand(core))return false;
                if(!stop)return true;
                if(!Listeners.Read().Only(core)||!File.ReadAllLines(Info7).SequenceEqual(data)
                   || !Matches(h,Helper7)||!Matches(c,Core7)||!WatcherRunning())return false;
                h.Kill();
                if(!h.WaitForExit(3500))return false;
                if(!c.HasExited&&Matches(c,Core7))c.Kill();
                return c.WaitForExit(3500);
            }
        }catch(ArgumentException){return false;}
    }
    static bool Socks(){
        try{
            using(var tcp=new TcpClient(AddressFamily.InterNetwork)){
                var a=tcp.ConnectAsync(IPAddress.Loopback,Route.Port);
                if(!a.Wait(1200))return false;
                tcp.ReceiveTimeout=1300;tcp.SendTimeout=1300;
                using(var s=tcp.GetStream()){
                    s.Write(new byte[]{5,1,0},0,3);
                    return s.ReadByte()==5&&s.ReadByte()==0;
                }
            }
        }catch{return false;}
    }
    static Result Report(ServiceState s,Mode mode,string title,string detail){
        return new Result(mode,s.Label,title,detail);
    }
    static Result InspectCore(){
        var service=ManagedProxy.Read();
        if((!Valid(Route.Helper,Hash8)&&!Valid(Route.Helper,ReleaseHashes.Helper)
            &&!Valid(Route.Helper,"84D9AD3E5CA8BC39B704681FD649728181661774E94198C0AB9FB6AC7EA7891B")
            &&!Valid(Route.Helper,"7EC8F05E10ED46C60210F5391A6164F2C20E14797B797D7785265C7317D48BF0")
          &&!Valid(Route.Helper,"DBABBA0CFF266ADFDB6374715948445FFDEE028D92434D64041B94C46558480F"))
          ||!Valid(Route.Core,CoreHash)||!Installed())
            return Report(service,Mode.Blocked,"未找到完整的 v8 安装","请使用安装 v8 时的 Windows 账户运行。若组件或启动项缺失，请重新运行 v8 安装程序。");
        if(!service.Online)
            return Report(service,Mode.Blocked,"分流服务未就绪",service.Policy==Policy.Foreign?
                "无法确认 ProxiFyre 的专用规则。已保留原配置，请先检查服务和规则。":"请回到 v8 启动或修复 ProxiFyre 服务，然后重新检查。");
        var owned=Listeners.Read();
        if(owned.Ids.Count==0){
            if(!Route.Free())return Report(service,Mode.Blocked,"无法确认端口归属","请稍后重新检查。若仍未就绪，"+Login);
            return Report(service,Mode.Start,"本机转发未启动","内部端口空闲。可以直接启动 v8 转发，保留已保存的代理设置。");
        }
        if(Legacy(owned,false))
            return Report(service,Mode.Switch,"旧版转发仍在运行","v7 正在使用内部端口 "+Route.Port+"。切换会停止 v7 转发并启动 v8，现有连接可能短暂中断。");
        if(owned.Ids.Count==1&&owned.Only(owned.Ids.First())){
            int id=owned.Ids.First();
            using(var core=Process.GetProcessById(id)){
                if(Matches(core,Route.Core)){
                    Settings s=Settings.Saved();
                    if(!Route.Ready(s))return Report(service,Mode.Refresh,"v8 状态未同步","v8 已在监听。可让后台组件重新检查代理配置并更新转发状态。");
                    if(!Socks())return Report(service,Mode.Blocked,"本机握手失败","v8 正在监听，但未正确响应本机 SOCKS5 握手。"+Login);
                    return Report(service,Mode.Ready,"本机转发已就绪",s==null?
                        "尚未读取到代理配置。请回到 v8 填写代理信息，点“保存配置”，再测试连接。":
                        "本机握手通过。请回到 v8 点“测试连接”，通过后再点“开启 GPT”。");
                }
                if(Matches(core,Core7))return Report(service,Mode.Blocked,"旧版转发信息不完整","无法核实旧版进程，未自动停止。"+Login);
            }
        }
        string names=String.Join("、",owned.Ids.Select(Owner));
        return Report(service,Mode.Blocked,"内部端口被占用",names+" 正在使用 "+Route.Port+"。请确认占用程序后再检查，无需修改代理端口。");
    }
    public static Result Inspect(){
        try{return InspectCore();}
        catch(Exception e){return Error(e);}
    }
    static Result Error(Exception e){
        return new Result(Mode.Blocked,ManagedProxy.Read().Label,"未能完成检查",e.Message+" 请稍后重新检查。");
    }
    static Result Timeout(){
        var r=Inspect();
        if(r.Mode!=Mode.Start&&r.Mode!=Mode.Refresh)return r;
        if(r.Mode==Mode.Start){
            using(var tcp=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp))
            using(var udp=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp)){
                try{
                    var ep=new IPEndPoint(IPAddress.Loopback,Route.Port);
                    tcp.Bind(ep);udp.Bind(ep);
                }catch(SocketException e){
                    return new Result(Mode.Blocked,r.Label,"Windows 无法绑定内部端口","端口 "+Route.Port+"，错误 "+e.ErrorCode+"。"+e.Message);
                }
            }
            try{
                using(var q=new System.Management.ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='ChatGPT-Route-Core.exe'"))
                using(var rows=q.Get()){int count=rows.Count;}
            }catch{return new Result(Mode.Blocked,r.Label,"无法查询后台进程","请检查 Windows Management Instrumentation (WMI) 服务是否正常。");}
        }
        return new Result(Mode.Blocked,r.Label,"v8 转发启动超时","未确认转发组件已就绪。请稍后重新检查。若仍失败，"+Login);
    }
    public static Result Apply(Mode requested){
        try{
            var now=Inspect();
            if(requested!=now.Mode||requested==Mode.Ready||requested==Mode.Blocked)return now;
            if(requested==Mode.Switch){
                // Launch the new watcher first. It waits for the old port to be released.
                if(!WatcherRunning())Route.Start();
                Thread.Sleep(450);
                if(!WatcherRunning())return new Result(Mode.Blocked,now.Label,"v8 后台组件未启动","已保留 v7 转发。"+Login);
                if(!Legacy(Listeners.Read(),true))return Inspect();
            }else{
                if(requested==Mode.Refresh && !Route.Ready(Settings.Saved()) && File.Exists(Route.Info)){
                    if((File.GetAttributes(Route.Info)&FileAttributes.ReparsePoint)!=0)
                        return new Result(Mode.Blocked,now.Label,"状态文件异常","无法确认 v8 状态文件，已停止操作。");
                    // The watcher rewrites this generated marker from the running child.
                    File.Delete(Route.Info);
                }
                Route.Start();
            }
            for(int i=0;i<75;i++){
                Thread.Sleep(200);
                if(Route.Ready(Settings.Saved()))return Inspect();
            }
            return Timeout();
        }catch(Exception e){return Error(e);}
    }
}
