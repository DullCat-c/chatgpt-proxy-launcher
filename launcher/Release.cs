using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal sealed class Release {
    internal const string Api="https://api.github.com/repos/DullCat-c/chatgpt-proxy-launcher/releases/latest";
    const string Releases="https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/";
    const string Base=Releases+"download/";
    const string Manifest="SHA256SUMS.txt";
    const string Setup="ChatGPT-Proxy-Setup-x64.exe";
    const int Limit=16*1024*1024;
    internal string Tag;
    string url,hash;
    int? size;
    internal static Release Fetch(){return Latest(new Version(Upgrade.VersionText));}
    internal static Release Latest(Version current){
        string json;
        try{json=Online.Json(Api);}
        catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(response==null||!Limited((int)response.StatusCode))throw;
            }
            // Shared proxies can exhaust the anonymous API quota. Use the same
            // repository's latest stable release, pinning its tag before download.
            return FromGitHubRelease(current);
        }
        return Parse(json,current);
    }
    internal static bool Limited(int code){return code==403||code==429;}
    internal static Release FromGitHubRelease(Version current){
        string tag=null;
        var manifest=Online.Bytes(Releases+"latest/download/"+Manifest,8192,uri=>tag=ManifestTag(uri));
        return ParseManifest(tag,Encoding.ASCII.GetString(manifest),current);
    }
    internal static string ManifestTag(Uri uri){
        var link=uri.AbsoluteUri;
        if(!link.StartsWith(Base,StringComparison.Ordinal))throw new InvalidDataException("版本来源异常。");
        string tag=link.Substring(Base.Length).Split('/')[0];
        if(!ValidTag(tag)||link!=Base+tag+"/"+Manifest)throw new InvalidDataException("版本地址异常。");
        return tag;
    }
    static bool ValidTag(string tag){
        Version version;
        return tag!=null&&Regex.IsMatch(tag,@"\Av[0-9]+\.[0-9]+\.[0-9]+\z")&&
            Version.TryParse(tag.Substring(1),out version);
    }
    internal static Release ParseManifest(string tag,string text,Version current){
        if(!ValidTag(tag))throw new InvalidDataException("缺少版本号。");
        if(new Version(tag.Substring(1))<=current)return null;
        string digest=null;
        foreach(string raw in text.Split('\n')){
            var line=raw.TrimEnd('\r');
            if(line.Length==0)continue;
            var match=Regex.Match(line,@"\A([0-9a-fA-F]{64})  ([a-zA-Z0-9._-]+)\z");
            if(!match.Success)throw new InvalidDataException("校验清单格式异常。");
            if(match.Groups[2].Value!=Setup)continue;
            if(digest!=null)throw new InvalidDataException("校验清单包含重复项。");
            digest=match.Groups[1].Value;
        }
        if(digest==null)throw new InvalidDataException("未找到安装包校验值。");
        return new Release{Tag=tag,url=Base+tag+"/"+Setup,hash=digest};
    }
    internal static Release Parse(string json,Version current){
        var doc=Online.Parse(json);
        string tag=doc.Text("tag_name");
        if(!object.Equals(doc["draft"],false)||!object.Equals(doc["prerelease"],false)||
           !ValidTag(tag)||new Version(tag.Substring(1))<=current)return null;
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
        if(data.Length<1024||data.Length>Limit||(size.HasValue&&data.Length!=size.Value)||
           !String.Equals(Upgrade.Digest(data),hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("更新校验失败，已取消。");
    }
    internal byte[] Download(){var data=Online.Bytes(url,size??Limit);Verify(data);return data;}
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
