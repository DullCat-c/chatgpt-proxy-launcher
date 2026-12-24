using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

class Tests {
    static void Check(bool ok,string label){
        if(!ok)throw new Exception("FAIL "+label);
        Console.WriteLine("PASS "+label);
    }
#if SANDBOX
    static void Wait(Func<bool> ok,string label){
        for(int i=0;i<100;++i){if(ok()){Check(true,label);return;}Thread.Sleep(140);}
        throw new Exception("Timeout "+label);
    }
    static void Main(string[] args){
        if(!Settings.Folder.Contains("sandbox-") || Route.Port.ToString()=="31105")throw new Exception("Not isolated");
        string old=Path.Combine(Settings.Folder,"Route7");
        string marker=Path.Combine(old,"active.txt");
        string target=Path.Combine(old,"ChatGPTDesktopRoute7.exe");
        if(!Route.Free())throw new Exception("Test port in use");
        string url="http://127.0.0.1:8080";
        Settings.Parse(url).Save();
        var listener=new TcpListener(IPAddress.Loopback,Route.Port);
        listener.Start();
        try{
            Result report=Fix.Inspect();
            Check(report.Mode==Mode.Blocked && report.Detail.Contains(Process.GetCurrentProcess().Id.ToString()),"foreign TCP owner identified");
            Check(Fix.Apply(Mode.Switch).Mode==Mode.Blocked&&listener.Server.IsBound,"unrelated owner refused");
        }finally{listener.Stop();}
        using(var udp=new UdpClient(new IPEndPoint(IPAddress.Loopback,Route.Port))){
            Check(Fix.Inspect().Mode==Mode.Blocked,"UDP-only conflict refused");
        }
        Check(Fix.Inspect().Mode==Mode.Start,"free port without v8");
        File.Move(Route.Helper,Route.Helper+".keep");
        try{
            Check(Fix.Inspect().Mode==Mode.Blocked,"missing v8 helper refused");
            File.WriteAllText(Route.Helper,"invalid");
            Check(Fix.Inspect().Mode==Mode.Blocked,"modified v8 helper refused");
        }finally{File.Delete(Route.Helper);File.Move(Route.Helper+".keep",Route.Helper);}
        try{
            using(var oldHelper=Process.Start(new ProcessStartInfo(target){UseShellExecute=false,WorkingDirectory=old})){
                Wait(()=>File.Exists(marker)&&Route.Listening(),"v7 active");
                Route.Start();
                Thread.Sleep(1800);
                Check(!Route.Ready(Settings.Saved()),"v8 blocked before Windows logout");
                string original=File.ReadAllText(marker);
                File.WriteAllText(marker,"unset\n"+Process.GetCurrentProcess().Id+"\n"+oldHelper.Id);
                try{Check(Fix.Apply(Mode.Switch).Mode==Mode.Blocked&&!oldHelper.HasExited,"wrong owner refused");}
                finally{File.WriteAllText(marker,original);}
                var state=Fix.Inspect();
                Console.WriteLine(state.Title+" "+state.Detail);
                Check(state.Mode==Mode.Switch && !oldHelper.HasExited,"read-only v7 detection");
                Check(Fix.Apply(Mode.Start).Mode==Mode.Switch&&!oldHelper.HasExited,"outdated confirmation refused");
                Result r=Fix.Apply(Mode.Switch);
                Console.WriteLine(r.Title+" "+r.Detail);
                Check(r.Mode==Mode.Ready&&oldHelper.WaitForExit(2000)&&Route.Ready(Settings.Saved()),"switch v7 to v8 without logout, SOCKS5 handshake");
                Check(Settings.Saved().Url==url,"upstream preserved");
                string id=File.ReadAllText(Route.Info);
                Check(Fix.Apply(Mode.Switch).Mode==Mode.Ready&&id==File.ReadAllText(Route.Info),"healthy v8 untouched");
                File.WriteAllText(Route.Info,"stale");
                Check(Fix.Inspect().Mode==Mode.Refresh,"stale v8 marker recognized");
                Check(Fix.Apply(Mode.Refresh).Mode==Mode.Ready&&id==File.ReadAllText(Route.Info),"v8 state rebuilt without restarting");
            }
            File.WriteAllText(Path.Combine(Settings.Folder,"test.stop"),"");
            Wait(()=>!File.Exists(Route.Info)&&Route.Free(),"v8 exited");
            File.Delete(Path.Combine(Settings.Folder,"test.stop"));
            File.Delete(marker);
            using(var oldHelper=Process.Start(new ProcessStartInfo(target){UseShellExecute=false,WorkingDirectory=old})){
                Wait(()=>File.Exists(marker)&&Route.Listening(),"v7 alone");
                Check(Fix.Apply(Mode.Switch).Mode==Mode.Ready && oldHelper.WaitForExit(2000),"switch from v7 when v8 watcher not started");
            }
            File.WriteAllText(Path.Combine(Settings.Folder,"test.stop"),"");
            Wait(()=>!File.Exists(Route.Info)&&Route.Free(),"second v8 exited");
            File.Delete(Path.Combine(Settings.Folder,"test.stop"));
            File.Delete(Path.Combine(Settings.Folder,"proxy.txt"));
            Result fresh=Fix.Apply(Mode.Start);
            Check(fresh.Mode==Mode.Ready&&fresh.Detail.Contains("保存配置"),"start v8 without saved proxy, no false internet success");
        }finally{
            File.WriteAllText(Path.Combine(Settings.Folder,"test.stop"),"");
            Wait(()=>Route.Free(),"test endpoint released");
        }
    }
#else
    static void Main(){
        var r=Fix.Inspect();
        Console.WriteLine(r.Label+" | "+r.Title+" | "+r.Detail);
        Check(r.Mode==Mode.Ready,"read-only v8 health");
    }
#endif
}
