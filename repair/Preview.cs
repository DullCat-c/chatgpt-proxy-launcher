using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Preview {
    [STAThread] static void Main(){
        var view=new RepairApp();
        var root=(FrameworkElement)view.Window.Content;
        view.Window.Content=null;
        var c=new System.Windows.Controls.Border{Width=460,Background=view.Window.Background,Child=root};
        c.Resources.MergedDictionaries.Add(view.Window.Resources);
        System.Windows.Documents.TextElement.SetFontFamily(c,view.Window.FontFamily);
        System.Windows.Documents.TextElement.SetFontSize(c,view.Window.FontSize);
        System.Windows.Documents.TextElement.SetForeground(c,view.Window.Foreground);
        foreach(var r in new[]{
            new Result(Mode.Switch,"运行中 · 自动启动","旧版转发仍在运行","v7 正在使用内部端口 31105。切换会停止 v7 转发并启动 v8，现有连接可能短暂中断。"),
            new Result(Mode.Ready,"运行中 · 自动启动","本机转发已就绪","本机握手通过。请回到 v8 点“测试连接”，通过后再点“开启 GPT”。"),
            new Result(Mode.Blocked,"运行中 · 自动启动","内部端口被占用","Example（PID 10020） 正在使用 31105。请确认占用程序后再检查，无需修改代理端口。")
        }){
            view.ShowResult(r);
            c.Measure(new Size(460,double.PositiveInfinity));
            c.Arrange(new Rect(c.DesiredSize));c.UpdateLayout();
            var b=new RenderTargetBitmap((int)c.ActualWidth,(int)c.ActualHeight,96,96,PixelFormats.Pbgra32);
            b.Render(c);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));
            using(var f=File.Create(r.Mode+".png"))png.Save(f);
        }
    }
}
