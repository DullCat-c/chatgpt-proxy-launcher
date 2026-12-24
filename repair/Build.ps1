param([switch]$Test,[switch]$Check,[switch]$Release,[switch]$Preview)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  $fw=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
  function Compile-Repair([string]$name,[string]$entry,[string[]]$files,[string[]]$options){
    & "$fw\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.Management.dll /r:System.ServiceProcess.dll /r:System.Web.Extensions.dll "/lib:$fw\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /win32icon:route.ico /resource:app-config.json,app-config.json "/out:$name" "/main:$entry" @options @files
    if($LASTEXITCODE){throw "Build failed $name"}
  }
  $hash=(Get-FileHash -LiteralPath '..\launcher\Helper.exe' -Algorithm SHA256).Hash
  ('internal static class ReleaseHashes { internal const string Helper="'+$hash+'"; }') |
      Set-Content -LiteralPath ReleaseHashes.cs -Encoding ascii
  $common=@('Settings.cs','Route.cs','ManagedProxy.cs','Fix.cs','ReleaseHashes.cs')
  if($Test){
    $id='sandbox-'+[guid]::NewGuid().ToString('N')
    $root=(New-Item -ItemType Directory -Path $id).FullName
    $profileDir=Join-Path $root 'profile'
    $settings=(Get-Content Settings.cs -Raw -Encoding UTF8).Replace('Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChatGPTProxyLauncher"','@"'+$root+'","profile"')
    if(!$settings.Contains($id)){throw 'profile not isolated'}
    $settings | Set-Content -LiteralPath "$id\Settings.cs" -Encoding utf8
    $port=Get-Random -Minimum 34700 -Maximum 43500
    $fix=Get-Content Fix.cs -Raw -Encoding UTF8
    Expand-Archive -LiteralPath '..\launcher\assets\core.zip' -DestinationPath $root
    $core=Join-Path $root 'mihomo-windows-amd64-compatible.exe'
    if((Get-FileHash -LiteralPath $core).Hash -ne 'C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27'){throw 'core digest mismatch'}
    foreach($v in 7,8){
      $dir=(New-Item -ItemType Directory -Path "$profileDir\Route$v" -Force).FullName
      Copy-Item -LiteralPath $core -Destination "$dir\ChatGPT-Route-Core.exe"
      $watch=(Get-Content -LiteralPath '..\launcher\Route.cs' -Raw -Encoding utf8).Replace('Route8',"Route$v").Replace('Port=31105','Port='+$port).Replace("Route"+$v+"_14ad590c","Route"+$v+$id).Replace('if(!File.Exists(Core))return 0;','if(File.Exists(Path.Combine(Settings.Folder,"test.stop"))||!File.Exists(Core))return 0;')
      if(!$watch.Contains('test.stop') -or !$watch.Contains($id) -or $watch.Contains('31105')){throw 'watcher not isolated'}
      $watch | Set-Content -LiteralPath "$id\Route$v.cs" -Encoding utf8
      $out="$dir\ChatGPTDesktopRoute$v.exe"
      Compile-Repair $out 'RouteMain' @("$id\Settings.cs","$id\Route$v.cs") @('/target:winexe','/define:SANDBOX')
      $digest=[regex]::Match($fix,('const string Hash'+$v+'="([0-9A-F]{64})";')).Groups[1].Value
      if(!$digest){throw 'digest mismatch'}
      $fix=$fix.Replace($digest,(Get-FileHash -LiteralPath $out).Hash)
    }
    $fix | Set-Content -LiteralPath "$id\Fix.cs" -Encoding utf8
    (Get-Content Route.cs -Raw -Encoding utf8).Replace('Port=31105','Port='+$port) | Set-Content -LiteralPath "$id\Route.cs" -Encoding utf8
    Compile-Repair "$id\Test.exe" 'Tests' @("$id\Settings.cs","$id\Route.cs",'ManagedProxy.cs',"$id\Fix.cs",'Tests.cs','ReleaseHashes.cs') @('/define:SANDBOX;SIMULATION')
    & ".\$id\Test.exe"
    if($LASTEXITCODE){throw 'Sandbox tests failed'}
  }
  if($Check){
    Compile-Repair 'ReadOnly.exe' 'Tests' ($common+@('Tests.cs')) @()
    & .\ReadOnly.exe
    if($LASTEXITCODE){throw 'Read-only check failed'}
  }
  if($Preview){
    Compile-Repair 'Preview.exe' 'Preview' ($common+@('App.cs','Preview.cs')) @('/resource:Window.xaml,Window.xaml')
    & .\Preview.exe
    if($LASTEXITCODE){throw 'Preview failed'}
  }
  if($Release){
    Compile-Repair 'Repair.exe' 'RepairApp' ($common+@('App.cs')) @('/target:winexe','/resource:Window.xaml,Window.xaml')
  }
}finally{Pop-Location}
