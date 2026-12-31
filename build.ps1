param([string]$Output='CitlaliKeys.exe',[switch]$TestBuild,[switch]$SingleFile)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$net="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$csc=Join-Path $net 'csc.exe'
if(!(Test-Path -LiteralPath $csc)){throw 'Requires the Windows x64 .NET Framework 4.x compiler.'}
$resources=foreach($file in 'arm.png','body.png','h1.png','h4.png','h5.png','KeyCat.ico'){
    "/resource:assets\$file,$file"
}
if($SingleFile){
    if($TestBuild){throw 'Use -SingleFile for the release executable only.'}
    foreach($name in '奥黛塔','桑多涅','知更鸟','知更鸟·晴歌'){
        foreach($part in 'blink.png','body.png','cuff.png','front.png','head.png','pupils.png','sleeve.png','wink.png','character.json'){
            $resources+="/resource:Characters\角色-$name\$part,Bundle/Characters/角色-$name/$part"
        }
    }
    foreach($doc in '使用说明.txt','角色接口说明.md'){
        $resources+="/resource:$doc,Bundle/$doc"
    }
}
$mode=if($TestBuild){'/target:exe','/main:TestRun'}else{'/target:winexe'}
$extra=if($TestBuild){'Test.cs'}
& $csc /nologo $mode /codepage:65001 /optimize+ /win32icon:assets\KeyCat.ico "/out:$Output" "/lib:$net\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsFormsIntegration.dll /r:System.Xaml.dll /resource:Dashboard.xaml,Dashboard.xaml /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $resources Studio.cs Skin.cs Desk.cs Motion.cs Hands.cs Characters.cs Dashboard.cs $extra
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
