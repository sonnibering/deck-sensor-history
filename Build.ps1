$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$null=New-Item .\bin -ItemType Directory -Force
$fx="$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -STA -NoProfile -File "$PSScriptRoot\MakeIcon.ps1"
if($LASTEXITCODE){throw 'Icon generation failed'}
$compiler=Join-Path $fx 'csc.exe'
$flags='/nologo','/target:winexe','/platform:x64','/optimize+','/warn:4','/r:System.Xml.dll','/r:System.Core.dll','/r:System.Windows.Forms.dll','/r:System.Management.dll'
$refs='WindowsBase','PresentationCore','PresentationFramework','System.Xaml'|ForEach-Object {
    if(Test-Path "$fx\WPF\$_.dll"){"/r:$fx\WPF\$_.dll"}else{"/r:$fx\$_.dll"}
}
& $compiler @flags @refs /r:System.Drawing.dll /resource:Main.xaml,Main.xaml /win32icon:SensorHistory.ico /resource:SensorHistory.ico,Icon.ico /out:bin\SensorHistory.exe App.cs Panel.cs Logs.cs LogRetention.cs Sensors.cs OptionalSensors.cs
if($LASTEXITCODE){throw 'Compilation failed'}
$check=Start-Process -FilePath '.\bin\SensorHistory.exe' -ArgumentList '--check' -WorkingDirectory (Resolve-Path .\bin).Path -WindowStyle Hidden -PassThru
if(!$check.WaitForExit(20000) -or $check.ExitCode){throw 'Offline self-check failed'}
.\setup\TestRetention.ps1
.\setup\TestSession.ps1
Copy-Item .\SensorHistory.png -Destination .\bin -Force
& $compiler /nologo /target:exe /main:DeckTests /platform:x64 /r:System.Drawing.dll /r:System.Web.Extensions.dll /out:bin\tests.exe deck\DeckSensorHistory.cs deck\DeckTests.cs
if($LASTEXITCODE){throw 'Plugin tests failed to compile'}
.\bin\tests.exe
if($LASTEXITCODE){throw 'Plugin tests failed'}
$bundle=Join-Path $PSScriptRoot ("bin\pack-"+[guid]::NewGuid().ToString("N"))
.\deck\Build.ps1 -Dashboard "$PSScriptRoot\bin\SensorHistory.exe" -Output $bundle
Set-Content -LiteralPath .\bin\bundle.txt -Value $bundle -Encoding UTF8
'Build and offline checks passed.'
