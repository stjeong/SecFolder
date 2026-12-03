# 보안 폴더 (SecFolder)

지정한 폴더에 파일이 생기거나 바뀌면 그 파일을 **Windows DPAPI로 자동 암호화**하는 트레이 상주 프로그램입니다.
암호화된 파일은 함께 제공되는 **보안 파일 편집기**로만 열어 보고 고칠 수 있습니다.

- Windows 10/11 (x64), .NET 9 WinForms
- 모니터별 DPI 대응(PerMonitorV2)
- 단일 실행 파일(exe) 또는 MSIX 패키지로 배포

---

## 주요 기능

### 트레이 메뉴

작업 표시줄 알림 영역의 아이콘을 마우스 오른쪽 버튼으로 누르면 다음 메뉴가 나옵니다.
아이콘을 더블클릭하면 "보안 폴더" 창이 열립니다.

| 메뉴 | 설명 |
|---|---|
| **보안 폴더** | 감시할 폴더 목록을 관리합니다. |
| **보안 파일 편집** | 암호화된 파일을 열어 편집하고 다시 암호화해 저장합니다. |
| **Run at startup** | 체크하면 Windows 로그인 시 자동으로 실행됩니다. |
| **최신 버전 업데이트** | GitHub의 최신 릴리스를 내려받아 설치합니다. |
| **정보** | 버전 정보를 보여 줍니다. |
| **종료** | 프로그램을 끝냅니다. |

### 보안 폴더 (자동 암호화)

- **추가... / 삭제** 버튼으로 감시할 디렉터리를 등록하거나 뺍니다. 하위 폴더까지 함께 감시합니다.
- **탐색기로 열기** 버튼(또는 목록 항목 더블클릭, Enter)으로 선택한 폴더를 Windows 탐색기에서 엽니다.
- 목록에서 폴더를 빼도 폴더와 파일은 지워지지 않으며, 감시만 멈춥니다.

등록된 폴더에서 파일이 **생성·변경·이름 변경**되면 다음과 같이 처리합니다.

1. **변화가 잦아들 때까지 기다립니다.**
   그 보안 폴더(하위 폴더 포함)에서 마지막 변화 후 **500ms 동안 새 변화가 없을 때** 처리를 시작합니다.
   예: `[변경] → 10ms → [변경]` 이면 첫 변경에서 바로 암호화하지 않고, 두 번째 변경 뒤 500ms 동안 조용하면 시작합니다.
2. **파일을 독점으로 엽니다.**
   암호화하는 동안 다른 프로그램이 파일을 열거나 수정·이름 변경·삭제할 수 없습니다.
   다른 프로그램이 파일을 쓰고 있어 독점으로 열 수 없으면 **1초 뒤 다시 시도**하고, 성공할 때까지 계속합니다
   (2분이 넘으면 트레이 알림으로 한 번 알려 줍니다).
3. **이미 암호화된 파일은 건너뜁니다.** 파일 내용이 보안 헤더로 시작하면 아무것도 하지 않습니다.
4. 그렇지 않으면 파일 내용을 **DPAPI로 암호화 → Base64 인코딩 → 헤더 뒤에 붙여** 같은 파일에 덮어씁니다.
   쓰다가 실패하면(디스크 공간 부족 등) 원래 내용으로 되돌려 놓습니다.

빈 파일은 보호할 내용이 없으므로 건너뛰며, 내용이 써지면 그때 암호화됩니다.

### 보안 파일 편집

- **열기 (Ctrl+O)**: 파일이 보안 헤더로 시작하는지 검사합니다.
  - 헤더가 있으면 복호화한 내용을 편집 창에 보여 줍니다.
  - 헤더가 없으면 "올바르지 않은 형식" 메시지를 띄우고 열지 않습니다.
- **저장 (Ctrl+S)**: 편집 창의 내용을 암호화해 보안 파일 형식으로 저장합니다.
- 원본의 문자 인코딩(UTF-8, BOM, UTF-16, CP949 등 시스템 코드 페이지)과 줄바꿈(LF/CRLF)을 기억했다가 저장할 때 그대로 씁니다.
- 저장하지 않은 변경이 있으면 창을 닫거나 다른 파일을 열 때 저장 여부를 묻습니다.

### 시작 시 실행

**Run at startup**을 체크하면
`HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` 에 `SecFolder` 값으로 실행 파일 경로를 기록하고,
체크를 풀면 그 값을 지웁니다. 메뉴를 열 때마다 레지스트리의 실제 상태를 읽어 체크 표시를 맞춥니다.

### 최신 버전 업데이트

GitHub의 [최신 릴리스](https://github.com/stjeong/SecFolder/releases/latest)를 확인해 현재 버전보다 새 버전이 있으면 내려받아 설치합니다.

- 프로그램이 시작되면 백그라운드에서 한 번, 그 뒤 실행 중에는 **하루마다** 새 버전을 확인합니다.
  새 버전이 있으면 메뉴가 **"최신 버전 업데이트 \*"** 처럼 별표와 함께 표시됩니다. 설치는 메뉴를 눌렀을 때만 진행합니다.

- **ZIP으로 받은 exe**: 새 exe로 자신을 교체한 뒤 다시 시작합니다. 열려 있는 편집 창이 있으면 먼저 저장 여부를 묻습니다.
- **MSIX로 설치한 경우**: 새 `.msix`를 내려받아 Windows 앱 설치 관리자로 엽니다.
- GitHub가 파일의 SHA-256 값을 제공하면 내려받은 파일과 대조하고, 다르면 설치하지 않습니다.

---

## 보안 파일 형식

```
{05856347-7325-4F42-B30F-ACD28D185801}<Base64(DPAPI 암호문)>
```

| 항목 | 값 |
|---|---|
| 헤더 | `{05856347-7325-4F42-B30F-ACD28D185801}` (ASCII) |
| 암호화 | DPAPI `ProtectedData.Protect`, 범위 `CurrentUser` |
| Entropy | `{ 0xbc, 0xc9, 0xa3, 0x53, 0xb2, 0x36 }` |
| 인코딩 | 암호문을 Base64로 인코딩해 헤더 뒤에 붙임 |

PowerShell로 직접 복호화하는 예:

```powershell
Add-Type -AssemblyName System.Security
$text = [IO.File]::ReadAllText('secret.txt')
$cipher = [Convert]::FromBase64String($text.Substring(38))
$plain = [Security.Cryptography.ProtectedData]::Unprotect(
    $cipher, [byte[]](0xbc,0xc9,0xa3,0x53,0xb2,0x36), 'CurrentUser')
[Text.Encoding]::UTF8.GetString($plain)
```

---

## 꼭 알아 둘 점

- **암호화한 사용자 계정에서만 복호화됩니다.** DPAPI `CurrentUser` 범위이므로 다른 Windows 계정이나 다른 PC에서는 풀 수 없습니다.
  Windows 계정 암호를 관리자가 강제로 재설정하면 복호화하지 못할 수 있으니, 중요한 파일은 따로 백업하세요.
- **등록하기 전부터 있던 파일은 암호화하지 않습니다.** 감시는 생성·변경·이름 변경에만 반응합니다.
- **폴더 안의 모든 파일이 대상입니다.** Office처럼 작업 중 임시 파일을 만드는 프로그램으로 보안 폴더 안에서 직접 작업하면
  임시 파일까지 암호화되어 문제가 생길 수 있습니다.
- 폴더에 변화가 쉬지 않고 계속되면(로그 파일을 계속 쓰는 경우 등) 그동안은 암호화가 시작되지 않습니다.
- MSIX로 설치한 경우:
  - **Run at startup**은 동작하지 않습니다. MSIX 앱의 `HKCU` 쓰기는 앱 전용 위치로 옮겨지기 때문입니다.
  - 폴더 목록 설정도 앱 전용 위치에 저장되며, 앱을 제거하면 함께 지워집니다.

---

## 설치

[Releases](https://github.com/stjeong/SecFolder/releases) 페이지에서 받습니다.

### ZIP (권장)

`SecFolder-<버전>-win-x64.zip` 을 풀어 `SecFolder.exe` 를 원하는 폴더에 두고 실행합니다.
.NET 런타임이 포함된 단일 실행 파일이라 따로 설치할 것이 없습니다.

### MSIX

`SecFolder-<버전>-x64.msix` 를 더블클릭해 설치합니다.
릴리스에 `.cer` 파일이 함께 있으면 자체 서명 인증서로 서명된 것이므로, 설치 전에 한 번 신뢰해야 합니다.

```powershell
# 관리자 PowerShell
Import-Certificate -FilePath SecFolder-<버전>.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

---

## 설정 파일

| 내용 | 위치 |
|---|---|
| 보안 폴더 목록 | `%AppData%\SecFolder\folders.json` |
| 시작 시 실행 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 의 `SecFolder` 값 |

---

## 빌드

필요한 것: Visual Studio 2022 (17.12 이상) 또는 .NET 9 SDK

```powershell
# 디버그 빌드
dotnet build SecFolder.sln

# Release 빌드: 빌드 후 단일 파일 게시까지 자동으로 진행
dotnet build SecFolder.sln -c Release
# 결과: SecFolder\bin\Release\publish\SecFolder.exe
```

Release 빌드는 런타임을 포함한(self-contained, win-x64) 압축된 단일 exe를 만듭니다.

### 아이콘

아이콘(`SecFolder\app.ico`)과 MSIX 로고(`packaging\Assets\*.png`)는 스크립트로 그려 만듭니다.

```powershell
pwsh -File tools\make-icon.ps1
```

### MSIX 수동 생성

Windows SDK(makeappx, signtool)가 필요합니다.

```powershell
pwsh -File tools\build-msix.ps1 -PublishDir SecFolder\bin\Release\publish -Version 1.0.7.0 `
     -PfxPath cert.pfx -PfxPassword <암호> -OutFile out\SecFolder-1.0.7-x64.msix
```

매니페스트의 Publisher는 서명 인증서의 Subject로 자동으로 채워집니다.

---

## 릴리스 (GitHub Actions)

`.github/workflows/release.yml` 이 ZIP과 MSIX를 만들어 GitHub Release에 올립니다.

```powershell
git tag v1.0.7
git push origin v1.0.7
```

또는 Actions 탭 → **Release** → **Run workflow** 에서 버전을 입력해 실행합니다.

| 결과물 | 설명 |
|---|---|
| `SecFolder-<버전>-win-x64.zip` | 단일 실행 파일 |
| `SecFolder-<버전>-x64.msix` | 서명된 MSIX 패키지 |
| `SecFolder-<버전>.cer` | 자체 서명 인증서일 때만 포함 |

MSIX를 고정된 인증서로 서명하려면 저장소 Secrets에 다음을 등록합니다.

| Secret | 값 |
|---|---|
| `MSIX_CERTIFICATE` | PFX 파일을 Base64로 인코딩한 값 |
| `MSIX_CERTIFICATE_PASSWORD` | PFX 암호 |

등록하지 않으면 릴리스할 때마다 자체 서명 인증서(`CN=SecFolder`)를 새로 만들어 서명합니다.

---

## 프로젝트 구조

```
SecFolder.sln
SecFolder/
  Program.cs                 진입점, 단일 실행, 업데이트 후 재시작 처리
  TrayAppContext.cs          트레이 아이콘과 메뉴, 각 창 관리
  FolderWatcherService.cs    폴더 감시, 대기(디바운스), 독점 열기와 재시도, 암호화
  SecureFile.cs              보안 파일 형식(헤더 + Base64 + DPAPI)
  FolderStore.cs             보안 폴더 목록 저장
  FoldersForm.cs             "보안 폴더" 창
  EditorForm.cs              "보안 파일 편집" 창
  AboutForm.cs               정보 대화 상자
  StartupRegistration.cs     Run at startup (레지스트리)
  Updater.cs                 GitHub 릴리스 확인, 다운로드, 설치
  UpdateProgressForm.cs      업데이트 진행 창
  DpiAwareForm.cs            PerMonitorV2 공통 폼
  AppIcons.cs                아이콘 로딩
packaging/                   MSIX 매니페스트와 로고
tools/                       아이콘 생성, MSIX 생성 스크립트
.github/workflows/           릴리스 워크플로
```
