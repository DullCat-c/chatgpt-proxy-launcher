param([switch]$Online)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try{
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    & "$fx\csc.exe" /nologo /codepage:65001 /platform:x64 /r:System.Management.dll /r:System.Web.Extensions.dll /out:NewsTests.exe /main:NewsTests NewsTests.cs Online.cs Tibo.cs Release.cs Upgrade.cs Settings.cs Route.cs
    if($LASTEXITCODE){throw 'NewsTests build'}
    if($Online){.\NewsTests.exe --online}else{.\NewsTests.exe}
    if($LASTEXITCODE){throw 'NewsTests failed'}
}finally{Pop-Location}
