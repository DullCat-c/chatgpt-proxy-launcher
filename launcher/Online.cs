using System;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Globalization;

internal static class Online {
    internal static bool Allowed(Uri uri){
        return uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
            (uri.Host=="codex-reset.com"||uri.Host=="api.github.com"||
             uri.Host=="github.com"||uri.Host=="release-assets.githubusercontent.com"||
             uri.Host=="objects.githubusercontent.com");
    }
    internal static byte[] Bytes(string url,int limit,Action<Uri> firstRedirect=null){
        var uri=new Uri(url);
        var settings=Settings.Saved();
        if(settings!=null&&!Route.Ready(settings))throw new IOException("本机转发未就绪");
        var started=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<5;i++){
            if(!Allowed(uri))throw new IOException("下载地址不受信任");
            var request=(HttpWebRequest)WebRequest.Create(uri);
            if(settings!=null)request.Proxy=new WebProxy(Route.Local.Url);
            request.UserAgent="ChatGPT-Proxy-Launcher/"+Upgrade.VersionText;
            request.AllowAutoRedirect=false;
            request.Timeout=20000;
            request.ReadWriteTimeout=15000;
            request.KeepAlive=false;
            using(var response=(HttpWebResponse)request.GetResponse()){
                int code=(int)response.StatusCode;
                if(code==301||code==302||code==303||code==307||code==308){
                    Uri next;
                    if(!Uri.TryCreate(uri,response.Headers["Location"],out next)||
                       (uri.Host=="codex-reset.com")!=(next.Host=="codex-reset.com"))
                        throw new IOException("无效的跳转");
                    if(i==0&&firstRedirect!=null)firstRedirect(next);
                    uri=next;continue;
                }
                if(code!=200||response.ContentLength>limit)throw new IOException("响应大小异常");
                using(var input=response.GetResponseStream())
                using(var output=new MemoryStream()){
                    var buffer=new byte[32768];int read;
                    while((read=input.Read(buffer,0,buffer.Length))>0){
                        if(output.Length+read>limit||started.Elapsed.TotalSeconds>90)
                            throw new IOException("传输超出限制");
                        output.Write(buffer,0,read);
                    }
                    if(response.ContentLength>=0&&output.Length!=response.ContentLength)
                        throw new IOException("响应不完整");
                    return output.ToArray();
                }
            }
        }
        throw new IOException("跳转次数过多");
    }
    internal static string Json(string url){return Encoding.UTF8.GetString(Bytes(url,1024*1024));}
    internal static Dictionary<string,object> Parse(string json){
        return (Dictionary<string,object>)new JavaScriptSerializer{MaxJsonLength=1024*1024,RecursionLimit=32}.DeserializeObject(json);
    }
    internal static string Text(this Dictionary<string,object> obj,string key){
        object value;
        return obj!=null&&obj.TryGetValue(key,out value)?(value as string??""):"";
    }
    internal static DateTimeOffset Date(this Dictionary<string,object> obj,string key){
        return DateTimeOffset.Parse(obj.Text(key),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal);
    }
}
internal sealed class CheckSchedule {
    readonly TimeSpan interval;
    static readonly int[] RetrySeconds={5,15,60,300,900};
    DateTimeOffset next;
    int failures;
    internal bool Active{get;private set;}
    internal CheckSchedule(TimeSpan interval){this.interval=interval;}
    internal bool Begin(DateTimeOffset now,bool manual=false){
        if(Active||(!manual&&now<next))return false;
        Active=true;next=now+interval;return true;
    }
    internal void End(bool success,DateTimeOffset now){
        Active=false;
        if(success){failures=0;return;}
        // Network, proxy and local relay can all come up after Windows sign-in.
        next=now.AddSeconds(Math.Min(interval.TotalSeconds,RetrySeconds[failures]));
        if(failures<RetrySeconds.Length-1)failures++;
    }
}
internal static class NotificationState {
    internal static void Once(string path,string key,Action send){
        if(File.Exists(path)&&File.ReadAllText(path)==key)return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        send();
        Settings.WriteAtomic(path,key);
    }
}
