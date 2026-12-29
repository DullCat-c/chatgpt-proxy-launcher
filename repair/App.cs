using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Security.Principal;

[assembly: AssemblyTitle("ChatGPT 分流修复 v8")]
[assembly: AssemblyDescription("检查本机转发，支持从 v7 切换到已安装的 v8。")]
[assembly: AssemblyVersion("8.2.0.0")]

class RepairApp {
    public readonly Window Window;
    readonly TextBlock headline,detail,service;
    readonly Button retry,action;
    Mode mode;
    bool pending;
    public RepairApp(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))Window=(Window)XamlReader.Load(s);
        headline=(TextBlock)Window.FindName("Headline");
        detail=(TextBlock)Window.FindName("Detail");
        service=(TextBlock)Window.FindName("Service");
        retry=(Button)Window.FindName("Retry");
        action=(Button)Window.FindName("Action");
        retry.Click+=(s,e)=>Run(false);
        action.Click+=(s,e)=>{
            if(mode==Mode.Ready||mode==Mode.Blocked)Window.Close();
            else Run(true);
        };
        Window.Closing+=(s,e)=>{if(pending)e.Cancel=true;};
    }
    public void ShowResult(Result r){
        mode=r.Mode;
        service.Text=r.Label;
        headline.Text=r.Title;
        headline.Foreground=new SolidColorBrush((Color)ColorConverter.ConvertFromString(
            mode==Mode.Ready?"#006B59":mode==Mode.Blocked?"#B43522":"#995009"));
        detail.Text=r.Detail;
        action.Content=mode==Mode.Switch?"切换到 v8":mode==Mode.Start?"启动转发":mode==Mode.Refresh?"更新转发状态":"关闭";
        retry.IsEnabled=action.IsEnabled=true;
    }
    async void Run(bool apply){
        if(pending)return;
        var choice=mode;
        pending=apply;
        retry.IsEnabled=action.IsEnabled=false;
        action.Content=apply?"正在处理…":"正在检查…";
        headline.Foreground=Brushes.DarkSlateGray;
        headline.Text=apply?"正在等待 v8 就绪…":"正在检查本机转发…";
        detail.Text=apply?"正在检查本机握手，通常只需几秒钟。":"正在检查服务和内部端口。";
        try{
            var r=await Task.Run(()=>apply?Fix.Apply(choice):Fix.Inspect());
            ShowResult(r);
        }catch(Exception e){ShowResult(new Result(Mode.Blocked,"未确认","操作未完成",e.Message));}
        finally{pending=false;}
    }
    [STAThread] public static void Main(){
        try{
            if(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)){
                MessageBox.Show("请用安装 v8 的账户直接双击运行，无需管理员权限。","ChatGPT 分流修复 v8");
                return;
            }
            bool first;
            using(var mutex=new Mutex(true,@"Local\ChatGPTRepair8_9d929b26",out first)){
                if(!first){MessageBox.Show("分流修复工具已打开。","ChatGPT 分流修复 v8");return;}
                var app=new Application();
                var view=new RepairApp();
                view.Window.ContentRendered+=(s,e)=>view.Run(false);
                app.Run(view.Window);
            }
        }catch(Exception e){MessageBox.Show(e.Message,"ChatGPT 分流修复 v8");}
    }
}
