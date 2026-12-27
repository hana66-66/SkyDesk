param([switch]$Verify)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $version='1.0.4402.50'
    $expected='CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
    $csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if(-not (Test-Path -LiteralPath 'webview2.nupkg')){
        $uri="https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
        Invoke-WebRequest -Uri $uri -UseBasicParsing -OutFile 'webview2.nupkg'
    }
    if((Get-FileHash -Algorithm SHA256 -LiteralPath 'webview2.nupkg').Hash -ne $expected){throw 'Microsoft.Web.WebView2 package checksum mismatch'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[System.IO.Compression.ZipFile]::OpenRead("$pwd\webview2.nupkg")
    try {
        New-Item -ItemType Directory -Path 'release','test' -Force | Out-Null
        foreach($entryName in @('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.WinForms.dll','runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt','NOTICE.txt')){
            $entry=$archive.GetEntry($entryName)
            $file=$entry.Name
            if($file.EndsWith('.txt')){ $file="WebView2-$file" }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry,"$pwd\release\$file",$true)
            if($Verify){ Copy-Item -LiteralPath "release\$file" -Destination "test\$file" -Force }
        }
    }finally{$archive.Dispose()}
    & $csc /nologo /codepage:65001 /target:exe /r:System.Drawing.dll /out:test\CreateIcon.exe Icon.cs
    if($LASTEXITCODE -ne 0){throw 'Could not compile icon tool'}
    & .\test\CreateIcon.exe
    if($LASTEXITCODE -ne 0){throw 'Could not create app icon'}
    $ccArgs=@('/nologo','/codepage:65001','/optimize+','/platform:x64','/win32manifest:Library.manifest','/win32icon:Library.ico',
              '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:release\Microsoft.Web.WebView2.WinForms.dll','/r:release\Microsoft.Web.WebView2.Core.dll')
    & $csc @ccArgs /target:winexe '/out:release\坎公资源库.exe' Library.cs
    if($LASTEXITCODE -ne 0){throw 'Client build failed'}
    if($Verify) {
        & $csc @ccArgs /target:exe /define:VERIFY /out:test\Verify.exe Library.cs
        if($LASTEXITCODE -ne 0){throw 'Test build failed'}
        Push-Location -LiteralPath 'test'
        try {
            & .\Verify.exe
            if($LASTEXITCODE -ne 0){throw 'Test invocation failed'}
        } finally { Pop-Location }
    }
}finally{Pop-Location}
