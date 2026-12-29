using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;
using Forms=System.Windows.Forms;
class Integration {
 static void Pump(int ms) {
   var sw=Stopwatch.StartNew();
   while(sw.ElapsedMilliseconds<ms){Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));Thread.Sleep(30);}
 }
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("OK "+msg);}
 static void Toggle(Launcher ui,string name){
   var box=(CheckBox)ui.window.FindName(name);
   Check(box.IsEnabled,"enabled "+name);
   box.IsChecked=box.IsChecked!=true;
   box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
 }
 static Launcher Make(){
   var ui=new Launcher();ui.window.ShowActivated=false;ui.window.Opacity=0;ui.window.ShowInTaskbar=false;ui.CreateTray();return ui;
 }
 static void TestWatches(){
   int alerts=0,versions=0,downloads=0,restarts=0;
   bool tray=false;
   Func<Launcher> create=()=>{
     var ui=Make();
     ui.readForecast=()=>{Interlocked.Increment(ref alerts);return null;};
     ui.readVersion=()=>{Interlocked.Increment(ref versions);return new Release{Tag="v99.0.0"};};
     ui.downloadUpdate=r=>{Interlocked.Increment(ref downloads);return "test package";};
     ui.applyUpdate=(r,path,hidden)=>{if(path=="test package"&&r.Tag=="v99.0.0")restarts++;tray=hidden;};
     return ui;
   };
   var startup=create();
   startup.StartWatches();Pump(500);
   Check(alerts==1&&versions==1&&downloads==1&&restarts==1&&tray,"immediate login checks and unattended tray update");
   var editing=create();
   editing.window.Show();
   var port=(TextBox)editing.window.FindName("PortBox");
   port.Text="1234";
   editing.StartWatches();Pump(500);
   Check(downloads==2&&restarts==1&&port.Text=="1234","unsaved proxy defers update");
   port.Text="";
   Pump(5200);
   Check(restarts==2&&!tray&&downloads==2&&alerts==2,"apply once after edits cleared, keep visible window");
   var manual=create();
   Toggle(manual,"CheckUpdates");
   Toggle(manual,"ResetAlerts");
   manual.StartWatches();Pump(200);
   Check(alerts==2&&versions==2,"disabled checks stay off at login");
   var button=(Button)manual.window.FindName("Update");
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(500);
   Check(versions==3&&downloads==2&&restarts==2,"manual check respects opt out");
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(500);
   Check(downloads==3&&restarts==3,"explicit manual install when opted out");
   new Preferences().Save();
   var cancel=create();
   using(var finish=new ManualResetEvent(false)){
     cancel.downloadUpdate=r=>{Interlocked.Increment(ref downloads);finish.WaitOne(3000);return "test package";};
     cancel.StartWatches();Pump(400);
     Toggle(cancel,"CheckUpdates");
     finish.Set();Pump(500);
     Check(downloads==4&&restarts==3,"disable during download prevents automatic install");
   }
   cancel.Quit();
   new Preferences().Save();
 }
 [STAThread] static int Main(string[] args){
  try{
   var app=new Application();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
   SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
   Check(Desktop.Find().EndsWith("LauncherTestChild.exe") && Settings.Folder.Contains("integration_"),"isolated test");
   foreach(string protocol in new[]{"http","https","socks5"}){
     var proxySettings=new Settings(protocol,"127.0.0.1","__TEST_PORT__");
     string before=Environment.GetEnvironmentVariable("HTTPS_PROXY");
     var info=proxySettings.StartInfo(Desktop.Find());
     Check(!info.UseShellExecute && info.Arguments.Contains("--proxy-server="+proxySettings.Url) &&
       info.Arguments.Contains("--disable-quic") && info.Arguments.Contains("--force-webrtc-ip-handling-policy=disable_non_proxied_udp") &&
       !info.Arguments.Contains("host-resolver") && !info.Arguments.Contains("chatgpt.com"),"app scoped switches "+protocol);
     Check(info.EnvironmentVariables["HTTPS_PROXY"]==proxySettings.Url && info.EnvironmentVariables["HTTP_PROXY"]==proxySettings.Url &&
       info.EnvironmentVariables["ALL_PROXY"]==proxySettings.Url && info.EnvironmentVariables["NO_PROXY"]=="localhost,127.0.0.1,::1,[::1]" &&
       before==Environment.GetEnvironmentVariable("HTTPS_PROXY"),"only child environment "+protocol);
   }
   var registry=Microsoft.Win32.Registry.CurrentUser;
   using(var key=registry.CreateSubKey(@"Software\"+new DirectoryInfo(Settings.Folder).Name)){
     string old="\""+Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ChatGPT代理启动器-v5.exe")+"\" --startup";
     key.SetValue("ChatGPTProxyLauncher","unrelated");
     Preferences.Upgrade();
     Check((string)key.GetValue("ChatGPTProxyLauncher")=="unrelated","unrelated startup untouched");
     key.SetValue("ChatGPTProxyLauncher",old);
     Preferences.Upgrade();
     Check(Preferences.AutoRun,"migrate v5 startup");
     Preferences.AutoRun=false;
   }
   TestWatches();
   var ui=Make();
   Check(Preferences.Load().CheckUpdates && Preferences.Load().ResetAlerts,"default automatic checks");
   Toggle(ui,"ResetAlerts");Toggle(ui,"CheckUpdates");
   Check(!Preferences.Load().CheckUpdates && !Preferences.Load().ResetAlerts,"disable automatic checks");
   Check(ui.window.FindName("Remote")==null && ui.window.FindName("RemoteLabel")==null &&
     typeof(Launcher).Assembly.GetType("RemoteRelay")==null && typeof(Launcher).Assembly.GetType("HostMap")==null,"no domain relay");
   Check(((TextBox)ui.window.FindName("PortBox")).Text=="","fresh setup has no preset port");
   var tray=(Forms.NotifyIcon)typeof(Launcher).GetField("tray",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(ui);
   Check(tray.Visible && tray.ContextMenuStrip.Items.Count==8,"tray icon and commands");
   tray.ContextMenuStrip.Items[2].PerformClick();Pump(200);
   Check(ui.window.IsVisible,"open from tray");
   ui.window.WindowState=WindowState.Minimized;Pump(200);
   Check(!ui.window.IsVisible,"minimize to tray");
   tray.ContextMenuStrip.Items[2].PerformClick();Pump(200);
   Check(ui.window.IsVisible && ui.window.WindowState==WindowState.Normal,"restore");
   ui.window.Close();Pump(200);
   Check(!ui.window.IsVisible && tray.Visible,"close to tray");
   tray.ContextMenuStrip.Items[2].PerformClick();Pump(200);
   Toggle(ui,"MinTray");
   Check(!Preferences.Load().MinTray,"minimum option persisted");
   Toggle(ui,"MinTray");
   Check(!Preferences.AutoRun,"default startup disabled");
   Toggle(ui,"AutoRun");
   Check(Preferences.AutoRun,"registered startup in isolated test key");
   ((TextBox)ui.window.FindName("HostBox")).Text="127.0.0.1";
   ((TextBox)ui.window.FindName("PortBox")).Text="__TEST_PORT__";
   Toggle(ui,"AutoChat");
   Check(Preferences.Load().AutoChat && Settings.Saved().Url=="http://127.0.0.1:__TEST_PORT__","auto-launch + save");
   tray.ContextMenuStrip.Items[7].PerformClick();Pump(100);
   Check(!tray.Visible,"exit from tray");
   ui=Make();ui.Guard();ui.Login();
   Check(((CheckBox)ui.window.FindName("ResetAlerts")).IsChecked==false &&
         ((CheckBox)ui.window.FindName("CheckUpdates")).IsChecked==false,"restart keeps preferences");
   Check(!ui.window.IsVisible,"silent login");
   var start=(Button)ui.window.FindName("Launch");
   var stop=(Button)ui.window.FindName("Stop");
   var text=(TextBlock)ui.window.FindName("Status");
   var until=DateTime.UtcNow.AddSeconds(14);
   while(!stop.IsEnabled || stop.Content.ToString()=="取消等待"){Pump(200);if(DateTime.UtcNow>until)break;}
   Console.WriteLine(text.Text);
   Check(File.Exists("test-child.txt") && File.ReadAllText("test-child.txt").Contains(Route.Local.Url+" --proxy-server="+Route.Local.Url),"login with saved proxy");
   Check(stop.IsEnabled && !start.IsEnabled && Client.Read().Count==1,"one client, start disabled");
   Check(((TextBlock)ui.window.FindName("AppState")).Text.Contains("有代理参数"),"proxy parameter detected");
   start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Pump(300);
   Check(Client.Read().Count==1 && File.ReadAllLines("test-child.txt").Length==1,"duplicate launch blocked");
   var savedPort=(TextBox)ui.window.FindName("PortBox");
   var applyButton=(Button)ui.window.FindName("Save");
   savedPort.Text="1";
   applyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(3000);
   Check(Settings.Saved().Port==1 && Route.Ready(Settings.Saved()),"offline edit accepted and applied");
   savedPort.Text="__TEST_PORT__";
   applyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(3200);
   Check(Settings.Saved().Port==__TEST_PORT__ && Route.Ready(Settings.Saved()),"recovery without reinstall");
   var original=Client.Read()[0];
   var renderer=Process.Start(new ProcessStartInfo(Desktop.Find(),"--type=renderer"){UseShellExecute=false,CreateNoWindow=true});
   Pump(800);
   var other=Process.Start(new ProcessStartInfo(Desktop.Find(),"type=click"){UseShellExecute=false,CreateNoWindow=true});
   var plain=Process.Start(new ProcessStartInfo(Desktop.Find(),"ordinary"){UseShellExecute=false,CreateNoWindow=true});
   var end=DateTime.UtcNow.AddSeconds(7);
   while((!other.HasExited || !plain.HasExited) && DateTime.UtcNow<end)Pump(150);
   Pump(500);
   Check(other.HasExited && plain.HasExited && original.Alive(),"new notification and ordinary duplicate intercepted");
   Check(!renderer.HasExited && Client.Read().Count==1 && Client.Read()[0].Id==original.Id,"original + renderer untouched");
   Console.WriteLine(((TextBlock)ui.window.FindName("GuardLabel")).Text);
   renderer.CloseMainWindow();Pump(600);
   var hanging=Process.Start(new ProcessStartInfo(Desktop.Find(),"refuse"){UseShellExecute=false,CreateNoWindow=true});
   Pump(2800);
   Check(hanging.HasExited && original.Alive(),"stubborn duplicate removed, original stays");
   tray=(Forms.NotifyIcon)typeof(Launcher).GetField("tray",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(ui);
   tray.ContextMenuStrip.Items[4].PerformClick();Pump(3900);
   Check(!Desktop.Running() && start.IsEnabled && !stop.IsEnabled,"tray close and no automatic restart");
   start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(3000);
   Check(Desktop.Running() && stop.IsEnabled && Client.Read().Count==1,"manual open");
   stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(3700);
   Check(!Desktop.Running() && start.IsEnabled && !stop.IsEnabled,"manual close, stays closed");
   ui.Quit();Pump(300);
   var click=Process.Start(new ProcessStartInfo(Desktop.Find(),"type=click"){UseShellExecute=false,CreateNoWindow=true});
   var proxy=Process.Start(new Settings("http","127.0.0.1","__TEST_PORT__").StartInfo(Desktop.Find()));
   Pump(900);ui=Make();ui.Guard();Pump(2600);
   Check(click.HasExited && !proxy.HasExited && Client.Read().Count==1,"initial duplicate: keep proxy");
   proxy.Refresh();Check(proxy.CloseMainWindow(),"close request received by mock client");Check(proxy.WaitForExit(8000),"mock exited");Pump(1800);
   Check(!Desktop.Running(),"user close stays closed");
   using(var direct=Process.Start(new ProcessStartInfo(Desktop.Find(),"ordinary"){UseShellExecute=false,CreateNoWindow=true})){
     Pump(3700);
     Check(((TextBlock)ui.window.FindName("AppState")).Text.Contains("无代理参数"),"external client without proxy detected");
     direct.Refresh();Check(direct.CloseMainWindow() && direct.WaitForExit(5000),"close unproxied test app");Pump(800);
   }
   ui.window.Show();Toggle(ui,"AutoRun");
   Check(!Preferences.AutoRun && !Preferences.Load().AutoChat,"remove test startup and disable auto-launch");
   Toggle(ui,"CloseTray"); ui.window.Close();Pump(150);
   Check(!Preferences.Load().CloseTray,"close preference");
   return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
