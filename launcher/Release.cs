using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal sealed class Release {
    internal const string Api="https://api.github.com/repos/DullCat-c/chatgpt-proxy-launcher/releases/latest";
    const string Base="https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/download/";
    const string Setup="ChatGPT-Proxy-Setup-x64.exe";
    const int Limit=16*1024*1024;
    internal string Tag;
    string url,hash;
    int size;
    internal static Release Fetch(){return Parse(Online.Json(Api),new Version(Upgrade.VersionText));}
    internal static Release Parse(string json,Version current){
        var doc=Online.Parse(json);
        string tag=doc.Text("tag_name");
        Version ver;
        if(!object.Equals(doc["draft"],false)||!object.Equals(doc["prerelease"],false)||
           !Regex.IsMatch(tag,@"\Av[0-9]+\.[0-9]+\.[0-9]+\z")||!Version.TryParse(tag.Substring(1),out ver)||
           ver<=current)return null;
        foreach(Map asset in (object[])doc["assets"]){
            if(asset.Text("name")!=Setup)continue;
            string link=Base+tag+"/"+Setup;
            string digest=asset.Text("digest");
            int count=(int)asset["size"];
            if(asset.Text("state")!="uploaded"||asset.Text("browser_download_url")!=link||
               !Regex.IsMatch(digest,@"\Asha256:[0-9a-fA-F]{64}\z")||count<1024||count>Limit)
                throw new InvalidDataException("更新文件信息异常。");
            return new Release{Tag=tag,url=link,hash=digest.Substring(7),size=count};
        }
        throw new InvalidDataException("此版本未提供兼容安装包。");
    }
    internal void Verify(byte[] data){
        if(data.Length!=size||!String.Equals(Upgrade.Digest(data),hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("更新校验失败，已取消。");
    }
    internal byte[] Download(){var data=Online.Bytes(url,size);Verify(data);return data;}
    internal string Stage(){
        var bytes=Download();
        var where=Path.Combine(Settings.Folder,"updates");
        Directory.CreateDirectory(where);
        var path=Path.Combine(where,Guid.NewGuid().ToString("N")+".exe");
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes,0,bytes.Length);
        try{
            var asm=AssemblyName.GetAssemblyName(path);
            if(asm.Name!="ChatGPT-Proxy-Setup-x64"||asm.Version!=new Version(Tag.Substring(1)+".0"))
                throw new InvalidDataException("更新包版本不符。");
            return path;
        }catch{File.Delete(path);throw;}
    }
    internal void Start(string path,bool tray){
        if(!String.Equals(Assembly.GetExecutingAssembly().Location,Upgrade.Target,StringComparison.OrdinalIgnoreCase))
            throw new IOException("请用已安装的启动器更新。");
        using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent()){
            if(new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                throw new IOException("请以普通用户身份运行启动器。");
        }
        var actual=Upgrade.Digest(File.ReadAllBytes(Upgrade.Target));
        using(var file=File.OpenRead(path)){
            Verify(File.ReadAllBytes(path));
            using(var proc=Process.Start(new ProcessStartInfo(path,"--apply-launcher "+actual+(tray?" --tray":"")){
                UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)
            })){
                if(proc==null)throw new IOException("无法启动更新程序。");
            }
        }
    }
}
