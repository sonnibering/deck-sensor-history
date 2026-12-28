[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Dashboard,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$uuid = 'org.airflowcommunity.monitor'
$inputExe = (Get-Item -LiteralPath $Dashboard).FullName
$base = Split-Path -Parent $inputExe
$icon = Join-Path $base 'SensorHistory.png'
if (!(Test-Path -LiteralPath $icon -PathType Leaf)) { $icon = Join-Path $base 'Airflow.png' }
if (!(Test-Path -LiteralPath $icon -PathType Leaf)) { throw 'Supply SensorHistory.png beside the dashboard.' }
$dir = Join-Path $Output "$uuid.sdPlugin"
if (Test-Path -LiteralPath $dir) { throw 'Choose an output directory without an existing plugin bundle.' }
[void][IO.Directory]::CreateDirectory($dir)
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$plugin = Join-Path $dir 'DeckSensorHistory.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /r:System.Drawing.dll /r:System.Web.Extensions.dll "/out:$plugin" "$PSScriptRoot\DeckSensorHistory.cs"
if ($LASTEXITCODE -ne 0) { throw 'Plugin compilation failed.' }
$assets = Start-Process -FilePath $plugin -WorkingDirectory $dir -ArgumentList '--assets' -WindowStyle Hidden -Wait -PassThru
if ($assets.ExitCode -ne 0) { throw 'Key rendering failed.' }
Copy-Item -LiteralPath $inputExe -Destination "$dir\SensorHistory.exe"
Add-Type -AssemblyName System.Drawing
function Write-DeckImage([string]$Source, [string]$Name, [int]$Size) {
    $image = [Drawing.Image]::FromFile($Source)
    try {
        $bitmap = [Drawing.Bitmap]::new($Size,$Size)
        try {
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($image,0,0,$Size,$Size)
            } finally { $graphics.Dispose() }
            $bitmap.Save("$dir\$Name.png",[Drawing.Imaging.ImageFormat]::Png)
        } finally { $bitmap.Dispose() }
    } finally { $image.Dispose() }
}
Write-DeckImage $icon 'plugin' 256
Write-DeckImage $icon 'plugin@2x' 512
Write-DeckImage $icon 'action' 20
Write-DeckImage $icon 'action@2x' 40
$names = 'CPU load','CPU temperature','CPU power','CPU clock','GPU load','GPU temperature','GPU power','GPU fan','Memory usage','DIMM 1 temperature','DIMM 2 temperature','Chassis fan'
$actions = for ($i=0; $i -lt $names.Count; $i++) {
    Write-DeckImage "$dir\sensor$i@2x.png" "sensor$i" 72
    [ordered]@{
        UUID="$uuid.sensor$i"
        Name=$names[$i]
        Icon='action'
        Tooltip="View $($names[$i]) history."
        Controllers=@('Keypad')
        SupportedInMultiActions=$false
        UserTitleEnabled=$false
        States=@(@{Image="sensor$i"; ShowTitle=$false})
    }
}
$manifest = [ordered]@{
    UUID=$uuid
    Name='Deck Sensor History'
    Author='CyberDad'
    Category='Deck Sensor History'
    CategoryIcon='action'
    Description='Watch PC sensors on Stream Deck and press a key to open its local history graph.'
    Version='0.1.0.0'
    SDKVersion=2
    CodePath='DeckSensorHistory.exe'
    Icon='plugin'
    Software=@{MinimumVersion='6.5'}
    OS=@(@{Platform='windows'; MinimumVersion='10'})
    Actions=@($actions)
}
[IO.File]::WriteAllText("$dir\manifest.json",($manifest | ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'LICENSE') -Destination (Join-Path $dir 'LICENSE.txt')
Write-Output $dir
