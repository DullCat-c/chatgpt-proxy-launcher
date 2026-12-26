param([switch]$Test,[string]$OutFile='ChatGPT-Setup-v8.exe')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try{
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $flags=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/win32icon:route.ico',"/lib:$fx\WPF",'/r:WindowsBase.dll','/r:System.Xaml.dll','/r:PresentationFramework.dll','/r:PresentationCore.dll','/r:System.Management.dll','/r:System.ServiceProcess.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:Microsoft.CSharp.dll')
    & "$fx\csc.exe" @flags /target:winexe /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:Launcher.exe /main:Launcher /resource:Window.xaml,Window.xaml /resource:app-config.json,app-config.json ManagedProxy.cs Settings.cs Route.cs Probe.cs Launcher.cs Background.cs Online.cs Tibo.cs Upgrade.cs Release.cs Preferences.cs Client.cs SingleClient.cs
    if($LASTEXITCODE){ throw 'Launcher build failed'}
    & "$fx\csc.exe" @flags /target:winexe /out:Helper.exe /main:RouteMain Settings.cs Route.cs
    if($LASTEXITCODE){ throw 'Route helper build failed'}
    foreach($item in 'Launcher.exe','Helper.exe','app-config.json','Setup.xaml','NOTICE.txt','mihomo.LICENSE.txt','ndisapi.LICENSE.txt','proxifyre.LICENSE.txt'){ $flags+="/resource:$item,$item" }
    $code=@('Settings.cs','Route.cs','Home.cs','Artifact.cs','Download.cs','Upgrade.cs','Gui.cs','Preferences.cs','ManagedProxy.cs')
    if($Test){ $flags+=@('/target:exe','/main:HomeTests');$code+='Test.cs' }else{ $flags+=@('/target:winexe','/main:SetupWindow') }
    & "$fx\csc.exe" @flags "/out:$OutFile" @code
    if($LASTEXITCODE){throw 'Build failed'}
}finally{Pop-Location}
