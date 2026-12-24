using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Management;
using System.Net.NetworkInformation;
using System.Text;

internal static class Route {
    // This loopback endpoint is shared only by the app, the routing service and the bundled core.
    internal const int Port=31105;
    internal static string Folder {get{return Path.Combine(Settings.Folder,"Route8");}}
    internal static string Core {get{return Path.Combine(Folder,"ChatGPT-Route-Core.exe");}}
    internal static string FileName {get{return Path.Combine(Folder,"desktop.yaml");}}
    internal static string Helper {get{return Path.Combine(Folder,"ChatGPTDesktopRoute8.exe");}}
    internal static string Info {get{return Path.Combine(Folder,"active.txt");}}
    internal static string Args {get{return "-d \""+Folder+"\" -f \""+FileName+"\"";}}
    internal static string Profile(Settings s){
        var b=new StringBuilder();
        b.AppendLine("mode: rule");
        b.AppendLine("mixed-port: "+Port);
        b.AppendLine(@"allow-lan: false
bind-address: 127.0.0.1
log-level: warning
ipv6: true
find-process-mode: off
dns:
  enable: false
tun:
  enable: false
sniffer:
  enable: true
  parse-pure-ip: true
  override-destination: true
  sniff:
    TLS:
      ports: [1-65535]
    HTTP:
      ports: [80, 8080-8880]
    QUIC:
      ports: [443, 8443]");
        if(s==null) return b.AppendLine("rules:\n  - MATCH,REJECT").ToString();
        b.AppendLine("proxies:\n  - name: app-upstream");
        b.AppendLine("    type: "+(s.Protocol=="socks5"?"socks5":"http"));
        b.AppendLine("    server: '"+s.Host+"'");
        b.AppendLine("    port: "+s.Port);
        if(s.Protocol=="https") b.AppendLine("    tls: true\n    skip-cert-verify: false");
        if(s.Protocol=="socks5") b.AppendLine("    udp: true");
        b.AppendLine("rules:\n  - MATCH,app-upstream");
        return b.ToString();
    }
    internal static bool Listening(){
        var net=IPGlobalProperties.GetIPGlobalProperties();
        return Array.Exists(net.GetActiveTcpListeners(),e=>e.Port==Port&&e.Address.Equals(System.Net.IPAddress.Loopback))
            &&Array.Exists(net.GetActiveUdpListeners(),e=>e.Port==Port&&e.Address.Equals(System.Net.IPAddress.Loopback));
    }
    internal static bool Free(){
        var net=IPGlobalProperties.GetIPGlobalProperties();
        return !Array.Exists(net.GetActiveTcpListeners(),e=>e.Port==Port) &&
               !Array.Exists(net.GetActiveUdpListeners(),e=>e.Port==Port);
    }
    static string Key(Settings s){return s==null?"unset":s.Url;}
    static bool Alive(int id,string expected){
        try {using(var p=Process.GetProcessById(id))return !p.HasExited&&String.Equals(expected,p.MainModule.FileName,StringComparison.OrdinalIgnoreCase);}
        catch{return false;}
    }
    internal static bool Ready(Settings s){
        try{
            var lines=File.ReadAllLines(Info);
            return lines.Length==3 && lines[0]==Key(s) && Alive(int.Parse(lines[1]),Core)
                && Alive(int.Parse(lines[2]),Helper) && Listening();
        }catch{return false;}
    }
    internal static void Start(){
        if(!File.Exists(Helper)||!File.Exists(Core))throw new IOException("缺少分流组件，请重新安装 v8。");
        using(var p=Process.Start(new ProcessStartInfo(Helper){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Folder})){}
    }
    internal static async Task<bool> Apply(Settings s){
        s.Save();
        return await Ensure(s);
    }
    internal static async Task<bool> Ensure(Settings s){
        if(Ready(s))return true;
        Start();
        for(int i=0;i<60;i++){
            await Task.Delay(200);
            if(Ready(s))return true;
        }
        return false;
    }
    internal static Settings Local {get{return new Settings("http","127.0.0.1",Port.ToString(),true);}}
    static Process Existing(){
        using(var self=Process.GetCurrentProcess())
        using(var qry=new ManagementObjectSearcher("SELECT ProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE Name='ChatGPT-Route-Core.exe' AND SessionId="+self.SessionId))
        using(var rows=qry.Get()){
            foreach(ManagementObject row in rows)using(row){
                if(!String.Equals(row["ExecutablePath"] as string,Core,StringComparison.OrdinalIgnoreCase)
                  ||!((string)row["CommandLine"]??"").EndsWith(" "+Args,StringComparison.OrdinalIgnoreCase))continue;
                int id=Convert.ToInt32(row["ProcessId"]);
                if(Alive(id,Core))return Process.GetProcessById(id);
            }
        }
        return null;
    }
    static void Stop(Process child){
        if(child==null)return;
        try{
            if(!child.HasExited && Alive(child.Id,Core)){child.Kill();child.WaitForExit(4000);}
        }catch(InvalidOperationException){}
        finally{child.Dispose();}
    }
    internal static int Watch(){
        bool first;
        using(var gate=new Mutex(true,@"Local\ChatGPTDesktopRoute8_14ad590c",out first))
        using(var self=Process.GetCurrentProcess()){
            if(!first)return 0;
            Process child=null;
            try{
                while(File.Exists(Core)){
                    try{
                        Settings s=Settings.Saved();
                        string desired=Profile(s);
                        if(child!=null && child.HasExited){child.Dispose();child=null;}
                        if(child==null)child=Existing();
                        if(child!=null && (!File.Exists(FileName) || File.ReadAllText(FileName)!=desired)){
                            File.Delete(Info);Stop(child);child=null;
                        }
                        if(child==null){
                            File.Delete(Info);
                            if(!Free()){Thread.Sleep(1500);continue;}
                            Settings.WriteAtomic(FileName,desired);
                            child=Process.Start(new ProcessStartInfo(Core,Args){
                                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Folder
                            });
                        }
                        if(!File.Exists(Info)||!Ready(s)){
                            for(int i=0;i<60&&!child.HasExited&&!Listening();i++)Thread.Sleep(100);
                            if(!child.HasExited && Listening())
                                Settings.WriteAtomic(Info,Key(s)+"\n"+child.Id+"\n"+self.Id);
                        }
                        if(child.HasExited){Thread.Sleep(2000);continue;}
                        var key=Key(s);
                        while(!child.WaitForExit(650)){
                            if(!File.Exists(Core))return 0;
                            if(Key(Settings.Saved())!=key||!File.Exists(Info))break;
                        }
                    }catch(Exception){Thread.Sleep(2000);}
                }
                return 0;
            }finally{Stop(child);try{File.Delete(Info);}catch{}}
        }
    }
}
internal class RouteMain {
    public static int Main(){return Route.Watch();}
}
