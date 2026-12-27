param([string]$Zig='zig.exe')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  # Rebuild the optional native component using Zig 0.13.0. Uses local, vendored headers.
  & $Zig cc -O2 -s -shared -target x86_64-windows-gnu SkyVoice.c -o SkyVoice.dll
  if($LASTEXITCODE) {throw 'Decoder build failed'}
  $source=[IO.File]::ReadAllText("$PSScriptRoot\miniaudio.h")
  $vorbis=[IO.File]::ReadAllText("$PSScriptRoot\stb_vorbis.c")
  $notice="SkyVoice — miniaudio 0.11.26 and stb_vorbis 1.22 from miniaudio 1.73 (PyPI)."+[Environment]::NewLine
  $notice+=$source.Substring($source.LastIndexOf("ALTERNATIVE 2 - MIT No Attribution"))+[Environment]::NewLine
  $notice+=$vorbis.Substring($vorbis.LastIndexOf("ALTERNATIVE A - MIT License")).Split(@("ALTERNATIVE B - Public Domain"),[StringSplitOptions]::None)[0]
  [IO.File]::WriteAllText("$PSScriptRoot\SkyVoice-NOTICE.txt",$notice,[Text.Encoding]::UTF8)
} finally {Pop-Location}
