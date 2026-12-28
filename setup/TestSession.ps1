$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try{
 $null=New-Item .\evidence -ItemType Directory -Force
 $fx="$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
 $code=Get-Content .\Logs.cs -Raw
 $code=$code -replace 'internal const string Folder=[^;]*;','internal static readonly string Folder=Path.Combine(App.DataFolder,"history");'
 if(!$code.Contains('Path.Combine(App.DataFolder,"history")')){throw 'History isolation failed'}
 $code |Set-Content -LiteralPath .\evidence\LogsUnderTest.cs -Encoding utf8
 & "$fx\csc.exe" /nologo /target:exe /platform:x64 /r:"$fx\WPF\WindowsBase.dll" /out:evidence\SessionTest.exe evidence\LogsUnderTest.cs LogRetention.cs setup\SessionTest.cs
 if($LASTEXITCODE){throw 'Session test did not compile'}
 .\evidence\SessionTest.exe
 if($LASTEXITCODE){throw 'Session test failed'}
}finally{Pop-Location}
