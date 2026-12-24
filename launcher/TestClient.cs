using System;
using System.IO;
using System.Windows.Forms;
class Child {
 [STAThread] static void Main(string[] args){
   var window=new Form{Opacity=0,FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.Manual,Left=-2000,Text="ClientTest"};
   if(args.Length>0 && args[0]=="refuse")window.FormClosing+=(o,e)=>e.Cancel=true;
   window.Shown+=(o,e)=>File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-child.txt"),Environment.GetEnvironmentVariable("HTTPS_PROXY")+" "+String.Join(" ",args)+"\n");
   var timer=new Timer{Interval=28000};
   timer.Tick+=(o,e)=>Environment.Exit(0);timer.Start();
   Application.Run(window);
 }
}
