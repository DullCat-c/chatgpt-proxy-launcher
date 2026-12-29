using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

[assembly: AssemblyTitle("ChatGPT 代理启动器")]
[assembly: AssemblyDescription("为 ChatGPT 单独设置代理")]
[assembly: AssemblyVersion(Upgrade.AssemblyNumber)]

internal partial class Launcher {
    internal readonly Window window;
    readonly TextBox host,port;
    readonly RadioButton http,https,socks;
    readonly CheckBox autoRun,autoChat,minTray,closeTray;
    readonly Button test,start,stop,save,manage;
    readonly FrameworkElement fields,warning,options;
    readonly TextBlock status,appState;
    readonly System.Windows.Shapes.Ellipse dot;
    readonly DispatcherTimer timer=new DispatcherTimer();
    Forms.NotifyIcon tray;
    Forms.ToolStripMenuItem menuStart,menuStop,menuTest,menuState;
    Forms.ContextMenuStrip menu;
    System.Drawing.Icon icon;
    CancellationTokenSource boot;
    bool running,busy,quitting,registered;
    readonly SingleClient guard;
    readonly TextBlock guardLabel;
    Client currentClient;
    string lastSet;
    T Get<T>(string id){return (T)window.FindName(id);}
    internal Launcher() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
            window=(Window)XamlReader.Load(stream);
        guardLabel=Get<TextBlock>("GuardLabel");
        guard=new SingleClient((count,error)=>{
            if(window.Dispatcher.HasShutdownStarted)return;
            window.Dispatcher.BeginInvoke(new Action(()=>{
                if(quitting)return;
                guardLabel.Text=error??("已拦截 "+count+" 次");
                guardLabel.Foreground=error==null?Brushes.Teal:Brushes.Firebrick;
                Refresh();
            }));
        });
        guard.ClientChanged=client=>{
            if(window.Dispatcher.HasShutdownStarted)return;
            window.Dispatcher.BeginInvoke(new Action(()=>{
                if(quitting)return;
                currentClient=client;
                if(!busy && boot==null){Refresh();ShowClientState();UpdateMenu();}
            }));
        };
        host=Get<TextBox>("HostBox");port=Get<TextBox>("PortBox");
        http=Get<RadioButton>("Http"); https=Get<RadioButton>("Https");socks=Get<RadioButton>("Socks");
        test=Get<Button>("Test");start=Get<Button>("Launch");stop=Get<Button>("Stop");save=Get<Button>("Save");
        fields=Get<FrameworkElement>("Fields");warning=Get<FrameworkElement>("Warning");
        options=Get<FrameworkElement>("Options");appState=Get<TextBlock>("AppState");
        status=Get<TextBlock>("Status");dot=Get<System.Windows.Shapes.Ellipse>("Dot");
        autoRun=Get<CheckBox>("AutoRun");autoChat=Get<CheckBox>("AutoChat");
        minTray=Get<CheckBox>("MinTray");closeTray=Get<CheckBox>("CloseTray");
        var s=Settings.Saved();
        host.Text=s==null?"127.0.0.1":s.Host;port.Text=s==null?"":s.Port.ToString();
        (s!=null && s.Protocol=="https"?https:s!=null && s.Protocol=="socks5"?socks:http).IsChecked=true;
        manage=Get<Button>("Manage");
        manage.Click+=(o,e)=>Manage();
        start.Click+=(o,e)=>Start();
        stop.Click+=(o,e)=>Stop();
        test.Click+=(o,e)=>Test();
        save.Click+=(o,e)=>SaveProxy();
        host.TextChanged+=(o,e)=>Edit();port.TextChanged+=(o,e)=>Edit();
        foreach(var radio in new[]{http,https,socks})radio.Checked+=(o,e)=>Edit();
        autoRun.Click+=(o,e)=>ToggleStartup();
        foreach(var option in new[]{autoChat,minTray,closeTray})option.Click+=(o,e)=>SaveOptions(option);
        timer.Interval=TimeSpan.FromSeconds(3);
        timer.Tick+=(o,e)=>Refresh();
        window.StateChanged+=(o,e)=>{
            if(window.WindowState==WindowState.Minimized && minTray.IsChecked==true && tray!=null)window.Hide();
        };
        window.Closing+=(o,e)=>{
            if(!quitting && closeTray.IsChecked==true && tray!=null){e.Cancel=true;window.Hide();}
        };
        window.Closed+=(o,e)=>Cleanup();
        BindWatches();Idle();Refresh();LoadOptions();timer.Start();
    }
    internal void Guard(){guard.Start();}
    void ShowService(){
        var svc=ManagedProxy.Read();
        var saved=Settings.Saved();
        bool ready=Route.Ready(saved);
        Get<TextBlock>("ServiceState").Text=svc.Label;
        Get<System.Windows.Shapes.Ellipse>("ServiceDot").Fill=svc.Online&&ready?Brushes.Teal:Brushes.DarkOrange;
        manage.IsEnabled=!busy&&boot==null&&svc.Installed&&svc.Policy!=Policy.Foreign;
        manage.Content=!svc.Running?"启动服务":svc.Online&&svc.Automatic&&ready?"重启服务":"修复分流";
        var label=Get<TextBlock>("Scope");
        label.Text=!svc.Installed?"请运行 v8 安装程序。":svc.Policy==Policy.Foreign?"已保留自定义规则。":
            !svc.Online?"分流未就绪，请检查服务。":saved==null?"请填写下方代理。":!ready?"本机转发未就绪。":
            saved.Protocol.ToUpperInvariant()+"   "+saved.Host+"   端口 "+saved.Port;
    }
    async void Manage(){
        if(busy||boot!=null||quitting)return;
        var state=ManagedProxy.Read();
        if(!state.Installed||state.Policy==Policy.Foreign){ShowService();return;}
        busy=true;Lock(true);Say("正在检查分流组件…");
        try{
            if(!await Route.Ensure(Settings.Saved())){Say("本机转发未启动，请检查端口占用。",-1);return;}
            if(quitting)return;
            if(state.Online&&state.Automatic&&manage.Content.ToString()=="修复分流"){Say("本机转发已恢复。",1);return;}
            Say("正在管理 ProxiFyre，请确认管理员提示。");
            int result=await Task.Run(()=>ManagedProxy.Repair());
            if(result==0&&ManagedProxy.Read().Online)Say("ProxiFyre 已运行，服务自启已开启。",1);
            else Say("ProxiFyre 未就绪，请检查服务。",-1);
        }catch(System.ComponentModel.Win32Exception ex){Say(ex.NativeErrorCode==1223?"已取消管理员授权。":ex.Message,-1);}
        catch(Exception ex){Say(ex.Message,-1);}
        finally{busy=false;Lock(false);Refresh();}
    }
    void LoadOptions(){
        var p=new Preferences();
        try {p=Preferences.Load();}catch{Say("无法读取窗口设置。",-1);}
        minTray.IsChecked=p.MinTray;closeTray.IsChecked=p.CloseTray;
        try {registered=Preferences.AutoRun;}catch{autoRun.IsEnabled=false;Say("无法读取开机启动项。",-1);}
        autoRun.IsChecked=registered;
        autoChat.IsEnabled=registered;
        autoChat.IsChecked=registered && p.AutoChat;
        alerts.IsChecked=p.ResetAlerts;updates.IsChecked=p.CheckUpdates;
    }
    void ToggleStartup(){
        try{
            Preferences.AutoRun=autoRun.IsChecked==true;
            registered=autoRun.IsChecked==true;
            autoChat.IsEnabled=registered;
            if(!registered)autoChat.IsChecked=false;
            SaveOptions(autoRun);
        }catch{autoRun.IsChecked=registered;Say("无法修改开机启动项。",-1);}
    }
    void SaveOptions(CheckBox changed){
        try {
            if(changed==autoChat && autoChat.IsChecked==true){
                var current=Read();
                if(current==null || !Store(current)){autoChat.IsChecked=false;return;}
            }
            new Preferences {MinTray=minTray.IsChecked==true,CloseTray=closeTray.IsChecked==true,
                ResetAlerts=alerts.IsChecked==true,CheckUpdates=updates.IsChecked==true,
                AutoChat=registered && autoChat.IsChecked==true}.Save();
            Say(changed==autoRun?(registered?"开机后将在托盘运行。":"已关闭开机自启。"):
                changed==autoChat && autoChat.IsChecked==true?"开机后将用已保存的代理启动 ChatGPT。":"设置已保存。",1);
        } catch {LoadOptions();Say("无法保存窗口设置。",-1);}
    }
    async void SaveProxy(){
        if(busy||boot!=null||quitting)return;
        var current=Read(); if(current==null)return;
        busy=true;Lock(true);Say("正在应用配置…");
        try{
            if(await Route.Apply(current)){
                if(ManagedProxy.Read().Online)Say("已保存，新连接使用此代理。",1);
                else Say("代理已保存，请先修复分流。",-1);
            }
            else Say("已保存，分流未就绪。请重试或检查服务。",-1);
        }catch(Exception ex){Say("应用失败。"+ex.Message,-1);}
        finally{busy=false;Lock(false);Refresh();}
    }
    bool Store(Settings s){
        try{s.Save();Route.Start();return true;}catch{Say("无法保存代理配置。",-1);return false;}
    }
    internal void CreateTray(){
        icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        menu=new Forms.ContextMenuStrip();
        menuState=new Forms.ToolStripMenuItem{Enabled=false};
        menu.Items.Add(menuState);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("打开主窗口",null,(o,e)=>Show());
        menuStart=new Forms.ToolStripMenuItem("",null,(o,e)=>Start());
        menuStop=new Forms.ToolStripMenuItem("关闭 GPT",null,(o,e)=>Stop());
        menuTest=new Forms.ToolStripMenuItem("测试连接",null,(o,e)=>Test());
        menu.Items.Add(menuStart);menu.Items.Add(menuStop);menu.Items.Add(menuTest);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出启动器",null,(o,e)=>Quit());
        menu.Opening+=(o,e)=>{Refresh();UpdateMenu();};
        tray=new Forms.NotifyIcon {Icon=icon,ContextMenuStrip=menu,Text="ChatGPT 代理启动器"};
        tray.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)Show();};
        tray.BalloonTipClicked+=(o,e)=>Show();
        UpdateMenu();tray.Visible=true;
    }
    void UpdateMenu(){
        if(tray==null)return;
        menuStart.Text=start.Content.ToString();
        menuStart.Enabled=start.IsEnabled;
        menuStop.Text=stop.Content.ToString();menuStop.Enabled=stop.IsEnabled;
        menuTest.Enabled=test.IsEnabled;
        menuState.Text=appState.Text;
        tray.Text="ChatGPT 代理启动器\n"+(boot!=null?"等待代理连接":appState.Text);
    }
    void Inform(string msg,int tone){
        if(tray!=null && !window.IsVisible && !quitting){
            try {tray.ShowBalloonTip(4000,"ChatGPT 代理启动器",msg,tone<0?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);}catch{}
        }
    }
    internal void Show(){
        if(quitting)return;
        if(!window.IsVisible)window.Show();
        window.WindowState=WindowState.Normal;window.Activate();
    }
    internal void Quit(){
        if(quitting)return;
        quitting=true;window.Close();
    }
    internal void Cleanup(){
        quitting=true;timer.Stop();watches.Stop();guard.Stop();
        if(boot!=null)boot.Cancel();
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(menu!=null){menu.Dispose();menu=null;}
        if(icon!=null){icon.Dispose();icon=null;}
    }
    void Say(string msg,int tone=0){
        dot.Fill=new SolidColorBrush(tone<0?Color.FromRgb(194,64,32):tone>0?Color.FromRgb(0,132,95):Color.FromRgb(90,118,131));
        status.Text=msg;
        if(tone<0)Inform(msg,tone);
    }
    void Lock(bool locked){
        manage.IsEnabled=!locked;
        fields.IsEnabled=test.IsEnabled=save.IsEnabled=options.IsEnabled=!locked;
        start.IsEnabled=!locked && !running;
        stop.IsEnabled=(!locked && running) || boot!=null;
        UpdateMenu();
    }
    void Edit(){Say("点“保存配置”应用修改，也可以先测试。");}
    void ShowClientState(){
        appState.Text=!running?"GPT 未开启":currentClient==null?"GPT 正在运行":
            currentClient.HasProxy?"GPT 已开启 · 有代理参数":"GPT 已开启 · 无代理参数";
    }
    void Idle(){
        if(busy||boot!=null)return;
        lastSet=Desktop.ProcessSet();
        running=lastSet.Length!=0;
        if(!running)currentClient=null;
        ShowClientState();
        stop.Content="关闭 GPT";
        Lock(false);
        Say(running?"改好后点“保存配置”，新连接即生效。":"开启 GPT 时自动保存配置。");
    }
    void Refresh() {
        warning.Visibility=Settings.SystemProxy()?Visibility.Visible:Visibility.Collapsed;
        if(busy || quitting || boot!=null)return;
        ShowService();
        if(lastSet!=Desktop.ProcessSet()){
            bool oldRunning=running;
            string message=status.Text;var color=dot.Fill;
            Idle();
            if(oldRunning==running){status.Text=message;dot.Fill=color;}
        }
    }
    Settings Read(){
        try {return new Settings(https.IsChecked==true?"https":socks.IsChecked==true?"socks5":"http",host.Text,port.Text);}
        catch(FormatException ex){Say(ex.Message,-1);return null;}
    }
    async void Test(){
        Settings s=Read();if(s==null)return;
        busy=true;Lock(true);Say("正在测试代理…");
        var clock=Stopwatch.StartNew();
        try {
            var stored=Settings.Saved();bool applied=stored!=null && stored.Url==s.Url;
            if(applied && (!ManagedProxy.Read().Online||!await Route.Ensure(s))){Say("请先修复分流，再测试连接。",-1);return;}
            var result=await Probe.Run(applied?Route.Local:s);
            if(result.Length==0){
                string text=(applied?"转发连接成功，用时 ":"填写的代理可用，未保存。用时 ")+clock.ElapsedMilliseconds+" 毫秒。";
                Say(text,1);Inform(text,1);
            } else Say(result,-1);
        }catch(Exception){Say("连接失败，请检查网络。",-1);}
        finally {busy=false;Lock(false);UpdateMenu();}
    }
    internal async void Login(){
        if(!registered || autoChat.IsChecked!=true || Desktop.Running())return;
        Settings s=Settings.Saved();
        if(s==null){Say("请先保存代理配置。",-1);return;}
        var source=new CancellationTokenSource();
        boot=source;
        stop.Content="取消等待";Lock(true);Say("正在等待代理连接…");UpdateMenu();
        string error="";bool ready=false;
        try{
            var clock=Stopwatch.StartNew();
            if(!Route.Ready(s))Route.Start();
            while(clock.Elapsed.TotalSeconds<180 && !Desktop.Running()){
                if(!ManagedProxy.Read().Online || !Route.Ready(s)){
                    error="分流未就绪，请在启动器里检查 ProxiFyre。";
                    Say("正在等待 ProxiFyre 和本机转发…");
                    await Task.Delay(2000,source.Token);
                    continue;
                }
                Say("正在等待代理连接…");
                var result=Probe.Run(Route.Local);
                if(await Task.WhenAny(result,Task.Delay(Timeout.Infinite,source.Token))!=result)return;
                source.Token.ThrowIfCancellationRequested();
                error=await result;
                if(error==""){ready=true;break;}
                await Task.Delay(3500,source.Token);
            }
        } catch(OperationCanceledException){return;}
        catch{error="无法测试代理。";}
        finally{
            boot=null;source.Dispose();Idle();
        }
        if(quitting || running)return;
        if(ready)Open(s);
        else Say("未启动 ChatGPT。"+error,-1);
    }
    void Start(){
        if(busy||boot!=null||quitting)return;
        if(Desktop.Running()){Idle();Say("GPT 已开启。");return;}
        Settings s=Read();
        if(s!=null)Open(s);
    }
    async void Stop(){
        if(boot!=null){boot.Cancel();return;}
        if(busy||quitting)return;
        busy=true;Lock(true);
        string msg=null;int tone=0;
        try{
            var clients=Client.Read();
            if(clients.Count==0){
                if(Desktop.Running()){msg="无法识别主进程，请从 GPT 托盘退出。";tone=-1;}
                return;
            }
            var selected=clients;
            Say("正在关闭 GPT…");
            foreach(var client in selected)client.Alive(false);
            for(int i=0;i<16 && !quitting;i++){
                await Task.Delay(250);
                selected.RemoveAll(c=>!c.Alive());
                if(selected.Count==0)break;
            }
            if(quitting)return;
            if(selected.Count>0){
                Show();
                string prompt="仍有 "+selected.Count+" 个所选客户端在后台运行。\n强制退出可能中断任务或丢失未保存的内容。\n\n要强制退出吗？";
                if(MessageBox.Show(window,prompt,"关闭 GPT",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes){
                    msg="已取消强制退出。";return;
                }
                foreach(var client in selected)client.Alive(true);
                await Task.Delay(800);
                if(selected.Exists(c=>c.Alive())){msg="仍有客户端运行，请从 GPT 托盘退出。";tone=-1;return;}
            }
            msg="GPT 已关闭。";tone=1;
        }catch(Exception){msg="无法关闭 GPT，请从 GPT 托盘退出。";tone=-1;}
        finally{
            busy=false;Idle();
            if(msg!=null){Say(msg,tone);if(tone>0)Inform(msg,tone);}
        }
    }
    async void Open(Settings s){
        busy=true;Lock(true);appState.Text="正在启动 ChatGPT";Say("正在应用代理…");UpdateMenu();
        string result="";bool ok=false;
        try {
            string path=Desktop.Find();
            if(path==null){result="找不到 ChatGPT，请检查安装。";}
            else if(Desktop.Running()){result="请先退出 ChatGPT。";}
            else if(!ManagedProxy.Read().Online){result="请先启动或修复 ProxiFyre。";}
            else if(!await Route.Apply(s)){result="分流未就绪，请检查后台组件。";}
            else if(Desktop.Running()){result="GPT 已开启。";}
            else {
                using(var p=Process.Start(Route.Local.StartInfo(path))){
                    for(int i=0;i<20;i++){await Task.Delay(500);if(Desktop.Running()){await Task.Delay(1200);ok=Desktop.Running();if(ok)break;}}
                }
                if(ok){
                    result="GPT 已开启，代理协议为 "+s.Protocol.ToUpperInvariant()+"。";

                } else result="启动超时，请检查 ChatGPT。";
            }
        } catch(Exception){result="启动失败，请检查分流组件和 GPT 安装。";}
        busy=false;running=Desktop.Running();Idle();Say(result,ok?1:-1);
    }
    [STAThread] static void Main(string[] args){
        if(args.Length==1&&args[0]=="--repair-proxifyre"){
            try{ManagedProxy.Configure(true);}
            catch(Exception ex){MessageBox.Show(ex.Message,"ProxiFyre");Environment.ExitCode=1;}
            return;
        }
        bool first;
        bool login=Array.IndexOf(args,"--startup")>=0;
        using(var mutex=new Mutex(true,Upgrade.Gate,out first))
        using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ChatGPTProxyShow_v8_4501c16d")) {
            if(!first){if(!login)wake.Set();return;}
            try{
                var app=new Application();
                if(!login)Preferences.Upgrade();
                var ui=new Launcher();
                app.MainWindow=ui.window;
                app.ShutdownMode=ShutdownMode.OnMainWindowClose;
                app.SessionEnding+=(o,e)=>ui.quitting=true;
                app.Exit+=(o,e)=>ui.Cleanup();
                var listener=ThreadPool.RegisterWaitForSingleObject(wake,(o,expired)=>{
                    if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(ui.Show));
                },null,Timeout.Infinite,false);
                app.Startup+=(o,e)=>{
                    try{ui.CreateTray();}
                    catch{ui.Cleanup();ui.quitting=false;ui.timer.Start();ui.Show();ui.Say("托盘不可用，请重启启动器。",-1);return;}
                    ui.Guard();
                    try{if(!Route.Ready(Settings.Saved())) Route.Start();}catch{ui.Say("无法启动本机转发，请检查安装。",-1);}
                    if(login)ui.Login();else if(Array.IndexOf(args,"--tray")<0)ui.Show();
                    ui.StartWatches();
                };
                try{app.Run();}finally{listener.Unregister(null);}
            }
            catch(Exception e){MessageBox.Show(e.GetBaseException().Message,"启动器错误");}
        }
    }
}
