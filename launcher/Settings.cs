using System;
using System.IO;
using System.Globalization;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

internal sealed class Settings {
    public readonly string Protocol, Host;
    public readonly int Port;
    public Settings(string protocol,string host,string port,bool internalEndpoint=false) {
        if(protocol!="http" && protocol!="https" && protocol!="socks5") throw new FormatException("请选择代理协议。");
        Protocol=protocol;
        host=host.Trim();
        if(host.StartsWith("[") && host.EndsWith("]") && host.Contains(":")) host=host.Substring(1,host.Length-2);
        IPAddress ip;
        const string invalid="请输入 IP 或域名，不含协议和端口。";
        if(host.Length==0 || host.Length>253 || !Regex.IsMatch(host,@"^[A-Za-z0-9.:\-]+$")) throw new FormatException(invalid);
        if(IPAddress.TryParse(host,out ip)) {
            if(ip.AddressFamily==AddressFamily.InterNetwork && ip.ToString()!=host) throw new FormatException(invalid);
            Host=ip.ToString();
        } else {
            if(Uri.CheckHostName(host)!=UriHostNameType.Dns || Regex.IsMatch(host,@"^[0-9.]+$") || host.Contains(":")) throw new FormatException(invalid);
            Host=host.ToLowerInvariant();
        }
        if(!Int32.TryParse(port.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out Port)|| Port<1 || Port>65535) throw new FormatException("请输入 1–65535 的端口号。");
        if(!internalEndpoint && Port==Route.Port && (Host=="localhost" || (IPAddress.TryParse(Host,out ip)&&IPAddress.IsLoopback(ip))))throw new FormatException("这个端口用于本机转发，请填写代理软件的端口。");
    }
    public string Url { get {return Protocol+"://"+(Host.Contains(":")?"["+Host+"]":Host)+":"+Port.ToString(CultureInfo.InvariantCulture);} }
    public static Settings Parse(string url) {
        Match m=Regex.Match(url,@"^(http|https|socks5)://(\[[0-9a-fA-F:.\-]+\]|[A-Za-z0-9.\-]+):(\d+)$");
        if(!m.Success)throw new FormatException();
        return new Settings(m.Groups[1].Value,m.Groups[2].Value,m.Groups[3].Value);
    }
    internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChatGPTProxyLauncher");
    static readonly string FileName=Path.Combine(Folder,"proxy.txt");
    internal static Settings Saved(){
        try {return Parse(File.ReadAllText(FileName).Trim());} catch {return null;}
    }
    public void Save() {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        WriteAtomic(FileName,Url);
    }
    internal static void WriteAtomic(string path,string value){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,value,new System.Text.UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    const string Internet=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    public static bool SystemProxy(){
        try {return Convert.ToInt32(Registry.GetValue(Internet,"ProxyEnable",0))!=0 || !String.IsNullOrWhiteSpace(Registry.GetValue(Internet,"AutoConfigURL","") as string);}catch{return false;}
    }
    public ProcessStartInfo StartInfo(string exe) {
        // Apply the proxy only to this launch. Keep local IPC working.
        var info=new ProcessStartInfo(exe,"--proxy-server="+Url+
            " --proxy-bypass-list=localhost;127.0.0.1;[::1]"+
            " --disable-quic --force-webrtc-ip-handling-policy=disable_non_proxied_udp");
        info.UseShellExecute=false;
        info.WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(var name in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY"}) info.EnvironmentVariables[name]=Url;
        info.EnvironmentVariables["NO_PROXY"]="localhost,127.0.0.1,::1,[::1]";
        if(Protocol!="socks5")info.EnvironmentVariables["NODE_USE_ENV_PROXY"]="1";
        else info.EnvironmentVariables.Remove("NODE_USE_ENV_PROXY");
        return info;
    }
}

internal static class Desktop {
    public static string Find() {
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach(string rel in new[]{@"Microsoft\WindowsApps\OpenAI.Codex_2p2nqsd0c76g0\chatgpt-desktop.exe",@"Microsoft\WindowsApps\chatgpt-desktop.exe",@"Programs\ChatGPT\ChatGPT.exe",@"ChatGPT\ChatGPT.exe"}){
            string exe=Path.Combine(local,rel);
            if(File.Exists(exe))return exe;
        }
        return null;
    }
    public static bool Running() {return ProcessSet().Length!=0;}
    public static string ProcessSet() {
        int session;
        using(var current=Process.GetCurrentProcess())session=current.SessionId;
        var ids=new System.Collections.Generic.List<int>();
        foreach(var p in Process.GetProcessesByName("ChatGPT")) {
            using(p) {try {if(p.SessionId==session && !p.HasExited)ids.Add(p.Id);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){ids.Add(p.Id);}}
        }
        ids.Sort();
        return String.Join(",",ids);
    }
}
