# GTM300 AR 글래스 프로젝트

> 이 파일은 Claude Code가 자동으로 읽습니다. 이 폴더를 VS Code로 열고 Claude에게
> 바로 작업을 시키면 됩니다. 아래 내용이 전부 맥락으로 들어갑니다.

## 한 줄 요약

PANACEA **GTM300** 스마트글래스용 Unity AR 앱. MAXST AR SDK 기반.
현재 **카메라 기반 트래킹은 막혀 있고**, IMU(머리 추적) + 글래스 디스플레이로 UI/아바타를 띄우는 단계.

---

## 1. 환경 (확인된 사실)

| 항목 | 값 |
|---|---|
| 프로젝트 경로 | `C:\Users\82104\GTM300_Unity` |
| Unity | **2022.3.62f1** |
| SDK | `GTM300_MAXSTARSDK_Unity_6.2.1_240717.unitypackage` (임포트 완료) |
| 패키지명 | `com.panacea.gtmsdk2` |
| 라이선스 키 | `AqMkEkknzALn2j0gbzeBQbswhs17KPNce/J6/nmSyTE=` |
| Api Compatibility | **.NET Framework** (SerialPort 때문에 필수) |
| Min SDK | Android API 26 |
| 빌드 타깃 | Windows (Standalone), Intel 64-bit |
| 빌드 출력 | `Build/GTM300_Unity.exe` |

### SDK 실제 API (중요 — 가이드와 다름)

| 항목 | 실제 값 |
|---|---|
| 네임스페이스 | **`maxstAR`** (소문자 m) — `MaxstAR` 아님 |
| PanaceaDevice | `Assets.MaxstAR.Script.Panacea` 네임스페이스 |
| Configuration 애셋 | `Assets/Resources/MaxstAR/Configuration.asset` |
| 라이선스 필드 | `AbstractConfigurationScriptableObject.LicenseKey` |
| Wearable 열거형 | `WearableCalibration.WearableType.{None, OpticalSeeThrough}` |
| 샘플 필드명 | `ImageTrackerSample.arCamera`, `.canvasTrackable` |
| 트래커블 맵 키 | `ImageTrackableBehaviour.TrackableName` |

---

## 2. 현재 상태

### 동작하는 것
- 글래스가 **Display 1 (1920x1080)** 로 인식됨
- `SetWearableEye()` 가 `EyeLeft` / `EyeRight` 카메라를 만들어 **targetDisplay=1** 로 출력
- IMU: `COM3` 포트 열림, 머리 움직임 수신
- 라이선스 통과, 빌드 에러 0

### 막힌 것
- **카메라**: Windows가 차단. `WebCamTexture.devices` 가 노트북 내장 웹캠 1개(`OV02C10`, front)만 반환.
  **글래스 카메라는 Windows에 잡히지 않음.** → 이미지 트래킹 불가.
  - Windows 카메라 앱에서도 까만 화면 확인됨
  - 해결하려면: Windows 카메라 권한(데스크톱 앱 포함) / 삼성 노트북 자체 차단 / 물리 셔터 확인

### 미해결 이슈
- **"사람이 두 명으로 보임"** — OST 양안 렌더링이 글래스에서 합쳐지지 않음.
  `GTM300RuntimeTuner` 에서 `2`키(왼쪽 눈만)로 한 명으로 만들 수 있음. 기본값이 `LeftOnly`.

---

## 3. 파일 구조

```
Assets/
├── Editor/GTM300/
│   └── GTM300Setup.cs           ← 모든 자동화 메뉴 (에디터 전용)
├── Scripts/GTM300/
│   ├── GTM300ImuReader.cs             IMU 읽기 (리플렉션, SDK 버전 무관)
│   ├── GTM300ImuSceneController.cs    디스플레이 활성화 + 양안 구성 + 카메라 차단
│   ├── GTM300RuntimeTuner.cs          실행 중 키보드 조정 + 저장
│   ├── GTM300PhotoAvatar.cs           사진 아바타 (페이드인 + 부유)
│   ├── GTM300GazeInteractor.cs        시선 조준 + 응시 선택 (IGTM300Gazeable 인터페이스 포함)
│   ├── GTM300ArTarget.cs              홀로그램 오브젝트
│   ├── GTM300MenuButton.cs            시선 메뉴 버튼
│   ├── GTM300LayoutMenu.cs            4배치 전환 메뉴
│   ├── GTM300AvatarIdle.cs            프리미티브 아바타 모션
│   ├── GTM300TextUtil.cs              런타임 OS 폰트 로더
│   ├── GTM300RuntimeFont.cs           Text 에 폰트 주입 후 활성화
│   ├── GTM300Diagnostics.cs           실행 상태 자동 리포트 (디스플레이/카메라/트래킹)
│   ├── GTM300ImageTrackerController.cs  이미지 트래킹 (MAXST_AR 심볼로 가드)
│   └── GTM200SerialReader.cs          PC용 GTM-200 UART 리더 (.NET Framework 가드)
└── GTM300/Textures/avatar_01.png      배경 제거된 아바타 이미지 (512x768 RGBA)
```

---

## 4. Unity 상단 `GTM300` 메뉴

| 메뉴 | 하는 일 |
|---|---|
| `0.` 전체 자동 설정 | Player 설정 + 라이선스 + ImageTracker 씬 |
| `1.` Player 설정 | 패키지명, .NET Framework, minSdk, MAXST_AR 심볼 |
| `2.` 라이선스 주입 | Configuration 에 키 + Wearable Type |
| `3.` ImageTracker 씬 | 타깃 2dmap 자동 연결까지 |
| `5.` IMU 테스트 씬 | 카메라 불필요, 색 큐브 6개 |
| `6.` AR 데모 씬 | 시선 인터랙션 홀로그램 |
| `7.` 아바타 레이아웃 데모 | 4배치(좌/우/상/하) 시선 전환 |
| **`8.` 사진 아바타 데모** | **현재 주력. 왼쪽 하단 사진 아바타 + 실시간 튜너** |
| `9.` 설치 상태 진단 | 막히면 이것부터 |

씬은 생성 시 **Build Settings 0번에 자동 등록**됩니다.

---

## 5. 실행 중 키보드 조작 (`GTM300RuntimeTuner`)

글래스를 쓴 채 PC 키보드로 조정합니다. 화면 좌상단에 현재 상태가 계속 표시됩니다.

### 선택 축

| 축 | 값 | 키 |
|---|---|---|
| 구성 요소 | 아바타만 / 아바타+자막 / 자막만 | `C` |
| 자막 내용 | 모든 문장 / 핵심 단어 | `V` |
| 눈 모드 | 양안 / 왼쪽만 / 오른쪽만 | `1` `2` `3` |
| 조정 대상 | 아바타 ↔ 자막 | `Tab` |

- 모든 축은 **독립적으로 조합**됩니다 (예: 자막만 + 핵심 단어 + 왼쪽 눈).
- 자막 문구는 Inspector 의 `fullSentence` / `keywords` 에서 바꿉니다.
  기본값: `안녕하세요, 무엇을 도와드릴까요?` / `인사, 무엇, 도움`
- 핵심 단어 모드는 `keywordFontScale`(기본 1.35배) 만큼 글자가 커집니다.

### 위치·크기

```
←→↑↓   이동          Q / E   가까이 / 멀리      [ / ]  축소 / 확대
S 저장   R 초기화   H 안내 표시 토글   Shift 같이 누르면 10배 미세 조정
```

**아바타와 자막은 각각 따로** 위치·크기를 가집니다. `Tab` 으로 대상을 바꿔가며 조정하세요.

저장 위치: `%USERPROFILE%\AppData\LocalLow\Panacea\GTM300_Unity\gtm300_layout.json`
`S` 로 저장하면 **다음 실행부터 그 값으로 시작**합니다 (위치·크기·구성·자막·눈 모드 전부).

### 글래스 화면 녹화

- `ARCamera` 가 **targetDisplay=0** 이라 **노트북 창에 같은 내용이 이미 표시**됩니다. `Win+G` 로 그 창을 녹화하면 됩니다.
- 글래스 신호 그대로 받으려면 OBS → 디스플레이 캡처 → **디스플레이 2 (1920x1080)**.
- ⚠ OST 라 화면 녹화는 **배경이 검정**으로 나옵니다. 현실 위에 겹친 모습은 **렌즈 너머를 폰으로 촬영**해야 나옵니다.

## 6. 작업 루프

1. Unity 창 클릭 → **컴파일 끝날 때까지 대기** (우측 하단 스피너)
2. `GTM300` 메뉴에서 씬 생성
3. `File → Build And Run`
4. 로그 확인: `%USERPROFILE%\AppData\LocalLow\Panacea\GTM300_Unity\Player.log`

### 로그에서 볼 것
```
[GTM300-DIAG] DISPLAY        → Display.displays 개수 (2여야 정상)
[GTM300-DIAG] CAMERA DEVICES → 카메라 목록
[GTM300-IMU]  ...            → 양안 구성 / 디스플레이 활성화
[GTM300-TUNER] ...           → 현재 위치/크기/눈 모드
>>> 트래킹 성공/실패          → 이미지 트래킹 상태
```

---

## 7. 반드시 지킬 것 (실제로 당한 것들)

### 폰트
`AssetDatabase.GetBuiltinExtraResource<Font>("Arial.ttf")` **절대 쓰지 말 것.**
Unity 2022 에서 `Arial.ttf` 가 제거됐고, 이 프로젝트에는 대체재인 `LegacyRuntime.ttf` 도 없습니다.
**예외가 던져져 씬 생성이 통째로 중단됩니다.**
→ `GTM300TextUtil.GetFont()` 로 **런타임에 OS 폰트**를 가져오고, Text 는 `enabled=false` 로 만든 뒤
`GTM300RuntimeFont` 가 Awake 에서 폰트를 넣고 켭니다.

### 디스플레이 인덱스
MAXST 샘플에 버그가 있습니다:
```csharp
if (Display.displays.Length > 0 && !Display.displays[1].active)   // ← 0인데 [1] 접근
```
디스플레이가 1개면 `IndexOutOfRangeException` 으로 **Awake 에서 앱이 즉사**합니다.
샘플 5개(`HomeSceneManager`, `ImageTrackerSample`, `MarkerTrackerSample`, `ObjectTrackerSample`,
`QrCodeTrackerSample`)를 `> 1` 로 수정해 뒀습니다. 원본은 `.bak` 백업.

### OST 렌더링
- 검은색 = 투명. 카메라 `clearFlags = SolidColor`, `backgroundColor = black`
- 아바타/아이콘 이미지는 **배경이 투명한 PNG**여야 함. 아니면 밝은 네모 판으로 보임
- 좌/우 눈 카메라는 **Display 1 로 고정 출력**. 글래스가 2번 디스플레이가 아니면 아무것도 안 보임
- **에디터 Play 로는 OST 확인 불가.** 반드시 빌드해야 함

### 시선 레이캐스트
조준을 막으면 안 되는 오브젝트(레티클, 아바타, 그리드)는 **Collider 를 제거**해야 합니다.

---

## 8. 다음에 할 만한 것

- [ ] 양안 정합 맞추기 (`2`키 한 명 모드로 쓸지, Stereo 를 보정할지 결정)
- [ ] 아바타 위치 확정 후 `gtm300_layout.json` 값을 씬 기본값으로 반영
- [ ] 텍스트를 말풍선 형태로 (현재는 평문)
- [ ] 카메라 문제 해결 시 이미지 트래킹 복귀 (`MAXST_AR` 심볼 + 메뉴 3번)
- [ ] 안드로이드 빌드 검토 — 폰 후면 카메라를 쓰면 카메라 문제가 사라짐

---

## 9. Claude 에게

- 스크립트 수정 후에는 **Unity 창을 클릭해 컴파일이 끝났는지 먼저 확인**시킬 것.
  컴파일 전에 빌드하면 옛 코드가 그대로 들어갑니다 (여러 번 당함).
- 파일을 쓴 뒤에는 **바이트 수/줄 수로 실제 반영을 검증**할 것.
- SDK 타입은 가능하면 **리플렉션**으로 접근 (SDK 버전이 바뀌어도 컴파일이 깨지지 않음).
- 추측하지 말고 **`Player.log` 를 먼저 읽을 것.** 이 프로젝트의 문제는 대부분 로그에 답이 있었습니다.
