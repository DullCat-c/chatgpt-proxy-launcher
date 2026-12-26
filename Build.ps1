[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try{
    if(![Environment]::Is64BitProcess -or !(Test-Path "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe")){
        throw 'Use x64 PowerShell on Windows with .NET Framework 4.8.'
    }
    if($Test){
        Push-Location launcher
        try{
            .\Get-Dependencies.ps1
            .\Test-Requirements.ps1
            .\Test-News.ps1
            .\Build.ps1 -Test -OutFile Test.exe
            .\Test.exe
            if($LASTEXITCODE){throw 'Installer verification failed'}
            .\RouteTest.ps1
        }finally{Pop-Location}
    }
    .\launcher\Build.ps1 -OutFile ChatGPT-Proxy-Setup-x64.exe
    .\repair\Build.ps1 -Release -Test:$Test
    $setup='ChatGPT-Proxy-Setup-x64.exe'
    $repair='ChatGPT-Proxy-Repair-x64.exe'
    $bundle='ChatGPT-Proxy-Windows-x64.zip'
    $out=New-Item -Path 'out' -ItemType Directory -Force
    Copy-Item -LiteralPath "launcher\$setup" -Destination "$out\$setup"
    Copy-Item -LiteralPath 'repair\Repair.exe' -Destination "$out\$repair"
    $extras=@('launcher\NOTICE.txt','launcher\mihomo.LICENSE.txt','launcher\proxifyre.LICENSE.txt','launcher\ndisapi.LICENSE.txt','launcher\使用说明.txt')
    $files=@("$out\$setup","$out\$repair",'launcher\Get-Dependencies.ps1')+$extras
    Compress-Archive -LiteralPath $files -DestinationPath "$out\$bundle" -Force
    $lines=foreach($name in $setup,$repair,$bundle){
        $hash=(Get-FileHash -LiteralPath "$out\$name" -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $name"
    }
    $lines | Set-Content -LiteralPath "$out\SHA256SUMS.txt" -Encoding ascii
    $lines
}finally{Pop-Location}
