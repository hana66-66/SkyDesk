param([switch]$Full)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf="$net\WPF"
$cc="$net\csc.exe"
Push-Location -LiteralPath $root
try{
  & .\work\native\build.ps1
  $proc=Start-Process -FilePath "$root\work\native\bin\桌上浮游城.exe" -ArgumentList '--test',('"'+$PSScriptRoot+'"') -WindowStyle Hidden -PassThru
  if(!$proc.WaitForExit(180000)){throw 'Desktop test timeout'}
  Get-Content "$PSScriptRoot\result.txt" -Encoding UTF8
  if($proc.ExitCode){throw 'Desktop test failed'}
  & $cc /nologo /codepage:65001 /optimize+ /r:System.Drawing.dll /r:System.IO.Compression.dll /out:work\tests2\CheckPack.exe work\native\Pack.cs work\packtests\CheckPack.cs
  if($LASTEXITCODE){throw 'Pack compilation failed'}
  & .\work\tests2\CheckPack.exe
  if($LASTEXITCODE){throw 'Pack test failed'}
  & $cc /nologo /codepage:65001 /optimize+ /r:System.Drawing.dll /out:work\tests2\LedgesTest.exe work\native\Ledges.cs work\ledgetests\Test.cs
  if($LASTEXITCODE){throw 'Ledges compilation failed'}
  & .\work\tests2\LedgesTest.exe
  if($LASTEXITCODE){throw 'Ledges test failed'}
  if($Full){
    Copy-Item -LiteralPath work\native\spine-csharp.dll -Destination $PSScriptRoot -Force
    & $cc /nologo /codepage:65001 /optimize+ /platform:x64 /r:work\native\spine-csharp.dll "/r:$wpf\WindowsBase.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /resource:work\native\placement.tsv,placement /out:work\tests2\LiveAudit.exe work\native\NativeRig.cs work\native\Live.cs work\liveaudit\LiveAudit.cs
    if($LASTEXITCODE){throw 'Audit compilation failed'}
    & .\work\tests2\LiveAudit.exe "$root\outputs\桌上浮游城\角色素材" 30 "$PSScriptRoot\audit" | Tee-Object -FilePath "$PSScriptRoot\audit.txt"
    if($LASTEXITCODE){throw 'Render test failed'}
  }
}finally{Pop-Location}
