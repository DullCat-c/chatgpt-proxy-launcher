using System;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

internal sealed partial class Artifact {
    internal static readonly Artifact Engine = new Artifact(
        "ProxiFyre-2.10.1-win-x64.msi",
        "63CB455EE755F291DEDA3AD4B2FBF3C7062E7DBC5C416B77DC3311A4BDFEAD4E",2359296);
    internal static readonly Artifact Filter = new Artifact(
        "Windows.Packet.Filter.3.6.2.1.x64.msi",
        "9C388C0B7F189F7FA98720BAE2CAECF7D64F30910838B80B438ECF8956B8502C",819200);
    internal static readonly Artifact Runtime = new Artifact(
        "VC_redist.x64.exe",
        "CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B",25635768);
    internal readonly string Name;
    readonly string sha;
    readonly long length;
    Artifact(string name,string hash,long size){Name=name;sha=hash;length=size;}

    // Both third-party signed prerequisites must also pass Windows trust verification.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct TrustFile {internal uint size;[MarshalAs(UnmanagedType.LPWStr)] internal string path; internal IntPtr file,subject;}
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData {
        internal uint size; internal IntPtr policy,client;
        internal uint ui,revoke,choice; internal IntPtr info;
        internal uint action; internal IntPtr state,url;
        internal uint flags,context;internal IntPtr signatureSettings;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr hwnd,ref Guid id,ref TrustData data);
    static bool Signed(string path){
        var f=new TrustFile{size=(uint)Marshal.SizeOf(typeof(TrustFile)),path=Path.GetFullPath(path)};
        var ptr=Marshal.AllocHGlobal((int)f.size);
        try {
            Marshal.StructureToPtr(f,ptr,false);
            var data=new TrustData{size=(uint)Marshal.SizeOf(typeof(TrustData)),ui=2,choice=1,info=ptr};
            var verify=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            return WinVerifyTrust(new IntPtr(-1),ref verify,ref data)==0;
        } finally{Marshal.DestroyStructure(ptr,typeof(TrustFile));Marshal.FreeHGlobal(ptr);}
    }
    internal bool Valid(string path){
        if(!File.Exists(path)||new FileInfo(path).Length!=length)return false;
        using(var f=File.OpenRead(path))using(var algo=SHA256.Create()){
            if(BitConverter.ToString(algo.ComputeHash(f)).Replace("-","")!=sha)return false;
        }
        return this==Engine || Signed(path);
    }
    internal void ExtractChecked(string protectedDir){
        string copy=Path.Combine(protectedDir,Name);
        using(var source=Open()){
            if(source==null||source.Length!=length)throw new IOException("缺少安装组件 "+Name);
            using(var dest=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None))source.CopyTo(dest);
        }
        if(!Valid(copy))throw new IOException("安装文件校验失败 "+Name);
    }
    internal void Install(string protectedDir){
        ExtractChecked(protectedDir);
        string copy=Path.Combine(protectedDir,Name);
        if(!Valid(copy))throw new IOException("安装文件校验失败 "+Name);
        bool msi=Name.EndsWith(".msi",StringComparison.OrdinalIgnoreCase);
        var p=new ProcessStartInfo(msi?Path.Combine(Environment.SystemDirectory,"msiexec.exe"):copy,
            (msi?"/i \""+copy+"\"":"/install")+" /passive /norestart"){
            WorkingDirectory=protectedDir,UseShellExecute=false};
        using(var installer=Process.Start(p)){
            installer.WaitForExit();
            if(installer.ExitCode==3010 || installer.ExitCode==1641)throw new IOException("组件要求重启。保存工作并重启电脑后，再运行一次安装。");
            if(installer.ExitCode!=0)throw new IOException(Name+" 安装未完成，Windows 返回 "+installer.ExitCode+"。");
        }
    }
}
