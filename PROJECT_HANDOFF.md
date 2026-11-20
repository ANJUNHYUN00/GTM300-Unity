# GTM300 AR 글래스 프로젝트 — 인수인계 문서

작성일 2026-11-17 · 대상 경로 `C:\Users\82104\GTM300_Unity`

> 이 문서 하나로 맥락 없이 이어받을 수 있게 썼습니다.
> **먼저 §9(함정 모음)와 §11(작업 규칙)을 읽으세요.** 여기 적힌 것들은 전부 실제로 한 번씩 당해서 시간을 크게 쓴 항목입니다.

---

## 1. 프로젝트 개요

PANACEA **GTM300** 스마트글래스용 Unity AR 앱.
MAXST AR SDK 기반이며, 현재는 **AR 아바타/자막을 시야 어디에 어떻게 띄울지 결정하는 레이아웃 실험** 단계입니다.

원래 목표는 이미지 마커 기반 AR이었으나, **Windows에서 카메라를 쓸 수 없어 경로를 변경**했습니다(§4 참조). 지금은 카메라를 전혀 쓰지 않고 **IMU(머리 추적) + 글래스 디스플레이**만으로 동작합니다.

---

## 2. 환경

| 항목 | 값 |
|---|---|
| 프로젝트 경로 | `C:\Users\82104\GTM300_Unity` |
| Unity | **2022.3.62f1** (Built-in Render Pipeline) |
| SDK | `GTM300_MAXSTARSDK_Unity_6.2.1_240717.unitypackage` |
| 개발 가이드 | `GTM300 AR SDK 개발가이드 v0.3` (24.08.23) |
| 패키지명 | `com.panacea.gtmsdk2` |
| 라이선스 키 | `AqMkEkknzALn2j0gbzeBQbswhs17KPNce/J6/nmSyTE=` |
| Api Compatibility | **.NET Framework** (`apiCompatibilityLevel: 3`) |
| Min SDK | Android API 26 |
| 빌드 타깃 | Windows Standalone, Intel 64-bit |
| 빌드 출력 | `Build/GTM300_Unity.exe` |
| 실행 로그 | `%USERPROFILE%\AppData\LocalLow\Panacea\GTM300_Unity\Player.log` |
| 튜너 저장값 | 같은 폴더의 `gtm300_layout.json` |

> **라이선스 키는 패키지명에 종속**됩니다. `com.panacea.gtmsdk2` 를 바꾸면 키를 새로 발급받아야 합니다.

### 하드웨어 연결

GTM300은 **모니터처럼 붙는 글래스**입니다. 영상(HDMI)과 데이터/전원(USB)이 따로 들어갑니다.

```
글래스 ──①── [페네시아 HDMI→USB-C 젠더] ──②── 노트북 USB-A
                      └──③── 노트북 HDMI
```

- ① 마이크로 코엑셜 USB-C 케이블 (글래스 ↔ 젠더)
- ② micro 5pin → USB-A (USB 2.0 데이터 + 전원 5V/500mA)
- ③ HDMI (1080p VESA)

Windows 설정에서 반드시 **디스플레이 확장**(복제 아님). 글래스는 **1920×1080, Display 2** 로 잡혀야 합니다.

---

## 3. 현재 상태 — 되는 것

마지막 검증: 2026-11-17 07:12 빌드

```
Display.displays : 2개   [0] 2880x1800 노트북   [1] 1920x1080 글래스
EyeLeft  targetDisplay=1  rect=(0,0,1,1)      ← LeftOnly 적용됨
ARCamera targetDisplay=0                      ← 노트북 창에도 같은 내용 표시
Open port : COM3                              ← IMU 연결
[GTM300-TUNER] 초기값  구성=아바타+자막  자막=모든 문장  눈=LeftOnly
컴파일 에러 0
```

- 글래스 디스플레이 출력 정상
- IMU(머리 회전) 수신 정상
- 사진 아바타 + 자막 표시, 실시간 조정 패널 동작
- 라이선스 통과

---

## 4. 현재 상태 — 막힌 것

### 카메라 (이미지 트래킹 불가)

Windows가 **글래스 카메라를 인식하지 못합니다.** 진단 코드로 확인한 결과:

```
연결된 카메라 장치: 1개
  [0] "Camera Sensor OV02C10"  front=True     ← 노트북 내장 웹캠
```

글래스 카메라는 목록에 **아예 없습니다.** 게다가 그 유일한 웹캠마저 Windows 카메라 앱에서도 검은 화면이라 차단된 상태입니다.

SDK 코드를 보면 빌드된 앱은 `Configuration.CameraType` 값을 **장치 인덱스**로 사용합니다:

```csharp
// CameraDevice.cs
if (Application.platform == OSXEditor || WindowsEditor)
    cameraType = WebcamType;        // 에디터에서만 Webcam Type 설정 사용
else
    cameraType = (int)CameraType;   // 빌드 앱은 CameraType 을 인덱스로
```

장치가 1개뿐이라 **인덱스를 바꿔도 선택지가 없습니다.**

**해결 시도 경로** (미완):
1. Windows 설정 → 개인 정보 및 보안 → 카메라 → **"데스크톱 앱이 카메라에 액세스하도록 허용"** 확인
2. 삼성 노트북(갤럭시 북) 자체 카메라 차단 — Samsung Settings / `Fn`+카메라키 / 물리 셔터
3. 다른 앱이 카메라 점유 중인지 (Teams, Zoom, 이전 빌드 앱)
4. **안드로이드 빌드로 전환** — 폰 후면 카메라를 쓰면 이 문제가 통째로 사라집니다. 가이드의 주 경로이기도 합니다

### 양안 정합 ("사람이 두 명")

OST 모드에서 `SetWearableEye()` 가 화면을 좌/우 절반으로 나눠(Side-by-Side) 그리는데, **글래스가 이를 합치지 못해 두 명으로 보였습니다.**

→ **`LeftOnly` 모드를 기본값으로** 두어 우회 중입니다. 왼쪽 눈 카메라가 화면 전체를 쓰고 오른쪽은 끕니다.
→ 글래스를 3D(SBS) 모드로 전환할 수 있다면 `Stereo` 가 정답일 수 있습니다. **미검증.**

---

## 5. 작업 타임라인

### 10-23 — 환경 구축

- 개발가이드 2종 정독 (GTM300 AR SDK v0.3, GTM-200 User Guide v1.2)
- `Downloads` 에서 SDK 패키지 발견, gzip 무결성 및 2,753 엔트리 확인
- **패키지 내부를 직접 열어 실제 API 조사** (§8) — 가이드와 다른 점 다수 발견
- Unity Hub로 빈 프로젝트 생성 (2022.3.62f1)
- `.unitypackage` 를 직접 전개해 **526개 애셋을 GUID(.meta) 보존하며 배치** (Unity 임포트 대화상자 없이)
- `Configuration.asset` 에 라이선스 키 주입, `ProjectSettings.asset` 에 패키지명/API 레벨/minSdk 선적용
- `GTM300Setup.cs` 자동화 에디터 스크립트 작성
- IMU 리더 2종 작성 (`GTM300ImuReader`, `GTM200SerialReader`)

### 10-27 — 이미지 트래킹 시도, 카메라 벽에 부딪힘

- ImageTracker 씬 자동 생성 기능 구현
- **`Arial.ttf` 예외로 씬 생성이 중단되는 문제** 발견·수정 (§9-1)
- `.2dmap` 타깃 자동 연결 구현 — 공식 `ImageTrackableEditor` 의 드래그&드롭 동작을 재현
- **`TouchController` 가 Selectable 을 못 찾아 `Start()` 에서 죽는 문제** 수정 (§9-3)
- **MAXST 샘플의 `Display.displays[1]` 인덱스 버그** 발견·수정 (§9-2)
- `GTM300Diagnostics.cs` 작성 — 실행 상태를 Player.log 에 자동 리포트
- 진단 결과 **카메라가 노트북 웹캠 1개뿐**임을 확인 → 이미지 트래킹 경로 보류

### 11-03 — 카메라 없는 경로로 전환

- `5. IMU 테스트 씬` — 색 큐브 6개, 머리 돌려 찾기
- `6. AR 데모 씬` — 시선 조준 + 응시 선택(dwell select) 홀로그램
- `7. 아바타 레이아웃 데모` — 좌/우/상/하 4배치를 시선으로 전환
- `GTM300TextUtil` / `GTM300RuntimeFont` — 런타임 OS 폰트 로더

### 11-04 — VS Code 환경

- `.vscode/settings.json` (Library 인덱싱 제외가 핵심), `extensions.json`, `launch.json`
- `CLAUDE.md` 작성 — VS Code 쪽 AI가 맥락을 바로 잡도록

### 11-06 — 사진 아바타

- 사용자 제공 인물 사진의 **배경을 투명하게 제거** (테두리 연결 영역만 플러드필, 흰 상의 보존)
- `8. 사진 아바타 데모 씬` — 왼쪽 하단 고정, 실행 즉시 표시
- `GTM300RuntimeTuner` 1차 — 실행 중 키보드 조정 + JSON 저장
- **VS Code 쪽에서 `GTM300EyeLayout.cs`, `GTM300RuntimeTunerEditor.cs` 추가** (슬라이더 패널 포함)

### 11-12 — 선택 축 추가

- 화면 구성 3종(아바타만 / 아바타+자막 / 자막만), 자막 내용 2종(모든 문장 / 핵심 단어)
- 자막을 아바타에서 **독립된 오브젝트로 분리** — 각각 켜고 끄고 위치·크기 따로
- ⚠ 이때 **튜너를 전면 재작성하면서 VS Code 쪽 작업을 깨뜨림** (§10 참조)

### 11-16~17 — 복구

- 세이프 모드 발생, 컴파일 에러 10개 — 전부 `GTM300RuntimeTunerEditor.cs` 의 구 API 참조
- 에디터 확장을 새 API에 맞춰 재작성
- **슬라이더·버튼 패널 UI 복원** + 새 선택 축 통합
- 눈 모드 로직 중복 제거 → `GTM300EyeLayout` 으로 통합
- `GUI.skin.font` 에 OS 폰트 주입 (패널 한글 깨짐 방지)

---

## 6. 파일 맵

```
Assets/
├── Editor/GTM300/
│   ├── GTM300Setup.cs                64KB  모든 자동화 메뉴. 씬 생성·설정 주입
│   └── GTM300RuntimeTunerEditor.cs    4KB  튜너 Inspector 확장 (저장값→씬 기본값 굳히기)
├── Scripts/GTM300/
│   ├── GTM300RuntimeTuner.cs         21KB  ★ 실행 중 조정 패널 (슬라이더/버튼) + 저장
│   ├── GTM300EyeLayout.cs             3KB  ★ 눈 모드 단일 진입점 (Stereo/LeftOnly/RightOnly)
│   ├── GTM300PhotoAvatar.cs           2KB  사진 아바타 페이드인 + 부유
│   ├── GTM300ImuSceneController.cs    7KB  디스플레이 활성화 + 양안 구성 + 카메라 차단
│   ├── GTM300ImuReader.cs             9KB  IMU 읽기 (리플렉션, SDK 버전 무관)
│   ├── GTM300Diagnostics.cs           8KB  실행 상태 자동 리포트
│   ├── GTM300TextUtil.cs              3KB  런타임 OS 폰트 로더
│   ├── GTM300RuntimeFont.cs           1KB  Text 에 폰트 주입 후 활성화
│   ├── GTM300GazeInteractor.cs        4KB  시선 조준 + 응시 선택 (IGTM300Gazeable)
│   ├── GTM300ArTarget.cs              4KB  홀로그램 오브젝트
│   ├── GTM300MenuButton.cs            2KB  시선 메뉴 버튼
│   ├── GTM300LayoutMenu.cs            3KB  4배치 전환 메뉴
│   ├── GTM300AvatarIdle.cs            1KB  프리미티브 아바타 모션
│   ├── GTM300ImageTrackerController.cs 15KB 이미지 트래킹 (MAXST_AR 심볼 가드)
│   └── GTM200SerialReader.cs          8KB  PC용 GTM-200 UART (.NET Framework 가드)
├── GTM300/Textures/avatar_01.png          배경 제거된 아바타 (512×768 RGBA)
└── Scenes/
    ├── GTM300_PhotoAvatar.unity       ★ 현재 주력
    ├── GTM300_AvatarLayout.unity        4배치 비교
    ├── GTM300_ImuTest.unity             색 큐브
    └── GTM300_ImageTracker_OST/VST.unity 카메라 복구 시 사용
```

★ = 지금 주로 건드리는 파일

---

## 7. 에디터 메뉴 (`GTM300`)

| 메뉴 | 내용 |
|---|---|
| `0.` 전체 자동 설정 | Player 설정 + 라이선스 + ImageTracker 씬 |
| `1.` Player 설정 | 패키지명, .NET Framework, minSdk, `MAXST_AR` 심볼 |
| `1b.` MAXST_AR 심볼 동기화 | SDK 유무 감지해 심볼 on/off |
| `2.` 라이선스 주입 | Configuration 에 키 + Wearable Type |
| `3.` ImageTracker 씬 | 타깃 `.2dmap` 자동 연결까지 |
| `3c.` 열린 씬에 타깃 연결 | 씬 재생성 없이 타깃만 |
| `4.` Build Settings 등록 | |
| `5.` IMU 테스트 씬 | 카메라 불필요 |
| `6.` AR 데모 씬 | 시선 인터랙션 |
| `7.` 아바타 레이아웃 데모 | 4배치 비교 |
| **`8.` 사진 아바타 데모** | **현재 주력** |
| `9.` 설치 상태 진단 | 막히면 이것부터 |

생성된 씬은 **Build Settings 0번에 자동 등록**됩니다.

---

## 8. SDK 실측 정보 (가이드와 다름 — 중요)

패키지 내부를 직접 열어 확인한 값입니다.

| 항목 | 실제 값 |
|---|---|
| 네임스페이스 | **`maxstAR`** (소문자 m) — `MaxstAR` 아님. 대소문자 틀리면 컴파일 불가 |
| PanaceaDevice | `Assets.MaxstAR.Script.Panacea` 네임스페이스 |
| Configuration 애셋 | `Assets/Resources/MaxstAR/Configuration.asset` |
| 라이선스 필드 | `AbstractConfigurationScriptableObject.LicenseKey` (public string) |
| Wearable 열거형 | `WearableCalibration.WearableType.{None, OpticalSeeThrough}` — `NONE` 아님 |
| 샘플 필드명 | `ImageTrackerSample.arCamera`, `.canvasTrackable` |
| 트래커블 맵 키 | `ImageTrackableBehaviour.TrackableName` |
| 눈 카메라 | `SetWearableEye()` 가 런타임에 `EyeLeft`/`EyeRight` 생성, **targetDisplay=1 고정** |

### ⚠ IMU API 불일치

개발가이드 v0.3(24.08.23)은 이렇게 안내합니다:

```csharp
PanaceaDevice.GetInstance().GetEulerAngles();   // "Pitch,Roll,Yaw,timestamp;"
PanaceaDevice.GetInstance().GetQuaternion();    // "z,y,x,w,timestamp;"
```

그러나 **보유 중인 240717 빌드에는 두 메서드가 없습니다.** `Panacea.dll` 심볼을 확인한 결과 노출되는 것은 `GetIMUData` 계열뿐이고, 공개 API는 **`GetIMUDataAsString()`** 하나입니다.

→ `GTM300ImuReader` 가 `GetEulerAngles` → `GetQuaternion` → `GetIMUDataAsString` 순으로 탐색해 **있는 것을 자동 사용**합니다. 나중에 v0.3 대응 빌드로 교체하면 코드 수정 없이 첫 번째 경로로 넘어갑니다.
→ 오일러각 정밀도가 중요해지면 **Panacea에 v0.3 대응 SDK 빌드를 요청**하는 것이 가장 확실합니다.

---

## 9. 함정 모음 — 반드시 읽을 것

### 9-1. 폰트: `GetBuiltinExtraResource` 를 쓰지 말 것

```csharp
AssetDatabase.GetBuiltinExtraResource<Font>("Arial.ttf")      // ❌ 예외
AssetDatabase.GetBuiltinExtraResource<Font>("LegacyRuntime.ttf") // ❌ 이 프로젝트엔 없음
```

Unity 2022에서 `Arial.ttf` 가 제거됐고, 대체재인 `LegacyRuntime.ttf` 도 이 프로젝트에 없습니다.
**예외가 던져져 씬 생성이 통째로 중단됩니다.** 실제로 두 번 당했습니다.

→ `GTM300TextUtil.GetFont()` 로 **런타임에 OS 폰트**를 가져옵니다 (맑은 고딕 → 나눔고딕 → Segoe UI → Arial 순).
→ UI Text 는 `enabled=false` 로 만들고 `GTM300RuntimeFont` 가 Awake 에서 폰트를 넣고 켭니다.
→ **OnGUI 패널도 마찬가지**입니다. Unity 내장 GUI 폰트에는 한글 글리프가 없어서 `GUI.skin.font` 를 교체하지 않으면 전부 네모로 나옵니다.

### 9-2. MAXST 샘플의 디스플레이 인덱스 버그

```csharp
if (Display.displays.Length > 0 && !Display.displays[1].active)   // 0인데 [1] 접근
```

디스플레이가 1개면 `IndexOutOfRangeException` 으로 **Awake 에서 앱이 즉사**합니다.
샘플 5개(`HomeSceneManager`, `ImageTrackerSample`, `MarkerTrackerSample`, `ObjectTrackerSample`, `QrCodeTrackerSample`)를 `> 1` 로 수정해 뒀습니다. **원본은 `.bak` 백업.**
SDK를 다시 임포트하면 이 수정이 날아갑니다. 재적용하세요.

### 9-3. TouchController 는 Selectable 이 최소 1개 필요

```
InvalidOperationException: Sequence contains no elements
  at TouchController.getFirstSelectableOrNull ()
```

Canvas에 Button 등 Selectable이 하나도 없으면 `.First()` 가 터져 `Start()` 가 중단됩니다.
→ 씬 생성 시 반투명 더미 버튼을 하나 넣습니다.

### 9-4. `Camera.allCameras` 는 꺼진 카메라를 뺀다

한쪽 눈 카메라를 끄면 `Camera.allCameras` 로는 **다시 찾을 수 없습니다.**
→ `GTM300EyeLayout` 이 `GameObject.Find` 로 우회합니다. 눈 카메라를 직접 찾지 말고 **반드시 `GTM300EyeLayout.Apply()` 를 쓰세요.**

### 9-5. OST 렌더링 규칙

- **검은색 = 투명.** 카메라 `clearFlags = SolidColor`, `backgroundColor = black`
- 아바타·아이콘 이미지는 **배경이 투명한 PNG**여야 함. 아니면 밝은 네모 판으로 보임
- 좌/우 눈 카메라는 **Display 1 고정 출력.** 글래스가 2번 디스플레이가 아니면 아무것도 안 보임
- **에디터 Play 로는 OST 확인 불가.** 반드시 빌드해야 함
- `OnGUI` 는 **주 디스플레이(노트북)에만** 그려집니다. 조정 패널이 글래스에 안 뜨는 건 정상

### 9-6. 시선 레이캐스트

조준을 막으면 안 되는 오브젝트(레티클, 아바타, 그리드)는 **Collider 를 제거**해야 합니다.

### 9-7. 화면 녹화

- `ARCamera` 가 `targetDisplay=0` 이라 **노트북 창에 같은 내용이 이미 표시**됩니다. `Win+G` 로 녹화 가능
- 글래스 신호 그대로는 OBS → 디스플레이 캡처 → **디스플레이 2**
- ⚠ OST라 화면 녹화는 **배경이 검정**입니다. 현실 위에 겹친 모습은 **렌즈 너머를 폰으로 촬영**해야 나옵니다

---

## 10. 실행 중 조정 패널

노트북 화면 좌상단에 뜹니다. 제목 줄을 드래그해 옮길 수 있습니다.

```
아바타 조정 — 글래스에 바로 반영

조정 대상   [ 아바타 ] [ 자막 ]        ← 둘은 독립된 위치·크기

좌우  [-] ──●────── [+]  -0.38
상하  [-] ───●───── [+]  -0.20
거리  [-] ───●───── [+]   1.60
크기  [-] ───●───── [+]   1.00

화면 구성   [ 아바타만 ] [ 아바타+자막 ] [ 자막만 ]
자막 내용   [ 모든 문장 ] [ 핵심 단어 ]
눈 모드     [ 1 양안 ] [ 2 왼쪽 눈 ] [ 3 오른쪽 눈 ]

[ 저장 ] [ 저장값 불러오기 ] [ 기본값 ]
```

**키보드**: `Tab` 대상전환 · `←→↑↓` 이동 · `Q/E` 거리 · `[ ]` 크기 · `C` 화면구성 · `V` 자막내용 · `1/2/3` 눈모드 · `S` 저장 · `R` 기본값 · `H` 패널 숨기기 · `Shift` 미세조정

모든 축은 **독립 조합**됩니다 (예: 자막만 + 핵심 단어 + 왼쪽 눈).
자막 문구는 Inspector 의 `fullSentence` / `keywords` 에서 변경.
`S` 저장 → `gtm300_layout.json` → **다음 실행부터 복원**.
Inspector 의 **"저장된 값을 씬 기본값으로 반영"** 버튼으로 씬에 굳힐 수 있습니다.

---

## 11. 작업 규칙

이 프로젝트는 **여러 AI 세션이 동시에 손댔고, 그래서 한 번 크게 깨졌습니다.**

1. **파일을 고치기 전에 반드시 현재 내용을 읽을 것.**
   11-12에 튜너를 통째로 재작성하면서 다른 세션이 만든 슬라이더 패널과 에디터 확장을 날렸습니다. 복구에 하루가 걸렸습니다.
2. **통째로 덮어쓰지 말고 필요한 부분만 수정할 것.**
3. **파일을 쓴 뒤 바이트 수/줄 수로 실제 반영을 검증할 것.** 전송이 조용히 실패한 적이 있습니다.
4. **스크립트 수정 후에는 Unity 창을 클릭해 컴파일이 끝났는지 먼저 확인할 것.** 컴파일 전에 빌드하면 옛 코드가 그대로 들어갑니다. `Library/ScriptAssemblies/*.dll` 타임스탬프로 확인 가능하지만, **플레이어 빌드는 별도 경로로 컴파일**되므로 이 방법이 항상 맞지는 않습니다.
5. **SDK 타입은 가능하면 리플렉션으로 접근할 것.** SDK 버전이 바뀌어도 컴파일이 깨지지 않습니다.
6. **추측하지 말고 `Player.log` 를 먼저 읽을 것.** 이 프로젝트의 문제는 거의 전부 로그에 답이 있었습니다.

### 로그에서 볼 것

```
[GTM300-DIAG] DISPLAY        → Display.displays 개수 (2여야 정상)
[GTM300-DIAG] CAMERA DEVICES → 카메라 목록
[GTM300-IMU]  ...            → 양안 구성 / 디스플레이 활성화
[GTM300-EYE]  ...            → 눈 모드 적용
[GTM300-TUNER] ...           → 현재 구성/자막/눈/위치
[GTM300-UI] 폰트: ...        → OS 폰트 로드 성공 여부
>>> 트래킹 성공/실패          → 이미지 트래킹 (현재 미사용)
```

---

## 12. 다음에 할 일

### 우선순위 높음
- [ ] **아바타 기본 위치 재조정.** `x=-0.38` 은 계산상 중심에서 23%밖에 안 벗어나 "왼쪽 하단"이 아닙니다. 실기기에서 슬라이더로 맞춘 뒤 Inspector 버튼으로 씬에 굳히기
- [ ] **자막 글자 크기.** 현재 설정으로는 1080 화면에서 약 17px로 렌더돼 작습니다. 슬라이더로 키우고 저장
- [ ] **양안 정합 결론.** 글래스를 3D(SBS) 모드로 바꿀 수 있는지 확인. 가능하면 `Stereo`, 아니면 `LeftOnly` 확정

### 우선순위 중간
- [ ] 자막을 말풍선 형태로 (현재는 평문)
- [ ] 레이아웃 비교 실험 설계 — 어떤 배치/구성이 가독성이 좋은지 기록 남기기

### 보류 중
- [ ] **카메라 문제 해결** → 이미지 트래킹 복귀 (`MAXST_AR` 심볼 + 메뉴 3번)
- [ ] **안드로이드 빌드 검토** — 폰 후면 카메라를 쓰면 카메라 문제가 사라지고, 가이드의 주 경로와도 일치합니다. 카메라가 필요해지면 이 쪽이 현실적입니다
