# 编译「GTA6 中文启动器」——单个独立 exe，用 Windows 自带的 .NET Framework 4.8 编译器。
#
# 为什么用系统自带的 csc.exe：不装 SDK、不装运行时、不用 PyInstaller，
# Windows 10/11 出厂就带 .NET Framework 4.8，编出来的 exe 只有几十 KB，双击即开。
#
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\launcher\build.ps1
#   powershell ... -File tools\launcher\build.ps1 -OutDir "F:\Game\GTA 6"
#
# 产物：tools\launcher\bin\GTA6中文启动器.exe

[CmdletBinding()]
param(
    # 编译后额外复制到这个目录（例如游戏目录）
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $here)
$source = Join-Path $here 'Launcher.cs'
$fontSource = Join-Path $here 'Font5x9.cs'
$updaterSource = Join-Path $here 'Updater.cs'
$tracksSource = Join-Path $here 'Tracks.cs'
$icon = Join-Path $here 'app.ico'
$qr = Join-Path $repo 'zh-cn\assets\gbtgame-qr.png'
$out = Join-Path $here 'bin\GTA6中文启动器.exe'

foreach ($path in @($source, $fontSource, $updaterSource, $tracksSource, $icon, $qr)) {
    if (-not (Test-Path -LiteralPath $path)) {
        Write-Host ('缺少文件：' + $path) -ForegroundColor Red
        exit 1
    }
}

$csc = $null
foreach ($candidate in @(
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'))) {
    if (Test-Path -LiteralPath $candidate) { $csc = $candidate; break }
}
if (-not $csc) {
    Write-Host '找不到 C# 编译器 csc.exe（需要 .NET Framework 4.x，Windows 10/11 自带）。' -ForegroundColor Red
    exit 1
}

New-Item -ItemType Directory -Force -Path (Split-Path -Parent $out) | Out-Null
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Force }

# 源码必须是 UTF-8 with BOM + CRLF，否则 csc 会按系统代码页读中文，编出来的界面全是乱码。
# 编辑器经常悄悄去掉 BOM，所以每次编译前强制修一次。
$bytes = [IO.File]::ReadAllBytes($source)
$hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
$text = (New-Object System.Text.UTF8Encoding($false)).GetString($bytes)
if ($hasBom) { $text = $text.TrimStart([char]0xFEFF) }
$normalized = ($text -replace "`r`n", "`n") -replace "`n", "`r`n"
if (-not $hasBom -or $normalized -ne $text) {
    [IO.File]::WriteAllText($source, $normalized, (New-Object System.Text.UTF8Encoding($true)))
    Write-Host '已把 Launcher.cs 规范为 UTF-8 with BOM + CRLF。' -ForegroundColor Yellow
}

$fontBytes = [IO.File]::ReadAllBytes($fontSource)
$fontText = (New-Object System.Text.UTF8Encoding($false)).GetString($fontBytes)
$fontBom = ($fontBytes.Length -ge 3 -and $fontBytes[0] -eq 0xEF)
if ($fontBom) { $fontText = $fontText.TrimStart([char]0xFEFF) }
[IO.File]::WriteAllText($fontSource, $fontText, (New-Object System.Text.UTF8Encoding($true)))

$updaterBytes = [IO.File]::ReadAllBytes($updaterSource)
$updaterText = (New-Object System.Text.UTF8Encoding($false)).GetString($updaterBytes)
$updaterBom = ($updaterBytes.Length -ge 3 -and $updaterBytes[0] -eq 0xEF)
if ($updaterBom) { $updaterText = $updaterText.TrimStart([char]0xFEFF) }
$updaterText = ($updaterText -replace "`r`n", "`n") -replace "`n", "`r`n"
[IO.File]::WriteAllText($updaterSource, $updaterText, (New-Object System.Text.UTF8Encoding($true)))

$tracksBytes = [IO.File]::ReadAllBytes($tracksSource)
$tracksText = (New-Object System.Text.UTF8Encoding($false)).GetString($tracksBytes)
$tracksBom = ($tracksBytes.Length -ge 3 -and $tracksBytes[0] -eq 0xEF)
if ($tracksBom) { $tracksText = $tracksText.TrimStart([char]0xFEFF) }
$tracksText = ($tracksText -replace "`r`n", "`n") -replace "`n", "`r`n"
[IO.File]::WriteAllText($tracksSource, $tracksText, (New-Object System.Text.UTF8Encoding($true)))

Write-Host ('编译器：' + $csc) -ForegroundColor Gray
Write-Host ('源码  ：' + $source) -ForegroundColor Gray

$garage = Get-Item (Join-Path $here 'obj/GBTGarage.dll') -ErrorAction SilentlyContinue
$garageInputs = Get-Item (Join-Path $here 'garage/menu.rs'), (Join-Path $here 'garage/roster.rs'), (Join-Path $here 'garage/build.py')
if (-not $garage -or ($garageInputs | Where-Object LastWriteTimeUtc -gt $garage.LastWriteTimeUtc) -or -not (Test-Path (Join-Path $here 'obj/SDL3.dll'))) {
    & python (Join-Path $here 'garage/build.py')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/codepage:65001',
    ('/win32icon:' + $icon),
    ('/resource:' + $qr + ',GBTGameQr'),
    ('/out:' + $out),
    ('/resource:' + (Join-Path $here 'input/xbox.png') + ',Pad_xbox'),
    ('/resource:' + (Join-Path $here 'input/dualsense.png') + ',Pad_dualsense'),
    ('/resource:' + (Join-Path $here 'input/dualshock4.png') + ',Pad_dualshock4'),
    ('/resource:' + (Join-Path $here 'input/switch_pro.png') + ',Pad_switch_pro'),
    ('/resource:' + (Join-Path $here 'input/pad-layout.tsv') + ',PadLayout'),
    ('/resource:' + (Join-Path $here 'input/pad-license.txt') + ',PadLicense'),
    ('/resource:' + (Join-Path $here 'obj/SDL3.dll') + ',InputSDL'),
    ('/resource:' + (Join-Path $here 'obj/SDL-LICENSE.txt') + ',SDLLicense'),
    ('/resource:' + (Join-Path $here 'obj/GBTGarage.dll') + ',GaragePlugin'),
    ('/resource:' + (Join-Path $here 'garage/NOTICE.md') + ',GarageNotice'),
    ('/resource:' + (Join-Path $here 'obj/garage-source/LICENSE') + ',GarageLicense'),
    ('/resource:' + (Join-Path $here 'obj/menyoo-source/LICENSE') + ',GarageSdkLicense'),
    '/r:System.Core.dll',
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.IO.Compression.dll',
    '/r:System.IO.Compression.FileSystem.dll',
    '/r:System.Management.dll',
    '/r:System.Web.Extensions.dll',
    $source,
    $fontSource,
    $updaterSource,
    $tracksSource,
    (Join-Path $here 'LauncherPackages.cs'),
    (Join-Path $here 'input/InputProfile.cs'),
    (Join-Path $here 'input/PadDevice.cs'),
    (Join-Path $here 'input/InputDiagram.cs'),
    (Join-Path $here 'input/BindingEditor.cs'),
    (Join-Path $here 'garage/GarageAddon.cs')
)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    Write-Host '编译失败。' -ForegroundColor Red
    exit $LASTEXITCODE
}

$info = Get-Item -LiteralPath $out
$version = (Get-Item -LiteralPath $out).VersionInfo
Write-Host ''
Write-Host '编译成功：' -ForegroundColor Green
Write-Host ('  文件    ：' + $out)
Write-Host ('  大小    ：' + [math]::Round($info.Length / 1KB, 1) + ' KB')
Write-Host ('  产品名  ：' + $version.ProductName)
Write-Host ('  公司    ：' + $version.CompanyName)
Write-Host ('  说明    ：' + $version.FileDescription)
Write-Host ('  SHA-256 ：' + (Get-FileHash -LiteralPath $out -Algorithm SHA256).Hash)

if ($OutDir) {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $dest = Join-Path $OutDir (Split-Path -Leaf $out)
    Copy-Item -LiteralPath $out -Destination $dest -Force
    Write-Host ('  已复制到：' + $dest) -ForegroundColor Green
}

exit 0
