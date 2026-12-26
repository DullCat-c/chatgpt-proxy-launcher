using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;

internal sealed partial class Artifact {
    internal static readonly Artifact Core = new Artifact("core.zip",
        "EF7DD4DFD66A3C0F89325B6A69A946CA0962F5419C2E35DF70D64647CDE5DC6A",22436776);

    internal string Url {
        get {
            if(this==Core)return "https://github.com/MetaCubeX/mihomo/releases/download/v1.19.35/mihomo-windows-amd64-compatible-v1.19.35.zip";
            if(this==Filter)return "https://github.com/wiresock/ndisapi/releases/download/v3.6.2/"+Name;
            if(this==Engine)return "https://github.com/wiresock/proxifyre/releases/download/v2.10.1/"+Name;
            if(this==Runtime)return "https://download.visualstudio.microsoft.com/download/pr/73aabf2e-9532-4f68-99f7-3247081a619c/"+sha+"/"+Name;
            throw new InvalidOperationException();
        }
    }
    // Read at most the pinned size and verify the exact bytes before extracting or staging.
    internal MemoryStream CheckedStream(Stream source){
        var buffer=new byte[(int)length];
        int used=0;
        while(used<buffer.Length){
            int n=source.Read(buffer,used,Math.Min(65536,buffer.Length-used));
            if(n==0)throw new IOException("文件不完整，请重新获取 "+Name);
            used+=n;
        }
        if(source.ReadByte()!=-1)throw new IOException("文件大小异常 "+Name);
        using(var alg=SHA256.Create())
            if(BitConverter.ToString(alg.ComputeHash(buffer)).Replace("-","")!=sha)
                throw new IOException("SHA-256 校验失败，请重新获取 "+Name);
        return new MemoryStream(buffer,false);
    }
    internal Stream Open(){
        string local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets",Name);
        if(File.Exists(local)){
            if(new FileInfo(local).Length!=length)throw new IOException("请核对安装程序同目录的 assets 文件夹内的 "+Name);
            using(var input=File.OpenRead(local))return CheckedStream(input);
        }
        var uri=new Uri(Url);
        try {
            for(int i=0;i<6;i++){
                if(uri.Scheme!=Uri.UriSchemeHttps || !(uri.Host=="github.com"||
                    uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)||
                    uri.Host=="download.visualstudio.microsoft.com"))
                    throw new IOException("下载域名不在允许列表中。");
                var req=(HttpWebRequest)WebRequest.Create(uri);
                Uri proxy;
                if(Uri.TryCreate(Environment.GetEnvironmentVariable("HTTPS_PROXY"),UriKind.Absolute,out proxy)
                    &&proxy.Scheme==Uri.UriSchemeHttp && String.IsNullOrEmpty(proxy.UserInfo))
                    req.Proxy=new WebProxy(proxy);
                req.AllowAutoRedirect=false;
                req.Timeout=45000;req.ReadWriteTimeout=45000;
                req.UserAgent="ChatGPT-Proxy-Launcher/"+Upgrade.VersionText;
                using(var res=(HttpWebResponse)req.GetResponse()){
                    int status=(int)res.StatusCode;
                    if(status==301||status==302||status==303||status==307||status==308){
                        Uri next;
                        if(!Uri.TryCreate(uri,res.Headers["Location"],out next))throw new IOException("无效的下载地址。");
                        uri=next; continue;
                    }
                    if(status!=200||(res.ContentLength>=0&&res.ContentLength!=length))
                        throw new IOException("下载大小不符合预期。");
                    using(var source=res.GetResponseStream())return CheckedStream(source);
                }
            }
            throw new IOException("下载跳转过多。");
        }catch(Exception e){
            throw new IOException("无法获取 "+Name+"。"+e.Message+"\n请检查网络，或按项目说明将依赖放入 assets 文件夹。",e);
        }
    }
}
