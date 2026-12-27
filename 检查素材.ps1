#requires -Version 5.1
# 只读检查。默认查看脚本所在目录，自动化可使用 -Root <本地目录> -NoPause。
param([string]$Root = $PSScriptRoot, [switch]$NoPause)
$ErrorActionPreference = 'Stop'

function Test-LocalFile([string]$Path) {
    $file = [IO.FileInfo]::new($Path)
    return $file.Exists -and !($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -and $file.Length -gt 0
}

function Test-LocalFolder([string]$Path) {
    $dir = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $dir) {
        if (!$dir.Exists -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
        $dir = $dir.Parent
    }
    return $true
}

function Read-LocalJson([string]$Path, [int]$Limit = 4MB) {
    if (!(Test-LocalFile $Path) -or [IO.FileInfo]::new($Path).Length -gt $Limit) {
        throw "文件缺失、为空或超出大小限制 $Path"
    }
    $raw = [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8)
    if ($PSVersionTable.PSEdition -eq 'Desktop') {
        $json = [System.Web.Script.Serialization.JavaScriptSerializer]::new()
        $json.MaxJsonLength = $Limit
        $json.RecursionLimit = 48
        return ,$json.DeserializeObject($raw)
    }
    return ,(ConvertFrom-Json -InputObject $raw -AsHashtable -NoEnumerate)
}

function Find-Atlas([IO.DirectoryInfo]$Directory) {
    foreach ($file in $Directory.EnumerateFiles('*.atlas')) {
        if (!($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $file }
    }
    foreach ($sub in $Directory.EnumerateDirectories()) {
        if (!($sub.Attributes -band [IO.FileAttributes]::ReparsePoint)) { Find-Atlas $sub }
    }
}

function Get-RigProblem([IO.FileInfo]$Atlas) {
    $side = $Atlas.BaseName + '_side.bytes'
    if (!(Test-LocalFile ([IO.Path]::Combine($Atlas.DirectoryName, $side)))) { return "缺少或为空 $side" }
    try {
        $page = ''
        foreach ($line in [IO.File]::ReadLines($Atlas.FullName)) {
            if ($line.Trim()) { $page = $line.Trim(); break }
        }
        if (!$page -or $page.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0) {
            return "请检查 $($Atlas.Name) 首个贴图文件名"
        }
        if (!(Test-LocalFile ([IO.Path]::Combine($Atlas.DirectoryName, $page)))) { return "缺少或为空 $page" }
    } catch { return "无法读取 $($Atlas.Name)" }
}

function Show-DialogueCount {
    $matched = @{}
    $invalid = 0
    foreach ($folder in '台词','gtwiki\data','gtlibrary\gtwiki\data') {
        $dir = [IO.Path]::Combine($Root, $folder)
        if (!(Test-LocalFolder $dir)) { continue }
        foreach ($path in [IO.Directory]::EnumerateFiles($dir, '*.json')) {
            try {
                $doc = Read-LocalJson $path
                $id = [string]$doc.id
                $stem = [IO.Path]::GetFileNameWithoutExtension($path)
                if ($heroes.ContainsKey($id) -and ($stem -eq $id -or $stem -match '^\d+$') -and
                    ($doc.lines -or $doc.voiceLines)) { $matched[$id] = $true }
            } catch { $invalid++ }
        }
    }
    Write-Host "  台词    在台词或图鉴 JSON 中匹配到 $($matched.Count) 位角色（按 id 统计）"
    if ($invalid) { Write-Host "          已跳过 $invalid 个无法读取的 JSON 文件" }
}

function Show-VoiceCount {
    $dir = [IO.Path]::Combine($Root, '角色语音')
    $index = [IO.Path]::Combine($dir, 'voices-manifest.json')
    if (!(Test-LocalFolder $dir) -or !(Test-LocalFile $index)) {
        Write-Host '  语音    未找到 角色语音\voices-manifest.json，可仅用字幕'
        return
    }
    $actors = Read-LocalJson $index 16MB
    $found = @{cn = 0; ja = 0; en = 0}
    $folders = @{}
    $missing = 0
    foreach ($id in $actors.Keys) {
        $actor = $actors[$id]
        if ($actor.id -cne $id -or !$heroes.ContainsKey($id) -or !$actor.languages) { continue }
        foreach ($lang in 'cn','ja','en') {
            foreach ($clip in $actor.languages[$lang]) {
                $name = [string]$clip.name
                $relative = [string]$clip.file
                if ($name -cnotmatch '\A[0-9][A-Za-z0-9_]{0,127}\z' -or
                    $clip.bytes -lt 32 -or $clip.bytes -gt 8MB -or $clip.duration -le 0 -or $clip.duration -gt 60 -or
                    $clip.channels -notin 1,2 -or $clip.sampleRate -lt 8000 -or $clip.sampleRate -gt 96000) { continue }
                if ($id -ceq 'princess') {
                    if ($lang -ne 'en' -or $relative -cne "其他_小公主/little_princess/$name.ogg") { continue }
                } else {
                    $parts = $relative.Split('/')
                    if ($parts.Length -ne 4 -or $parts[0] -cne $lang -or $parts[1] -notin '2星','3星' -or
                        !$parts[2].StartsWith($id + '_', [StringComparison]::Ordinal) -or
                        $parts[2].IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
                        $parts[3] -cne "$name.flac") { continue }
                }
                $file = [IO.FileInfo]::new([IO.Path]::Combine($dir, $relative))
                $parent = $file.DirectoryName
                if (!$folders.ContainsKey($parent)) { $folders[$parent] = Test-LocalFolder $parent }
                if ($folders[$parent] -and $file.Exists -and $file.Length -eq $clip.bytes -and
                    !($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $found[$lang]++ }
                else { $missing++ }
            }
        }
    }
    Write-Host "  语音    中文 $($found.cn) 段，日语 $($found.ja) 段，英语 $($found.en) 段"
    if ($missing) { Write-Host "          有 $missing 段缺失或大小不符" }
}

function Invoke-ResourceCheck {
    Write-Host "桌上浮游城 · 本地文件检查"
    Write-Host $Root
    if (!$Root -or $Root -notmatch '^[A-Za-z]:\\' -or
        [IO.DriveInfo]::new($Root.Substring(0, 3)).DriveType -eq 'Network' -or !(Test-LocalFolder $Root)) {
        throw '请用 -Root 指定已解压的本地桌宠目录，避开网络盘和目录链接。'
    }
    $ok = $true
    $release = [Microsoft.Win32.Registry]::GetValue('HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full','Release',0)
    if (![Environment]::Is64BitOperatingSystem -or $release -lt 528040) {
        Write-Host '  需要 64 位 Windows 和 .NET Framework 4.8 或更高版本'
        $ok = $false
    } else { Write-Host '  环境    64 位 Windows，.NET Framework 4.8 或更高版本' }
    if ($PSVersionTable.PSEdition -eq 'Desktop') { Add-Type -AssemblyName System.Web.Extensions }
    foreach ($name in '桌上浮游城.exe','spine-csharp.dll') {
        if (!(Test-LocalFile ([IO.Path]::Combine($Root, $name)))) {
            Write-Host "  缺少    $name，请完整解压 Windows 发布包"
            $ok = $false
        }
    }
    $assets = [IO.Path]::Combine($Root, '角色素材')
    $manifest = [IO.Path]::Combine($assets, 'manifest.json')
    if (!(Test-LocalFolder $assets) -or !(Test-LocalFile $manifest)) {
        Write-Host "  缺少    $manifest"
        Write-Host '  请把自备的「角色素材」文件夹放到「桌上浮游城.exe」旁，清单放在文件夹第一层。'
        Write-Host '  每个角色需有同目录的 <assetName>.atlas、<assetName>_side.bytes 和图集指定的贴图。'
        return 1
    }
    try { $catalog = Read-LocalJson $manifest 2MB }
    catch { throw '无法读取 角色素材\manifest.json，请检查 UTF-8 编码、JSON 格式和文件大小。' }
    if ($catalog -isnot [array] -or !$catalog.Length) { throw '角色素材\manifest.json 应为非空 JSON 数组。' }
    $heroes = @{}
    $base = @{}
    $outfitDir = [IO.Path]::Combine($assets, '造型与时装') + '\'
    $outfits = 0
    $outfitTotal = 0
    foreach ($atlas in (Find-Atlas ([IO.DirectoryInfo]::new($assets)))) {
        if ($atlas.FullName.StartsWith($outfitDir, [StringComparison]::OrdinalIgnoreCase)) {
            $outfitTotal++
            if (!(Get-RigProblem $atlas)) { $outfits++ }
        } elseif (!$base.ContainsKey($atlas.BaseName)) { $base[$atlas.BaseName] = $atlas }
    }
    $errors = 0
    foreach ($item in $catalog) {
        $id = [string]$item.id
        $key = [string]$item.assetName
        $heroes[$id] = $true
        if (!$id -or !$key) { $reason = '清单条目缺少 id 或 assetName' }
        elseif (!$base.ContainsKey($key)) { $reason = "未找到 $key.atlas" }
        else { $reason = Get-RigProblem $base[$key] }
        if ($reason) {
            $errors++
            if ($errors -le 5) { Write-Host "  待补    $id  $reason" }
        }
    }
    Write-Host "  角色    清单共 $($catalog.Length) 项，基础 Spine 文件齐全 $($catalog.Length - $errors) 项"
    if ($errors) {
        Write-Host "          请补全 $errors 项，或从清单移除没有对应文件的条目。"
        $ok = $false
    }
    Write-Host '可选内容'
    Write-Host "  造型    造型与时装目录下，配套文件齐全的图集共 $outfits / $outfitTotal 套"
    try { Show-DialogueCount } catch { Write-Host '  台词    无法检查，请确认台词或图鉴目录可读' }
    try { Show-VoiceCount } catch { Write-Host '  语音    无法读取语音清单，请检查 JSON 和音频路径' }
    if (!(Test-LocalFile ([IO.Path]::Combine($Root, 'SkyVoice.dll')))) {
        Write-Host '  缺少 SkyVoice.dll，语音无法播放。'
    }
    Write-Host '仅检查本地文件结构和语音大小，不解码素材，也不启动桌宠。'
    if (!$ok) { return 1 }
    Write-Host '必需文件检查通过。'
    return 0
}

try {
    $Root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Root)
    $result = Invoke-ResourceCheck
} catch {
    Write-Host "检查中止。$($_.Exception.Message)"
    $result = 1
}
if (!$NoPause) { [void](Read-Host '按回车键关闭') }
exit $result
