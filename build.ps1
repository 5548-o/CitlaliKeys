param([string]$Output='CitlaliKeys.exe',[switch]$TestBuild)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$net="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$csc=Join-Path $net 'csc.exe'
if(!(Test-Path -LiteralPath $csc)){throw 'Requires the Windows x64 .NET Framework 4.x compiler.'}
$resources=foreach($file in 'arm.png','body.png','h1.png','h4.png','h5.png','KeyCat.ico'){
    "/resource:assets\$file,$file"
}
$mode=if($TestBuild){'/target:exe','/main:TestRun'}else{'/target:winexe'}
$extra=if($TestBuild){'Test.cs'}
& $csc /nologo $mode /codepage:65001 /optimize+ /win32icon:assets\KeyCat.ico "/out:$Output" "/lib:$net\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsFormsIntegration.dll /r:System.Xaml.dll /resource:Dashboard.xaml,Dashboard.xaml /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $resources Studio.cs Skin.cs Desk.cs Motion.cs Hands.cs Characters.cs Dashboard.cs $extra
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
