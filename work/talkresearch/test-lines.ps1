$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  $csc = Join-Path $env:Windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  & $csc /nologo /langversion:5 /optimize+ /codepage:65001 /target:exe /out:LocalLinesTest.exe /r:System.Web.Extensions.dll ..\native\LocalLines.cs LocalLinesTest.cs
  if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }
  & .\LocalLinesTest.exe
  if ($LASTEXITCODE -ne 0) { throw 'Test failed' }
} finally { Pop-Location }
