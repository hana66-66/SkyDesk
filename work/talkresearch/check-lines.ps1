$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  $csc = Join-Path $env:Windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  & $csc /nologo /langversion:5 /nowarn:0649 /optimize+ /codepage:65001 /target:exe /out:CheckAtlasLines.exe /r:System.Web.Extensions.dll ..\native\LocalLines.cs CheckAtlasLines.cs
  if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }
  $root = (Get-ChildItem -LiteralPath '..\..\outputs' -Directory | Where-Object {Test-Path -LiteralPath (Join-Path $_.FullName 'gtwiki\data\362.json')} | Select-Object -First 1).FullName
  if (-not $root) { throw 'No local wiki directory found' }
  & .\CheckAtlasLines.exe $root | Tee-Object -FilePath 'coverage.txt'
  if ($LASTEXITCODE -ne 0) { throw 'Test failed' }
} finally { Pop-Location }
