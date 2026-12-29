param(
    [string]$CscPath = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
    [string]$Source = (Join-Path $PSScriptRoot 'src\HrotRadar.cs'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'bin')
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $CscPath)) { throw "找不到 csc.exe：$CscPath" }
if (-not (Test-Path -LiteralPath $Source)) { throw "找不到源文件：$Source" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# 旧版 csc 对含空格和中文的路径有时解析异常，先复制到无空格临时目录编译
$work = Join-Path $env:TEMP 'HrotRadarBuild'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$srcCopy = Join-Path $work 'HrotRadar.cs'
$outExe = Join-Path $work 'HrotRadar.exe'
Copy-Item -LiteralPath $Source -Destination $srcCopy -Force

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    '/codepage:65001',
    "/out:$outExe",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    $srcCopy
)

& $CscPath @argsList
if ($LASTEXITCODE -ne 0) { throw "编译失败（csc exit $LASTEXITCODE）" }
Copy-Item -LiteralPath $outExe -Destination (Join-Path $OutDir 'HrotRadar.exe') -Force

$ini = Join-Path $OutDir 'HrotRadar.ini'
if (-not (Test-Path -LiteralPath $ini)) {
    @'
; HROT 雷达 Mod 配置文件（UTF-8）
[Radar]
; 标记最大距离（游戏坐标单位，约等于米）
Range=30
; 水平视场角（度），用于把目标方向换算到屏幕 x
Fov=90
; 同屏最多显示多少个标记（按距离从近到远取）
MaxMarkers=14
; 开关覆盖层的按键（F8 或 0x77 十六进制写法）
ToggleKey=F8
; 切换“仅最近目标”的按键
ModeKey=F9
; 标记文字是否带距离数值
ShowDistance=1
'@ | Set-Content -LiteralPath $ini -Encoding UTF8
}
Write-Host "已编译： $(Join-Path $OutDir 'HrotRadar.exe')"