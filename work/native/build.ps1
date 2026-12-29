$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
 $framework="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
 $wpf=Join-Path $framework 'WPF'
 $csc=Join-Path $framework 'csc.exe'
 New-Item -ItemType Directory -Path bin -Force | Out-Null
 $runtime='..\..\outputs\SkyDeskUnity\Assets\Spine38'
 if(Test-Path -LiteralPath "$runtime\Animation.cs"){
   & $csc /nologo /target:library /optimize+ /codepage:65001 /out:spine-csharp.dll "/recurse:$runtime\*.cs"
   if($LASTEXITCODE -ne 0){throw 'Spine C# 编译失败'}
   Copy-Item -LiteralPath "$runtime\LICENSE.txt" -Destination 'bin\Spine-Runtimes-LICENSE.txt' -Force
   $notice=(Get-Content -LiteralPath "$runtime\Animation.cs" -Encoding UTF8 -TotalCount 29) -join "`r`n"
   [IO.File]::WriteAllText("$PSScriptRoot\bin\Spine-Runtimes-NOTICE.txt",$notice,[Text.Encoding]::UTF8)
 }
 Copy-Item -LiteralPath '..\voicecodec\SkyVoice.dll','..\voicecodec\SkyVoice-NOTICE.txt' -Destination bin -Force
 & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:App.manifest /win32icon:crown.ico /out:bin\桌上浮游城.exe /resource:special.json,dresses /resource:placement.tsv,placement /resource:catalog.tsv,catalog /resource:Manager.xaml,manager /resource:crown.ico,icon "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:spine-csharp.dll /r:System.Web.Extensions.dll App.cs Login.cs Walker.cs Pack.cs Ledges.cs NativeRig.cs Live.cs LocalLines.cs Wardrobe.cs Voice.cs VoiceOutput.cs VoiceControls.cs
 if($LASTEXITCODE -ne 0){throw '构建失败'}
 Copy-Item -LiteralPath spine-csharp.dll -Destination bin -Force
} finally {Pop-Location}
