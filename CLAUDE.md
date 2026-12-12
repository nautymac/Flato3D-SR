# Flato3D-SR 작업 규칙

평면 2D 게임을 입체로 만드는 프로젝트입니다. 새 게임을 작업하거나 래퍼를 고칠 때는 먼저 [docs/WORKFLOW.ko.md](docs/WORKFLOW.ko.md)를 읽고 체크포인트(CP0~CP7) 순서대로 진행합니다.

## 구성

- `ogl3d/`: 래퍼(OGL3D-SR `flato3d` 브랜치) 서브모듈. 로컬 폴더는 `D:\ClaudeCode\Projects\OpenGL-3D-Wrapper` 저장소의 worktree입니다. OGL3D-SR `main`(1.0.0)은 건드리지 않습니다.
- `loader/`: WineD3D로 보내는 `version.dll`
- `installer/`: 설치기(C# WinForms, .NET Framework 4.x)
- `data/`: 프로필(`game_profiles.json`), 작업 게임 목록(`GAMES.ko.md`, 영어판 `GAMES.md`), 후보 목록
  - 로컬 원본(`data/private/`, 소장 정보 포함)은 올리지 않습니다.
- `tools/analysis/`: 자동 실행과 측정 도구

## 꼭 지킬 것

- **측정 먼저:** 원인을 덤프와 draw 기록으로 확인한 뒤 고칩니다.
  - Ctrl+F12, `trace_steps = 1`
  - `dispmap.py`, `maskdisp.py`
- **일반 규칙으로 수정:** 게임 이름으로 분기하지 않습니다. 게임별 값은 ini와 프로필에만 둡니다.
- **회귀 확인:** 래퍼를 고치면 이미 작업한 모든 게임에 배포하고, 다른 게임이 깨지지 않았는지 확인합니다.
- **세이브 보호:** 플레이 테스트 전에 세이브를 `test-backups/`에 백업하고, 끝나면 되돌립니다.
- **사용자 PC 사용 중:** 이때는 자동 실행(gametest)을 돌리지 않습니다.
- **원격 확인:** 출력을 `sbs`로 둡니다.
- **기록:** 결과는 바로 남깁니다. 프로필(`test` 절차 포함), `GAMES.ko.md`와 영어판 `GAMES.md`(둘 다 같은 내용으로), 커밋.
- **영어 문서:** 한국어 문서를 고치면 영어판도 함께 고칩니다(`README.md`, `docs/WORKFLOW.md`, `data/GAMES.md`, `tools/analysis/README.md`, `STATUS.md`). 한국어가 원본입니다.
- **커밋 순서:**
  1. `ogl3d/`에서 커밋 → `git push origin flato3d`
  2. 이 저장소에서 서브모듈과 자료를 커밋 → `git push`
- **릴리스:** 작업이 끝날 때마다 `prerelease.ps1 -Wait`로 `D:\OneDrive\AI\ClaudeCode\Flato3D_github_release`의 pre-release 패키지를 갱신합니다. 이 스크립트는 `reports\`를 건드리지 않고, 사용자가 그 폴더의 설치기를 쓰는 중이면 닫힐 때까지 기다립니다. GitHub 릴리스(배포 zip)는 사용자가 pre-release를 시험한 뒤에 올립니다. **릴리스마다 새 버전**으로 냅니다: `installer\src\Library.cs`의 `AppInfo.Version`·`Date`를 올리고 설치기를 다시 빌드한 뒤 `v<버전>` 태그로 새 릴리스를 만듭니다. 이미 낸 릴리스의 zip이나 태그는 바꾸지 않고, 새 릴리스를 낸 뒤 이전 릴리스는 태그와 함께 지웁니다(최신 버전만 유지). pre-release 폴더 이름은 버전과 상관없이 `Flato3D-SR`로 고정하고, zip만 `Flato3D-SR-<버전>.zip`으로 버전을 붙입니다(설치기 제목에는 버전 표시).
- **"상태보고 반영해줘" / "이상로그 수정해줘":** 설치기 **상태 보고** 버튼으로 모인 보고(`Flato3D_github_release\reports\`, 공개 보고는 GitHub 이슈)를 처리합니다. 잘 됨은 프로필·목록의 상태를 갱신하고, 문제 보고는 고칩니다. 절차는 WORKFLOW의 "상태 보고 처리"입니다.
- **파일 편집:** PowerShell `Get-Content`/`Set-Content`로 소스를 다시 쓰지 않습니다(한글 깨짐). 작업 파일은 CRLF입니다.

## 빌드

- 래퍼: `ogl3d\build.ps1`
- 로더: `loader\build.ps1`
- 설치기: `installer\src\build.cmd` (설치기 하나: SR 모드와 Intel Arc 모드를 켜질 때 고름)
- 패키지: `package.ps1` (`dist\Flato3D-SR`, zip `Flato3D-SR-<버전>.zip`, Intel Arc 모드 안내 `README-IntelARC.txt` 포함)
- pre-release: `prerelease.ps1 -Wait` (OneDrive `Flato3D_github_release\Flato3D-SR`)

## 모드 (0.3.2부터 패키지 하나)

- **설치기 하나, 모드 둘 (2026-11-27~):** 설치기가 켜질 때 `Mode`(`SystemCheck.cs`)가 고릅니다. AstraDepth3D가 있거나 NVIDIA 없이 Intel GPU만 있으면 Intel Arc 모드, 그 밖에는 SR 모드(NVIDIA 노트북에도 Intel GPU가 있어서 "Intel GPU 있음"만으로는 정하지 않음). 창 아래 [모드]로 직접 고르면 exe 옆 `installer.ini`(`mode = auto | sr | intelarc`)에 남고 설치기가 다시 시작됩니다. 창 제목·상태 보고 이름은 모드 이름(`Flato3D-SR` / `Flato3D-IntelARC`), 보고에 `mode:` 줄. 이전의 `INTELARC` 빌드와 `-Edition IntelARC` 패키지는 없어졌습니다.
- **SR 모드 (Flato3D-SR):** NVIDIA GPU, SR 디스플레이(+ SBS/위아래). 기준 PC는 Helios3D.
- **Intel Arc 모드 (Flato3D-IntelARC, 2026-11-05~):** Intel Arc GPU의 3D One 노트북용. 출력은 SBS(또는 위아래)뿐이고, 설치기가 AstraDepth3D의 `gamelist.json`(Program Files, 관리자 권한 copy)에 게임을 `type 1`(SBS 소스)로 등록·제거하며 [AstraDepth3D 재시작] 버튼이 있습니다(AstraDepth3D는 켜질 때만 목록을 읽음). GPU 경고·`GpuPreference` 기록은 모드에 따라 다릅니다(`AppInfo.IntelArc`). Intel Arc 모드는 업스케일을 기본으로 켭니다(`upscale_window = 0`, 2026-12-12): 래퍼가 게임을 DPI 인식으로 만들어 게임 창이 패널 크기가 되고, 게임은 16:10 표준 해상도(권장 1920×1200)로 그리며 래퍼가 창에 맞게 늘리고 마우스 좌표를 되돌립니다. 게임에는 패널 비율의 표준 해상도만 보입니다. 래퍼 자체 창(GL→D3D11 interop)은 Intel에서 쓰지 않습니다. 래퍼 수정은 두 모드에 공통이므로 Intel에서 고친 뒤 Helios3D(NVIDIA)에서도 회귀 확인합니다.
