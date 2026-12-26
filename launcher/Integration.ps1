param([Parameter(Mandatory=$true)][ValidateRange(1,65535)][int]$HttpPort)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$tag="integration_"+[guid]::NewGuid().ToString("N")
$source=Get-Content 'Settings.cs' -Raw
$source=$source.Replace('Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChatGPTProxyLauncher"','@"'+$PSScriptRoot+'","'+$tag+'"')
$source=$source.Replace('GetProcessesByName("ChatGPT")','GetProcessesByName("LauncherTestChild")')
$source=$source.Substring(0,$source.IndexOf('string local='))+'return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LauncherTestChild.exe");}'+$source.Substring($source.IndexOf('    public static bool Running()'))
if(!$source.Contains($tag) -or !$source.Contains('GetProcessesByName("LauncherTestChild")')) {throw 'Bad test setup'}
$source | Set-Content 'SimulationSettings.cs'
$key="Software\$tag"
$pref=(Get-Content Preferences.cs -Raw).Replace('Software\Microsoft\Windows\CurrentVersion\Run',$key)
if(!$pref.Contains($key) -or $pref.Contains('CurrentVersion')) {throw 'key'}
$pref | Set-Content 'SimulationPreferences.cs'
$client=(Get-Content Client.cs -Raw).Replace('ProcessName="ChatGPT"','ProcessName="LauncherTestChild"')
$client=$client.Substring(0,$client.IndexOf('if(String.IsNullOrEmpty(exe))'))+'return String.Equals(exe,Desktop.Find(),StringComparison.OrdinalIgnoreCase);}'+$client.Substring($client.IndexOf('internal static List<Client> Read()'))
if(!$client.Contains('ProcessName="LauncherTestChild"') -or !$client.Contains('return String.Equals(exe,Desktop.Find()')){throw 'client isolation'}
$client | Set-Content SimClients.cs
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
(Get-Content 'TestClient.cs' -Raw).Replace('BaseDirectory,"test-child.txt"','BaseDirectory,"'+$tag+'","test-child.txt"') | Set-Content Child2.cs
(Get-Content 'Integration.cs' -Raw).Replace('__TEST_PORT__',[string]$HttpPort).Replace('"test-child.txt"','Path.Combine(Settings.Folder,"test-child.txt")') | Set-Content Integration2.cs
$sub=New-Item -Type Directory -Path "$tag\Route8"
$route=(Get-Content -LiteralPath Route.cs -Raw -Encoding utf8).Replace('Port=31105','Port='+(Get-Random -Minimum 35000 -Maximum 43000)).Replace('Route8_14ad590c',$tag).Replace('if(!File.Exists(Core))return 0;','if(File.Exists(Path.Combine(Settings.Folder,"test.stop"))||!File.Exists(Core))return 0;')
if(!$route.Contains('test.stop') -or !$route.Contains($tag) -or $route.Contains('Port=31105')){throw 'Test isolation failure'}
$route | Set-Content -LiteralPath SimRoute.cs -Encoding utf8
& "$fw\csc.exe" /nologo /codepage:65001 /r:System.Management.dll /target:winexe "/out:$tag\Route8\ChatGPTDesktopRoute8.exe" SimulationSettings.cs SimRoute.cs
if($LASTEXITCODE){throw 'helper build'}
Expand-Archive -LiteralPath 'assets\core.zip' -DestinationPath $sub.FullName
$file=Join-Path $sub.FullName 'mihomo-windows-amd64-compatible.exe'
if((Get-FileHash -LiteralPath $file).Hash -ne 'C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27'){throw 'core hash'}
Rename-Item -LiteralPath $file -NewName ChatGPT-Route-Core.exe
& "$fw\csc.exe" /nologo /r:System.Windows.Forms.dll /target:winexe /out:LauncherTestChild.exe Child2.cs
if($LASTEXITCODE){throw 'child build'}
& "$fw\csc.exe" /nologo /codepage:65001 /define:SIMULATION /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll /resource:app-config.json,app-config.json /main:Integration /out:Integration.exe /win32icon:route.ico /resource:Window.xaml,Window.xaml "/lib:$fw\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll Integration2.cs ManagedProxy.cs SimRoute.cs Launcher.cs Background.cs Online.cs Tibo.cs Upgrade.cs Release.cs SingleClient.cs SimClients.cs SimulationSettings.cs Probe.cs SimulationPreferences.cs
if($LASTEXITCODE){throw 'test build'}
try { .\Integration.exe; if($LASTEXITCODE){throw 'Integration test failed'} }
finally { Set-Content -LiteralPath "$tag\test.stop" -Value stop; [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($key,$false) }
