using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

internal sealed class Preferences {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Entry="ChatGPTProxyLauncher";
    static readonly string FileName=Path.Combine(Settings.Folder,"window.ini");
    static readonly string Command="\""+Assembly.GetExecutingAssembly().Location+"\" --startup";
    public bool MinTray=true,CloseTray=true,AutoChat=false;
    public bool ResetAlerts=true,CheckUpdates=true;

    // Only migrate an existing registration in the same directory.
    public static void Upgrade(){
        try {
            using(var key=Registry.CurrentUser.OpenSubKey(Key,true)){
                if(key==null)return;
                foreach(string version in new[]{"v2","v3","v4","v5","v5.1","v6","v7"}){
                    string previous=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ChatGPT代理启动器-"+version+".exe");
                    if(String.Equals(key.GetValue(Entry) as string,"\""+previous+"\" --startup",StringComparison.OrdinalIgnoreCase)){
                        key.SetValue(Entry,Command,RegistryValueKind.String);
                        return;
                    }
                }
            }
        }catch{}
    }

    public static bool AutoRun {
        get {
            using(var key=Registry.CurrentUser.OpenSubKey(Key))
                return key!=null && String.Equals(key.GetValue(Entry) as string,Command,StringComparison.OrdinalIgnoreCase);
        }
        set {
            using(var key=Registry.CurrentUser.CreateSubKey(Key)){
                if(value) key.SetValue(Entry,Command,RegistryValueKind.String);
                else if(String.Equals(key.GetValue(Entry) as string,Command,StringComparison.OrdinalIgnoreCase))
                    key.DeleteValue(Entry,false);
            }
            if(AutoRun!=value)throw new IOException();
        }
    }
    public static Preferences Load(){
        var p=new Preferences();
        if(File.Exists(FileName))foreach(var line in File.ReadAllLines(FileName)){
            if(line=="min=0") p.MinTray=false;
            if(line=="close=0")p.CloseTray=false;
            if(line=="chat=1")p.AutoChat=true;
            if(line=="alerts=0")p.ResetAlerts=false;
            if(line=="updates=0")p.CheckUpdates=false;
        }
        return p;
    }
    public void Save(){
        Directory.CreateDirectory(Settings.Folder);
        Settings.WriteAtomic(FileName,String.Join(Environment.NewLine,new[]{"min="+(MinTray?"1":"0"),"close="+(CloseTray?"1":"0"),"chat="+(AutoChat?"1":"0"),
            "alerts="+(ResetAlerts?"1":"0"),"updates="+(CheckUpdates?"1":"0")}));
    }
}
