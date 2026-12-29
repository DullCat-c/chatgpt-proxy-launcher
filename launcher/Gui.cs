using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Controls;
using System.Reflection;

[assembly: AssemblyTitle("ChatGPT 应用分流安装程序")]
[assembly: AssemblyDescription("v"+Upgrade.VersionText+" · ChatGPT 桌面端应用分流")]
[assembly: AssemblyVersion(Upgrade.AssemblyNumber)]
internal sealed class SetupWindow{
    internal readonly Window window;
    readonly Button action,cancel;
    readonly CheckBox startup,autoChat;
    readonly ProgressBar busy;
    readonly TextBlock message;
    bool working,done,legacy;
    public SetupWindow(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Setup.xaml"))window=(Window)XamlReader.Load(s);
        action=(Button)window.FindName("Action");cancel=(Button)window.FindName("Cancel");
        busy=(ProgressBar)window.FindName("Busy");message=(TextBlock)window.FindName("Message");
        startup=(CheckBox)window.FindName("Startup");
        autoChat=(CheckBox)window.FindName("StartGPT");
        startup.IsChecked=Home.ExistingStartup||!System.IO.File.Exists(System.IO.Path.Combine(Settings.Folder,"window.ini"));
        autoChat.IsEnabled=startup.IsChecked==true;
        try{autoChat.IsChecked=autoChat.IsEnabled && Preferences.Load().AutoChat;}catch{}
        startup.Click+=(s,e)=>{autoChat.IsEnabled=startup.IsChecked==true;if(!autoChat.IsEnabled)autoChat.IsChecked=false;};
        action.Click+=(s,e)=>Click();cancel.Click+=(s,e)=>window.Close();
        window.Closing+=(s,e)=>{if(working)e.Cancel=true;};
    }
    void Lock(bool value){
        working=value;
        action.IsEnabled=cancel.IsEnabled=!value;
        busy.Visibility=value?Visibility.Visible:Visibility.Collapsed;
        busy.IsIndeterminate=value;
    }
    void Status(string text){window.Dispatcher.Invoke(new Action(()=>message.Text=text));}
    async void Click(){
        if(working)return;
        if(done){
            try{if(!legacy)Home.Open();window.Close();}catch(Exception e){message.Text=e.Message;}
            return;
        }
        bool logon=startup.IsChecked==true, startGPT=autoChat.IsChecked==true;
        startup.IsEnabled=autoChat.IsEnabled=false;
        Lock(true);message.Foreground=Brushes.DarkSlateGray;action.Content="正在安装…";
        string error=null;
        try{
            legacy=await Task.Run(()=>Home.Install(Status,logon,startGPT));done=true;
        }catch(Win32Exception ex){error=ex.NativeErrorCode==1223?"已取消管理员授权。":ex.Message;}
        catch(Exception ex){error=ex.Message;}
        Lock(false);
        if(!done){startup.IsEnabled=true;autoChat.IsEnabled=startup.IsChecked==true;}
        action.Content=done?(legacy?"完成":"打开启动器"):"重试";
        message.Foreground=done?Brushes.Teal:Brushes.Firebrick;
        message.Text=done?(legacy?"安装完成。请注销 Windows 并重新登录，切换到新版分流。":"安装完成。请打开启动器，填写或修改代理。"):error;
    }
    [STAThread] public static int Main(string[] args){

        try{
            if(args.Length==1 && args[0]=="--system")return Home.SystemInstall();
            if(args.Length>0 && args[0]=="--apply-launcher"){
                if(args.Length!=2 && !(args.Length==3 && args[2]=="--tray"))
                    throw new InvalidOperationException("更新参数无效。");
                if(Home.Admin)throw new InvalidOperationException("更新启动器无需管理员权限。");
                Upgrade.Apply(args[1],Home.Bytes("Launcher.exe"),()=>Home.Open(args.Length==3));
                return 0;
            }
            bool first;
            using(var gate=new Mutex(true,@"Local\ChatGPTDesktopHomeSetup_e1986b16",out first)){
                if(!first){MessageBox.Show("安装程序已打开。","ChatGPT 应用分流");return 0;}
                var app=new Application();return app.Run(new SetupWindow().window);
            }
        }catch(Exception ex){MessageBox.Show(ex.Message,"安装未完成",MessageBoxButton.OK,MessageBoxImage.Warning);return 1;}
    }
}
