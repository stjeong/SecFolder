# 폴더 + 자물쇠 아이콘(app.ico)을 여러 크기로 그려 만든다.
# MSIX 패키지용 로고 PNG(packaging\Assets)도 같은 그림으로 만든다.
# 사용: pwsh -File tools\make-icon.ps1
param(
    [string]$Out = (Join-Path $PSScriptRoot '..\SecFolder\app.ico'),
    [string]$AssetsDir = (Join-Path $PSScriptRoot '..\packaging\Assets')
)

Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

function New-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = [Math]::Max($r * 2, 0.1)
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconPng([int]$size) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    $g.ScaleTransform($s, $s)

    # 폴더: 뒤판 + 탭
    $back = New-RoundRect 12 44 220 168 18
    $tab = New-RoundRect 12 28 96 40 14
    $backBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0xD9, 0x8E, 0x04))
    $g.FillPath($backBrush, $tab); $g.FillPath($backBrush, $back)
    # 폴더: 앞판
    $front = New-RoundRect 12 76 220 136 18
    $frontBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(0, 76), [System.Drawing.PointF]::new(0, 212),
        [System.Drawing.Color]::FromArgb(0xFF, 0xD5, 0x5A), [System.Drawing.Color]::FromArgb(0xF5, 0xB0, 0x1E))
    $g.FillPath($frontBrush, $front)

    # 자물쇠 (오른쪽 아래). 작은 크기에서도 보이도록 흰 테두리를 두른다.
    # 오른쪽 아래 모서리를 기준으로 80% 크기로 그린다.
    $g.TranslateTransform(252, 252); $g.ScaleTransform(0.8, 0.8); $g.TranslateTransform(-252, -252)
    $outline = [System.Drawing.Color]::White
    $lockColor = [System.Drawing.Color]::FromArgb(0x1F, 0x3A, 0x68)
    # 고리(shackle)
    $shackle = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $shackle.AddArc(150, 104, 76, 76, 180, 180)
    $shackle.AddLine(226, 142, 226, 170)
    $shackle.StartFigure()
    $shackle.AddLine(150, 142, 150, 170)
    $penOut = [System.Drawing.Pen]::new($outline, 40); $penOut.StartCap = 'Round'; $penOut.EndCap = 'Round'
    $penIn = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(0x6B, 0x7F, 0x9E), 20)
    $g.DrawPath($penOut, $shackle)
    $g.DrawPath($penIn, $shackle)
    # 몸통
    $bodyOut = New-RoundRect 116 148 144 108 26
    $g.FillPath([System.Drawing.SolidBrush]::new($outline), $bodyOut)
    $body = New-RoundRect 128 160 120 84 16
    $g.FillPath([System.Drawing.SolidBrush]::new($lockColor), $body)
    # 열쇠 구멍
    $hole = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0xFF, 0xD5, 0x5A))
    $g.FillEllipse($hole, 174, 180, 28, 28)
    $g.FillRectangle($hole, 182, 196, 12, 30)

    $g.Dispose()
    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

# ICO 파일 작성 (각 항목을 PNG 로 저장: Windows Vista 이상 지원)
$images = foreach ($sz in $sizes) { , (New-IconPng $sz) }
$fs = [System.IO.File]::Create([System.IO.Path]::GetFullPath($Out))
$w = [System.IO.BinaryWriter]::new($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $images[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$data.Length); $w.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $w.Write($data) }
$w.Dispose()
"Created $Out"

# MSIX 로고 (AppxManifest.xml 에서 참조)
New-Item -ItemType Directory -Force $AssetsDir | Out-Null
$assets = @{ 'Square44x44Logo.png' = 44; 'Square150x150Logo.png' = 150; 'StoreLogo.png' = 50 }
foreach ($name in $assets.Keys) {
    [System.IO.File]::WriteAllBytes((Join-Path $AssetsDir $name), (New-IconPng $assets[$name]))
}
"Created MSIX assets in $AssetsDir"
