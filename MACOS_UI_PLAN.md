# macOS 팝오버 UI와 공통 표시 로직 — 분석·계획

작성: 2026-10-08 KST. 상태: PR 1~6(#21·#22·#23·#24·#26·#28, Mac 0.2.0), 공통 검사 단일 실행(#25), build.sh 실행 중 앱 보호(#27)는 병합됐습니다. 남은 순서는 [4-2](#4-2-남은-작업-순서와-담당-2026-10-08-결정)를 봅니다. 진행 중 조정은 [4-1](#4-1-진행-중-조정-2026-10-08)을 봅니다.

## Context
- 목표: macOS 메뉴바 UI를 Windows 트레이 패널과 같은 구성의 팝오버로 바꾸고, Windows 변경을 macOS에 쉽게 반영하는 구조를 만든다.
- 분석 기준: `main` = `1384177`. Windows 2.2.3, Mac 0.1.5(build 6).
- 이 문서는 클라우드 세션에서 소스만 읽고 작성했습니다. 빌드·실행은 하지 않았습니다. "추정"으로 표시한 항목은 실제 Mac에서 확인이 필요합니다.

---

## 1) 현재 상태 요약

**macOS 버전의 위치**
- 별도 저장소·별도 브랜치가 아니라 **main의 `Mac/` 폴더**입니다. PR #12(10-03 병합)로 들어왔고 이후 #13~#19도 병합됨. `feature/macos-native`는 main에 모두 포함.
- 공통 코드는 별도 라이브러리가 아니라 `Shared/SharedSources.props`가 루트 원본 20개를 Mac 프로젝트·`Shared.Tests`에 **링크**하는 방식입니다. Windows는 루트 `*.cs` glob으로 같은 파일을 컴파일합니다.
- AGENTS.md 분담: Windows = ChatGPT(WinForms·Windows csproj), macOS = 사용자 Mac의 Claude Code(`Mac/`), 공통 원본은 양쪽이 PR로 수정.

---

## 2) 구조 분석과 공통 라이브러리 분리안

### 2-1. macOS 기술 스택
- `net10.0-macos27.3`, `osx-arm64`, .NET macOS 바인딩의 **네이티브 AppKit**(NSStatusItem·NSWindow·NSMenu·NSAlert). 알림 UserNotifications, 로그인 항목 SMAppService. Avalonia·MAUI·WebView 없음.
- NuGet은 `Microsoft.Data.Sqlite 10.0.12` 하나. 자체 서명(ad-hoc), 샌드박스 없음.

### 2-2. 코드 분류

| 구분 | 파일 |
|---|---|
| 공유(링크 20개) | AgentSchedule, UsFederalHolidays, Phase2Models, ProviderStatusClient, ProviderStatusPages, StatusMonitor, UsageStore, QuotaJsonContext, AccountQuota{Models,Client,Parsers,Policy,Monitor}, RecommendationNotifications, NetworkRefreshScheduler, TrayPresentation, StatisticsAnalysis, DisplayFormatting, AppPaths, MacCliPaths |
| Windows 전용 | Program, TrayApplicationContext, StatusWindow, AccountQuotaView, StatisticsWindow, MeasurementDialog, AutoStartManager, WindowsProviderNames, LiveStatusProbe, LiveQuotaProbe, SelfTest·SmokeTest·UI 검사 |
| Mac 전용 | Mac/Program, MacApplication, MacStatusWindow, MacStatisticsWindow, MacStatusIcon, MacServices |

### 2-3. 복사해서 따로 고친 부분 (이미 어긋남)
화면과 무관한데 양쪽 호스트에 따로 있는 로직입니다. Windows 변경이 Mac에 안 넘어가는 주원인입니다.

| 로직 | Windows | Mac | 현재 차이 |
|---|---|---|---|
| Provider 표시명(OpenAI→ChatGPT) | `WindowsProviderNames` | `MacStatusWindow.ProviderName` | 같음(중복만) |
| 시간표 영역 문구 | `StatusWindow.UpdateStatus` | `MacStatusWindow.Update` | Windows는 "다음:"에 " · 주말+공휴일" 등 접미사·상세 Tooltip, Mac은 별도 줄. 공휴일+주말 겹치면 Mac은 공휴일만 |
| Provider 카드 문구·Tooltip | `StatusWindow.UpdateProviders` | `MacStatusWindow.Update` | 제목 공백·"↗" 차이, Tooltip 항목 수 차이 |
| 조회 시각 문구 | "최근 조회 시도 / 다음 조회 / 공식 상태 확인 중…" | "Checked: / Next check:" | 문구·조건 다름 |
| 저장 오류 표시 | 바뀔 때만 표시, 복구 시 지움 | 매초 덮어쓰고 지우지 않음 | 동작 다름 |
| 한도 문구·색 | `AccountQuotaView` | `MacStatusWindow.QuotaText` | 구분자, " KST", "이전 조회값" 표시, 잔여량별 색 유무 |
| 사용 경험 기록 | `TrayApplicationContext.RecordMeasurement` | `MacApplication.RecordAsync`/`SaveMeasurementAsync` | `UsageMeasurement` 생성 코드 복사. Windows는 메모 창 **전** 시각·상태 캡처, Mac은 **후**. 오류 문구 다름 |
| 기록 메뉴 항목 | `StatusWindow.CreateRecordingMenu` | `MacStatusWindow.RecordMenu` | 구조 같음 |
| 공휴일 토글 흐름·문구 | `SetHolidayAdjustmentAsync` | `ChangeHolidayAsync` | 문구 다름 |
| 통계 요약·설명 문구 | `StatisticsWindow` | `MacStatisticsWindow` | 문구 다름 |
| 시작·매초 갱신·종료 순서 | `TrayApplicationContext` | `MacApplication` | 큰 흐름 같음, 세부 다름 |

PR #14에서 HTTP 설정, 알림 문구, 네트워크 재조회 제한은 이미 공통으로 옮겼습니다.

### 2-4. 검사 공유 현황
- 공통 검사 파일 10개(Schedule, HolidaySchedule, ProviderStatus, Monitor, Storage, HolidayStorage, HolidayMonitor, AccountQuota, AccountQuotaMonitor, PortablePlatform)는 **이미 Windows `SelfTest`와 `Shared.Tests`(net10.0)가 함께 실행**합니다.
- Windows만 실행하는 것:
  - `AutoStartTests`: 레지스트리를 쓰므로 Windows 전용이 맞습니다.
  - `TrayPresentationTests`: 대부분 플랫폼 무관이지만 `StatusWindow.FormatRemaining`, `WindowsProviderNames`, System.Drawing 아이콘에 걸려 있습니다. 둘로 나누면 공통 부분을 함께 쓸 수 있습니다.
  - `AccountQuotaClientTests`: Windows 경로를 예시로 씁니다. OS별 예시로 나누면 공통으로 쓸 수 있습니다.
- Mac UI 검사는 `MacApplication.RunSmokeAsync`(앱 안 `--smoke-test`) 하나뿐입니다.

### 2-5. 분리 기준: "필수 로직은 공통, UI는 각 OS 네이티브"

**결론: 이 기준을 따릅니다.** 현재 구조도 이미 이 방향입니다. Windows는 WinForms, Mac은 AppKit으로 UI가 나뉘어 있고, 핵심 로직 20개는 공통입니다. 남은 문제는 **UI가 아닌 로직이 아직 각 UI 호스트 파일 안에 남아 있다는 점**입니다(2-3 표). 이것들을 공통 영역으로 내리고, UI 파일에는 "그리기와 OS 연동"만 남기는 것이 이번 분리의 범위입니다.

**경계 정의**

| 층 | 들어가는 것 | 위치 |
|---|---|---|
| A. 핵심 로직(이미 공통) | 시간표·DST·공휴일, 공식 상태 조회·판정, 권고, 계정 한도 조회·주기, SQLite, 통계 계산, 알림 문구, 네트워크 재조회 제한 | 루트 공통 원본 20개 |
| B. 앱 흐름 로직(지금 호스트에 중복, 공통으로 이동) | 시작 순서(DB 초기화→공휴일 설정 읽기→모니터 시작), 매초 갱신과 알림 판정, 공휴일 토글 저장 흐름, 사용 경험 기록 생성(`UsageMeasurement`)과 메모 제한, Refresh·절전 복귀·네트워크 재조회, 종료 순서 | 새 공통 원본 |
| C. 화면 상태 데이터(경계 영역, 결정 5-1) | 패널에 무엇을 보일지: 상태·권고·**톤(enum)**·카운트다운·조회 시각, 그리고 표시 문구 | 공통 또는 각 OS |
| D. 네이티브 UI(각 OS) | 레이아웃, 컨트롤, 색·글꼴, 클릭·우클릭·팝오버·트레이, 대화상자, 자동 실행(레지스트리/SMAppService), OS 알림 API, 아이콘 그리기 | Windows: `StatusWindow` 등 / Mac: `Mac/` |

**C층(표시 문구)의 판단: 공통에 두는 것을 권장합니다.**
- 공통에 둘 때:
  - 문구는 "정상", "GO", "다음 조회" 같은 **판정 결과를 사람이 읽는 말로 바꾼 것**입니다. 그래서 의미상 로직에 가깝습니다.
  - 지금 Mac과 Windows가 어긋난 지점 대부분이 바로 이 문구입니다(2-3 표). 공통에 두면 Windows 문구 변경이 Mac에 자동으로 따라옵니다.
  - 색은 공통에 두지 않고 톤 이름만 둡니다. Mac은 다크 모드용 시스템 색, Windows는 기존 RGB로 각자 매핑합니다.
- 각 OS에 둘 때:
  - OS 관례에 맞춘 문구(예: "로그인 시 자동 실행", 메뉴 항목 이름)를 자유롭게 쓸 수 있습니다.
  - 대신 지금처럼 문구가 계속 어긋나고, 변경을 손으로 옮겨야 합니다.
- 절충안:
  - 패널 본문 문구(시간표·카드·조회 시각·한도)는 공통으로 둡니다.
  - OS 고유 항목(자동 실행 문구, 메뉴 구성, 단축키, Tooltip/팝오버 방식)은 각 OS에 둡니다.
  - 이 안을 권장합니다.

**공통 영역의 형태(링크 vs 라이브러리)**
- 권장: 지금의 링크 방식(`Shared/SharedSources.props`)을 유지합니다.
  - `Shared.Tests`가 net10.0으로 공통 원본을 컴파일하므로, 공통 코드에 WinForms/AppKit이 섞이면 바로 빌드가 실패합니다. 기준이 이미 강제되고 있습니다.
- 실제 `AiBurgerClock.Core`(net10.0) 라이브러리로 바꾸려면 다음 비용이 듭니다(확인된 사실).
  - 공통 타입이 전부 `internal`이라 `InternalsVisibleTo` 또는 `public` 전환이 필요합니다.
  - `ProviderStatusClient`(34행)·`AccountQuotaClient`(207행)가 `typeof(...).Assembly` 버전을 User-Agent·CLI 클라이언트 버전으로 보냅니다. 라이브러리로 옮기면 라이브러리 버전이 나가므로, 호스트가 앱 버전을 넘기게 바꿔야 합니다.
  - Windows csproj(ChatGPT 담당) 변경과 단일 EXE publish 재검증이 필요합니다.
- 경계를 지키는 효과는 링크 방식과 같으므로, 라이브러리 전환은 마지막 선택 단계로 둡니다.

**분리 순서**
1. **B층 일부 + C층**: `ProviderNames`(표시명), `StatusPanelModel`·`QuotaPanelModel`(표시 데이터 + 톤 + 본문 문구, 현재 Windows 문구 기준 골든 검사), `UsageMeasurementFactory`(메모 창 **전에** 캡처하는 Windows 방식)와 메모 1,000자 제한.
2. **B층 나머지**: 새 공통 원본 `AppCoordinator`(가칭)로 옮깁니다. (2026-10-08: 매초 갱신·알림 판정(7a)만 먼저 진행하고 나머지는 보류. 4-2)
   - 대상: 시작·갱신·공휴일 토글·기록 저장·종료 순서.
   - 호스트와는 이벤트/콜백으로 연결합니다. UI 호스트는 "표시해", "알림 띄워", "메모 물어봐"만 구현합니다.
   - Windows `TrayApplicationContext`를 크게 바꿔야 하므로 1단계 뒤에 별도로 진행합니다.
3. **통계 문구**: 요약·No data·설명 문구를 `StatisticsAnalysis` 쪽으로 옮깁니다.
4. **검사 정리**
   - `TrayPresentationTests`를 공통 부분과 Windows 아이콘 부분으로 나눕니다.
   - `AccountQuotaClientTests`는 OS별 예시로 나눕니다.
   - 새 공통 검사는 `Shared.Tests`와 Windows `SelfTest` 양쪽에 등록합니다. 그러면 Windows self-test의 공통 부분은 Mac에서도 같은 검사로 돌아갑니다. (#25 이후에는 `SharedTestSuite` 한 곳에만 등록합니다.)
5. (선택) `AiBurgerClock.Core` 라이브러리 전환.

**각 OS에 남는 것(분리 후)**
- Windows:
  - `StatusWindow`·`AccountQuotaView`·`StatisticsWindow`·`MeasurementDialog`(그리기만)
  - `TrayApplicationContext`(NotifyIcon·메뉴·Windows 이벤트 연결)
  - `AutoStartManager`, 아이콘 그리기
- Mac:
  - 팝오버 패널, 통계 창, 메모 NSAlert
  - NSStatusItem·메뉴, `MacStatusIcon`, `MacServices`(알림·SMAppService)

---

## 3) UI 구현 계획 (macOS)

### 3-1. 팝오버 구현 방식 (현재 AppKit 그대로 가능)
- **클릭 구분**
  - 지금은 `statusItem.Menu = menu`라서 왼쪽 클릭에도 메뉴가 뜹니다. `Menu`를 비우고 `statusItem.Button`에 Action과 `SendActionOn(LeftMouseUp | RightMouseUp)`을 지정합니다.
  - 동작 시점의 `NSApplication.SharedApplication.CurrentEvent`로 왼쪽·오른쪽을 구분합니다. control-클릭은 오른쪽으로 취급합니다.
- **왼쪽 클릭**: `NSPopover`를 `Behavior = Transient`로 띄우고 버튼 아래에 붙입니다. 바깥을 클릭하면 닫힙니다. Accessory 앱이라 표시 직전에 `NSApplication.Activate()`가 필요합니다(현재 `Show()`와 같은 방식).
- **오른쪽 클릭**: Refresh / 한도 회복 알림(체크, 기본 꺼짐; #59 연결 때 추가) / 한도 조기 초기화 알림(체크, 기본 꺼짐; #70 연결 때 추가) / 로그인 항목 설정 열기… / 종료(⌘Q)만 있는 짧은 NSMenu를 버튼 아래에 띄웁니다.
- **패널 내용**: 새 `MacStatusPanel`(NSViewController)이 Windows 순서 1)~8)을 `NSStackView`로 세로 배치합니다.
  - 현재 절대 좌표 방식(`MacStatusWindow`)을 대체합니다.
  - 기존 `MacStatusWindow`(NSWindow)와 "상태 창 열기" 메뉴는 제거합니다. 클릭했을 때만 표시합니다(결정 5-3).
  - 고정 표시가 필요한 경우는 **Mac 전용 데스크탑 위젯**으로 향후 별도 개발합니다(BACKLOG 등록 대상, 이번 범위 밖).
- **Provider 카드**
  - 둥근 배경 `NSBox`(Custom)에 시스템 배경색을 씁니다.
  - 카드 전체 왼쪽 클릭은 `NSClickGestureRecognizer`로 받아 `ProviderStatusPages.For`를 엽니다.
  - 카드 `NSView.Menu`에 기록 메뉴를 지정하면 AppKit이 오른쪽 클릭과 control-클릭을 자동 처리합니다.
- **문구·글꼴**: 자동 실행 문구는 "로그인 시 자동 실행", 글꼴은 시스템 글꼴을 씁니다.
- **색(결정 5-4)**: 색 바탕에 흰 글자를 쓰지 않습니다. **흰 바탕에 글자 색만 바뀌는 형태**로 합니다.
  - 바탕: 라이트 모드는 흰색, 다크 모드는 시스템 배경색입니다. `NSColor.ControlBackground` 계열 의미 색으로 자동 전환됩니다.
  - 글자색: 공통 톤(enum)을 Mac에서 색으로 매핑합니다. 다크 모드에서도 읽히도록 `SystemGreen`·`SystemOrange`·`SystemRed`·`SecondaryLabel` 사용을 권장합니다(추정, 실제 대비 확인 필요).
  - 적용 범위(결정 5-4): 팝오버의 상태 제목·Provider 카드·한도 행, 그리고 **메뉴바 아이콘**입니다. 메뉴바 아이콘은 지금 색 원 안에 흰 F/B입니다. 이를 흰(다크 모드는 어두운) 원 바탕에 색 글자 F/B로 바꿉니다.
- **메뉴바 아이콘 주의**
  - 메뉴바 밝기는 시스템 모드와 배경화면에 따라 바뀝니다. 그래서 아이콘을 외형(appearance)에 맞춰 다시 그려야 합니다.
  - 방법은 두 가지입니다(추정): `NSImage`를 그리기 핸들러로 만들어 외형마다 다시 그리게 하거나, 버튼의 `EffectiveAppearance` 변경을 감지해 다시 만듭니다.
  - 0.1.2에서 겪은 "비활성 메뉴바에 아이콘이 안 보이는 문제"가 재발하지 않는지 실제 Mac 두 화면에서 확인해야 합니다. 현재 `MacStatusIcon.VerifyImages` 픽셀 검사도 새 색 규칙에 맞게 바꿉니다.
  - 구현(PR 6): 그리기 핸들러 이미지(`NSImage.ImageWithSize`)로 메뉴바의 외형에서 매번 그립니다. 화면마다 메뉴바 밝기가 달라도 각자 맞는 원이 그려집니다. 밝은 메뉴바에서 흰 원의 경계가 묻히지 않도록 같은 색의 1.5pt 테두리를 둡니다(결정 4).

### 3-2. 제약·주의 (추정 포함)
- **기록 메모 창**: transient 팝오버는 모달 NSAlert(기록 메모 창)이 뜨면 닫힙니다(추정). 메모 기록은 팝오버를 먼저 닫고 NSAlert를 띄운 뒤 저장 후 다시 여는 흐름으로 합니다. Windows는 저장 후 `ShowNearTray`로 다시 엽니다.
- **팝오버 크기 고정**: 현재 Mac 창은 430×720pt입니다. Windows 구성(카드 3개 + 버튼 + 체크박스 2개)은 약 380×560pt로 추정합니다(실측 필요). 한도 화면은 같은 영역 안에서 스크롤합니다.
- **듀얼 모니터**: 팝오버는 클릭한 메뉴바의 버튼에 붙습니다. 0.1.2에서 겪은 비활성 메뉴바 표시 문제와는 별개로 실제 확인이 필요합니다.
- **매초 갱신**: 팝오버가 열려 있을 때만 패널을 갱신하고, 같은 문구면 다시 쓰지 않습니다(Windows와 같은 방식). 이렇게 해야 한도 영역 스크롤과 선택이 유지됩니다.

### 3-3. 한도 표시: Mac은 항상 표시(전환 없음)

**결정(2026-10-08, 결정 10): Mac 팝오버는 상태 카드와 한도를 한 화면에 항상 함께 표시합니다. Windows의 "한도 보기"↔"상태 보기" 전환은 Mac에 넣지 않습니다.**
- 이유
  - 팝오버는 클릭할 때만 잠깐 여는 화면이라, 한 번 열어 상태와 한도를 같이 보는 편이 편합니다.
  - 높이 문제는 PR 5의 화면 높이 맞춤으로 해결했습니다. 낮은 화면에서는 한도 영역만 줄여 스크롤합니다.
- 한도 구간 제목은 공통 `개인 계정 사용량`이고 행마다 사용량 막대를 둡니다(결정 15, 0.4.0).
- 이 계획 초안에 있던 나머지 항목은 이미 반영했습니다.
  - 한도 행의 톤별 글자색: PR 4.
  - ⓘ → Tooltip(결정 5-5): PR 4.
  - 문구를 `QuotaPanelModel`로 맞추기: PR 4.
- **Windows와의 차이(의도된 OS별 레이아웃)**
  - Windows: 트레이 패널에서 "한도 보기" 버튼으로 카드 자리를 한도로 바꿉니다. 그때 아래 안내 줄이 `QuotaPanelModel.Caption`으로 바뀝니다.
  - Mac: 한도를 카드 아래 별도 구간에 항상 표시하고, 아래 안내 줄은 조회 시각 2줄 그대로입니다.
  - Mac은 `QuotaPanelModel`의 `ShowQuotas`·`ShowStatus`·`ToggleDetail`·`Caption`을 쓰지 않습니다. 한도 구간의 본문 문구와 톤은 양쪽이 같습니다.
  - 공통 원칙(레이아웃은 각 OS)에 따른 차이입니다. Windows가 한도를 패널에 함께 표시하게 되면 결정 9(정렬 규칙)를 따릅니다.

### 3-4. 패널 데이터가 Windows와 같은 로직에서 나오는지

| 요소 | 데이터 출처 | 차이 |
|---|---|---|
| 상태·전환까지·US 오프셋 | 공통(`AgentSchedule`, `TrayPresentation`, `DisplayFormatting`) | 같음. Mac은 "●" 없음 |
| 다음 전환 + 주말/공휴일 | 공통 snapshot, 문구는 각자 | 위 2-3 참조 |
| 권고·Official 라벨 | 공통(`RecommendationPolicy`) | 같음. 카드 제목 형식·Tooltip은 다름 |
| 조회 시각 | 공통(`StatusMonitor`) | 문구·조건 다름 |
| 한도 | 공통(`AccountQuotaMonitor`, `DisplayFormatting.ResetCountdown`) | 문구·색 다름 |
| 체크박스 | 공휴일은 공통 DB 설정, 자동 실행은 OS별 | 정상적인 차이 |

공통 모델(2-5의 1)을 쓰면 표의 "문구 다름"은 모두 없어지고, 색·글꼴만 OS별로 남습니다.

---

## 4) PR 단위와 순서

**작업 흐름(결정 5-2)**
- 개선안은 메인 채팅에서 확정하고, 확정된 공통 개선은 지시받은 쪽이 **공통 영역 PR**로 올립니다(2026-10-28 변경, AGENTS.md "기획과 결정: 메인 채팅").
- 상대 플랫폼 담당은 그 PR을 받아 자기 UI에 맞춰 반영합니다.
- 반영할 수 없는 부분은 이유와 대안을 담아 "재검토 회신"으로 PR 코멘트에 남깁니다.
- 이 규칙은 AGENTS.md "작업 분담" 절에 추가합니다(아래 PR 0).

| # | PR | 작성 | 확인 |
|---|---|---|---|
| 0 | 문서 PR(이 문서 포함). 1) AGENTS.md에 위 작업 흐름·분리 원칙 추가 2) "별도 테스트 프로젝트는 없습니다" 문구를 Shared.Tests 현황에 맞게 수정 3) Mac 버전 규칙(csproj만 수정) 링크 4) BACKLOG에 이 작업과 "Mac 데스크탑 위젯(향후)" 추가 | 클라우드 세션 | 문서만 |
| 1 | 공통: `ProviderNames`, `StatusPanelModel`, `QuotaPanelModel`(데이터·톤·본문 문구) + 골든 검사(현재 Windows 문구). 아직 어느 호스트도 사용 안 함 | Mac 로컬 챗 | Shared.Tests, `-p:EnableWindowsTargeting=true` Windows 컴파일. PR 본문에 "공통 원본 변경"과 Windows 확인 요청 |
| 2 | Windows: `StatusWindow`·`AccountQuotaView`가 PR1 모델 사용. 화면 변화 없음 | ChatGPT | Windows self-test·smoke, 렌더 PNG 비교, 재검토 회신 |
| 3 | 공통(B층 일부): `UsageMeasurementFactory`, 메모 제한, 공휴일 피드백 문구, 기록 메뉴 항목 목록 | Mac 로컬 챗 | PR1과 같음 |
| 4 | Mac: 상태 아이콘 왼쪽 클릭→팝오버, 오른쪽 클릭→짧은 메뉴(Refresh/로그인 항목 설정 열기…/종료 ⌘Q), "상태 창 열기"와 상태 NSWindow 제거. 팝오버 안은 PR1 모델로 Windows 순서 배치. **(앞당김)** 카드 오른쪽/control-클릭 기록 메뉴(PR3 공통 코드)와 메모 흐름, 한도 ⓘ→줄별 Tooltip, 불투명 배경과 대비 4.5:1 이상의 톤 색 | Mac 로컬 챗 | build.sh, smoke(새 레이아웃 검사), 실제 클릭·바깥 클릭·듀얼 모니터 |
| 5 | Mac: 카드 **전체** 왼쪽 클릭(공식 페이지)과 카드에만 hover·손가락 커서. 정렬 개선: 한도를 Provider별 박스(카드와 같은 모양, 클릭 없음)에 넣고, 제목은 바깥 기준선·박스 안 글자는 같은 x(결정 9). 작은 화면에서는 한도 영역만 줄여 스크롤. 기록 메뉴·메모 흐름은 PR 4로 옮겼습니다 | Mac 로컬 챗 | smoke(글자 시작 x·hover 대비·화면 높이), 실제 조작(카드 클릭·기록·메모 흐름) |
| 6 | Mac 0.2.0: 메뉴바 아이콘의 흰(다크 모드는 어두운) 원 바탕+색 글자 F/B와 다크 모드 연동, MACOS_PORT 기록, 버전 0.2.0(`Version`·`AssemblyVersion`·`FileVersion`·`ApplicationVersion` 함께). "한도 보기" 전환은 넣지 않습니다(3-3, 결정 10). ⓘ→Tooltip과 팝오버의 불투명 배경·톤 색은 PR 4로 옮겼습니다 | Mac 로컬 챗 | 라이트/다크·두 화면 스크린샷, 다크 모드 메뉴바의 아이콘 표시(바탕·글자 대비, 비활성 화면 포함), 아이콘 픽셀 검사 갱신 |
| 8 | 공통 검사 정리(**한 PR**): `TrayPresentationTests`의 OS와 무관한 부분(아이콘 색 우선순위·Tooltip·알림 제목)과 `AccountQuotaClientTests`의 CLI 프로토콜·파싱·재시도 부분을 새 공통 검사로 옮기고 `SharedTestSuite`에 등록. 원래 파일에서는 옮긴 부분을 지우고 Windows 전용(트레이 아이콘 픽셀, Windows 경로 예시)만 남김 | ChatGPT | Windows self-test(건수 이동 확인). Mac은 PR HEAD에서 Shared.Tests·build.sh로 macOS 통과 확인(역슬래시 경로 등) 후 PR 코멘트 |
| S | 공통: 통계 요약·No data·설명·읽기 실패·소표본 문구와 기간·구간 선택 항목을 공통 `StatisticsText`로 + 골든 검사(현재 Windows 문구 기준). "어디서 기록하는지" 문장은 클릭 동작이라 각 OS가 넘깁니다(`StatisticsText.Empty(howToRecord)`). Mac 통계 창이 이 문구를 사용하고, 빈 상태 안내(현재 "메뉴바의 사용 경험 기록을 이용하세요")를 카드 오른쪽 클릭 기록에 맞게 수정 | Mac 로컬 챗 | Shared.Tests, Windows 컴파일, build.sh·smoke. "공통 원본 변경"과 Windows 확인 요청 |
| Sw | Windows: `StatisticsWindow`가 S의 공통 문구 사용. 빈 상태 안내는 `StatisticsText.Empty("Provider 행이나 트레이 메뉴에서 사용 경험을 기록하세요.")`로 지금 문구 유지. "각 탭에서 … 비교할 수 있습니다." 줄은 Windows 탭 안내라 Windows에 남음. S 병합 뒤 7a와 동시 진행 | ChatGPT | Windows self-test·smoke, 렌더 PNG 비교 |
| 7a | 공통: 매초 갱신·알림 판정 엔진(전환 감지, Provider 알림, 공휴일 알림 양보 판정, 아이콘 상태). 입출력 없음, 호스트는 아직 사용 안 함. **코드 전에 API 초안(4-3)을 Windows가 리뷰** | Mac 로컬 챗 | Shared.Tests(골든), Windows 컴파일, build.sh |
| 7a-w | Windows: `TrayApplicationContext.RefreshStatus`·`UpdateProviderDisplay`가 7a 사용. 동작 변화 없음 | ChatGPT | Windows self-test·smoke |
| 7a-m | Mac: `MacApplication.RefreshDisplay`가 7a 사용 | Mac 로컬 챗 | build.sh, smoke |
| 7b | 공통: 기록·공휴일 토글 흐름(저장 대기, 실패 처리, 메모 콜백, 피드백) — **보류 유지(2026-10-09 재판단, 4-4)** | — | — |
| 7c | 공통: 시작·종료·재조회 수명 주기(`AppCoordinator`) — **보류 유지(2026-10-09 재판단, 4-4)** | — | — |

- PR1이 들어가면 PR2(Windows)와 PR4~6(Mac)은 서로 기다리지 않고 함께 진행할 수 있습니다.
- PR7 앱 흐름 공통화는 범위가 커서 팝오버 작업 뒤로 둡니다(가정: 5-1 "권장안"에 포함된 것으로 해석). 2026-10-08에 7a만 진행하고 7b·7c는 보류하기로 했습니다(4-2, 결정 11).
- 8w(옮긴 검사 정리)는 PR 8 한 PR에 합쳤습니다. #25 이후 공통 검사는 `SharedTestSuite` 한 곳에만 등록하므로 Windows `SelfTest` 등록 단계는 필요 없습니다.
- 각 담당은 상대 OS 전용 파일을 고치지 않습니다(AGENTS.md). 그래서 공통 PR과 Windows·Mac 전환 PR을 나눴습니다.
- 공통 영역은 링크 방식을 유지합니다(5-1). `AiBurgerClock.Core` 라이브러리 전환은 이번 계획에서 뺍니다.

### 4-1. 진행 중 조정 (2026-10-08)

계획과 달라진 점입니다. 위 표에는 이미 반영했습니다.

- **기록 메뉴를 PR 5에서 PR 4로 앞당김.**
  - 이유: PR 4에서 메뉴바의 기록 하위 메뉴와 상태 창 "기록" 버튼이 없어집니다. 카드 메뉴가 없으면 기록할 방법이 남지 않습니다.
  - PR 4 범위: 카드의 오른쪽/control-클릭 기록 메뉴(`UsageMeasurementFactory.MenuItems`), 메모 창 전 캡처(`Capture`/`WithNote`), 메모 흐름(팝오버 닫기 → NSAlert → 저장·취소 후 재오픈), `FeedbackText` 문구.
- **한도 ⓘ → Tooltip(결정 5-5)을 PR 6에서 PR 4로 앞당김.**
  - 이유: PR 4에서 한도 줄을 `QuotaPanelModel`로 다시 만들면서, 모델이 주는 줄별 상세를 바로 Tooltip으로 붙였습니다.
  - 매초 카운트다운이 갱신돼도 Tooltip이 닫히지 않는 것을 사용자가 확인했습니다.
- **팝오버 배경과 톤 색(결정 5-4의 팝오버 부분)도 PR 4에서 처리.**
  - 이유: 기본 팝오버 배경이 반투명이라, 뒤가 밝으면 시스템 녹색 글자가 거의 읽히지 않았습니다(흰 바탕에서 약 2:1).
  - 처리: 팝오버를 불투명 `ControlBackground`(라이트 흰색, 다크 시스템 어두운 색)로 칠합니다. 톤 색은 `Assets.xcassets`의 라이트/다크 이름 색으로 바꿔 양쪽 모드에서 4.5:1 이상을 맞췄습니다. smoke가 이 대비를 검사합니다.
- **남은 범위**
  - PR 5: 카드 전체 왼쪽 클릭으로 공식 페이지 열기(PR 4는 Provider 이름 버튼만 엶). 카드 클릭·기록·메모 흐름의 실제 조작 확인. Tooltip 첫 줄 "클릭: 공식 상태 페이지 열기"는 이때 실제 동작과 맞춰집니다.
  - PR 5 정렬 개선(2026-10-08 사용자 요청)
    - 문제: Provider 카드 안 글자는 박스 안쪽 여백만큼 들어가 있는데, 한도 영역은 박스 없이 바깥 기준선에서 시작해서 시작 위치가 어긋났습니다.
    - 한도를 Provider별(ChatGPT, Claude)로 상태 카드와 같은 모양의 박스에 넣습니다.
    - "개인 계정 잔여 한도" 제목은 박스 밖, "AI AGENT TRAFFIC"과 같은 바깥 기준선에 둡니다.
    - 박스 안 글자의 시작 x는 상태 카드와 한도 박스가 같습니다. smoke가 두 영역의 글자 시작 x와 제목 x를 검사합니다.
    - 한도 박스는 클릭 동작이 없습니다. hover 색과 손가락 커서는 상태 카드에만 줍니다.
    - 팝오버 높이와 화면: 648pt에서 673pt로 늘었습니다(+25pt). 1280×800 화면에는 그대로 들어갑니다. 1024×640(13인치 "큰 텍스트")처럼 낮은 화면에서는 한도 영역만 줄여 스크롤하고, 나머지는 잘리지 않습니다(smoke 검사).
  - PR 6: 메뉴바 아이콘의 흰(다크 모드는 어두운) 원 바탕+색 글자 F/B와 픽셀 검사 갱신, 다크 모드·두 화면 확인, 0.2.0, MACOS_PORT 기록. "한도 보기" 전환은 빼기로 했습니다(결정 10).

### 4-2. 남은 작업 순서와 담당 (2026-10-08 결정)

| 순서 | PR | 담당 | 범위 |
|---|---|---|---|
| 1 | 문서(#29) | Mac 로컬 챗 | 문서만. **병합** |
| 2 | PR 8 공통 검사 정리(#31) | ChatGPT(한 PR), Mac은 PR HEAD에서 macOS 통과 확인 | 공통 검사 + Windows 검사. **병합** |
| 3 | S 통계 문구 공통화 + Mac 통계 창(#32) | Mac 로컬 챗 | 공통 코드 + Mac. **병합** |
| 4 | **S 병합 뒤 동시 진행:** Sw Windows 통계 창 전환 ∥ 7a 공통 판정 엔진 | Sw: ChatGPT / 7a: Mac 로컬 챗(API 초안 4-3은 #31에서 Windows 리뷰 완료) | Sw: Windows / 7a: 공통 코드 |
| 5 | 7a-w Windows 전환 | ChatGPT | Windows. 7a 병합 뒤 |
| 6 | 7a-m Mac 전환 | Mac 로컬 챗 | Mac. 7a 병합 뒤(7a-w와 순서 무관) |

- Sw와 7a는 서로 다른 파일을 바꿉니다(Sw는 `StatisticsWindow.cs`, 7a는 새 공통 원본과 검사). 그래서 S 병합 뒤 함께 진행합니다. 7a는 공통 코드 변경이므로 병합 전 Windows 검증이 필요하며, Sw 검증과 같은 시기에 진행될 수 있습니다.

- 7b·7c는 **보류(7a 이후 재판단)**입니다. 7a의 Windows·Mac 전환이 끝난 뒤 필요성을 다시 판단합니다.
- **동작 차이 기준(결정 12)**
  - 기본은 Windows 동작에 맞춥니다. 7a에 해당하는 차이는 Windows 기준으로 맞춥니다.
  - 다음 두 가지는 Mac 방식이 나을 수 있어, 7b·7c 재판단 때 근거와 함께 다시 제안합니다.
    - 시작 순서: Mac은 DB 초기화와 공휴일 설정 읽기를 끝낸 뒤 모니터를 만듭니다. Windows는 먼저 만듭니다.
    - 공휴일 토글: Mac은 같은 값이면 무시합니다.
- 7a 범위에서 확인한 양쪽 차이
  - 매초 갱신·알림 판정은 양쪽이 사실상 같습니다. 전환 감지, Provider 알림 허용 조건 `(notify || notifyProviders) && !changed`, 아이콘 상태 변경 감지가 그렇습니다.
  - 7a 당시에는 Mac만 Tooltip에 분 단위를 썼습니다(35-1절). 현재는 Windows와 Mac 모두 `TrayPresentation.Tooltip`에 `minutePrecision: true`를 넘깁니다.
  - Mac의 공휴일 알림 양보 판정(`providerNotificationSerial`)은 #24에서 Windows와 같게 맞췄습니다.

### 4-3. 7a 판정 엔진 API (초안 → #31 Windows 리뷰 → 7a 구현)

목표: Windows `RefreshStatus` + `UpdateProviderDisplay`와 Mac `RefreshDisplay`에서 **표시·알림을 띄우기 전의 판정**만 공통으로 옮깁니다. 화면·알림·타이머·스레드 전환은 호스트에 남습니다. 이름은 가칭이며, `AppCoordinator`라는 이름은 7c 재판단 때 쓰도록 남겨 둡니다.

```csharp
// 공통 원본(가칭 StatusTicker.cs). UI 스레드에서만 호출하며 스레드 안전하지 않습니다.
internal enum TickReason
{
    Initial,         // 시작·정책 첫 로드: 알림 없음            = Windows RefreshStatus(false)
    Timer,           // 매초 타이머·창 열기: 전환·Provider 알림  = RefreshStatus(true)
    ProviderChanged, // 모니터 Changed를 UI 스레드로 넘긴 뒤     = RefreshStatus(true)
    PolicyChanged    // 공휴일 토글 저장 뒤: Provider 알림만     = RefreshStatus(false, notifyProviders: true)
}

internal sealed record ProviderAlert(ProviderKind Provider, Recommendation Recommendation,
    bool Recovered, string Title, string Body);

internal sealed record TickResult(
    ScheduleSnapshot Schedule,
    IReadOnlyList<ProviderStatus> Providers,
    bool ScheduleChanged,
    (string Title, string Body)? Transition,     // 전환 알림을 낼 때만 값
    IReadOnlyList<ProviderAlert> ProviderAlerts,  // 이번 판정에서 낼 Provider 알림
    TrayAppearance Appearance,
    bool AppearanceChanged);

internal sealed class StatusTicker
{
    // displayName 기본 ProviderNames.Provider. strictInput: 검사용(중복 Provider면 예외).
    // warn: 실행 중 중복 Provider 경고를 받을 호스트 콜백(로그 출력은 호스트가 정함).
    public StatusTicker(Func<ProviderKind, string>? displayName = null, bool strictInput = false, Action<string>? warn = null);
    public TickResult Tick(ScheduleSnapshot schedule, IReadOnlyList<ProviderStatus> providers, TickReason reason);
}
```

**판정 규칙(지금 Windows 코드 그대로)**
- `ScheduleChanged` = 이전 판정이 있고 Schedule 상태가 바뀜. 판정마다 이전 상태를 갱신합니다. `PolicyChanged`에서도 갱신하므로, 그때의 전환은 알림 없이 소비됩니다(현재 Windows와 같음).
- `Transition`은 `Timer`·`ProviderChanged`이고 `ScheduleChanged`일 때만 `TrayPresentation.TransitionNotification` 결과를 냅니다.
- Provider 알림 허용 = `reason != Initial && !ScheduleChanged`.
  - `RecommendationNotifications`는 Schedule 경계에서 확인 상태를 지우므로, `!ScheduleChanged`가 실제로 결과를 바꾸는 경우는 드뭅니다. Provider 목록이 빈 판정 때문에 `Observe`가 경계를 보지 못한 경우가 그렇습니다. 7a는 Windows 조건을 그대로 두고, 이 경우를 골든 검사로 고정합니다.
  - 판정마다 **모든** Provider를 기존 `RecommendationNotifications.Observe`에 넣습니다. 확인된 상태 추적이 끊기지 않게 하려는 것입니다(현재 Windows 반복문과 같음).
  - 알림 문구는 `TrayPresentation.ProviderNotification`, `Recovered`는 `Recommendation.Go`입니다.
- `Appearance`는 `TrayPresentation.Calculate` 결과입니다. `AppearanceChanged`는 이전 결과와 비교합니다(첫 판정은 true).
- 공휴일 알림 양보: 호스트는 `PolicyChanged` 판정 결과의 `ProviderAlerts`가 비었을 때만 공휴일 알림을 띄웁니다. 지금의 `providerNotificationSerial` 비교를 대신합니다.

**입력 계약과 중복 Provider (2026-10-08 사용자 결정)**
- 입력 `providers`는 Provider당 한 번입니다. 빠진 Provider는 허용하며, 지금처럼 아이콘을 회색으로 판정합니다(`TrayPresentation.Calculate`).
- 같은 Provider가 두 번 이상 들어오면:
  - **검사에서는 오류로 실패**시킵니다. 엔진을 엄격 모드(`strictInput: true`)로 만들면 `ArgumentException`을 던지고, 공통 골든 검사는 이 모드로 실행합니다.
  - **실제 실행 중에는 첫 번째 값만 쓰고 나머지는 무시**하며 로그를 남깁니다(기본 모드). 매초 갱신 경로에서 예외로 앱이 멈추지 않게 하려는 것입니다.
  - 로그는 호스트가 넘기는 경고 콜백(`Action<string>? warn`)으로 남깁니다. 앱에는 아직 로그 기능이 없어서, 실제 출력 위치(Mac은 통합 로그, Windows는 `Trace` 등)는 7a-m·7a-w에서 정합니다.
  - 매초 같은 경고가 쌓이지 않도록, 중복 Provider 집합이 처음 나타나거나 바뀔 때만 경고합니다.
- 결과 `Providers`·`ProviderAlerts`는 `ProviderKind` 순서로 고정하고, 입력과 분리된 복사본으로 돌려줍니다(#31 리뷰).

**호스트에 남는 것**
- 알림 표시: Windows 풍선(Info/Warning 아이콘), Mac UNNotification.
- 아이콘 교체, Tooltip 문자열(Windows·Mac 모두 분 단위), 메뉴 줄, 패널 갱신.
- 1초 타이머, 모니터 이벤트를 UI 스레드로 넘기기, 종료 중 무시.
- Windows 검사용 이벤트(`TransitionNotificationRequested`, `ProviderNotificationRequested`): 결과로부터 호스트가 계속 냅니다.

**검사(골든, Shared.Tests — 7a 구현: `StatusTickerTests` 63건)**
- 7a 전 Windows `RefreshStatus` + `UpdateProviderDisplay` 로직을 검사 안에 그대로 옮긴 사본과 비교합니다. 무작위 판정 10,000회(입력 순서는 섞음)에서 전환·Provider 알림·아이콘 결과가 모두 같아야 합니다.
- #31 리뷰 추가 항목: Initial 재호출의 전환 소비, PolicyChanged 두 경우(같은 FULL + Provider 변화 / 정책으로 인한 전환), 동시 변화의 ProviderKind 순서, 입력을 바꿔도 이전 결과 유지, 첫 회색 아이콘과 같은 Appearance 재사용.
- 중복 Provider: 엄격 모드 예외와 상태 불변. 기본 모드는 첫 값 사용, 중복 집합이 새로 나타날 때만 경고, 깨끗한 입력 뒤 재발 시 다시 경고.
- 검사가 실제로 잡는지 확인: 규칙 두 가지를 일부러 바꾼 사본에서 각각 실패했습니다. 바꾼 규칙은 "전환 판정에서도 Provider 알림 허용"과 "PolicyChanged에서도 전환 알림".
- 첫 판정에는 알림이 없습니다.
- 매초 판정 중 FULL↔BURGER 전환 때 전환 알림 1회가 나고, 같은 판정에서는 Provider 알림이 없습니다.
- GO→HOLD→STOP→GO 알림이 나옵니다. Unknown/STALE 공백을 지나도 확인 상태가 유지되고, BURGER에서는 알림이 없습니다.
- `PolicyChanged`는 전환을 알리지 않고 Provider 알림만 냅니다.
- Provider 순서가 결과에 영향을 주지 않습니다.
- `displayName`이 알림 제목에 반영됩니다.
- 아이콘 상태 변경 감지.

**Windows 리뷰에서 확인받을 것** (→ [#31](https://github.com/hydron75/ai-burger-clock/pull/31) 본문 "4-3 API 리뷰"에서 4가지 모두 적합으로 회신. 권고 사항은 위 입력 계약과 7a 골든 검사에 반영)
1. 입력으로 `ScheduleSnapshot`을 받는 방식(시각·공휴일 설정은 7c까지 호스트가 가짐)이 Windows 검사 주입(`utcNow`)과 맞는지.
2. `TickReason` 네 가지가 현재 `RefreshStatus` 호출 지점(생성자, 타이머, `ShowWindow`, `OnProviderChanged`, 공휴일 토글)을 빠짐없이 덮는지.
3. 결과 기반 이벤트 발생으로 `UIRegressionChecks`·`HolidayUiChecks`·`SmokeTest`의 기존 기대(`context.RefreshStatus` 32곳 등)가 바뀌지 않는지. `RefreshStatus`는 내부에서 `Tick`을 부르는 형태로 남길 수 있습니다.
4. 이름(`StatusTicker`, `TickResult`, `ProviderAlert`)과 파일 위치.

### 4-4. 7b·7c 재판단 (2026-10-09, 7a 완료 뒤)

7a(공통 #33, Mac #35, Windows #36)가 끝난 뒤 main `f52f1f1` 코드로 다시 판단했습니다. **결정: 7b·7c 모두 보류 유지**(결정 13).

**남은 중복과 실제 차이**
- 7a 이후 두 호스트에 남은 중복은 흐름 제어입니다. 기록(약 45줄씩), 공휴일 토글(약 35줄씩), 시작·종료·재조회가 해당합니다. 문구·기록 생성·판정은 이미 공통입니다(PR 1·3·S·7a).
- 중복 때문에 실제로 생겼던 차이는 모두 공통화로 해결했습니다.
  - Mac이 메모 창 뒤에 캡처하던 문제(#23·#24)
  - Mac 저장 오류 표시(#24)
  - 기록·공휴일·통계 문구(#23·#32)
  - 공휴일 알림 양보(#24·7a)
- 남은 실제 차이는 하나입니다. Windows는 #25에서 메모 입력 제한을 풀었지만, 1,000자 초과로 잘릴 때 안내(`FeedbackText.NoteTruncated`)가 없습니다. Windows 작은 PR(ChatGPT)로 처리합니다.
- 시작·종료·재조회는 양쪽 순서가 같습니다. 모니터 조회 시작은 양쪽 모두 공휴일 설정을 읽은 뒤이고, 종료는 시작 대기 → 모니터 정지 → 저장 대기 순서입니다.

**결정 12의 Mac 방식 제안 2가지: 다시 확인한 결과**
- 시작 순서(설정을 읽은 뒤 모니터 생성)
  - Windows는 모니터 객체만 먼저 만들고, 조회 시작은 이미 설정을 읽은 뒤입니다.
  - Windows에 적용해도 사용자에게 보이는 변화가 없습니다.
- 공휴일 토글에서 같은 값이면 무시
  - Windows UI에서는 같은 값 요청이 생기지 않습니다. 체크박스·메뉴는 값이 바뀔 때만 이벤트를 내고, 저장 중에는 비활성이며, 실패하면 원래 값으로 되돌립니다.
  - Windows에 적용해도 정상 사용에서는 변화가 없습니다.
- 두 제안 모두 방어용 정리라, 그 자체로 7b·7c를 할 이유가 되지 않습니다.

**하지 않을 때의 위험과 대응**
- 기록·공휴일 흐름을 바꿀 때 한쪽만 고쳐질 수 있습니다. 메모 잘림 안내가 그 예입니다.
- Mac smoke는 공휴일 토글·메모 창 흐름을 직접 검사하지 않습니다.
- 대응으로 AGENTS.md "분리 원칙"에 규칙을 추가했습니다. 기록·공휴일·시작·종료 흐름을 바꾸는 PR은 상대 호스트 확인 항목을 반드시 적습니다.

**경우별 비용(판단 근거)**

| 경우 | PR 수 | 위험 |
|---|---|---|
| 둘 다 하지 않음(선택) | 0 (+ Windows 메모 잘림 안내 1) | 가장 낮음 |
| 7b만 | 3 (공통·Windows·Mac) | 중간. 메모 창 콜백(Windows 모달·Mac NSAlert+팝오버), Windows 검사의 흐름 내부 의존 |
| 둘 다 | 6 | 높음. 7c는 Windows 생성자·검사 주입 구조와 Mac smoke 경로를 바꾸지만, 지금 차이가 없어 체감 이득이 거의 없음 |

**7b 재검토 기준**: 다음 중 하나가 생기면 7b를 다시 검토합니다.
- 기록·공휴일 흐름에 대한 변경 요청이 앞으로 두 번 이상 생김.
- 한쪽 호스트만 고쳐진 문제가 하나 더 발견됨(메모 잘림 안내 다음).

7c는 시작·종료 순서에 실제 차이나 결함이 생길 때만 다시 검토합니다.

---

## 5) 결정 사항 (사용자 회신)
1. 표시 문구: 절충안. 패널 본문 문구는 공통, OS 고유 항목은 각 OS. 공통 영역은 링크 방식 유지.
2. 작업 흐름: 먼저 개선한 쪽이 공통 PR로 올리고, 상대가 자기 플랫폼에 맞춰 반영합니다. 반영할 수 없는 부분은 재검토 회신. (2026-10-28: 개선안 확정은 메인 채팅으로 변경, AGENTS.md "기획과 결정: 메인 채팅")
3. Mac은 클릭했을 때만 팝오버를 표시합니다. 고정 표시는 Mac 전용 데스크탑 위젯으로 향후 별도 개발.
4. 색: 흰 바탕에 글자 색만 바꿉니다. 다크 모드에서는 바탕만 시스템 다크 색으로 바뀝니다.
   - 메뉴바 아이콘에도 적용합니다(2026-10-08 확정, PR 6 시작 전 재확인). 흰(다크 모드는 어두운) 원 바탕에 색 글자 F/B입니다. 다크 모드 메뉴바에서의 표시는 PR6 확인 항목입니다.
   - 구현 보완: 밝은 메뉴바에서 흰 원의 경계가 보이도록 글자와 같은 색의 1.5pt 테두리를 둡니다. 글자색은 팝오버 톤 색(라이트/다크 쌍)을 써서 원 바탕 대비 4.5:1 이상입니다.
5. 한도 ⓘ 설명은 Tooltip으로 옮깁니다.
6. Mac 버전은 0.2.0으로 올립니다.
7. Mac에 기존 로컬 챗은 없습니다. 구현은 **Mac에서 새 로컬 Claude Code 챗**으로 진행합니다.
8. 기록 메뉴 항목(2026-10-08, #23 리뷰 P1 2번): 메뉴 항목의 종류·순서·문구는 공통(`UsageMeasurementFactory.MenuItems` 등)에 둡니다. 메뉴를 만들고 띄우는 코드·단축키·위치·열리는 방식은 각 OS가 맡습니다. AGENTS.md "분리 원칙"의 예외로 적었습니다.
9. 패널 정렬(2026-10-08): **제목은 바깥 기준선, 항목은 박스**에 둡니다.
   - "AI AGENT TRAFFIC", "개인 계정 잔여 한도" 같은 구간 제목은 박스 밖, 패널의 같은 바깥 기준선에서 시작합니다.
   - Provider 상태 카드, Provider별 한도 같은 항목은 같은 모양의 박스에 넣습니다. 박스 안 글자는 모든 박스에서 같은 안쪽 여백(같은 x)에서 시작합니다.
   - 클릭할 수 있는 박스(상태 카드)만 hover 효과를 줍니다. 클릭 동작이 없는 박스(한도)는 같은 모양이되 hover가 없습니다.
   - Windows에서 한도를 패널에 표시하게 되면 같은 규칙을 따릅니다. 지금 Windows는 "한도 보기"로 카드 자리를 바꿔 두 계정 한도를 흰 패널 하나에 표시하므로, Provider별 박스로 나누는 것이 이 규칙에 해당합니다.
10. 한도 표시(2026-10-08): Mac 팝오버는 한도를 항상 표시하고 "한도 보기" 전환을 넣지 않습니다. Windows는 전환 방식을 유지합니다. 차이와 이유는 3-3절에 적었습니다.
11. 남은 작업(2026-10-08): 순서는 문서 → PR 8(Windows 한 PR, Mac 확인) → S 통계 문구(Mac, Windows 전환 Sw는 ChatGPT) → 7a 공통 → 7a-w → 7a-m입니다. 7b·7c는 보류(7a 이후 재판단)입니다. 7a 공통 코드는 Mac이 작성하되, 코드 전에 API 초안(4-3)을 Windows가 리뷰합니다.
12. 호스트 동작 차이(2026-10-08): 공통으로 옮길 때 기본은 Windows 기준입니다. 단 시작 순서와 "공휴일 토글 같은 값이면 무시"는 7b·7c 재판단 때 Mac 방식을 근거와 함께 다시 제안합니다.
13. 7b·7c 재판단(2026-10-09): 둘 다 보류 유지입니다. 7b 재검토 기준은 "기록·공휴일 흐름 변경 요청이 두 번 이상" 또는 "한쪽만 고쳐진 문제가 하나 더"입니다. 결정 12의 Mac 방식 두 가지는 Windows에 적용해도 보이는 변화가 없어 제안하지 않습니다. 근거는 4-4절에 있습니다.
14. Provider 카드 Tooltip의 빈 항목(2026-10-09, #37): 공통 `StatusPanelModel.Card`의 상세 Tooltip은 선택 항목을 **값이 있을 때만** 표시합니다. Windows·Mac에 같이 적용됩니다.
   - 숨기는 조건: `관련`(`RelevantComponent`)·`사건`(`IncidentTitle`)·`사건 ID`(`IncidentId`)·출처(`Source`)는 `string.IsNullOrWhiteSpace`(빈 문자열 또는 공백뿐)일 때. `마지막 알려진 상태`(`LastKnownStatus`)는 `null`일 때.
   - 항상 표시: 클릭 안내, 이유, `최근 조회 시도`, `마지막 상태 확인 성공`(조회 전에는 `없음`).
   - 값이 있는 줄의 문구·순서는 바뀌지 않고, 표시할 값의 공백도 다듬지 않습니다.
   - 주의: `ProviderStatus` 생성자 인자 순서는 `RelevantComponent, IncidentId, IncidentTitle, Source`입니다(사건 ID가 사건 제목보다 앞). 검사 fixture를 읽을 때 두 값을 바꿔 읽지 않도록 합니다.

15. 한도 사용량 막대(2026-10-10, #45 후속, Mac 0.4.0): Mac 팝오버의 한도 구간은 공통 제목(`QuotaPanelModel.AccessibleName`)을 쓰고, 값이 있는 행마다 읽기 전용 막대를 둡니다. 막대 색은 Windows와 같은 Provider 대표색이며 라이트·다크 모두 패널 배경 대비 3:1 이상입니다. 이전·경과 값은 회색 톤입니다. 상세 Tooltip은 `QuotaSectionText.Detail` 하나를 Provider 박스 전체에 연결합니다. 결정 9(정렬)·10(한도 항상 표시)은 그대로입니다. 근거와 검증은 [MACOS_PORT 42절](docs/archive/MACOS_PORT_1-96.md#42-040-한도-사용량-막대)에 있습니다.

16. 한도 막대의 시간 비교(2026-10-15, #52 후속, Mac 0.5.0): Mac 막대는 공통 `QuotaLine.ElapsedPercent`로 `바탕 → 시간 층 → 사용 층 → 1pt 경계선`을 겹쳐 그립니다. 비교가 없거나 Muted인 행은 지금 모양을 유지합니다. 색은 라이트·다크 각각 패널 배경에서 계산해 시간 층 1.5:1, 경계선 3:1을 만족하고, VoiceOver는 행 문구 뒤에 공통 `ComparisonText`를 붙여 읽습니다. 결정 9·10과 팝오버 높이는 그대로입니다. 기록은 [MACOS_PORT 44절](docs/archive/MACOS_PORT_1-96.md#44-050-한도-막대의-시간-층경계선과-voiceover-비교-문구)입니다.

17. 다크 모드 Gemini 막대 색(2026-10-15, Mac 0.5.1): 시간 층은 트랙과 1.5:1을 만족하는 최소 농도라 농도만으로는 사용 층과의 구분을 더 키울 수 없다. 다크 모드의 Gemini 사용 색만 `#5091F7`로 올려 ChatGPT·Claude와 같은 휘도 단계(시간 층↔사용 층 2.2:1 이상)로 맞춘다. 라이트 모드·공통 규칙·Windows는 그대로다. 근거는 [MACOS_PORT 45절](docs/archive/MACOS_PORT_1-96.md#45-051-다크-모드-gemini-막대-색)이다.

## 6) 진행 방법 (Mac 새 로컬 챗)
- Mac에서 저장소 폴더를 열고 `git switch main && git pull`로 최신 main을 받습니다. 기존 Mac 로컬 챗은 없으므로 새 Claude Code 챗을 엽니다.
- 이 문서와 [AGENTS.md](AGENTS.md), [Mac/README](Mac/README.md)를 먼저 읽고 4) 표의 PR 1부터 순서대로 진행합니다. PR마다 main에서 새 브랜치를 만듭니다.
- 공통 원본을 고친 PR은 본문에 "공통 원본 변경" 절을 두고, Mac에서 `dotnet build -c Release -warnaserror -p:EnableWindowsTargeting=true`로 Windows 컴파일까지 확인합니다. 실제 Windows 검사는 ChatGPT에 요청합니다.
- Mac UI PR은 `bash Mac/build.sh`와 `--smoke-test` 결과, 실제 화면 확인 범위를 PR과 [MACOS_PORT](MACOS_PORT.md)에 기록합니다.

## 검증(구현 단계 기준)
- Mac: `bash Mac/build.sh` 실행 후 `"…/AI Burger Clock.app/Contents/MacOS/AI Burger Clock" --smoke-test`. 그다음 실제 팝오버 열기·바깥 클릭·카드 클릭·우클릭 기록·한도 전환을 확인하고, 라이트/다크와 두 화면 메뉴바에서 확인합니다.
- 공통: `dotnet run --project Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release --property:TreatWarningsAsErrors=true`, `dotnet build -c Release -warnaserror -p:EnableWindowsTargeting=true`.
- Windows: ChatGPT가 PR HEAD로 `build.ps1`, `--self-test`, `--smoke-test`를 실행하고 결과를 PR 코멘트로 남깁니다.
