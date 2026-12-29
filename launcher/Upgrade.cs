using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

internal static class Upgrade {
    internal const string VersionText="8.2.1";
    internal const string AssemblyNumber=VersionText+".0";
    internal const string Gate=@"Local\ChatGPTProxyLauncher_v8_4501c16d";
    internal static readonly string Target=Path.Combine(Settings.Folder,"ChatGPT代理启动器-v8.exe");
    internal static string Digest(byte[] payload){
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(payload)).Replace("-","");
    }
    internal static void Replace(string target,byte[] bytes,string expected,Action after){
        var tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        var old=tmp+".bak";
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                output.Write(bytes,0,bytes.Length);output.Flush(true);
            }
            if((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0||
               new FileInfo(target).Length>16*1024*1024||Digest(File.ReadAllBytes(target))!=expected)
                throw new IOException("原文件已变更，更新已取消。");
            File.Replace(tmp,target,old);
            try{after();}
            catch{File.Replace(old,target,null);throw;}
            try{File.Delete(old);}catch{}
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static void Apply(string previous,byte[] launcher,Action restart){
        ApplyTo(Target,Gate,previous,launcher,restart);
    }
    internal static void ApplyTo(string target,string gateName,string previous,byte[] launcher,Action restart){
        if(!System.Text.RegularExpressions.Regex.IsMatch(previous,@"\A[A-F0-9]{64}\z"))
            throw new IOException("更新参数无效。");
        using(var gate=new Mutex(false,gateName)){
            try{if(!gate.WaitOne(20000))throw new IOException("请先退出旧版启动器。");}
            catch(AbandonedMutexException){}
            bool held=true;
            try{
                var source=AssemblyName.GetAssemblyName(target);
                var next=Assembly.ReflectionOnlyLoad(launcher).GetName();
                if(source.Name!="Launcher"||next.Name!=source.Name||next.Version<=source.Version||
                    next.Version!=new Version(AssemblyNumber))
                    throw new IOException("启动器版本不匹配。");
                for(int i=0;;i++){
                    try{
                        Replace(target,launcher,previous,()=>{
                            // The new launcher checks for existence, not ownership, of this mutex.
                            gate.ReleaseMutex();held=false;gate.Dispose();
                            restart();
                        });
                        return;
                    }
                    catch(IOException e){
                        if(!held||i>=20||(e.HResult&65535)!=32)throw;
                        Thread.Sleep(150);
                    }
                }
            }finally{if(held)gate.ReleaseMutex();}
        }
    }
}
