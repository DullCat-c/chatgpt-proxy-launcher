using System;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Text;

class RouteTest {
    static void Test(bool pass,string label){if(!pass)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static void WaitFor(Settings s){
        for(int i=0;i<150;i++){if(Route.Ready(s))return;Thread.Sleep(100);}
        throw new Exception("route readiness timeout: "+(s==null?"blank":s.Url));
    }
    static void LocalSwitch(string type){
        var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        try{
            var port=((IPEndPoint)server.LocalEndpoint).Port;
            var s=new Settings(type,"127.0.0.1",port.ToString());
            Test(Route.Apply(s).GetAwaiter().GetResult(),"route reloaded "+s.Url);
            Test(Settings.Saved().Url==s.Url,"saved endpoint and protocol");
            var receive=server.AcceptTcpClientAsync();
            using(var app=new TcpClient("127.0.0.1",Route.Port)){
                var request=Encoding.ASCII.GetBytes("CONNECT example.invalid:443 HTTP/1.1\r\nHost: example.invalid:443\r\n\r\n");
                app.GetStream().Write(request,0,request.Length);
                // A real client sends a ClientHello once the CONNECT tunnel opens.
                // Without it the relay can wait for protocol detection while the test waits for the relay.
                app.ReceiveTimeout=8000;
                var reply=new StreamReader(app.GetStream(),Encoding.ASCII);
                string status=reply.ReadLine();
                Test(status!=null&&status.Contains(" 200 "),"local CONNECT accepted");
                while(!String.IsNullOrEmpty(reply.ReadLine())){}
                using(var tls=new System.Net.Security.SslStream(app.GetStream(),true)){
                var handshake=tls.AuthenticateAsClientAsync("example.invalid");
                Test(receive.Wait(8000),"new traffic at port "+port);
                using(var proxy=receive.Result){
                    proxy.ReceiveTimeout=5000;
                    var b=new BinaryReader(proxy.GetStream());
                    if(type=="http") Test(Encoding.ASCII.GetString(b.ReadBytes(7))=="CONNECT","HTTP CONNECT");
                    if(type=="https")Test(b.ReadByte()==22&&b.ReadByte()==3,"HTTPS starts with TLS");
                    if(type=="socks5")Test(b.ReadByte()==5,"SOCKS5 greeting");
                }
                // The mock proxy intentionally disconnects after its first packet.
                try{handshake.Wait(2000);}catch(AggregateException){}
                }
            }
        }finally{server.Stop();}
    }
    static int Main(string[] args){
        Process helper=null;
        try{
            Test(Route.Port!=31105 && Settings.Folder.Contains("sandbox-"),"isolated runtime");
            Test(Route.Free(),"sandbox available");
            Directory.CreateDirectory(Route.Folder);
            File.Copy("TestHelper.exe",Route.Helper);File.Copy(args[0],Route.Core);
            helper=Process.Start(new ProcessStartInfo(Route.Helper){UseShellExecute=false,CreateNoWindow=true});
            WaitFor(null);
            Test(!File.Exists(Path.Combine(Settings.Folder,"proxy.txt")),"blank first run without proxy");
            Settings wrong=new Settings("http","127.0.0.1","1");
            Test(Route.Apply(wrong).GetAwaiter().GetResult(),"offline port can be saved");
            Test(Probe.Run(Route.Local).GetAwaiter().GetResult()!="","bad address fails instead of connecting directly");
            LocalSwitch("http");LocalSwitch("https");LocalSwitch("socks5");LocalSwitch("http");
            if(args.Length>1)foreach(string type in new[]{"http","socks5"}){
                var real=new Settings(type,"127.0.0.1",args[1]);
                Test(Route.Apply(real).GetAwaiter().GetResult(),"switch to available "+type);
                string result=Probe.Run(Route.Local).GetAwaiter().GetResult();
                Test(result=="","real TLS via "+type+" "+result);
            }
            Test(!helper.HasExited,"same helper stayed running");
            return 0;
        } catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{
            if(helper!=null&&!helper.HasExited){
                File.WriteAllText(Path.Combine(Settings.Folder,"test.stop"),"");
                if(!helper.WaitForExit(6000))Console.Error.WriteLine("Test helper did not exit");
            }
        }
    }
}
