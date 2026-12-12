# Flato3D 3D 변환 작업 절차

[English](WORKFLOW.md) · **한국어**

새 게임을 Flato3D로 입체로 만들 때 따르는 순서입니다. Technobabylon, Door Kickers: Action Squad, Huntdown, FRAMED, Astral Ascent를 작업하며 겪은 문제와 해결을 체크포인트별로 정리했습니다. 원칙은 세 가지입니다.

- **눈으로 보기 전에 숫자로 확인합니다.** 덤프, draw 기록, 시차 지도로 원인을 찾은 뒤 고칩니다.
- **고칠 때는 일반 규칙을 우선합니다.** 한 게임의 문제는 같은 엔진의 다른 게임에서도 나옵니다. 게임별 차이는 ini 값과 프로필로만 둡니다.
- **결과는 바로 기록합니다.** 프로필, 작업 게임 목록, 테스트 절차를 남겨야 다음 게임이 빨라집니다.

## 체크포인트 한눈에 보기

| 단계 | 할 일 | 통과 기준 | 남길 것 |
| --- | --- | --- | --- |
| CP0 사전 조사 | API·엔진·32/64비트 판별, 경로 결정, 기존 설치·세이브 확인 | 경로가 정해짐 (불가면 여기서 끝) | 메모 |
| CP1 설치·첫 실행 | 설치기로 설치, SBS 출력으로 실행 | 게임이 정상 화면으로 돌고 `OGL3D.log`에 프레임 기록 | 설치 기록 파일 |
| CP2 화면 구조 파악 | Ctrl+F12 덤프와 draw별 이미지로 그리는 순서 확인 | 무엇이 어느 draw·어느 버퍼에서 그려지는지 앎 | draw 기록 요약 |
| CP3 깊이 측정 | 시차 지도로 층별 시차 측정 | 먼 배경 > 지형 > 캐릭터 > HUD 순서, 이상한 값 없음 | 측정값 |
| CP4 수정 | ini 값 조정 또는 래퍼의 일반 규칙 수정 | CP3 기준 충족 | 바꾼 값, 커밋 |
| CP5 플레이 검증 | 여러 장면을 실제로 진행, 깜빡임·멈춤·fps 확인 | 장면 3개 이상에서 기준 충족, 60fps, 깜빡임 없음 | 장면별 측정값 |
| CP6 사용자 확인 | 사용자가 직접 플레이 (원격이면 SBS) | 사용자 확인 | 상태 갱신 |
| CP7 기록·배포 | 프로필, 목록, 테스트 절차, 커밋·푸시, 배포 | 저장소에 반영 | 커밋 |

---

## CP0 사전 조사

1. **목록 확인:** `data/game_profiles.json`(작업한 게임)과 `data/game_candidates.json`(후보 544개의 API, 엔진, 깊이 규칙 추정)을 먼저 봅니다. `kind = 1`(원근이 있는 일반 입체 게임 96개)은 Flato3D 대상이 아니고 Geo Gaming Hub에서 다룹니다.
2. **exe 판별:** 설치기 명령줄로 32/64비트와 경로를 봅니다.
   ```
   installer\bin\Flato3DInstaller.exe --detect "<게임 exe>" --log detect.txt
   ```
   - exe가 가져오는 DLL(opengl32 / d3d9 / d3d11·dxgi / d3d12 / vulkan-1)을 보고 경로를 정합니다.
   - Unity(`UnityPlayer.dll`)와 Unreal(`*-Shipping.exe`)은 D3D11로 봅니다.
   - 가져오는 DLL이 없으면(DLL을 실행 중에 불러오는 게임) 후보 목록의 API를 씁니다.
3. **경로 결정**

   | 그래픽 API | 경로 | 넣는 파일 |
   | --- | --- | --- |
   | OpenGL | 직접 | `opengl32.dll`, `OGL3D.ini` |
   | OpenGL 선택 가능 (AGS `driver=OGL`, Unity `-force-glcore`, FNA `/gldevice:OpenGL`, 실행 옵션) | 게임을 OpenGL로 바꾼 뒤 직접 | 위와 같음 + 게임 설정 변경 |
   | Direct3D 8/9, DirectDraw | WineD3D (일반) | 위 + `version.dll`(로더), `wined3d.dll`, `d3d9.dll`(필요하면 `d3d8.dll`, `ddraw.dll`) |
   | Direct3D 10/11 | WineD3D (이름 바꾼 세트) | 위 + `w3d11.dll`, `wxgi.dll`, `w3d10core.dll`, `wined3d.dll`(D3D10 게임은 `d3d10*.dll`도) |
   | Direct3D 12, Vulkan | 불가 (별도 프로젝트) | — |
   | 완성 화면 한 장 (DOSBox, ScummVM, 에뮬레이터, RPG Maker VX Ace, 소프트웨어 렌더링) | 불가 (AI 깊이만) | — |
   | 브라우저 엔진 (NW.js, Construct, RPG Maker MV/MZ) | 어려움 | — |

4. **엔진별 첫 설정**

   | 엔진·장르 | 설정 | 근거 |
   | --- | --- | --- |
   | AGS 등 어드벤처 (캐릭터가 바닥 위를 걸음) | `rule = feet` | Technobabylon, Machinarium(고정 기능) |
   | 횡스크롤, 탑다운 액션 | `rule = order` | DK, Huntdown, Astral Ascent |
   | Unity (시차 레이어를 같은 아틀라스로 따로 그림) | `group = draw`, `order_curve = 0.5` | Huntdown |
   | 저해상도 버퍼에 그린 뒤 화면으로 늘림 | 자동 처리(레이어 캐시). 화면 비율이 아니면 `cache_scale` | DK |
   | draw마다 glScissor를 거는 게임 | `screen_batch = 0` | FRAMED |
   | 인물이 이미 합쳐진 그림(동영상 칸 등) 안의 검은 실루엣 | `silhouette = <프로그램 해시>`, 셰이더의 좌표·텍스처 이름 | FRAMED |
   | Unity (exe가 opengl32를 가져와도 기본은 D3D11) | 경로는 `<exe>_Data\output_log.txt`나 `Player.log`의 `Version:` 줄로 판별, `group = draw`, `order_curve = 0.5` | Huntdown, GGC2 |
   | NVIDIA Cg로 ARB 어셈블리 프로그램을 쓰는 엔진 (PSSG 등, exe 옆 `cg.dll`/`cgGL.dll`) | 래퍼가 ARB 정점 프로그램을 자동으로 고침. 대개 `screen_batch = 0` | Rocketbirds |
   | GameMaker Studio 2 (옆에서 본 방을 화면 아래 밖까지 닿는 세로 조각으로 그림) | `rule = feet`, `plane_tall = 1` | Home |
   | FNA (XNA 재구현, .NET: `FNA.dll`, `FNA3D.dll`) | Steam 실행 옵션 `/gldevice:OpenGL`(프로필 `launch_options`, 설치기가 넣음)로 OpenGL 경로(opengl32.dll만, 로더는 .NET에서 로드 안 됨). 횡스크롤은 `rule = order` | Axiom Verge 1·2 |
   | 2.5D·3D(원근이 있는 장면) | Flato3D 대상 아님: Geo Gaming Hub에서 일반 입체로 설치 | Broken Age |
   | SteamWorld (SDL2·OpenGL 자체 엔진, exe 옆 `Bundle`) | 직접. Dig는 `rule = order`. Dig 2·Heist는 2D처럼 보여도 원근 카메라라 `[Flat] enable = 0`, 자동 Convergence | SteamWorld Dig, Dig 2, Heist |
   | Heaps (HashLink, `libhl.dll`, `*.hdll`) | OpenGL exe가 따로 있으면(Dead Cells `deadcells_gl.exe`) 그쪽. 층이 클립 z라 `[Flat] enable = 0`, `ortho_depth` | Dead Cells |

5. **기존 설치 확인:** 게임 폴더에 geo-11(`d3d11.dll`, `nvapi64.dll`, `d3dx.ini`), SRWeave(`dxgi.dll`), dgVoodoo(`D3D9.dll`), ReShade, OGL3D 1.0(`opengl32.dll`)이 있는지 봅니다. 설치기가 `Flato3D_backup`으로 옮기지만, 사용자가 쓰던 설치라는 것을 기록해 둡니다.
6. **세이브 백업:** 플레이를 진행해야 하면 세이브 폴더를 `test-backups\<게임>\`에 먼저 복사합니다. 세이브 위치는 PCGamingWiki나 Steam Cloud 경로로 찾습니다.
   - Unity: `AppData\LocalLow\<회사>\<게임>`
   - GameMaker: `%LOCALAPPDATA%\<게임>`
   - 그 밖: `Saved Games`, `Documents` 등

## CP1 설치·첫 실행

1. 설치기로 설치합니다. 원격 확인이면 출력을 `sbs`로 둡니다.
   ```
   Flato3DInstaller.exe --install "<게임 exe>" --output sbs --log install.txt
   ```
2. 자동 실행은 `tools\analysis\gametest.ps1`로 합니다. 게임별 단계는 프로필의 `test`에 있습니다.
   ```
   gametest.ps1 -AppId <Steam appid> -Proc <프로세스 이름> -OutDir <폴더> -Steps "wait:30,shot:a1,ctrlkey:7B,wait:4" -Keep
   ```
   - 실행 중인 게임을 이어서 조작할 때는 `-Attach`를 씁니다.
   - 키를 누르고 있어야 하면 `hold:<vk>:<초>`, 클릭은 `click:x:y`(화면 픽셀), 상대 이동은 `rmove`를 씁니다.
   - 화살표, Home/End, PgUp/PgDn, Insert/Delete는 확장 키 플래그와 함께 보냅니다. SDL 게임(FNA, Chowdren)은 스캔 코드를 읽어서, 플래그가 없으면 숫자 패드 키로 받습니다.
3. **로그 확인 (`OGL3D.log`)**
   - `loaded into`: 래퍼가 로드됨
   - `context ...`: OpenGL 컨텍스트 생성
   - `main context`: 첫 화면 출력
   - `fbo N: WxH -> stereo/mono`: 렌더 타깃 분류
   - `frame 600: ...`: 600프레임마다 통계(10초 간격이면 60fps)
4. **로더 로그 (`Flato3D_loader_<exe>.log`)**: `redirected ... -> w3d11.dll` 또는 `static import d3d11.dll!... -> w3d11.dll`이 보여야 WineD3D가 쓰인 것입니다.
5. **첫 실행 문제**

   | 증상 | 원인 | 해결 |
   | --- | --- | --- |
   | `OGL3D.log`가 생기지 않음 | 경로가 틀림(게임이 OpenGL을 안 씀) 또는 로더가 안 걸림 | API 재판별. 로더 로그 확인 |
   | 프레임 3에서 멈춤, 80~100초 뒤 진행 | 원인 미상(주로 DLL 교체 뒤 첫 실행) | 다시 실행. 프로필 알려진 문제에 기록됨 |
   | 시작하자마자 멈춤 (WineD3D) | CSMT와 NVIDIA 표시 경로의 교착 | `HKCU\Software\Wine\AppDefaults\<exe>\Direct3D` `csmt=0` (DK) |
   | CSMT를 끄면 다른 스레드 자원 오류로 죽음 | Unity 등은 CSMT 필요 | csmt 키를 두지 않음 (Huntdown) |
   | D3D11 게임이 멈춤 | NVIDIA 드라이버가 WineD3D의 `d3d11.dll`을 잡음 | 이름 바꾼 세트(`w3d11.dll`) 사용 (설치기가 처리) |
   | 플레이 중 "응답 없음"(수십 초~몇 분, 회차마다 다름) | 스레드 사이 잠금 순환. 래퍼, WineD3D, 드라이버 중 어디인지부터 가림 | `tools\hang\`로 재현하고 멈춘 순간의 스택·잠금 주인을 기록([tools/hang/README.ko.md](../tools/hang/README.ko.md)). 래퍼를 빼고, `csmt`를 바꾸고, WineD3D 버전을 바꿔 범위를 좁힘. 알려진 원인: `RtlpWaitOnCriticalSection` 안에서 영원히 돎 = WineD3D의 스레드 알림이 Windows 11 24H2+ 잠금 대기를 깨뜨림 → 래퍼가 처리(10-24, 로그 `WineD3D: command thread woken by an event`) (The Messenger) |
   | 시스템 D3D가 그대로 쓰임 | Steam 오버레이가 먼저 로드, 또는 exe가 정적으로 가져옴 | 로더가 처리. 로더 로그에서 확인 |
   | 평면 그대로이고 `Flato3D_loader_*.log`도 `OGL3D.log`도 없음 | 실행 파일과 그것이 가져오는 DLL이 `version.dll`을 가져오지 않아 로더가 불리지 않음 | 설치기가 중계 DLL(`loader/shim`, 지금은 `winmm.dll`)을 함께 넣음. `Flato3DInstaller.exe --detect <exe>`의 `loader start` 줄로 확인. 맞는 이름이 없으면 `SHIM_NAME`으로 새 중계 DLL을 빌드 (Braid AE) |
   | 화면이 위아래로 뒤집힘 | WineD3D의 glClipControl | 래퍼에서 처리됨. 다시 보이면 GlStateGuard 확인 |
   | 오른눈만 검거나 이상함 | 텍스처 뷰·복사 추적 누락 | draw 기록의 `samples`에서 `R` 표시 확인 |

## CP2 화면 구조 파악

1. `OGL3D.ini`에 `trace_steps = 1`을 넣습니다. 실행 중에도 1초 안에 반영됩니다.
2. 장면에서 Ctrl+F12를 누릅니다. 사용자가 플레이 중이면 키 대신 ini에 앞으로의 프레임 번호를 적습니다.
   - `dump_frames = N+1`
   - `trace_frames = N`
3. **결과 파일**
   - `OGL3D_frameNNNNN.bmp`: 두 눈 이미지(반 해상도 SBS)
   - `OGL3D.log`의 `T` 줄: draw별 기록
   - `OGL3D_stepNNNNN_DDD.bmp`: draw 하나가 끝날 때마다의 렌더 타깃(스테레오 타깃은 왼쪽|오른쪽 눈을 나란히: 한쪽 눈만 틀어질 때 처음 갈리는 draw를 찾음)
4. **draw 기록 읽는 법**
   - `T 1234.17 b0 DrawElements... prog=3/hash(gs) fb=2S(t13) tex=43(1024x1024)`
     - `fb=2S`: 스테레오 버퍼 2번에 그림. `S`가 없으면 모노입니다.
     - `(gs)`: 깊이용 지오메트리 셰이더가 붙음
   - `samples u1/s0:257(512x310)R`: 셰이더가 실제로 읽는 유닛과 텍스처
     - `R`: 오른눈 복제본이 있음 = 스테레오 렌더 타깃을 읽는 합성 패스
     - `v35`: 텍스처 35의 뷰
   - `order group 5/24 ... target 0.348 depth 0.348 slot 0.04 prims 2`: 층 위치(1=가장 뒤), 적용 깊이, 층 간격, 삼각형 수
   - `layout events N, root fbX, scratch targets: ..., composites/copies: fbA<fbB`
     - 합성 순서 계산의 근거입니다.
     - `root`: 최종 화면 버퍼
     - `fbA<fbB`: B의 그림을 A에 합성
   - `layout (far to near, N groups, M repeats)`: 최종 화면 기준의 층 순서입니다. 0개면 합성 경로가 끊긴 것입니다.
5. **이미지로 보기**
   - `sheet.py <폴더> "OGL3D_step*.bmp" out.png 4`: draw별 이미지를 한 장에 모읍니다.
   - `cachecrop.py`: 저해상도 캐시 영역만 잘라 확대합니다.
   - WineD3D 게임은 버퍼가 위아래로 뒤집혀 저장됩니다(정상).

## CP3 깊이 측정

- `dispmap.py <frame.bmp> out.png`: 24px 블록마다 시차(px)를 숫자로 표시합니다.
  - 양수는 화면 뒤, 음수는 화면 앞입니다.
  - 반복 무늬에서는 오측정이 섞입니다.
- `maskdisp.py <frame.bmp> player=x0,y0,x1,y1,purple ...`: 영역 하나의 시차를 잽니다. `purple`은 보라 픽셀만 보는 예입니다. 작은 캐릭터를 잴 때 씁니다.
- `eyes.py`: 애너글리프와 작은 SBS를 만듭니다.
- **좋은 상태의 기준** (분리값 25, 3840 화면, depth_screen 0.3)
  - 먼 배경 +30~60px
  - 지형·중간 +8~30px
  - 캐릭터 −10~+10px
  - HUD 0~−20px
  - 층 순서가 화면에서 보이는 앞뒤와 맞을 것

## CP4 수정

### ini 설정

| 설정 | 의미 | 언제 바꾸나 |
| --- | --- | --- |
| `[Stereo] separation` | 분리값(%) | 깊이 전체가 약하거나 강할 때. 평면 게임은 25 전후 |
| `[Stereo] ortho_depth`, `ortho_convergence` | w = 1인 정점을 클립 z로 옮김(배율, 화면 위치에 놓이는 z). `[Flat] enable = 0`과 함께 | 깊이 테스트로 앞에서부터 그려 층이 z에 있는 게임: order 규칙에서 앞 물체가 뒤로 감 (Dead Cells 0.6, 0) |
| `[Stereo] output` | auto(SR 디스플레이) / sbs / tab. 설치기에서는 "SR 디스플레이 (Acer, Samsung)", "좌우 SBS", "위아래" | 원격 확인은 sbs. SR 디스플레이가 아니면 sbs/tab을 직접 고름 |
| `[Flat] enable` | 평면 깊이 사용 | Flato3D에서는 항상 1(일반 입체 게임은 Geo Gaming Hub) |
| `[Flat] rule` | feet(발 위치) / order(그리는 순서) | CP0 표 참고 |
| `[Flat] depth_screen` | 화면 위치에 놓이는 깊이 | HUD가 튀어나오면 낮추고(0~0.3), 전체가 뒤로 멀면 높임. 게임 중 Ctrl+F5/F6 |
| `[Flat] depth_top` | 깊이 범위 | 보통 1 |
| `[Flat] group` | texture(같은 텍스처 연속 draw = 한 층) / draw(draw 하나 = 한 층) | Unity처럼 레이어마다 draw가 따로면 draw |
| `[Flat] order_curve` | 1 = 균등, 1보다 작으면 앞쪽(먼) 층에 깊이를 더 줌 | 층이 많아 배경 층들이 붙어 보일 때 0.5 |
| `[Flat] order_weight` | 0 = 층마다 한 칸, 0보다 크면 층이 화면을 덮는 비율만큼만 앞으로(최소 이 값). 렌더 타깃을 거의 다 덮는 단색(몇 픽셀 텍스처)은 최소 칸 | Unity처럼 스프라이트를 하나씩 그려 캐릭터가 바닥보다 앞에 뜰 때 0.02, `order_curve = 1`과 함께 (Blasphemous 1·2) |
| `[Flat] snap_pixels` | 1 = 눈마다 옮기는 양을 렌더 타깃의 정수 픽셀로 반올림(그룹 안 펼침도 끔) | 저해상도 버퍼에 그려 늘리는 픽셀 게임에서 스크롤할 때 층이 한 픽셀씩 앞뒤로 울렁일 때 (Axiom Verge) |
| `[Flat] cache_scale` | 저해상도 캐시 안의 이동량 비율(0 = scissor 기준 자동) | 캐시 영역이 화면에 대응하는 비율을 아는 경우(DK 0.406) |
| `[Flat] screen_batch` | 몇 번째 scissor 묶음부터 화면 깊이(UI)로 볼지, 0 = 끔 | AGS는 1, draw마다 scissor를 거는 게임은 0 |
| `[Flat] plane_size`, `plane_height`, `sprite_min` | feet 규칙의 평면·스프라이트 판정 | feet 규칙 게임 |
| `[Flat] silhouette` | 이 프로그램(해시, 쉼표로 여러 개)이 그리는 그림 안에서 어두운 픽셀을 그림보다 앞으로 | 인물이 한 장의 그림에 합쳐져 들어오는데 인물이 검은 실루엣일 때 |
| `[Flat] silhouette_uv`, `silhouette_tex` | 그 프래그먼트 셰이더의 텍스처 좌표 varying(vec2)과 그림 샘플러 이름 | `dump_shaders = 1`로 셰이더를 보고 정함(FRAMED: `texcoordOut`, `texture1`) |
| `[Flat] silhouette_depth`, `silhouette_threshold` | 앞으로 나오는 정도(depth_top 기준 비율), 어둡다고 볼 밝기(r, g, b 중 최댓값) | 기본 0.3, 0.15. 어두운 배경까지 나오면 threshold를 낮춤 |
| `[Inject] arb_programs` | ARB 어셈블리 정점 프로그램(`!!ARBvp1.0`, Cg arbvp1)을 고쳐 입체로 | 기본 1. 문제가 있으면 0 |
| `[Inject] cg_glsl` | Cg의 `cgGLGetLatestProfile`이 GLSL 프로필을 돌려주게 함, `cgCreateProgram` 결과 기록 | 기본 0. 엔진이 프로필을 직접 정하면 화면이 깨짐(Rocketbirds는 하얀 화면) |
| `[Display] swap_interval` | 1 = 수직동기화 강제 | WineD3D 게임 기본 1 |
| `[Display] upscale` | 1 = 게임은 DPI 비인식으로 낮은 해상도(4K 200%면 1920×1080)로 그리고, 래퍼가 기본 해상도 창에 확대해 표시. 해상도 변경은 막음 | 게임이 기본 해상도를 못 쓰거나 글씨가 너무 작을 때. 설치기의 **업스케일** |
| `[Keys] swallow` | 래퍼 단축키를 게임에 전달하지 않음 | 기본 1. 문제 있으면 0 |
| `[Overlay] cursor` | SBS·위아래 출력에서 게임이 고른 마우스 커서를 두 눈에 그리고, 게임 창 위의 Windows 커서는 숨김 | 기본 1. 커서가 이상하면 0(Windows 커서로 돌아감). 위빙·한 눈 출력에서는 원래 Windows 커서 |
| `[Debug] trace_steps`, `flicker_probe`, `dump_frames`, `trace_frames` | 분석용 | 끝나면 끔 |

### 증상별 원인과 해결

| 증상 | 원인 | 해결 |
| --- | --- | --- |
| 화면 전체가 평면(시차 0) | 깊이 셰이더가 안 붙음, 또는 모든 draw가 UI/합성으로 판정 | 기록에서 `(gs)`와 `order group` 줄 확인. scissor 게임이면 `screen_batch = 0` |
| 화면 전체가 한 덩어리로 같은 시차 | 장면을 저해상도 모노 캐시에 그린 뒤 한 번에 붙임 | 레이어 캐시 승격(자동). `fbo N ... layer cache` 로그 확인 |
| UI만 깊이가 있고 게임 화면은 평면 | 버퍼마다 scissor를 다시 걸어 UI 묶음으로 오판 | 같은 버퍼에서만 묶음 증가(수정됨) |
| 앞쪽 지형이 뒤쪽 벽보다 멀게 보임(order 규칙) | 깊이 테스트로 앞에서부터 그려 그리는 순서가 깊이와 반대. 층은 클립 z에 있음 | `[Flat] enable = 0`, `[Stereo] ortho_depth` (Dead Cells) |
| 배경이 앞쪽 물체보다 앞에 나옴 | 그리는 순서와 화면에서의 합성 순서가 다름 | 합성 순서 계산(`layout`) 확인. 0개면 합성 경로(뷰, blit, 복사) 추적 문제 |
| 여러 배경 레이어가 한 깊이 | 같은 아틀라스 레이어를 한 층으로 묶음 | `group = draw`, `order_curve = 0.5` |
| 일반 스프라이트가 깊이 없음 | 다른 유닛에 남은 렌더 타깃 때문에 합성으로 오판, 또는 업로드용 버퍼가 캐시로 승격 | 셰이더가 읽는 유닛만 봄, 그 프레임에 그려진 버퍼만 승격(수정됨). `samples`의 `R` 확인 |
| 화면을 가로지르는 대각선 | 사각형의 두 삼각형이 다른 깊이를 받음 | 사각형 단위로 깊이를 나눔(수정됨) |
| 글자 줄이 비스듬히 기울어짐 | 글자마다 따로 그려 층이 하나씩 앞으로 나옴 | 한 프레임에 여러 번 지우고 쓰는 임시 버퍼는 쓸 때마다 한 층(수정됨) |
| 같은 줄의 칸·카드가 계단식으로 다른 깊이 | 반복 구조가 그리는 순서대로 깊이를 받음 | 반복되는 draw 묶음은 같은 층(수정됨) |
| 캐릭터가 엉뚱하게 뒤에 있음 | 애니메이션 텍스처가 바뀌어 새 층으로 잡힘 | 새 층은 바로 앞 층 다음 자리(수정됨). `target`과 `depth` 비교 |
| 캐릭터가 서 있는 바닥보다 앞에 뜸 | 바닥을 먼저 그려서 더 멀게 잡힘 | 어드벤처면 `rule = feet`. 고정 기능 게임도 됨: 바닥은 경사, 위아래로 붙은 조각(다리, 몸, 머리)은 한 물체로 발 높이에 섬, 먼저 그린 물체 위에 그린 것은 그보다 멀지 않음, 스프라이트 뒤에 그린 화면 폭 그림(인벤토리 막대)과 그 안은 화면 깊이. 추적 기록 `feet floor/object/part/repeat/overlay` (Machinarium). order 규칙 횡스크롤에서 바닥과 캐릭터 사이에 작은 스프라이트(소품, 효과, 빛)를 많이 그린 경우면 `order_weight = 0.02`, `order_curve = 1`. 기록의 `layout` 줄에서 층마다 `cover`(덮는 비율)와 `x`(자리) 확인 (Blasphemous) |
| 칸·그림 안의 인물이 평면 | 인물이 이미 한 장의 그림에 합쳐져 들어옴 | 인물이 어두운 실루엣이면 `silhouette`(그 셰이더에서 어두운 픽셀만 눈마다 옮김). 로그의 `silhouette depth: ... rewritten`, `shift N px` 확인. 밝은 인물은 미해결(AI 깊이) |
| 깊이 단계가 거칢 | 저해상도 버퍼 픽셀 단위로만 이동 | 미해결(캐시를 크게 그리기 예정) |
| `renamed vertex shader N failed to compile` (`'__'` 예약어 오류) | 밑줄로 시작하는 셰이더 출력 이름에 접두사를 붙여 `__`가 생김(LÖVE) | 밑줄로 시작하면 다른 접두사 사용(수정됨) |
| 화면 전체가 평면이고 로그에 `shaders injected 0` | GLSL이 아니라 ARB 어셈블리 프로그램(Cg arbvp1) 또는 고정 기능으로 그림 | ARB는 자동 처리(로그 `ARB vertex program N rewritten`). draw 기록에 `(arbvp)`가 보이면 적용된 것. 고정 기능은 `fixed_function = 1`(기본)이면 정사영 draw의 투영 행렬을 층마다 옮김(Machinarium) |
| 장면이 2~3층으로 뭉치고 `layout events` 줄에 `scratch targets: fbNxK` | 한 프레임에 같은 버퍼를 여러 번 지워 임시 버퍼로 판정됨 | 색까지 지울 때만 셈(스텐실만 지우는 마스크는 제외, Machinarium), 최종 화면(root)은 임시 버퍼로 보지 않음(Rocketbirds는 HUD가 보이는 프레임에서 뭉쳤음) (수정됨) |
| 배경의 일부가 직사각형으로 잘려 앞에 뜸 | 배경 그림 일부를 나중에 다시 그리는 가림막(walk-behind)이 그리는 순서대로 앞으로 나옴 | 고정 기능: 앞서 그린 그림과 같은 텍스처를 같은 위치 대응으로 다시 그리면 그 그림의 층(추적 기록 `(repeats an earlier picture)`). 그사이 그린 물체를 덮는 조각은 앞에 남김(수정됨, Machinarium). 셰이더 경로는 아직 없음 |
| 조각이 만나는 곳에 가로줄·사각형(feet) | 그림을 여러 조각으로 나눠 그려서 좁은 조각마다 자기 아래 끝에 섬 | `plane_tall`(예: 0.12): 이 높이 이상인 조각은 폭과 상관없이 바닥 경사(Samorost 2). 고정 기능 게임은 조각을 자동으로 묶음 |
| 방·배경 전체가 그 앞에 선 캐릭터보다 앞에 나옴(feet, 배경이 화면 아래 끝 깊이보다 가까움) | 배경을 화면 아래 끝 너머까지 닿는 세로 조각으로 그려서, 좁은 조각이 화면 밖 아래의 자기 아래 끝에 섬(`sprite_min`은 `depth_screen`만큼 더 가까이 허용) | `plane_tall`을 캐릭터 키보다 크게 둠(Home: 1 = 화면 높이 절반, 캐릭터 약 0.7). 너무 작으면 캐릭터도 뒤로 기움 |
| 걷거나 스크롤할 때 타일·배경 층이 울렁임(정지하면 멀쩡함) | ① 저해상도 버퍼에서 눈마다 소수 픽셀만큼 옮겨, 소수 위치로 스크롤되는 스프라이트를 두 눈이 다르게 반올림 ② 물체가 들어오고 나가며 층 수가 바뀌어 모든 층 깊이가 따라 미끄러짐 | ① `snap_pixels = 1` ② 래퍼에서 수정됨: 층 수는 최근 최댓값 유지(둘보다 많이 줄면 바로). 걸으면서 `trace_frames`를 몇 프레임 간격으로 걸어 `order group ... depth`가 변하는지 봄 (Axiom Verge 2) |
| SBS에서 고정된 위치에 세로줄이 보이고, 스크롤하면 그림이 그 줄에서 튀거나 밀림(VSync와 무관) | 게임이 저해상도 화면을 정수배가 아니게 늘림("Stretch": AM2R 426px → 2560px = 6.009배, 7px 열 3개). 반쪽 SBS는 눈마다 2:1로 줄여서, 7px 열 뒤의 텍셀 경계는 홀수 열에 걸려 반씩 섞임 → 또렷한 띠와 번진 띠가 고정된 위치에서 갈림 | 게임의 화면 배율을 정수로(AM2R Display Scale 6x, 2560×1600 패널). 확인: 3D를 끈 화면에서 열 폭을 재 6px 아닌 열이 있는지, SBS 캡처에서 번진 경계 비율이 화면 구역마다 다른지 (AM2R 27%→2%) |
| FNA 게임인데 `OGL3D.log`가 생기지 않음 | FNA3D가 Windows에서 Direct3D 11을 고름 | Steam 실행 옵션 `/gldevice:OpenGL`. 환경 변수 `FNA3D_FORCE_DRIVER=OpenGL`은 Steam 재시작(`SteamAPI_RestartAppIfNecessary`) 때 빠짐. 시험만 할 때는 exe 옆 `steam_appid.txt` (Axiom Verge) |
| 래퍼를 넣자 화면이 검음(입체를 꺼도), 래퍼 없이 OpenGL은 정상 | 지오메트리 셰이더가 정점 셰이더의 출력을 넘기지 않음: MojoShader(FNA)는 `#define vs_oT0 gl_TexCoord[0]`처럼 매크로로 옛 내장 변수에 씀 | 래퍼에서 수정됨: 셰이더가 쓰는 매크로의 본문도 셈. 로그의 생성 셰이더에 `gl_TexCoord[0] = gl_in[...]`이 있는지 확인 (Axiom Verge) |
| 장면 전체가 시차 0이거나 한 층으로 뭉침, 추적 기록의 draw가 모두 같은 `fb` 번호 | 엔진이 FBO 하나에 렌더 타깃마다 부착물만 바꿔 그림(FNA): 타깃마다 거는 viewport가 새 묶음(UI)이 되고, 합성 순서가 모든 타깃을 한 임시 버퍼로 봄 | 래퍼에서 수정됨: 묶음과 합성 순서가 FBO + 색 부착물을 타깃으로 셈. 부착물이 바뀐 FBO는 레이아웃 줄에 큰 번호(`fb1073741825` 등)로 나옴 (Axiom Verge) |
| 장면을 앞으로 당기면(`depth_screen` 크게) 아래쪽 물체가 바닥보다 뒤로 꺼짐 | 물체는 `sprite_min`에서 막히는데 바닥은 더 가까워짐 | `sprite_min`이 `depth_screen`을 따라 움직임(수정됨) |
| 한쪽 눈에 장면 일부가 빠지고 로그에 `right-eye copy incomplete (0x8cd7)` | 오른쪽 눈 버퍼 사본에 붙일 텍스처를 만들지 못함. WineD3D가 멀티샘플 텍스처를 고정 저장소로 만들고 그 텍스처 뷰를 붙이는데, 사본이 고정 저장소가 아니면 뷰를 못 만듦(Snufkin) | 래퍼에서 수정됨(`glTexStorage2DMultisample` 추적, 뷰의 원본은 고정 저장소로 복제). 다른 원인이면 `fbo N` 번호로 추적 기록의 부착물 확인 |
| Intel GPU에서 배경(하늘)이 두 눈에서 다르고 로그에 `right-eye copy incomplete (0x8cdd)`가 수백 줄 | WineD3D가 게임이 올린 BC7 압축 텍스처(fmt `0x8e8c`)를 자기 프레임버퍼에 붙이는데, 16:9 비율이라 스테레오 타깃으로 보고 오른쪽 사본을 만듦. 압축 텍스처는 렌더 타깃이 될 수 없어 Intel은 `GL_FRAMEBUFFER_UNSUPPORTED`를 내고(NVIDIA는 통과), 오른쪽 눈에는 그 사본이 바인딩되어 다른 그림이 나옴(Astral Ascent, Blade Assault) | 래퍼에서 수정됨(11-05): 압축 형식(S3TC, RGTC, BPTC, ETC2, ASTC)은 그림으로 보고 사본을 만들지 않음. 로그의 `incomplete` 줄에 부착물(텍스처, 형식, 사본)이 함께 남음 |
| 장면 전체가 먼 끝(최대 분리값 근처)에 한 장으로 붙음 | 평면 2D가 아니라 원근 카메라의 실제 3D 게임. 평면 깊이가 켜져 있으면 자동 Convergence가 꺼져 시작값(3)에 머묾 | `[Flat] enable = 0`(자동 Convergence가 장면 거리에 맞춤, Snufkin은 약 65) |
| 평면 깊이를 끈 게임에서 깊이가 1초에 몇 번씩 출렁임, 로그에 `auto convergence:` 줄이 수백 개(적은 블록의 작은 근거리 값) | 장면이 거의 한 평면이라 수렴값이 맞으면 오프셋 0에서 일치해 2D로 빠지고, 남은 가장자리 블록이 틀린 근거리를 냄 | 래퍼에서 수정됨: 화면 평면의 블록이 나머지의 2배를 넘으면 수렴값을 둠 (SteamWorld Heist) |
| 오른쪽 눈만 색이 다름(새빨감 등) | 색 보정 표(Unity 후처리의 1024×32 띠)를 레이어 캐시로 보고 스테레오로 만들어 오른쪽 눈에서 밀어 버림(Blade Assault) | 래퍼에서 수정됨: 띠 모양(한 변이 다른 변의 4배 초과) 버퍼는 레이어 캐시가 아님 |
| 동영상 컷신에서 오른쪽 눈만 분홍·이상한 색 | 게임이 CPU에서 매 프레임 올리는 동영상 평면(Y·U·V)이 화면 비율이라 오른쪽 사본이 생겼는데 갱신되지 않음 | 래퍼에서 수정됨: CPU에서 올리는 텍스처는 그림(오른쪽 사본 없음, 붙은 프레임버퍼는 모노). 로그 `uploaded from the CPU: a picture`. 동영상은 평면 (Blasphemous 2) |
| 두 눈이 똑같음(UI만 깊이가 있거나 전혀 없음), Unity 2D | ① 조명 스프라이트가 화면의 빛 텍스처(스테레오 버퍼)를 읽어 합성 패스로 판정됨 ② WineD3D가 조명 패스마다 viewport를 걸어 장면이 뒤 묶음(UI)으로 판정됨 | ① 래퍼에서 수정됨: 자기 그림(64px 이상, 띠 아님)도 그리면 조명 스프라이트로 보고 깊이를 줌(추적 기록 `lit sprite`, `lit redraw`), 화면 전체를 덮는 삼각형은 화면 위치 ② `screen_batch = 0`(설치기가 Unity에 기본 적용) |
| 게임 중 draw가 몇 개뿐이고 장면 버퍼에 draw가 없음 | 엔진이 장면을 CPU에서 한 장으로 합쳐 올림(Blade Runner: Enhanced Edition) | 층이 없어 이 방식으로는 안 됨. AI 2D→3D 같은 다른 방식 필요 |
| SBS/상하 출력인데 화면이 그대로 한 장이고 분리값을 바꿔도 변화 없음(덤프는 정상) | 게임 창이 멀티샘플(로그 `virtual back buffer off: ... multisampled`)이라 GL이 창으로 가는 블릿을 거부 | 래퍼에서 수정됨: 멀티샘플 창에는 두 눈을 그림으로 그려 넣음(로그 `output drawn into the window`). 확인은 덤프가 아니라 화면 캡처로 |
| 업스케일을 켜도 게임이 4K로 그림(글씨가 그대로 작음) | 게임이 실행 중에 스스로 고해상도 인식을 켜고 해상도 옵션이 없음(Astral Ascent: SDL) | 업스케일 대신 게임의 배율(scale) 옵션을 씀. 프로필에 `upscale = 0` |
| 업스케일을 켠 Direct3D(WineD3D) 게임이 "응답하지 않습니다"가 뜨고 클릭이 안 먹음 | 표시 창이 WineD3D 렌더링 스레드에 만들어져 메시지를 처리하는 곳이 없고, `HTTRANSPARENT`가 다른 스레드의 게임 창으로 마우스를 넘기지 못함 | 표시 창을 게임 창의 스레드에서 만듦(로그 `window made there`)(수정됨, Samorost 2) |
| 업스케일 게임이 패널 왼쪽 위 1920×1200만 덮음 | 전체 화면 창을 바꾼 척한 해상도 크기로 만듦(Door Kickers: SDL2·WineD3D `SetWindowPos`) | 화면 모서리에 그 해상도 크기로 놓이는 최상위 창을 패널 크기로 키움(수정됨, 12-12) |
| 업스케일 게임에서 표시된 버튼을 눌러도 반응 없고, 확대 전 위치를 눌러야 함 | SteamStub exe의 메시지 루프가 가져오기 표에 안 보여 PeekMessage IAT 훅이 안 걸림 | 게임 창 스레드에 `WH_GETMESSAGE` 훅을 걸어 좌표를 바꿈(로그 `click at … for the game`, 처음 3번)(수정됨, Door Kickers 12-12) |
| exe가 Direct3D 12/9를 쓰는데 OpenGL 모드가 따로 있음 | 실행 스위치(`-ogl` 등)를 Steam이 넘기지 않음 | `[Inject] add_args = -ogl`: 게임이 명령줄을 읽기 전에 붙임. 로그 `command line: "-ogl" appended` 확인(Machinarium) |
| ARB 프로그램인데 모든 draw가 화면 깊이 | 프로그램이 읽는 유닛을 몰라 남은 렌더 타깃을 보고 합성으로 판정, 또는 패스마다 viewport를 걸어 UI 묶음으로 판정 | 조각 프로그램의 `texture[n]`으로 유닛 판별(수정됨), `screen_batch = 0` |
| 위빙 화면에 가로줄(티어링) | 게임이 수직동기화를 끔 | `swap_interval = 1` |
| 게임 기능이 단축키와 같이 켜짐 | 게임이 Ctrl을 무시하고 F키를 봄 | `swallow = 1`(기본) |
| SBS·위아래에서 마우스 커서가 안 보이거나 어느 눈의 그림과도 맞지 않음 | 게임이 Windows 커서를 씀: Windows는 실제 마우스 위치에 커서를 하나만 그림(반쪽 SBS에서 게임의 x는 화면의 x/2와 W/2 + x/2) | 래퍼가 게임이 고른 커서를 두 눈의 같은 위치(화면 깊이)에 그리고, 게임 창 위의 Windows 커서는 투명 커서로 바꿈(`[Overlay] cursor = 1`, 기본). 게임이 커서를 숨기거나 투명 커서를 쓰면 그리지 않음. 로그 `cursor: shape ...`. 화면 캡처에는 그린 커서만 찍힘(수정됨, Intravenous 2: Mercenarism, DK, Astral Ascent) |

### 코드를 고칠 때

- 래퍼 코드는 `ogl3d/` 서브모듈(OGL3D-SR `flato3d` 브랜치)에 있습니다.
- 수정은 일반 규칙으로 하고, 게임 이름으로 분기하지 않습니다.
- 빌드는 `ogl3d\build.ps1`입니다. 빌드한 뒤 작업 중인 게임 말고 **이미 작업한 모든 게임**에 배포하고, DK와 Huntdown 정도는 회귀 확인을 합니다. 한 게임을 위한 수정이 다른 게임을 깨뜨린 적이 있습니다.

## CP5 플레이 검증

- 여러 장면을 실제로 진행합니다. 이동은 `hold`, 점프와 공격은 `key`나 `lclick`을 씁니다. 장면마다 덤프를 남깁니다.
- `flicker_probe = 1`: 두 눈 중 한쪽만 깜빡이는 프레임을 잡아 이미지로 저장합니다. 두 눈에 똑같이 나타나면 게임 효과입니다.
- `frame N:` 줄 사이 시간으로 fps를 확인합니다. 600프레임이 10초면 60fps입니다.
- 끝나면 세이브를 백업으로 되돌리고, 분석 설정을 끄고, 덤프 파일을 지웁니다.

## CP6 사용자 확인

- 원격으로 보는 경우 `output = sbs`로 둡니다. 실행 중 Ctrl+Alt+W로 위빙을 켜고 끌 수 있습니다.
- 자동 실행(gametest)으로 확인할 때도 먼저 `output = sbs`로 바꿉니다. 사용자가 원격으로 지켜보기 때문입니다(설치기 기본값 `auto`는 SR 위빙).
- 사용자가 PC를 쓰는 동안에는 자동 실행(gametest)을 돌리지 않습니다. 창을 앞으로 가져오고 키를 보내기 때문입니다.
- 사용자가 맞춘 값(Ctrl+F7 저장)은 덮어쓰지 않습니다. 바꿔야 하면 이유를 알리고 바꿉니다.

## CP7 기록·배포

1. **`data/game_profiles.json`에 프로필을 추가합니다.**
   - 필드: `id`, `name`, `steam_appid`, `folder`, `exe`, `arch`, `engine`, `api`, `route`, `install`, `remove`, `registry`, `launch_options`(설치기가 Steam 실행 옵션에 넣음, Steam을 끈 상태에서), `ini`, `status`(working / verified), `verified_by_user`, `notes`, `known_issues`, `test`
   - `ini`에는 템플릿과 다른 값만 적습니다.
   - `test.steps`에는 gametest 단계를 적습니다.
2. **`data/GAMES.ko.md`와 영어판 `data/GAMES.md`에 표 한 줄과 메모를 추가합니다(두 목록은 손으로 맞춥니다).**
3. **커밋 순서**
   1. `ogl3d/`에서 커밋 → `git push origin flato3d`
   2. Flato3D 저장소에서 바뀐 서브모듈과 자료를 커밋 → `git push`
   - 커밋 메시지는 영어로 쓰고, 무엇을 왜 바꿨는지 적습니다.
4. **배포:** `installer\src\build.cmd` → `package.ps1` → `dist\Flato3D-SR-<버전>.zip` (GitHub 릴리스는 사용자 확인 뒤).
   - **버전:** 버전과 날짜는 `installer\src\Library.cs`의 `AppInfo` 한 곳에 둡니다. 설치기 창 제목, 상태 보고, 게임 폴더의 `Flato3D_install.json`(`flato3d`), 패키지 폴더·zip 이름, README 첫 줄이 이 값을 씁니다.
   - **GitHub 릴리스마다 새 버전**(`v0.2.0`, `v0.3.0` …)으로 냅니다. 이미 낸 릴리스의 zip이나 태그는 바꾸지 않습니다. 언제 것인지 알 수 없게 되기 때문입니다. 새 릴리스를 낸 뒤 이전 릴리스는 태그와 함께 지웁니다(`gh release delete v<이전> --cleanup-tag`, 최신 버전만 유지). 릴리스 전에 `AppInfo.Version`·`Date`를 올리고 설치기를 다시 빌드합니다.

## 상태 보고 처리 ("상태보고 반영해줘", "이상로그 수정해줘")

설치기의 **상태 보고** 버튼은 게임의 결과(`works` 잘 됨 / `issues` 일부 문제 / `broken` 안 됨)와 근거를 한 폴더에 모읍니다. 결과는 그 게임의 `Flato3D_install.json`(`user_status`)에도 남아 게임 목록의 **상태** 열에 "잘 됨 (내 확인 10-18)"처럼 바로 표시됩니다(초록/주황/빨강). 프로필의 공식 상태("확인됨")는 보고를 반영해 프로필을 고친 뒤 pre-release 설치기부터 바뀝니다.

- **저장 위치**
  - 개발자 PC(OneDrive에 pre-release 폴더가 있으면): `D:\OneDrive\AI\ClaudeCode\Flato3D_github_release\reports\<날짜_시각>_<결과>_<게임>\`. 결과가 없는 예전 폴더는 문제 보고입니다.
  - 그 밖: `%LOCALAPPDATA%\Flato3D\reports\`
  - **GitHub 상태 목록:** "GitHub 상태 목록에도 올리기"(기본으로 켜짐)를 고르면 이슈(`report` 라벨, 문제 보고는 `bug`도)가 생깁니다. GitHub CLI(`gh`)가 로그인돼 있으면(개발자 PC) 설치기가 바로 올리고, 아니면 양식(`status_report.yml`)이 채워진 채 열리고 zip을 만듭니다. 스크린샷과 로그 파일은 보고 폴더에만 남습니다.
  - 이슈가 열리거나 바뀌거나 닫힐 때마다 워크플로(`.github/workflows/status-list.yml`, `.github/scripts/status_list.py`)가 `STATUS.md`, `STATUS.ko.md`, `data/status.json`을 다시 만들어 커밋합니다. 프로필이 있는 게임은 보고가 없어도 목록에 나옵니다. 같은 사람의 최근 보고만 세고, 닫힌(completed) 문제 보고는 처리된 것으로 빠집니다. invalid/duplicate/spam/wontfix 라벨이나 "not planned"로 닫으면 목록에서 빠집니다. 프로필을 바꿔 푸시해도 다시 만듭니다.
- **들어가는 것**
  - `report.txt`: 결과, 메모·증상, 게임·exe·경로·프로필·후보 정보, 자동 선택과 그 근거, `OGL3D.ini` 주요 값, 설치기·Windows·SR 런타임·GPU, 로더 상태, exe 옆 DLL/ini/log 목록, `OGL3D.log`의 이상한 줄·처음·끝
  - 파일: `OGL3D.log`(끝 8MB), `OGL3D.ini`, `Flato3D_install.json`, `Flato3D_loader_*.log`, 그날의 마지막 Ctrl+F12 덤프
  - 스크린샷 `screenshot_NN.*`: 사용자가 체크한 것. 파일 추가, Ctrl+V 붙여넣기(Win+Shift+S 캡처)로 넣습니다. 이 게임의 Steam 스크린샷과 Windows·Game Bar 캡처 중 최근 2시간 것은 체크하지 않은 채 목록에 미리 나옵니다.
  - 경로의 사용자 이름은 `<user>`로 가립니다.
- **명령줄:** `Flato3DInstaller.exe --report "<exe>" --result works|issues|broken --symptom "<메모>" [--image <파일> ...] [--github]`

사용자가 "상태보고 반영해줘"나 "이상로그 수정해줘"라고 하면 다음 순서로 합니다.

1. `reports\` 아래에서 `handled.txt`가 없는 폴더를 오래된 것부터 봅니다. 공개 보고는 `gh issue list -R nautymac/Flato3D-SR --label report --state open`으로 봅니다(내 보고도 같은 이슈로 올라가 있음).
   - **`works`(잘 됨):** 프로필의 `status`를 `verified`로, `verified_by_user`에 날짜와 출력을 적습니다. 그 설정(`OGL3D.ini` 주요 값)을 프로필 `ini`에 반영하고, `GAMES.ko.md`·`GAMES.md`와 후보 목록의 `status`를 고칩니다. 프로필이 없는 게임이면 새로 만듭니다. 그다음 4~6으로 갑니다.
   - **`issues` / `broken`:** 2~6을 합니다.
2. `report.txt`에서 증상, 경로, 설정, 로그의 이상한 줄을 읽고, 스크린샷을 봅니다. 덤프가 있으면 `eyes.py`, `dispmap.py`로 봅니다.
3. 증상에 맞는 체크포인트로 돌아가 원인을 확인하고 고칩니다. CP1 첫 실행 문제, CP3/CP4 깊이 문제, 증상별 표를 참고합니다.
   - 재현이 필요하면 프로필의 `test` 절차로 자동 실행합니다. 사용자가 PC를 쓰는 중이면 기다립니다.
4. 프로필, `GAMES.ko.md`·`GAMES.md`, 증상별 표에 기록하고 커밋·푸시합니다. 그다음 `prerelease.ps1 -Wait`로 pre-release 패키지를 갱신합니다.
5. 보고 폴더에 `handled.txt`를 남깁니다. 날짜, 원인, 수정, 커밋을 적습니다. GitHub 이슈에는 같은 내용으로 답하고 **completed로 닫습니다**(`gh issue close N --reason completed`). 그러면 상태 목록에서 그 문제가 처리됨으로 바뀝니다. `works` 보고도 처리하면 닫습니다(닫혀도 플레이어 상태로 셈).
6. 사용자에게 무엇을 고쳤는지, 다시 확인할 것이 무엇인지 알립니다.

---

## 함정 모음

- **파일 인코딩:** PowerShell 5.1의 `Get-Content`/`Set-Content`로 소스를 다시 쓰지 않습니다. UTF-8 한글이 cp949로 깨집니다. Edit 도구나 Python(`newline=''`)을 씁니다.
- **줄바꿈:** 작업 폴더 파일은 CRLF(BOM 없음)입니다. `core.autocrlf=true`.
- **백슬래시:** Python 문자열 안의 `\a`, `\s` 같은 백슬래시는 다른 문자로 바뀝니다. JSON에 경로를 넣은 뒤에는 제어 문자가 없는지 확인합니다.
- **DLL 잠김:** 게임이 실행 중이면 DLL이 잠겨 복사가 실패합니다. 배포 전에 프로세스를 확인합니다.
- **Steam 중복 실행:** 게임이 이미 실행 중이면 Steam이 "이미 실행 중" 창을 띄웁니다. 자동 실행 전에 확인합니다.
- **프레임 3 멈춤:** 자동 실행에서 가끔 생깁니다. 한 번 더 실행합니다(재시도 반복문 사용).
- **덤프 크기:** 4K 덤프는 장당 16MB입니다. 끝나면 지웁니다.
- **세이브:** 플레이 테스트 전에 백업하고, 끝나면 되돌립니다. Steam Cloud는 로컬 변경을 올리므로 따로 처리할 필요가 없었습니다.
- **Defender 오탐 (2026-10-18~):** x64 로더 `version.dll`이 `Trojan:Win32/Cloxer`로 진단되어 격리됩니다(클라우드 판정이라 다시 빌드해도 곧 다시 걸림, x86은 아직 아님). 이 PC는 로더 경로들(`loader\bin`, `dist`, pre-release의 `loader`와 zip, WineD3D 게임들의 `version.dll`)을 예외로 등록했습니다. 새 게임에 설치하면 그 `version.dll`도 설치기의 **Defender 예외**로 등록해야 합니다. 증상: 설치기에 "version.dll 없음", 게임은 평면.
- **GPU:** Flato3D-SR은 NVIDIA용입니다. 하이브리드 노트북은 설치기가 `HKCU\Software\Microsoft\DirectX\UserGpuPreferences`에 `GpuPreference=2;`를 기록합니다.
- **AMD/Intel GPU의 WineD3D 비디오 메모리:** WineD3D는 NVIDIA 드라이버에서만 VRAM 크기를 읽습니다. 다른 GPU에서는 작은 추정값을 쓰다가 텍스처를 많이 올리는 게임에서 `Out of adapter memory`로 `CreateTexture`를 거부하고, 게임은 NULL 텍스처를 쓰다 죽습니다(Guns, Gore & Cannoli, Radeon RX 7600M XT: 시작 8초 뒤 `ggc.exe+0x29bf82` 접근 위반). 설치기가 NVIDIA가 없는 PC의 WineD3D 게임에 `HKCU\Software\Wine\AppDefaults\<exe>\Direct3D`의 `VideoMemorySize = "4096"`(문자열, MB)을 기록합니다(0.3.6). WineD3D 메시지는 `WINEDEBUG=warn+d3d,warn+d3d9`를 주고 exe의 stderr를 파일로 받으면 보입니다.
- **게임 해상도와 화면 비율:** 게임 해상도가 창과 비율이 다르면(새로 설치한 Unity 게임의 1024×768 등) 렌더 타깃이 mono로 남아 평면이 됩니다. 게임 옵션에서 화면 해상도로 맞춥니다. Intel Arc(3D One)에서는 같은 설치기가 **Intel Arc 모드**로 켜집니다(AstraDepth3D가 있거나 NVIDIA 없이 Intel GPU만 있을 때, `installer.ini`의 `mode =`로 강제 가능): 출력은 SBS뿐, 업스케일은 기본으로 켬(`upscale_window = 0`: 래퍼가 게임을 DPI 인식으로 만들어 게임 창이 패널 크기가 되고, 게임은 화면 비율이 같은 표준 해상도(권장 1920×1200)로 그리며 래퍼가 그 그림을 창에 맞게 늘리고 마우스 좌표를 되돌림. 게임에는 그 비율의 표준 해상도만 보임. 1707×1067 같은 비표준 크기는 게임이 거부함(Shank "No valid display modes"), 12-12. 게임이나 WineD3D가 전체 화면 창을 그 해상도 크기로 만들면 래퍼가 패널 크기로 키움(로그 `made as large as the screen`). 마우스는 게임 창 스레드의 `WH_GETMESSAGE` 훅으로 바꾸므로 메시지 루프가 어느 모듈에 있든 걸림(SteamStub exe 포함). 창 모드 전체 화면(borderless)은 바탕화면 해상도로 그리므로 업스케일이 안 됨: 전용 전체 화면으로 둠(Door Kickers `bBorderless="false"`). 래퍼 자체 창(GL→D3D11 interop)은 Intel에서 쓰지 않음), 설치기가 AstraDepth3D의 `gamelist.json`(Program Files, 관리자 권한)에 게임을 `type 1`(SBS)로 넣고 AstraDepth3D 재시작을 안내합니다. AstraDepth3D는 exe 이름과 경로의 마지막 두 요소(`<폴더>\<exe>`)로 게임을 찾고, 켜질 때만 목록을 읽습니다. Intel 드라이버(32.0.101.8991)에서 WineD3D의 ARB 탐침 프로그램(`C[A0.x + 65]` 오프셋 검사)은 원본도 실패하므로 로그의 `ARB vertex program 1: stereo rewrite failed ... offset '65' is out of range`는 무해합니다.
- **측정 중 값이 바뀜:** 덤프 로그의 `separation N%`가 ini 값과 다르면 누군가 Ctrl+F3/F4를 눌렀습니다(`separation ... flat screen depth` 줄). 측정값은 그 분리값으로 환산합니다.
- **데스크탑에 위빙이 남음:** SR 렌즈를 켠 게임이 끄지 않고 종료하면 렌즈가 켜진 채 남습니다. 새 프로그램의 렌즈 끄기나 SRSession 재시작으로는 안 풀리고, `Restart-Service 'SR Service'`(관리자)로 풉니다.
- **알려진 미해결:** 캐릭터가 바닥 앞에 뜸, 저해상도 캐시의 거친 깊이 단계, 합쳐진 그림 안의 밝은 인물, 프레임 3 멈춤.

## 도구 위치

| 도구 | 위치 |
| --- | --- |
| 설치기 (GUI·명령줄) | `installer\` (`build.cmd` → `installer\bin\Flato3DInstaller.exe`) |
| 자동 실행 | `tools\analysis\gametest.ps1` |
| 시차 지도, 영역 시차, 애너글리프 | `tools\analysis\dispmap.py`, `maskdisp.py`, `eyes.py` |
| draw별 이미지 모음, 캐시 확대 | `tools\analysis\sheet.py`, `cachecrop.py` |
| 메모리 문자열 검색, export 이름 | `tools\analysis\memstr.py`, `peexp.py` |
| 셰이더 컴파일 시간 | `tools\analysis\gstime\` |
| 멈춤 분석 (모든 스레드 스택) | `tools\stackdump\` |
| 멈춤 재현·잠금 주인·스택 이름 붙이기 | `tools\hang\` ([README](../tools/hang/README.ko.md)) |
| WineD3D 이름 바꾸기 | `tools\wined3d_rename.py` |
| 후보 목록 다시 만들기 | `tools\library_survey\` (`api_research.json`에 수동 조사 결과) |
