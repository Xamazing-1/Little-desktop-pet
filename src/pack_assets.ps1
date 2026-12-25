# 小小桌宠 · 生成内置资源包 assets.pak
# 只收集运行时会用到的帧、字体、图标、对话框和说明；开发素材不进包。
# 产物：src\build\assets.pak，由 build_single.ps1 用 csc /resource 嵌进 exe。
# 这是自定义的只读包（XXPK1），比 ZIP 少一层运行时解析，读取更稳、启动更省内存。

param(
    [string]$Root = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
} else {
    $Root = (Resolve-Path $Root).Path
}

$src = Join-Path $Root "src"
$body = Join-Path $Root "assets\body_v1"
$outDir = Join-Path $src "build"
$pakPath = Join-Path $outDir "assets.pak"
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
Remove-Item $pakPath -Force -ErrorAction SilentlyContinue

$entries = New-Object System.Collections.Generic.List[object]
function Add-File([string]$file, [string]$entryName, [string]$category) {
    if (-not (Test-Path -LiteralPath $file)) { throw "缺少资源：$file" }
    $entries.Add([pscustomobject]@{ File = (Resolve-Path -LiteralPath $file).Path; Entry = $entryName; Category = $category }) | Out-Null
}

# 1) 主程序 FrameNames 真正会用的帧
$petSource = Get-Content (Join-Path $src "Pet.cs") -Raw -Encoding UTF8
$block = [regex]::Match($petSource, 'FrameNames[^=]*=\s*new string\[\]\s*\{(?<body>[\s\S]*?)\};').Groups['body'].Value
$wanted = [regex]::Matches($block, '"([a-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
foreach ($name in $wanted) { Add-File (Join-Path $body "$name.png") "body_v1/$name.png" "body" }

# 2) 坐下/站起序列与坐姿常态（按前缀收集）
foreach ($pattern in @("sit_*.png", "up_*.png", "sitidle*.png")) {
    Get-ChildItem $body -Filter $pattern -File | ForEach-Object {
        Add-File $_.FullName ("body_v1/" + $_.Name) "body"
    }
}
Add-File (Join-Path $body "frames.txt") "body_v1/frames.txt" "body"

# 3) 其它运行时素材
Add-File (Join-Path $Root "assets\ui\dialog_panel.png") "ui/dialog_panel.png" "ui"
Add-File (Join-Path $Root "assets\fx\puff.png") "fx/puff.png" "fx"
Add-File (Join-Path $Root "assets\fonts\zcool_kuaile.ttf") "fonts/zcool_kuaile.ttf" "fonts"
Add-File (Join-Path $Root "assets\fonts\OFL.txt") "fonts/OFL.txt" "fonts"
Add-File (Join-Path $Root "assets\tray.ico") "tray.ico" "root"
Add-File (Join-Path $Root "使用说明.txt") "使用说明.txt" "root"

# 4) 聊天表情包：目录里新增图片会自动进包
$stickerDir = Join-Path $Root "assets\stickers"
$stickers = @(Get-ChildItem -LiteralPath $stickerDir -Filter *.png | Sort-Object Name)
foreach ($st in $stickers) {
    Add-File $st.FullName ("stickers/" + $st.Name) "stickers"
}

# 5) 她的房间：页面、底图和两个室内立绘，运行时填进 WebView2
$roomDir = Join-Path $Root "assets\room"
Add-File (Join-Path $roomDir "room.html") "room/room.html" "room"
Add-File (Join-Path $roomDir "room.jpg") "room/room.jpg" "room"
Add-File (Join-Path $roomDir "pet_idle.png") "room/pet_idle.png" "room"
Add-File (Join-Path $roomDir "pet_sit.png") "room/pet_sit.png" "room"

# 6) QQ农场一键长草（微信版）：内嵌独立小工具 exe 与七个模板
# 运行时由 Pet.Farm.cs 解到本机缓存再执行，发布目录仍然只有一个 小小桌宠.exe
$farmDir = Join-Path $Root "assets\farm"
Add-File (Join-Path $farmDir "QQ农场一键长草.exe") "farm/QQ农场一键长草.exe" "farm"
# 直接按素材目录里的真实文件打包，新增模板不用再改这份清单
$farmTpls = @(Get-ChildItem -LiteralPath (Join-Path $farmDir "素材") -Filter *.png | Sort-Object Name)
foreach ($tpl in $farmTpls) {
    Add-File $tpl.FullName ("farm/素材/" + $tpl.Name) "farm"
}

$manifest = [ordered]@{
    name = "Xiaoxiao Desktop Pet runtime assets"
    version = 1
    format = "XXPK1"
    categories = @(
        @{ name = "body"; path = "body_v1"; count = @($entries | Where-Object { $_.Category -eq "body" }).Count },
        @{ name = "ui"; path = "ui"; count = 1 },
        @{ name = "fx"; path = "fx"; count = 1 },
        @{ name = "fonts"; path = "fonts"; count = 2 },
        @{ name = "root"; path = "."; count = 2 },
        @{ name = "stickers"; path = "stickers"; count = $stickers.Count },
        @{ name = "room"; path = "room"; count = 4 },
        @{ name = "farm"; path = "farm"; count = (1 + $farmTpls.Count) }
    )
}
$manifestPath = Join-Path $outDir "assets_manifest.json"
$manifest | ConvertTo-Json -Depth 5 | Set-Content -Path $manifestPath -Encoding UTF8
Add-File $manifestPath "manifest.json" "meta"

# 写 XXPK1：magic + 条目数 + 目录（名字、偏移、长度）+ 文件数据
$fs = [System.IO.File]::Open($pakPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::ReadWrite)
$bw = New-Object System.IO.BinaryWriter($fs)
$utf8 = New-Object System.Text.UTF8Encoding($false)
try {
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("XXPK1"))
    $bw.Write([int]$entries.Count)

    $index = New-Object System.Collections.Generic.List[object]
    foreach ($item in $entries) {
        $nameBytes = $utf8.GetBytes($item.Entry)
        $bw.Write([int]$nameBytes.Length)
        $bw.Write($nameBytes)
        $offsetPos = $fs.Position
        $bw.Write([int]0)
        $bw.Write([int]0)
        $index.Add([pscustomobject]@{ Item = $item; OffsetPos = $offsetPos }) | Out-Null
    }

    for ($i = 0; $i -lt $index.Count; $i++) {
        $data = [System.IO.File]::ReadAllBytes($index[$i].Item.File)
        $offset = [int]$fs.Position
        $bw.Write($data)
        $index[$i] | Add-Member -NotePropertyName Offset -NotePropertyValue $offset
        $index[$i] | Add-Member -NotePropertyName Length -NotePropertyValue $data.Length
    }

    $bw.Flush()
    for ($i = 0; $i -lt $index.Count; $i++) {
        $null = $fs.Seek($index[$i].OffsetPos, [System.IO.SeekOrigin]::Begin)
        $bw.Write([int]$index[$i].Offset)
        $bw.Write([int]$index[$i].Length)
    }
    $bw.Flush()
} finally {
    $bw.Dispose()
    $fs.Dispose()
}

$size = (Get-Item $pakPath).Length
Write-Output ("assets.pak entries={0} size={1} MB" -f $entries.Count, [math]::Round($size / 1MB, 1))
Write-Output $pakPath
