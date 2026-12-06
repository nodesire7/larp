# larp 简体中文启动器（汉化：A-FEI- / GBTGame 网盘 pan.gbtgame.me）
#
# 这个脚本只做三件事：中文引导、启动前检查、把参数交给上游自己的 bin\launch.ps1。
# 真正的启动逻辑（环境变量、参数、日志）始终用上游文件，因此上游更新后不会失效。
#
# 由同目录的 5 个 .cmd 调用：
#   1-选择游戏目录.cmd        -> -Action select
#   2-启动-系列X.cmd          -> -Action play-x
#   2-启动-系列S.cmd          -> -Action play-s
#   3-可选-Defender白名单.cmd -> -Action defender
#   4-修复-NVIDIA着色器堆.cmd -> -Action nv-heap
#
# 本文件必须保存为 UTF-8 with BOM + CRLF，否则 Windows PowerShell 5.1 会把中文读成乱码。

[CmdletBinding()]
param(
    [ValidateSet('select', 'play-x', 'play-s', 'defender', 'nv-heap', 'help')]
    [string]$Action = 'help',

    # 跳过交互，直接指定游戏目录（供脚本调用 / 自检使用）
    [string]$GameDir,

    # 着色器堆 MiB：1024 或 2048
    [int]$Mb = 0,

    [switch]$Intro,
    [switch]$SeriesS
)

$ErrorActionPreference = 'Stop'

# 控制台按 chcp 65001 走，这样中文才能正常显示。
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { }

$NETDISK = 'https://pan.gbtgame.me'
$AUTHOR = 'A-FEI-'

function Write-Rule {
    Write-Host '====================================================================' -ForegroundColor DarkCyan
}

function Write-Banner([string]$Title) {
    Write-Host ''
    Write-Rule
    Write-Host ("  " + $Title) -ForegroundColor White
    Write-Host ('  汉化 / 整合：' + $AUTHOR + '    |    网盘：pan.gbtgame.me') -ForegroundColor DarkGray
    Write-Rule
    Write-Host ''
}

function Write-Step([string]$Text) { Write-Host ('  ' + $Text) -ForegroundColor Gray }

function Write-Ok([string]$Text) { Write-Host ('  [完成] ' + $Text) -ForegroundColor Green }

function Write-Warn([string]$Text) { Write-Host ('  [注意] ' + $Text) -ForegroundColor Yellow }

function Write-Fail([string]$Text) { Write-Host ('  [错误] ' + $Text) -ForegroundColor Red }

# 从本脚本所在目录向上找带 bin\larp.exe 的 Larp 根目录。
function Resolve-LarpRoot {
    $dir = $PSScriptRoot
    for ($i = 0; $i -lt 4; $i++) {
        if (-not $dir) { break }
        if (Test-Path -LiteralPath (Join-Path $dir 'bin\larp.exe')) { return $dir }
        $parent = Split-Path -Parent $dir
        if (-not $parent -or $parent -eq $dir) { break }
        $dir = $parent
    }
    return $null
}

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($id)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# 以管理员身份重新打开本脚本（只在需要改驱动设置 / Defender 时用）。
function Invoke-ElevatedSelf([string]$ExtraArgs) {
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Action {1}' -f $PSCommandPath, $ExtraArgs
    Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $argLine -Wait
}

function Get-GameDirFromFile([string]$Root) {
    $file = Join-Path $Root 'game-dir.txt'
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    $line = (Get-Content -LiteralPath $file -TotalCount 1)
    if ($null -eq $line) { return $null }
    $line = $line.Trim().Trim('"')
    if (-not $line) { return $null }
    return $line
}

function Test-GameDir([string]$Path) {
    if (-not $Path) { return $false }
    return (Test-Path -LiteralPath (Join-Path $Path 'game_scarlett_master.exe'))
}

# 读出 options.ini 里的帧率与流式预算，仅用于中文摘要显示；解析失败不拦截启动。
function Get-OptionsSummary([string]$Root) {
    $summary = [ordered]@{ frame_rate = '60'; stream_budget = 'default' }
    $ini = Join-Path $Root 'options.ini'
    if (Test-Path -LiteralPath $ini) {
        foreach ($line in Get-Content -LiteralPath $ini) {
            $text = ($line -replace '[;#].*$', '').Trim()
            if (-not $text) { continue }
            $parts = $text -split '=', 2
            if ($parts.Count -lt 2) { continue }
            $key = $parts[0].Trim().ToLowerInvariant()
            $value = $parts[1].Trim().ToLowerInvariant()
            if ($summary.Contains($key)) { $summary[$key] = $value }
        }
    }
    return $summary
}

function Get-ExitHint([int]$Code) {
    if ($Code -eq 0) { return '游戏已正常退出。' }
    $hex = ([uint32]([int64]$Code -band 0xFFFFFFFFL)).ToString('X8')
    switch ($hex) {
        '887A0005' { return 'GPU 设备移除（0x887A0005）。先运行「4-修复-NVIDIA着色器堆.cmd」把着色器堆设为 2048（8G 显存用 1024），再用「2-启动-系列S」并把 options.ini 的 stream_budget 改成 2000 左右。' }
        'C0000005' { return '访问冲突（0xC0000005）。AMD 显卡常见于 amdxc64 着色器编译器崩溃：换成最新版 larp.exe，并删除整个 Larp\cache 文件夹后重新启动。' }
        'C0000904' { return '栈溢出（0xC0000904）。多为内存/显存不足，降低分辨率或用「2-启动-系列S」。' }
        '80000003' { return '断点/资源缺失（0x80000003）。检查游戏文件是否完整，特别是 data\ttdb\graphics\ttdb_graphics.ttpf（34,411,776 字节）；也可能是分辨率不被支持。' }
        'C0000409' { return '栈缓冲溢出（0xC0000409）。先删 Larp\cache 再试，并确认显卡驱动为最新。' }
    }
    return '异常退出。可在 Larp\logs\play.log 里查看原因，或运行 bin\larp.exe zip-logs 打包日志后反馈。'
}

function Show-Help {
    Write-Host '用法：'
    Write-Host '  1-选择游戏目录.cmd           设置游戏文件夹（含 game_scarlett_master.exe）'
    Write-Host '  2-启动-系列X.cmd            以 Xbox Series X 启动（16 GB 及以上显存推荐）'
    Write-Host '  2-启动-系列S.cmd            以 Xbox Series S 启动（8-12 GB 显存推荐）'
    Write-Host '  3-可选-Defender白名单.cmd   把着色器缓存目录加入 Windows Defender 排除项'
    Write-Host '  4-修复-NVIDIA着色器堆.cmd   修改 NVIDIA 着色器堆大小，修复 0x887A0005'
    Write-Host ''
    Write-Host ('文档与网盘：' + $NETDISK)
}

# ---------------------------------------------------------------------------
# 第 1 步：选择游戏目录
# ---------------------------------------------------------------------------
function Invoke-Select([string]$Root) {
    Write-Banner '第 1 步：选择游戏目录'
    Write-Step '请选择包含 game_scarlett_master.exe 的文件夹（游戏本体解压后的目录）。'
    Write-Step '提示：整个 Larp 文件夹可以放在任何位置，但不要放进游戏目录里面。'
    Write-Host ''

    $current = Get-GameDirFromFile $Root
    if ($current) {
        if (Test-GameDir $current) { Write-Ok ('当前已设置：' + $current) }
        else { Write-Warn ('当前设置已失效：' + $current) }
    }

    $selected = $GameDir
    if (-not $selected) {
        Write-Host '  按回车会弹出文件夹选择窗口；也可以直接把路径粘贴到下面。' -ForegroundColor Gray
        $typed = Read-Host '  游戏文件夹路径'
        if ($typed) {
            $selected = $typed
        }
        else {
            $selected = Show-FolderPicker
            if (-not $selected) {
                Write-Warn '已取消，没有任何改动。'
                return 2
            }
        }
    }

    $selected = $selected.Trim().Trim('"').TrimEnd('\')
    if (-not (Test-Path -LiteralPath $selected)) {
        Write-Fail ('这个路径不存在：' + $selected)
        return 2
    }
    if (-not (Test-GameDir $selected)) {
        Write-Fail ('这个文件夹里没有 game_scarlett_master.exe：' + $selected)
        Write-Step '请选择游戏本体的根目录（不是 Larp 文件夹，也不是 bin 文件夹）。'
        return 2
    }

    $resolved = (Resolve-Path -LiteralPath $selected).Path
    $file = Join-Path $Root 'game-dir.txt'
    [IO.File]::WriteAllText($file, $resolved + "`r`n", (New-Object System.Text.UTF8Encoding($false)))

    Write-Host ''
    Write-Ok ('游戏目录已保存：' + $resolved)
    Write-Step ('配置写入：' + $file)
    Write-Host ''
    Write-Step '下一步：双击「2-启动-系列X.cmd」或「2-启动-系列S.cmd」开始游戏。'
    return 0
}

function Show-FolderPicker {
    $command = @'
Add-Type -AssemblyName System.Windows.Forms
$dlg = New-Object System.Windows.Forms.FolderBrowserDialog
$dlg.Description = "请选择包含 game_scarlett_master.exe 的游戏文件夹"
$dlg.ShowNewFolderButton = $false
if ($dlg.ShowDialog() -eq "OK") { $dlg.SelectedPath } else { "" }
'@
    try {
        return (& powershell.exe -NoProfile -ExecutionPolicy Bypass -Sta -Command $command 2>$null)
    }
    catch {
        return $null
    }
}

# ---------------------------------------------------------------------------
# 第 2 步：启动游戏
# ---------------------------------------------------------------------------
function Invoke-Play([string]$Root, [bool]$AsSeriesS) {
    $title = '以 Xbox Series S 启动（8-12 GB 显存推荐）'
    if (-not $AsSeriesS) { $title = '以 Xbox Series X 启动（16 GB 及以上显存推荐）' }
    Write-Banner $title

    $gameDir = Get-GameDirFromFile $Root
    if (-not $gameDir) {
        Write-Fail '还没有设置游戏目录。'
        Write-Step '请先双击「1-选择游戏目录.cmd」，再回到这里启动。'
        return 2
    }
    if (-not (Test-GameDir $gameDir)) {
        Write-Fail ('game-dir.txt 指向的目录里找不到 game_scarlett_master.exe：' + $gameDir)
        Write-Step '游戏可能被移动或删除了，请重新运行「1-选择游戏目录.cmd」。'
        return 2
    }

    $options = Get-OptionsSummary $Root
    Write-Step ('游戏目录：' + $gameDir)
    Write-Step ('主机模拟：Xbox Series ' + $(if ($AsSeriesS) { 'S' } else { 'X' }))
    Write-Step ('帧率上限：' + $options.frame_rate + '   流式加载预算：' + $options.stream_budget)
    Write-Step ('日志文件：' + (Join-Path $Root 'logs\play.log'))

    if ($options.stream_budget -eq 'default') {
        Write-Host ''
        Write-Warn '首次启动会编译着色器，画面顶部出现编译进度条后请耐心等待到 100%，其间键鼠和手柄会被锁定，这是正常现象。'
    }

    $launchArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Root 'bin\launch.ps1'))
    if ($AsSeriesS -or $SeriesS) { $launchArgs += '-SeriesS' }
    if ($Intro) { $launchArgs += '-Intro' }

    Write-Host ''
    Write-Rule
    Write-Host '  启动中……下面几行是上游启动脚本的英文输出（游戏路径 / options.ini / 日志位置），属正常现象。' -ForegroundColor DarkGray
    Write-Rule
    Write-Host ''

    & powershell.exe @launchArgs
    $code = $LASTEXITCODE

    Write-Host ''
    Write-Rule
    if ($code -eq 0) {
        Write-Host ('  退出码：0') -ForegroundColor Green
    }
    else {
        Write-Host ('  退出码：' + $code) -ForegroundColor Yellow
    }
    Write-Host ('  ' + (Get-ExitHint $code)) -ForegroundColor Gray
    Write-Rule
    return $code
}

# ---------------------------------------------------------------------------
# 可选：Defender 排除项
# ---------------------------------------------------------------------------
function Invoke-Defender([string]$Root) {
    Write-Banner '可选：把着色器缓存目录加入 Windows Defender 排除项'

    if (-not (Test-Admin)) {
        Write-Warn '这一步需要管理员权限，正在请求提权……'
        Invoke-ElevatedSelf 'defender'
        return 0
    }

    $pipelines = Join-Path $Root 'cache\pipelines'
    if ($env:LARP_PIPELINE_CACHE_DIR) { $pipelines = $env:LARP_PIPELINE_CACHE_DIR }

    Write-Step ('目录：' + $pipelines)
    Write-Host ''
    Write-Step '首次启动会在这里写入约 7.5 万个小文件（2.5 GB），Defender 实时保护会逐个扫描。'
    Write-Step '实测 6 核机器上首次编译因此多占约 4.5% 的 CPU 时间。只排除这一个文件夹，里面是编译后的着色器数据。'
    Write-Host ''
    Write-Host '    [1] 添加排除项'
    Write-Host '    [2] 移除排除项'
    Write-Host '    [3] 取消'
    Write-Host ''
    $choice = Read-Host '  请输入 1、2 或 3'
    if ($choice -eq '1') {
        Add-MpPreference -ExclusionPath $pipelines
        Write-Ok '已添加排除项。'
    }
    elseif ($choice -eq '2') {
        Remove-MpPreference -ExclusionPath $pipelines
        Write-Ok '已移除排除项。'
    }
    else {
        Write-Warn '已取消。'
    }
    return 0
}

# ---------------------------------------------------------------------------
# 可选：NVIDIA 着色器堆
# ---------------------------------------------------------------------------
function Invoke-NvHeap([string]$Root) {
    Write-Banner '修复 NVIDIA 着色器堆（0x887A0005 设备移除）'

    if (-not (Test-Admin)) {
        Write-Warn '这一步需要管理员权限，正在请求提权……'
        Invoke-ElevatedSelf 'nv-heap'
        return 0
    }

    $mb = $Mb
    if ($mb -ne 1024 -and $mb -ne 2048) {
        Write-Step '着色器堆是驱动给已编译着色器分配的内存。默认 512 MiB 时，游戏可能因设备移除而闪退。'
        Write-Host ''
        Write-Host '    [1] 1024 MiB —— 8 GB 显存的显卡'
        Write-Host '    [2] 2048 MiB —— 12 GB 及以上显存（推荐）'
        Write-Host '    [3] 取消'
        Write-Host ''
        $choice = Read-Host '  请输入 1、2 或 3'
        if ($choice -eq '1') { $mb = 1024 }
        elseif ($choice -eq '2') { $mb = 2048 }
        else {
            Write-Warn '已取消。'
            return 0
        }
    }

    Write-Host ''
    Write-Step ('正在设置着色器堆为 ' + $mb + ' MiB ……')
    & (Join-Path $Root 'bin\larp.exe') nv-profile --mb $mb
    $code = $LASTEXITCODE
    Write-Host ''
    if ($code -eq 0) {
        Write-Ok ('已请求 ' + $mb + ' MiB。改动会在游戏下次启动时生效；Windows 可能弹出管理员确认框。')
    }
    else {
        Write-Fail ('设置失败（退出码 ' + $code + '）。请确认是 NVIDIA 显卡且驱动为最新。')
    }
    return $code
}

# ---------------------------------------------------------------------------

$root = Resolve-LarpRoot
if (-not $root) {
    Write-Host ''
    Write-Fail '找不到 Larp 文件夹：本启动器需要和 bin\larp.exe 在同一个包里。'
    Write-Step '请把整个 Larp 文件夹完整解压后再运行，或把本文件放回 Larp\zh-cn\launchers\ 下。'
    exit 1
}

switch ($Action) {
    'select' { $code = Invoke-Select $root }
    'play-x' { $code = Invoke-Play $root $false }
    'play-s' { $code = Invoke-Play $root $true }
    'defender' { $code = Invoke-Defender $root }
    'nv-heap' { $code = Invoke-NvHeap $root }
    default { Show-Help; $code = 0 }
}

exit $code
