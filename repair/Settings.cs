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
#if SANDBOX
    public void Save() {File.WriteAllText(FileName,Url);}
    internal static void WriteAtomic(string path,string value){string tmp=path+".test"; File.WriteAllText(tmp,value); if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}
#endif
}
