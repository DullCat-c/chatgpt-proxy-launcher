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
}
