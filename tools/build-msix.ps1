# 게시된 단일 파일 exe 로 MSIX 패키지를 만들고 서명한다.
# 사용 예:
#   pwsh -File tools\build-msix.ps1 -PublishDir out\publish -Version 1.0.6.0 `
#        -PfxPath cert.pfx -PfxPassword secret -OutFile out\SecFolder-1.0.6-x64.msix
# 매니페스트의 Publisher 는 서명 인증서의 Subject 로 채운다(둘이 다르면 설치되지 않는다).
param(
    [Parameter(Mandatory)] [string]$PublishDir,
    [Parameter(Mandatory)] [string]$Version,
    [Parameter(Mandatory)] [string]$OutFile,
    [Parameter(Mandatory)] [string]$PfxPath,
    [Parameter(Mandatory)] [string]$PfxPassword,
    [string]$TimestampUrl = ''
)
$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "MSIX 버전은 4자리여야 합니다: $Version" }

# Windows SDK 도구 찾기(가장 높은 버전)
$sdkBin = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\10.*' -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName 'x64\makeappx.exe') } |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (-not $sdkBin) { throw 'Windows SDK(makeappx.exe)를 찾을 수 없습니다.' }
$makeappx = Join-Path $sdkBin.FullName 'x64\makeappx.exe'
$signtool = Join-Path $sdkBin.FullName 'x64\signtool.exe'

# 인증서 Subject → Publisher
$cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
    (Resolve-Path $PfxPath).Path, $PfxPassword)
$publisher = $cert.Subject
$cert.Dispose()

# 패키지 내용 구성
$root = Split-Path $PSScriptRoot -Parent
$stage = Join-Path ([System.IO.Path]::GetTempPath()) ("msix-stage-" + [guid]::NewGuid())
New-Item -ItemType Directory $stage | Out-Null
try {
    Copy-Item (Join-Path $PublishDir 'SecFolder.exe') $stage
    Copy-Item (Join-Path $root 'packaging\Assets') $stage -Recurse

    $manifest = Get-Content (Join-Path $root 'packaging\AppxManifest.xml') -Raw -Encoding utf8
    $manifest = $manifest.Replace('$VERSION$', $Version).Replace('$PUBLISHER$', [System.Security.SecurityElement]::Escape($publisher))
    [System.IO.File]::WriteAllText((Join-Path $stage 'AppxManifest.xml'), $manifest, [System.Text.UTF8Encoding]::new($false))

    $outDir = Split-Path ([System.IO.Path]::GetFullPath($OutFile)) -Parent
    New-Item -ItemType Directory -Force $outDir | Out-Null

    & $makeappx pack /d $stage /p $OutFile /o
    if ($LASTEXITCODE -ne 0) { throw "makeappx 실패 ($LASTEXITCODE)" }

    $signArgs = @('sign', '/fd', 'SHA256', '/f', $PfxPath, '/p', $PfxPassword)
    if ($TimestampUrl) { $signArgs += @('/tr', $TimestampUrl, '/td', 'SHA256') }
    & $signtool @signArgs $OutFile
    if ($LASTEXITCODE -ne 0) { throw "signtool 실패 ($LASTEXITCODE)" }

    "MSIX: $OutFile (Publisher: $publisher)"
}
finally {
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
}
