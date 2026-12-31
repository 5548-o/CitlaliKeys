$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
& .\build.ps1 -Output Test.exe -TestBuild
& .\Test.exe .\Characters .\动作预览
if($LASTEXITCODE -ne 0){throw 'Rendering test failed'}
