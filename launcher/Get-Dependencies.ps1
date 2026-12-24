# Optional offline preparation. No elevation or installation.
[CmdletBinding()]
param([uri]$Proxy, [string]$Destination=(Join-Path $PSScriptRoot 'assets'))
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$files=@(
    @('core.zip', 'https://github.com/MetaCubeX/mihomo/releases/download/v1.19.35/mihomo-windows-amd64-compatible-v1.19.35.zip', 'EF7DD4DFD66A3C0F89325B6A69A946CA0962F5419C2E35DF70D64647CDE5DC6A'),
    @('ProxiFyre-2.10.1-win-x64.msi', 'https://github.com/wiresock/proxifyre/releases/download/v2.10.1/ProxiFyre-2.10.1-win-x64.msi', '63CB455EE755F291DEDA3AD4B2FBF3C7062E7DBC5C416B77DC3311A4BDFEAD4E'),
    @('Windows.Packet.Filter.3.6.2.1.x64.msi', 'https://github.com/wiresock/ndisapi/releases/download/v3.6.2/Windows.Packet.Filter.3.6.2.1.x64.msi', '9C388C0B7F189F7FA98720BAE2CAECF7D64F30910838B80B438ECF8956B8502C'),
    @('VC_redist.x64.exe', 'https://download.visualstudio.microsoft.com/download/pr/73aabf2e-9532-4f68-99f7-3247081a619c/CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B/VC_redist.x64.exe', 'CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B')
)
$options=@{UseBasicParsing=$true; TimeoutSec=180}
if($Proxy){$options.Proxy=$Proxy}
$folder=[IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination))
foreach($entry in $files){
    $name,$url,$digest=$entry
    $target=Join-Path $folder.FullName $name
    if(!(Test-Path -LiteralPath $target)){
        $temp=Join-Path $folder.FullName ([guid]::NewGuid().ToString('N')+'.tmp')
        try{
            Write-Host "Downloading $name"
            Invoke-WebRequest -Uri $url -OutFile $temp @options
            if((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $digest){throw "Invalid download: $name"}
            [IO.File]::Move($temp,$target)
        }finally{
            if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp}
        }
    }
    if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $digest){throw "Unexpected file, not overwritten: $name"}
    Write-Host "Verified $name"
}
