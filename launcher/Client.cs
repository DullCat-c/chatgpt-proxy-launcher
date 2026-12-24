using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Management;
using System.Text.RegularExpressions;

internal sealed class Client {
    const string ProcessName="ChatGPT";
    internal int Id;
    internal DateTime Created;
    internal bool HasProxy, Notification;
    string path;
    static bool KnownPath(string exe){
        if(String.IsNullOrEmpty(exe))return false;
        string store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+@"\";
        if(exe.StartsWith(store,StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(exe.Substring(store.Length),@"^OpenAI\.(Codex|ChatGPT-Desktop)_[^\\]+__2p2nqsd0c76g0\\(app\\)?ChatGPT\.exe$",RegexOptions.IgnoreCase))return true;
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach(string rel in new[]{@"Programs\ChatGPT\ChatGPT.exe",@"ChatGPT\ChatGPT.exe"})
            if(String.Equals(exe,Path.Combine(local,rel),StringComparison.OrdinalIgnoreCase))return true;
        return false;
    }
    internal static List<Client> Read(){
        var clients=new List<Client>();
        int session;using(var p=Process.GetCurrentProcess())session=p.SessionId;
        string query="SELECT ProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE Name='"+ProcessName+".exe' AND SessionId="+session;
        using(var search=new ManagementObjectSearcher(query))
        using(var rows=search.Get()){
            foreach(ManagementObject row in rows)using(row){
                string cmd=row["CommandLine"] as string;
                string exe=row["ExecutablePath"] as string;
                if(String.IsNullOrWhiteSpace(cmd)||!KnownPath(exe)||Regex.IsMatch(cmd,@"(?:^|\s)""?--type(?:=|\s)",RegexOptions.IgnoreCase))continue;
                int id=Convert.ToInt32(row["ProcessId"]);
                try{
                    using(var p=Process.GetProcessById(id)){
                        if(p.SessionId!=session || !String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))continue;
                        clients.Add(new Client{Id=id,Created=p.StartTime,path=exe,
                            HasProxy=cmd.Contains("--proxy-server="),Notification=cmd.Contains("type=click")});
                    }
                }catch(ArgumentException){}catch(InvalidOperationException){}
            }
        }
        clients.Sort((a,b)=>b.Created.CompareTo(a.Created));
        return clients;
    }
    internal bool Alive(bool? force=null){
        try{
            using(var p=Process.GetProcessById(Id)){
                if(p.HasExited||p.StartTime!=Created||!String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return false;
                if(force==true)p.Kill();
                else if(force==false)p.CloseMainWindow();
                return !p.HasExited;
            }
        }catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
    }
}
