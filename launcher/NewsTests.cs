using System;
using System.IO;
using System.Web.Script.Serialization;
using System.Reflection;
using System.Linq;
using System.Text;

internal static class NewsTests {
    static readonly DateTimeOffset Now=DateTimeOffset.Parse("2026-12-26T03:00:00Z");
    const string Id="2136595292728484104";
    const string PostUrl="https://x.com/thsottiaux/status/"+Id;
    const string Time="2026-12-25T22:49:48Z";
    static void Check(bool ok,string name){
        if(!ok)throw new Exception("FAIL "+name);
        Console.WriteLine("PASS "+name);
    }
    static void Reject(Action run,string name){
        try{run();}catch(Exception){Check(true,name);return;}
        throw new Exception("FAIL "+name);
    }
    static string Feed(string msg){
        return new JavaScriptSerializer().Serialize(new {
            version=1,source_scope="timeline",profile=new {handle="thsottiaux"},stale=false,
            fetched_at="2026-12-26T02:55:00Z",
            signal=new {active=true,tweet_id=Id,url=PostUrl,kind="signal",at=Time},
            tweets=new[]{new {id=Id,url=PostUrl,kind="signal",at=Time,text=msg}},
            events=new[]{new {id=Id,type="reset",reset_verification_status="pending"}}
        });
    }
    static TiboNotice Parse(string json){return TiboNotice.FromJson(json,Now);}
    const string Hash="2d1210b1830ed6272d22af6b68d01436e9d4b12ae6df0aca975ca6f6eefd2c46";
    static string ReleaseInfo(){
        return new JavaScriptSerializer().Serialize(new {
            draft=false,prerelease=false,tag_name="v8.2.0",
            assets=new[]{new {name=ReleaseInfoName,state="uploaded",size=245248,digest="sha256:"+Hash,
                browser_download_url="https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/download/v8.2.0/"+ReleaseInfoName}}
        });
    }
    const string ReleaseInfoName="ChatGPT-Proxy-Setup-x64.exe";
    static Release Read(string feed){return Release.Parse(feed,new Version(8,1,0));}
    static void Run(){
        var sample=Feed("First one landed. Second reset landing tomorrow by 4pm PST. https://t.co/a");
        var parsed=Parse(sample);
        Check(parsed!=null&&parsed.Id==Id&&parsed.Url==PostUrl&&!parsed.Text.Contains("https:"),"upcoming reset with prior completion");
        foreach(string post in new[]{"We will reset Codex limits in two hours.","Reset lands before 1pm today.","Usage limits will be reset tonight.","Codex reset incoming!"})
            Check(Parse(Feed(post))!=null,"future announcement");
        foreach(string post in new[]{"The reset landed today.","No reset tomorrow.","Should we reset tomorrow?","The reset button will arrive tomorrow.","We have reset limits.","Maybe a reset tomorrow.","Reset canceled. No more today.","Weekly recap tomorrow."})
            Check(Parse(Feed(post))==null,"ignore completion, speculation or unrelated post");
        Check(Parse(sample.Replace("\"active\":true","\"active\":false"))==null,"inactive signal");
        Check(Parse(sample.Replace("pending","expired"))==null,"expired event");
        Check(Parse(sample.Replace(PostUrl,"https://x.com/fake/status/"+Id))==null,"author restriction");
        Check(Parse(sample.Replace("status/"+Id,"status/1111111111111111111"))==null,"post ID mismatch");
        Check(Parse(sample.Replace(Time,"2026-12-16T12:00:00Z"))==null,"old post");
        Reject(()=>Parse(sample.Replace("\"stale\":false","\"stale\":true")),"stale feed");
        Reject(()=>Parse(sample.Replace("2026-12-26T02","2026-12-25T02")),"stale fetch time");
        Reject(()=>Parse(sample.Replace("thsottiaux","other")),"wrong timeline");
        var folder=Directory.CreateDirectory("sandbox-news-"+Guid.NewGuid().ToString("N")).FullName;
        var f=Path.Combine(folder,"notice.txt");
        int calls=0;
        Action deliver=()=>calls++;
        NotificationState.Once(f,Id,deliver);
        NotificationState.Once(f,Id,deliver);
        Check(calls==1&&File.ReadAllText(f)==Id,"persistent deduplication");
        NotificationState.Once(f,"new",deliver);
        Check(calls==2,"new notice allowed");
        var schedule=new CheckSchedule(TimeSpan.FromHours(1));
        Check(schedule.Begin(Now)&&!schedule.Begin(Now.AddHours(2)),"no overlapping polls");
        schedule.End(true,Now);
        Check(!schedule.Begin(Now.AddMinutes(59))&&schedule.Begin(Now.AddHours(1)),"hourly poll");
        var feed=new CheckSchedule(TimeSpan.FromMinutes(5));
        Check(feed.Begin(Now),"immediate check on startup");
        var clock=Now;
        foreach(var seconds in new[]{5,15,60,300,300}){
            feed.End(false,clock);
            clock=clock.AddSeconds(seconds);
            Check(!feed.Begin(clock.AddSeconds(-1))&&feed.Begin(clock),"offline retry after "+seconds+"s");
        }
        feed.End(true,clock);
        Check(!feed.Begin(clock.AddSeconds(299))&&feed.Begin(clock.AddMinutes(5)),"five minute poll after recovery");
        clock=clock.AddMinutes(5);
        feed.End(false,clock);
        Check(feed.Begin(clock.AddSeconds(5)),"success resets retry delay");
        feed.End(true,clock);
        Check(feed.Begin(clock.AddSeconds(6),true)&&!feed.Begin(clock.AddSeconds(6),true),"manual check skips interval but never overlaps");
        var stable=ReleaseInfo();
        Check(Read(stable).Tag=="v8.2.0","new release");
        Check(Read(stable.Replace("8.2.0","8.1.0"))==null&&Read(stable.Replace("8.2.0","8.0.1"))==null,"no equal or older release");
        Check(Read(stable.Replace("\"prerelease\":false","\"prerelease\":true"))==null,"skip prerelease");
        Reject(()=>Read(stable.Replace("github.com","example.org")),"foreign download");
        Reject(()=>Read(stable.Replace(Hash,"")),"missing digest");
        Reject(()=>Read(stable).Verify(new byte[245248]),"bad setup hash");
        Check(Release.Limited(403)&&Release.Limited(429)&&!Release.Limited(500),"only fall back on API access limits");
        const string publicBase="https://github.com/DullCat-c/chatgpt-proxy-launcher/releases/download/";
        var manifestUrl=publicBase+"v8.2.1/SHA256SUMS.txt";
        string resolved=Release.ManifestTag(new Uri(manifestUrl));
        var current=new Version(8,2,0);
        var bundle=new byte[2048];
        string manifest=Upgrade.Digest(bundle)+"  "+ReleaseInfoName+"\r\n"+Hash+"  tools.zip\r\n";
        var fallback=Release.ParseManifest(resolved,manifest,current);
        Check(fallback.Tag=="v8.2.1","pin official stable release from manifest redirect");
        fallback.Verify(bundle);
        bundle[0]++;
        Reject(()=>fallback.Verify(bundle),"reject modified fallback download");
        foreach(string invalid in new[]{manifestUrl.Replace("DullCat-c","other"),manifestUrl+"?other",
            manifestUrl.Replace("v8.2.1","v8.2.1-rc"),manifestUrl.Replace("https:","http:")})
            Reject(()=>Release.ManifestTag(new Uri(invalid)),"reject unexpected redirect");
        Reject(()=>Release.ParseManifest(null,manifest,current),"reject direct manifest without tag");
        Reject(()=>Release.ParseManifest(resolved,manifest+manifest,current),"reject duplicate checksums");
        Reject(()=>Release.ParseManifest(resolved,Hash+"  other.exe",current),"reject missing setup");
        Check(Release.ParseManifest("v8.2.0",manifest,current)==null,"no reinstall via fallback");
        Check(!Online.Allowed(new Uri("http://github.com/"))&&!Online.Allowed(new Uri("https://github.com.evil.invalid/")),"HTTPS and host allowlist");
        var target=Path.Combine(folder,"test.exe");
        File.WriteAllText(target,"old");
        var bytes=Encoding.UTF8.GetBytes("new");
        Reject(()=>Upgrade.Replace(target,bytes,new string('a',64),()=>{}),"file changed since check");
        Check(File.ReadAllText(target)=="old","unknown file preserved");
        Reject(()=>Upgrade.Replace(target,bytes,Upgrade.Digest(File.ReadAllBytes(target)),()=>{throw new IOException();}),"restart failure");
        Check(File.ReadAllText(target)=="old","rollback");
        Upgrade.Replace(target,bytes,Upgrade.Digest(File.ReadAllBytes(target)),()=>{});
        Check(File.ReadAllText(target)=="new","atomic install");
        File.Delete(target);File.Delete(f);Directory.Delete(folder);
    }
    static int Main(string[] args){
        try{
            Run();
            if(args.Contains("--online")){
                var notice=TiboNotice.Fetch();
                Console.WriteLine("PASS public Tibo feed "+(notice==null?"no active forecast":notice.Url));
                var current=Release.Latest(new Version(0,0,0));
                Check(current!=null,"live GitHub latest");
                var data=current.Download();
                Console.WriteLine("PASS "+current.Tag+" release asset digest "+data.Length);
                var fallback=Release.FromGitHubRelease(new Version(0,0,0));
                Check(fallback!=null&&current.Tag==fallback.Tag,"GitHub release manifest version");
                fallback.Verify(data);
                Console.WriteLine("PASS GitHub release manifest digest");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
