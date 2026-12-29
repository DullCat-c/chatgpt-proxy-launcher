using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
class HomeTests {
    static void Require(bool pass,string label) { if(!pass)throw new Exception(label); Console.WriteLine("PASS "+label); }
    static void Render(Window w,string file,int width){
        var c=(FrameworkElement)w.Content;
        if(c is Panel){
            var panel=(Panel)c;
            panel.Background=w.Background;
            var margin=panel.Margin;
            panel.Margin=new Thickness(0);
            w.Content=null;
            var frame=new Border{Child=panel,Background=w.Background,Padding=margin};
            w.Content=frame;c=frame;
        }
        c.Measure(new Size(width,Double.PositiveInfinity));c.Arrange(new Rect(0,0,width,c.DesiredSize.Height));c.UpdateLayout();
        var b=new RenderTargetBitmap(width,(int)Math.Ceiling(c.ActualHeight+c.Margin.Top+c.Margin.Bottom),96,96,PixelFormats.Pbgra32);b.Render(c);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(file))png.Save(f);
    }
    [STAThread]public static int Main(){
        try{
            Require(Home.BlockedHosts("127.77.43.1 chatgpt.com # ChatGPTProxyLauncher-v5"),"v5 check");
            Require(Home.OldStartup("\"D:\\tools\\ChatGPT代理启动器-v5.exe\" --startup"),"migrate v5");
            Require(Home.OldStartup("\"D:\\tools\\ChatGPT代理启动器-v6.exe\" --startup"),"migrate v6");
            Require(Home.OldStartup("\"D:\\tools\\ChatGPT代理启动器-v8.exe\" --startup"),"reinstall v8");
            Require(!Home.OldStartup("\"D:\\unrelated.exe\" --startup"),"unrelated startup");
            Require(!Home.SameProfile("{}") && Home.SameProfile(File.ReadAllText("app-config.json")),"keep foreign rules");
            string active=File.ReadAllText("app-config.json");
            string previous=active.Replace("127.0.0.1:31105","127.0.0.1:10901");
            Require(ManagedProxy.Classify(active)==Policy.Ready,"managed rules");
            Require(ManagedProxy.Classify(previous)==Policy.Migrate,"recognize direct old upstream");
            Require(ManagedProxy.Classify(previous.Replace("ChatGPTDesktop","Unknown"))==Policy.Foreign,"don't migrate other applications");
            Require(ManagedProxy.Classify(previous.Replace("OpenAI.Codex_","Other.App_"))==Policy.Foreign,"different path");
            Require(ManagedProxy.Classify(previous.Replace("\"bypassLan\": true","\"bypassLan\": false"))==Policy.Foreign,"different LAN policy");
            Require(ManagedProxy.Classify(previous.Replace("\"logLevel\"","\"dns\":{},\"logLevel\""))==Policy.Foreign,"foreign DNS policy");
            Require(ManagedProxy.Classify(previous.Replace("\"enabled\": true","\"username\":\"abc\""))==Policy.Foreign,"authenticated upstream");
            Require(ManagedProxy.Classify(previous.Replace("\"enabled\": true","\"enabled\": false"))==Policy.Foreign,"disabled rule");
            Require(ManagedProxy.Classify(previous.Replace("\"excludes\": []","\"excludes\": [\"app\"]"))==Policy.Foreign,"custom exclusions");
            Require(ManagedProxy.Classify(ManagedProxy.Migrated(previous))==Policy.Ready,"migration output");
            Home.CheckPort(false,false);Home.CheckPort(true,true);
            bool blocked=false;try{Home.CheckPort(true,false);}catch(IOException){blocked=true;}
            Require(blocked,"detect port conflict");
            Require(Home.Bytes("Launcher.exe").SequenceEqual(File.ReadAllBytes("Launcher.exe")) && Home.Bytes("Helper.exe").SequenceEqual(File.ReadAllBytes("Helper.exe")),"embedded binaries");
            Require(!Artifact.Filter.Valid("Test.cs"),"reject tampering");
            bool rejected=false;
            try{using(var test=new MemoryStream(new byte[819200]))Artifact.Filter.CheckedStream(test);}
            catch(IOException){rejected=true;}
            Require(rejected,"same-size dependency with wrong digest rejected");
            Require(!System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceNames().Any(n=>n=="core.zip"||n.EndsWith(".msi")||n=="VC_redist.x64.exe"),"thin distribution");
            Require(!Route.Profile(null).Contains("DIRECT"),"no direct fallback when unset");
            var dir=Directory.CreateDirectory("offline-check-"+Guid.NewGuid().ToString("N")).FullName;
            var latestTest=File.Exists(Path.Combine("assets","v8.2.0.exe"))?"v8.2.0":"v8.1.0";
            foreach(string version in new[]{"v8.0.1","v8.1.0","v8.2.0"}){
                string previousSetup=Path.Combine("assets",version+".exe");
                if(!File.Exists(previousSetup))continue;
                var old=File.ReadAllBytes(previousSetup);
                string expected=version=="v8.0.1"?"2D1210B1830ED6272D22AF6B68D01436E9D4B12AE6DF0ACA975CA6F6EEFD2C46":
                    version=="v8.1.0"?"7725C4A9C6E93F4E397676ECC72935250BBD0C76673B1AE32FB56002CADD9158":
                    "D836EE232ACDB30378E5EA6BADA41AAC22D3D7F707D1CFDD14D359FCDCA837CE";
                Require(Upgrade.Digest(old)==expected,"pinned public "+version);
                var archive=System.Reflection.Assembly.ReflectionOnlyLoad(old);
                var target=Path.Combine(dir,"ChatGPT代理启动器-v8.exe");
                byte[] installed;
                using(var s=archive.GetManifestResourceStream("Launcher.exe"))
                using(var data=new MemoryStream()){s.CopyTo(data);installed=data.ToArray();}
                File.WriteAllBytes(target,installed);
                var payload=Home.Bytes("Launcher.exe");
                Home.Extract(target,"Launcher.exe");
                Require(payload.SequenceEqual(File.ReadAllBytes(target)),"manual upgrade from public "+version);
                // Load the new payload once. Use the latest available self-updating release.
                if(version!=latestTest){File.Delete(target);continue;}
                File.WriteAllBytes(target,installed);
                int restarts=0;
                string gate="Test-"+Guid.NewGuid().ToString("N");
                Upgrade.ApplyTo(target,gate,Upgrade.Digest(installed),payload,()=>{
                    bool first;
                    using(var check=new System.Threading.Mutex(false,gate,out first))
                        Require(first,"restart can take launcher mutex");
                    restarts++;
                });
                Require(restarts==1&&payload.SequenceEqual(File.ReadAllBytes(target)),"isolated update and restart from "+version);
                File.Delete(target);
            }
            var core=Path.Combine(dir,"ChatGPT-Route-Core.exe");Home.ExtractCore(core);
            foreach(var part in new[]{Artifact.Filter,Artifact.Engine,Artifact.Runtime}){
                part.ExtractChecked(dir);
                Require(part.Valid(Path.Combine(dir,part.Name)),part.Name);
                File.Delete(Path.Combine(dir,part.Name));
            }
            foreach(var s in new Settings[]{null,new Settings("http","127.0.0.1","8052"),new Settings("https","localhost","8443"),new Settings("socks5","::1","9124")}){
                var model=Route.Profile(s);string cfg=Path.Combine(dir,"test.yaml");File.WriteAllText(cfg,model);
                if(s!=null)Require(model.Contains("server: '"+s.Host+"'")&& model.Contains("port: "+s.Port)&&model.Contains("type: "+(s.Protocol=="socks5"?"socks5":"http")) && (model.Contains("tls: true")== (s.Protocol=="https")),"dynamic "+s.Protocol);
                using(var p=Process.Start(new ProcessStartInfo(core,"-t -d \""+dir+"\" -f \""+cfg+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
                    string msg=p.StandardOutput.ReadToEnd();p.WaitForExit();Require(p.ExitCode==0,"profile syntax "+(s==null?"unset":s.Protocol));
                }
            }
            File.Delete(core);File.Delete(Path.Combine(dir,"test.yaml"));
            if(Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir,false);
            var app=new Application();var ui=new SetupWindow();Render(ui.window,"installer.png",480);
            // Keep screenshots independent of the running user's proxy, preferences and process list.
            Window win;
            using(var layout=System.Reflection.Assembly.LoadFrom("Launcher.exe").GetManifestResourceStream("Window.xaml"))
                win=(Window)System.Windows.Markup.XamlReader.Load(layout);
            ((TextBlock)win.FindName("ServiceState")).Text="运行中 · 自动启动";
            ((TextBlock)win.FindName("Scope")).Text="HTTP   127.0.0.1   端口 8080";
            ((TextBlock)win.FindName("AppState")).Text="GPT 未开启";
            ((TextBlock)win.FindName("Status")).Text="已保存，新连接使用此代理。";
            ((TextBox)win.FindName("HostBox")).Text="127.0.0.1";
            ((TextBox)win.FindName("PortBox")).Text="8080";
            ((Button)win.FindName("Stop")).IsEnabled=false;
            ((Button)win.FindName("Manage")).Content="重启服务";
            ((Border)win.FindName("Warning")).Visibility=Visibility.Collapsed;
            foreach(var id in new[]{"MinTray","CloseTray","AutoRun","ResetAlerts","CheckUpdates"})((CheckBox)win.FindName(id)).IsChecked=true;
            foreach(var id in new[]{"ServiceDot","Dot"})((System.Windows.Shapes.Ellipse)win.FindName(id)).Fill=Brushes.Teal;
            Render(win,"launcher.png",488);
            if(!Home.Admin && Environment.GetEnvironmentVariable("CHECK_INSTALLED_V8")=="1"){Home.Preflight();Console.WriteLine("PASS local read-only preflight");}
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
