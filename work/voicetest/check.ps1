param([switch]$Device)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
Push-Location -LiteralPath $PSScriptRoot
try {
 Copy-Item -LiteralPath '..\voicecodec\SkyVoice.dll' -Destination . -Force
 & "$net\csc.exe" /nologo /langversion:5 /optimize+ /platform:x64 /codepage:65001 /out:VoiceCheck.exe /r:System.Web.Extensions.dll "/r:$net\WPF\WindowsBase.dll" ..\native\Voice.cs ..\native\LocalLines.cs ..\native\VoiceOutput.cs VoiceCheck.cs
 if($LASTEXITCODE){throw 'Voice test compile failed'}
 $options=@("$root\outputs\桌上浮游城")
 if($Device){$options+='--device'}
 & .\VoiceCheck.exe @options | Tee-Object -FilePath voice-result.txt
 if($LASTEXITCODE){throw 'Voice check failed'}
 & "$net\csc.exe" /nologo /langversion:5 /optimize+ /platform:x64 /codepage:65001 /out:QueueCheck.exe /r:System.Web.Extensions.dll "/r:$net\WPF\WindowsBase.dll" ..\native\Voice.cs ..\native\LocalLines.cs output\QueueCheck.cs
 if($LASTEXITCODE){throw 'Queue test compile failed'}
 & .\QueueCheck.exe $options[0]
 if($LASTEXITCODE){throw 'Queue test failed'}
 if($Device){
  & "$net\csc.exe" /nologo /langversion:5 /optimize+ /platform:x64 /codepage:65001 /out:output\SilentCheck.exe ..\native\VoiceOutput.cs output\SilentCheck.cs
  if($LASTEXITCODE){throw 'Device test compile failed'}
  & .\output\SilentCheck.exe
  if($LASTEXITCODE){throw 'Output check failed'}
 }
}finally{Pop-Location}
