# 把「官方 FULL 包」和「本汉化」合成一个可以直接发网盘的 ZIP。
#
# 做三件事：
#   1. 解压官方 larp-*-FULL.zip 到临时目录
#   2. 把 zh-cn\ 整个放进 Larp\zh-cn\，并在 Larp\ 根目录写一份中文说明
#   3. 用 UTF-8 文件名重新打包成 larp-<版本>-windows-nvidia-zh-CN-FULL.zip
#
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File zh-cn\tools\package-zh.ps1 -ReleaseZip D:\larp-v1.1.9-windows-nvidia-FULL.zip
#   powershell ... -File zh-cn\tools\package-zh.ps1 -ReleaseZip ... -OutDir D:\out -KeepTemp

[CmdletBinding()]
param(
    # 官方 FULL 包（larp-vX.Y.Z-windows-nvidia-FULL.zip / -amd- / -linux-proton-）
    [Parameter(Mandatory = $true)]
    [string]$ReleaseZip,

    # 输出目录，默认是仓库上一级
    [string]$OutDir,

    # 输出文件名，默认按官方包名推导
    [string]$Name,

    # 保留临时解压目录（调试用）
    [switch]$KeepTemp
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$zhcn = Join-Path $repo 'zh-cn'

if (-not (Test-Path -LiteralPath $ReleaseZip)) {
    Write-Host ('找不到官方包：' + $ReleaseZip) -ForegroundColor Red
    exit 1
}
if (-not (Test-Path -LiteralPath (Join-Path $zhcn 'README.md'))) {
    Write-Host ('找不到汉化目录：' + $zhcn) -ForegroundColor Red
    exit 1
}
if (-not $OutDir) { $OutDir = Split-Path -Parent $repo }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$base = [IO.Path]::GetFileNameWithoutExtension($ReleaseZip)
if (-not $Name) {
    if ($base -match '^(larp-.+?)-(FULL|UPDATE)$') {
        $Name = $Matches[1] + '-zh-CN-' + $Matches[2] + '.zip'
    }
    else {
        $Name = $base + '-zh-CN.zip'
    }
}
$outZip = Join-Path $OutDir $Name

$temp = Join-Path ([IO.Path]::GetTempPath()) ('larp-zh-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
Write-Host ''
Write-Host '=== 1/4 解压官方包 ===' -ForegroundColor Cyan
Write-Host ('  ' + $ReleaseZip)
[IO.Compression.ZipFile]::ExtractToDirectory($ReleaseZip, $temp)

$larp = Join-Path $temp 'Larp'
if (-not (Test-Path -LiteralPath $larp)) {
    $candidates = Get-ChildItem -LiteralPath $temp -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'bin\larp.exe') }
    if ($candidates.Count -eq 1) { $larp = $candidates[0].FullName }
}
if (-not (Test-Path -LiteralPath (Join-Path $larp 'bin\larp.exe'))) {
    Write-Host '这个 ZIP 里找不到 bin\larp.exe —— 你下的是 UPDATE 包还是源码包？' -ForegroundColor Red
    Write-Host ('解压目录：' + $temp)
    exit 1
}
Write-Host ('  Larp 根目录：' + $larp) -ForegroundColor Green

Write-Host '=== 2/4 放入汉化 ===' -ForegroundColor Cyan
$dest = Join-Path $larp 'zh-cn'
if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Recurse -Force }
Copy-Item -LiteralPath $zhcn -Destination $dest -Recurse -Force
$copied = (Get-ChildItem -LiteralPath $dest -Recurse -File | Measure-Object).Count
Write-Host ('  已复制 ' + $copied + ' 个汉化文件 -> Larp\zh-cn\') -ForegroundColor Green

# 根目录放一份中文说明，用户解压第一眼就能看到（UTF-8 with BOM，老版记事本也不乱码）
$readme = @'
larp 简体中文整合包 —— 使用说明
============================================================
汉化 / 整合：A-FEI-      资源网盘：https://pan.gbtgame.me
上游项目：https://github.com/gamingwithhomie/larp   (GPL-3.0-or-later)

本包不含任何游戏文件，你需要自备游戏本体
（解包后含 game_scarlett_master.exe 的目录）。

快速开始（4 步）
------------------------------------------------------------
1) 解压到任意位置（建议 NVMe SSD），得到 Larp 文件夹。
2) 双击  Larp\zh-cn\launchers\1-选择游戏目录.cmd
   选中含 game_scarlett_master.exe 的游戏文件夹。
3) NVIDIA 显卡：双击 Larp\zh-cn\launchers\4-修复-NVIDIA着色器堆.cmd
   8 GB 显存选 1024，12 GB 及以上选 2048。
4) 双击 2-启动-系列X.cmd（16 GB 及以上显存）
   或   2-启动-系列S.cmd（8-12 GB 显存）。

第一次启动会编译着色器，顶部进度条到 100% 之前
键鼠和手柄会被锁住，这是正常现象，不要急着关。

界面本来就是中文
------------------------------------------------------------
F10 设置菜单、F9 性能面板、编译提示都内置简体中文
（上游自带，420/420 条全译）。中文 Windows 自动就是中文；
也可以在 F10 里切换，或用 --lang zh-CN / LARP_LANGUAGE=zh-CN。

中文文档
------------------------------------------------------------
Larp\zh-cn\README.md        总说明（安装、显存对应表、故障速查）
Larp\zh-cn\docs\            7 篇中文文档（安装/发行版/排错/操作/FAQ/环境变量）
Larp\zh-cn\AUTHOR.md        汉化作者与网盘信息

常见退出码
------------------------------------------------------------
-2005270523  设备移除 0x887A0005 -> 跑 4-修复-NVIDIA着色器堆，或改用系列S
-1073741819  AMD 着色器编译器崩溃 -> 换最新 larp.exe，删掉 Larp\cache
-1073740791  WaterTarget 无主机副本 -> Windows 图形设置里指定独显
-2147483645  缺 ttdb_graphics.ttpf 或分辨率不支持 -> 检查游戏文件完整性

反馈问题时用：Larp\bin\larp.exe zip-logs
（会自动抹掉 Windows 用户名，日志在 Larp\logs\ 里）

免责：本包与游戏开发商、发行商无关，未获授权或背书。请支持正版。
'@
[IO.File]::WriteAllText((Join-Path $larp '使用说明-简体中文.txt'), ($readme -replace "`r`n", "`n" -replace "`n", "`r`n"), (New-Object System.Text.UTF8Encoding($true)))
Write-Host '  已写入 Larp\使用说明-简体中文.txt' -ForegroundColor Green

Write-Host '=== 3/4 重新打包（UTF-8 文件名）===' -ForegroundColor Cyan
if (Test-Path -LiteralPath $outZip) { Remove-Item -LiteralPath $outZip -Force }
$zip = [IO.Compression.ZipFile]::Open($outZip, 'Create', [Text.Encoding]::UTF8)
try {
    $rootName = Split-Path -Leaf $larp
    foreach ($file in Get-ChildItem -LiteralPath $larp -Recurse -File) {
        $rel = $file.FullName.Substring($larp.Length + 1).Replace('\', '/')
        $entryName = $rootName + '/' + $rel
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entryName, [IO.Compression.CompressionLevel]::Optimal)
    }
}
finally {
    $zip.Dispose()
}

Write-Host '=== 4/4 校验 ===' -ForegroundColor Cyan
$hash = (Get-FileHash -LiteralPath $outZip -Algorithm SHA256).Hash
$sizeMb = [math]::Round((Get-Item -LiteralPath $outZip).Length / 1MB, 1)
Write-Host ''
Write-Host '打包完成：' -ForegroundColor Green
Write-Host ('  文件：' + $outZip)
Write-Host ('  大小：' + $sizeMb + ' MB')
Write-Host ('  SHA-256：' + $hash)
Write-Host ''
Write-Host '上传网盘时可以附上 SHA-256，方便用户核对：' -ForegroundColor Gray
Write-Host ('  Get-FileHash .\' + $Name + ' -Algorithm SHA256')

if (-not $KeepTemp) {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}
else {
    Write-Host ('  临时目录保留在：' + $temp) -ForegroundColor Gray
}
exit 0
