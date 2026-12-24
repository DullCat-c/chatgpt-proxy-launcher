param([string]$LocalUpstream)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try{
  $fw=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
  $id='sandbox-'+[guid]::NewGuid().ToString("N")
  $root=New-Item -Type Directory -Path $id
  $source=(Get-Content -LiteralPath Settings.cs -Raw -Encoding utf8).Replace('Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChatGPTProxyLauncher"','@"'+$root.FullName+'","profile"')
  $endpoint=Get-Random -Minimum 34700 -Maximum 43500
  $route=(Get-Content -LiteralPath Route.cs -Raw -Encoding utf8).Replace('Port=31105','Port='+$endpoint).Replace('Route8_14ad590c',$id).Replace('if(!File.Exists(Core))return 0;','if(File.Exists(Path.Combine(Settings.Folder,"test.stop"))||!File.Exists(Core))return 0;')
  if(!$source.Contains($id) -or !$route.Contains('test.stop') -or !$route.Contains($id) -or $route.Contains('Port=31105')){throw 'Test isolation failure'}
  $source | Set-Content -LiteralPath "$id\Sandbox.cs" -Encoding utf8
  $route | Set-Content -LiteralPath "$id\SandboxRoute.cs" -Encoding utf8
  & "$fw\csc.exe" /nologo /codepage:65001 /r:System.Management.dll /target:winexe /out:TestHelper.exe "$id\Sandbox.cs" "$id\SandboxRoute.cs"
  if($LASTEXITCODE){throw 'helper build'}
  & "$fw\csc.exe" /nologo /codepage:65001 /r:System.Management.dll /out:RouteTest.exe /main:RouteTest "$id\Sandbox.cs" "$id\SandboxRoute.cs" Probe.cs RouteTest.cs
  if($LASTEXITCODE){throw 'tester build'}
  Expand-Archive -LiteralPath 'assets\core.zip' -DestinationPath $root.FullName
  $exe=Join-Path $root.FullName 'mihomo-windows-amd64-compatible.exe'
  if((Get-FileHash -LiteralPath $exe).Hash -ne 'C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27'){throw 'Core hash'}
  $a=@($exe);if($LocalUpstream){$a+=$LocalUpstream}
  .\RouteTest.exe @a
  if($LASTEXITCODE){throw 'Route check failed'}
}finally{Pop-Location}
