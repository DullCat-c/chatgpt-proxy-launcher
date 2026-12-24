$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$bad=@()
foreach ($name in 'Home.cs','Artifact.cs','Gui.cs','Setup.xaml','Settings.cs','Route.cs','Launcher.cs','Window.xaml') {
    if (!(Test-Path -LiteralPath $name)) {$bad += "$name missing";continue}
    $src=Get-Content -LiteralPath $name -Raw -Encoding utf8
    if($src -match 'Clash|verge-mihomo|Name="PortBox"[^>]*\sText="\d+"|Get<TextBox>\("PortBox"\)\.Text\s*=\s*"\d+"'){$bad+="$name requires specific proxy"}
    if($name -in @('Home.cs','Artifact.cs','Gui.cs') -and $src -match 'Probe\.|TestTunnel|WebRequest|\.Fetch\(|new WebProxy|\.Save\(\) *; *// upstream') { $bad+="$name still contacts upstream" }
}
if($bad.Count){throw ($bad -join ', ')}
'PASS no fixed proxy or installer network probe'
