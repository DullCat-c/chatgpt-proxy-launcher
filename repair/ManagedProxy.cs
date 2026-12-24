using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal enum Policy { Missing, Ready, Migrate, Foreign }
internal class ServiceState {
    internal bool Installed, Running, Automatic;
    internal Policy Policy;
    internal bool Online { get{return Installed && Running && Policy==Policy.Ready;} }
    internal string Label {get{
        if(!Installed)return "服务未安装";
        if(Policy==Policy.Foreign)return "使用其他规则";
        if(!Running)return "服务未运行";
        if(Policy!=Policy.Ready)return "需接入启动器";
        return Automatic?"运行中 · 自动启动":"运行中 · 手动启动";
    }}
}
internal static class ManagedProxy {
    internal const string Service="ProxiFyreService";
    static readonly string PF=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static readonly string Folder=Path.Combine(PF,"ProxiFyre");
    internal static readonly string Profile=Path.Combine(Folder,"app-config.json");
    static readonly string Exe=Path.Combine(Folder,"ProxiFyre.exe");
    internal static string Template {get{
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("app-config.json"))
        using(var r=new StreamReader(s))return r.ReadToEnd().Trim().Replace(@"C:\\Program Files\\WindowsApps\\",PF.Replace(@"\",@"\\")+@"\\WindowsApps\\");
    }}
    static Map Parse(string s){return (Map)new JavaScriptSerializer().DeserializeObject(s);}
    static object[] List(Map m,string k){return (object[])m[k];}
    static Map Rule(Map m){return (Map)List(m,"proxies").Single();}
    static bool SameKeys(Map m,string names){return !m.Keys.Except(names.Split(' ')).Any();}
    static bool Flag(Map m,string k,bool expected){return !m.ContainsKey(k)||object.Equals(m[k],expected);}
    internal static Policy Classify(string source){
        try{
            var m=Parse(source);
            if(!SameKeys(m,"logLevel bypassLan proxies excludes") || !(bool)m["bypassLan"] || List(m,"excludes").Length!=0)return Policy.Foreign;
            var a=Rule(m);var b=Rule(Parse(Template));
            if(!SameKeys(a,"id appNames enabled includeChildren socks5ProxyEndpoint username password socks5Transport tlsAllowInvalidCertificate supportedProtocols supportedAddressFamilies")||
               !Object.Equals(a["id"],b["id"]) || !Object.Equals(a["socks5Transport"],"TCP") ||
               !Flag(a,"enabled",true)||!Flag(a,"includeChildren",false)||!Flag(a,"tlsAllowInvalidCertificate",false))return Policy.Foreign;
            foreach(var key in new[]{"username","password"})if(a.ContainsKey(key)&&!String.IsNullOrEmpty((string)a[key]))return Policy.Foreign;
            foreach(var key in new[]{"appNames","supportedProtocols","supportedAddressFamilies"})
                if(!List(a,key).SequenceEqual(List(b,key)))return Policy.Foreign;
            var addr=(string)a["socks5ProxyEndpoint"];
            if(addr=="127.0.0.1:31105")return Policy.Ready;
            Uri uri;
            if(Uri.TryCreate("socks5://"+addr,UriKind.Absolute,out uri) && uri.IsLoopback && uri.Port>0 &&
                (addr=="127.0.0.1:"+uri.Port || addr=="localhost:"+uri.Port))return Policy.Migrate;
        }catch{}
        return Policy.Foreign;
    }
    internal static ServiceState Read(){
#if SIMULATION
        return new ServiceState{Installed=true,Running=true,Automatic=true,Policy=Policy.Ready};
#else
        var state=new ServiceState();
        try{
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service)){
                if(key==null)return state;
                string actual=(key.GetValue("ImagePath") as string??"").Trim().Trim('"');
                if(!String.Equals(actual,Exe,StringComparison.OrdinalIgnoreCase)||!File.Exists(Exe))return state;
                state.Installed=true;state.Automatic=Convert.ToInt32(key.GetValue("Start"))==2;
            }
            using(var svc=new ServiceController(Service))state.Running=svc.Status==ServiceControllerStatus.Running;
            state.Policy=File.Exists(Profile)?Classify(File.ReadAllText(Profile)):Policy.Missing;
        }catch{state.Policy=Policy.Foreign;}
        return state;
#endif
    }
}
