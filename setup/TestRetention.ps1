$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try{
 $null=New-Item .\evidence -ItemType Directory -Force
 $fx="$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
 & "$fx\csc.exe" /nologo /target:exe /platform:x64 /r:"$fx\WPF\WindowsBase.dll" /out:evidence\RetentionTest.exe Logs.cs LogRetention.cs setup\RetentionTest.cs
 if($LASTEXITCODE){throw 'Retention test did not compile'}
 .\evidence\RetentionTest.exe
 if($LASTEXITCODE){throw 'Retention test failed'}
}finally{Pop-Location}
