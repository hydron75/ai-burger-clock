# 작업 안내

AI Burger Clock 저장소에서 코드를 고치는 사람과 에이전트를 위한 요약입니다. 사용법은 [README](README.md), 소스 구조는 [CODE_GUIDE](CODE_GUIDE.md)를 봅니다. 기능·화면·보안에 영향을 주는 변경은 [제품 원칙](docs/PRODUCT.md), [화면 원칙](docs/DESIGN.md), [보안 원칙](docs/SECURITY.md)을 먼저 확인합니다.

## 대상 환경

- 본체는 Windows 11 x64용 WinForms 앱입니다. 대상 프레임워크·플랫폼·RID는 [AiBurgerClock.csproj](AiBurgerClock.csproj)가 기준입니다.
- macOS 27 / Apple Silicon용 AppKit 메뉴바 앱은 `Mac/`의 별도 프로젝트입니다. 대상 프레임워크·RID는 [Mac/AiBurgerClock.Mac.csproj](Mac/AiBurgerClock.Mac.csproj)가 기준이며 공통 원본은 `Shared/SharedSources.props`로 링크합니다. 빌드와 검사는 [Mac/README](Mac/README.md)를 따릅니다.
- SDK 버전은 `global.json`이 기준입니다. 미리보기 SDK는 쓰지 않습니다.
- NuGet 패키지 목록은 각 `.csproj`의 `PackageReference`가 기준입니다. 새 의존성은 추가하지 않는 것을 기본으로 합니다.
- 배포본은 framework-dependent 단일 EXE입니다. .NET 10 Desktop Runtime x64가 별도로 필요하며 trimming과 NativeAOT는 쓰지 않습니다.
- Windows EXE의 `--self-test`·`--smoke-test`는 Linux·macOS에서 실행할 수 없습니다. Mac 앱의 `--smoke-test`는 macOS에서 실행합니다([Mac/README](Mac/README.md)). 컴파일 확인은 `dotnet build -c Release -warnaserror -p:EnableWindowsTargeting=true`로 할 수 있습니다(Linux에서 확인).

## 빌드

프로젝트 폴더의 PowerShell에서 실행합니다.

~~~powershell
.\build.ps1            # Release 빌드 + --self-test
.\build.ps1 -Publish   # 승인된 배포 준비에서만 사용
~~~

- `dotnet build`와 `dotnet publish`에 모두 `-warnaserror`를 붙입니다. 경고 하나도 빌드 실패입니다.
- 빌드 뒤 결과 EXE로 `--self-test`를 실행합니다. 출력은 `artifacts\self-test.txt`, 오류는 `artifacts\self-test-errors.txt`에 남고, 종료 코드가 0이 아니면 실패합니다.
- WinExe는 `$LASTEXITCODE`가 신뢰할 수 없으므로 `Start-Process -Wait -PassThru`로 실제 프로세스의 `ExitCode`를 봅니다.
- PR 검증에는 `build.ps1`을 `-Publish` 없이 실행합니다. `-Publish`는 `dist\win-x64`의 EXE를 교체할 수 있으므로 승인된 배포 준비에서만 사용합니다.
- PR 검증 중 운영 앱을 잠시 닫고 재실행할 때는 아래 Windows 배포 절의 대화형 예약 작업만 사용합니다. 해당 작업이 준비되지 않았거나 정상 종료를 확인할 수 없으면 smoke를 중단하고 사유를 보고합니다.
- `bin/`, `obj/`, `dist/`, `artifacts/`, `*.db`는 `.gitignore` 대상입니다. 커밋하지 않습니다.
- **Mac 빌드:** 저장소 경로에서 `dotnet build Mac/AiBurgerClock.Mac.csproj`를 직접 실행하지 않습니다. 같은 bundle(`Mac/bin/Release/…`)로 실행 중인 앱의 디스크 번들이 덮어써집니다. Claude Code에서는 저장소 훅([.claude/hooks/guard_mac_repo_build.py](.claude/hooks/guard_mac_repo_build.py))이 메인 작업 트리의 Mac 프로젝트 `dotnet` 빌드를 막습니다. Mac 컴파일·빌드·`--smoke-test` 확인은 임시 사본(`git worktree`·`rsync`)에서 `Mac/build.sh`로 하고, 실제로 쓸 앱만 사용자 허락 뒤 저장소 경로에서 `Mac/build.sh`(실행 중이면 `--quit-running`)로 빌드합니다. 자세한 내용은 [Mac/README](Mac/README.md)의 "실행 중인 앱이 있을 때"를 봅니다.
- **Mac smoke 실행 횟수(2026-10-22):** `--smoke-test`는 상태 항목·팝오버·통계 창을 열어 사용자의 화면에 나타납니다. 전체 화면 앱 위에서 반복하면 메뉴바 표시가 남아 로그아웃으로만 풀린 적이 있습니다([MACOS_PORT 39절](docs/archive/MACOS_PORT_1-96.md#39-메뉴바-강제-표시-증상-원인-미확정-재부팅-후-해소)). 한 작업에서 마지막 확인 1~2회만 실행하고, 반복 디버깅은 Shared.Tests·컴파일처럼 앱을 띄우지 않는 검사로 합니다.
- **임시 사본 LaunchServices 등록(2026-10-26 측정):** `Mac/build.sh` 빌드만으로는 같은 번들 ID(`com.hydron75.aiburgerclock`) 등록이 늘지 않고, 임시 사본의 앱을 실행(`--smoke-test`)하면 그 사본 경로가 등록됩니다(측정: 빌드만 1→1, smoke 뒤 1→2). 등록이 쌓이면 알림 왼쪽 아이콘이 옛 것으로 남을 수 있으므로, 임시 사본은 지우기 전에 `/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"`로 해제합니다. 등록 수는 `lsregister -dump | grep -c 'identifier:.*com.hydron75.aiburgerclock'`로 세며 정상은 1입니다.

## 검사

Windows 앱 검사는 앱 EXE에 옵션을 붙여 실행합니다. 아래 표는 실제 환경에 미치는 영향을 알아야 하는 옵션이며, 전체 분기는 [Program.cs](Program.cs)가 기준입니다. 공통 원본의 검사는 OS와 무관한 `net10.0` 프로젝트 [Shared.Tests](Shared.Tests/Program.cs)로도 실행합니다(`dotnet run --project Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release --property:TreatWarningsAsErrors=true`). Mac 앱 검사는 [Mac/README](Mac/README.md)의 `--smoke-test`를 따릅니다.

| 옵션 | 하는 일 | 실제 환경에 미치는 영향 |
|---|---|---|
| `--self-test` | 시간표·DST·공휴일·Provider 파서·권고·SQLite·통계·자동 시작 판정·계정 한도(파서·조회 주기·CLI 프로토콜·재시도) 검사 | 임시 DB와 가짜 HTTP·CLI 응답만 사용. 사용자 DB·레지스트리·실제 계정은 건드리지 않음 |
| `--smoke-test` | 실제 WinForms 메시지 루프에서 트레이·창·버튼·알림 요청·기록·통계·한도 화면 연결 검사 | 테스트 창과 알림이 생길 수 있음. 앱이 실행 중이면 종료 코드 2로 거부 |
| `--smoke-test --verify-autostart` | 위 검사 + 자동 시작 UI | **실제 HKCU Run·StartupApproved 값을 잠시 바꾼 뒤 복원.** 개발 전용 |
| `--smoke-test --report-directory 경로` | 검사 중 폼을 PNG로 저장 | 지정 폴더에 이미지 생성 |
| `--quit-running` | 같은 사용자 로그온 세션의 운영 인스턴스에 트레이 종료를 요청하고 최대 15초 동안 Mutex 해제를 기다림 | 단독 사용. 종료 확인 0, 시간 초과 1, 혼합 인자 2, 실행 중 아님 3 |
| `--check-providers` | OpenAI·Claude·Gemini·xAI 공식 상태를 지금 조회해 출력 | 실제 인터넷 사용. 사용자 DB에는 기록하지 않음 |
| `--check-quotas` | 로그인된 Codex·Claude·Grok·agy CLI에서 계정 한도만 조회해 출력 | 실제 계정 조회. 모델 요청·리셋권 사용·사용자 DB 저장 없음. 한 Provider라도 실패하면 종료 코드 1 |
| `--register-quota-notifications` / `--unregister-quota-notifications [--dry-run]` | 한도 알림용 Windows 알림 등록·해제 | **실제 HKCU 등록을 바꿈**(`--dry-run`은 해제 대상 확인만). 별도 승인 범위([Windows 배포](#windows-배포)) |

- 검사는 가짜 현재 시각을 주입합니다. 시스템 시계를 바꾸지 않습니다.
- 공통 검사 실행 목록은 [SharedTestSuite.cs](SharedTestSuite.cs) 한 곳에서 관리합니다. [Shared.Tests](Shared.Tests/Program.cs)와 Windows [SelfTest.cs](SelfTest.cs)는 `SharedTestSuite.RunAllAsync()`를 각각 한 번만 호출하며, 공통 검사를 개별 호출하지 않습니다.
- 새 공통 검사는 루트의 `*Tests.cs` 파일로 만들고 `SharedTestSuite` 목록에만 등록합니다. 두 호스트 모두 이 파일들을 자동으로 컴파일합니다. 이미 다른 검사에서 호출하는 하위 검사는 다시 등록하지 않습니다. 예: `HolidayStorageTests`는 `StorageTests`를 거쳐 호출됩니다.
- Windows 전용 검사는 `SelfTest`에서 별도로 실행하고 `Shared.Tests/AiBurgerClock.Shared.Tests.csproj`의 공통 검사 컴파일 목록에서는 제외합니다. `SharedTestSuite`는 검사 전용 원본이므로 앱의 공통 원본 목록(`Shared/SharedSources.props`)에는 넣지 않습니다. 네이티브 UI 검사는 [SmokeTest.cs](SmokeTest.cs)에서 호출되는 경로에 연결합니다.
- 저장소 불변 조건(공통 테스트 등록·버전·`Mac/Info.plist`·패키지 버전 일치·공통 원본 이식성·저장소에 추적 중인 모든 마크다운의 상대 링크·앵커·이력 문서 크기·AGENTS.md 이력 표현·API 크레딧 로그인 창 복귀 페이지 판정을 공통 `ApiCreditPages.IsReturnPage` 한 곳에 두는지)은 OS와 무관하게 `python3 tools/check_repo_invariants.py`로 점검합니다.
- **커밋 전 검증:** 변경 범위별로 실행할 검사와 명령은 [verify 스킬](.claude/skills/verify/SKILL.md)에 있습니다. Claude Code는 문서·검사만 바꾼 커밋이 아니면 커밋 직전에 이 스킬을 실행합니다. 문서만 바꾼 커밋도 `check_repo_invariants.py`는 실행하고, 검사만 바꿨으면 PR을 올리기 전에 이 스킬을 직접 실행합니다.
- 실행 명령 예시는 [CODE_GUIDE 13절](CODE_GUIDE.md#13-검사는-어떻게-실행하나요)에 있습니다.
- **이력 문서 한도:** 루트 [MACOS_PORT](MACOS_PORT.md)가 24절 또는 110,000B를 넘거나, 루트 `MAINTENANCE_*.md`가 12개 또는 합계 90,000B를 넘으면 위 검사가 실패합니다. 아래 "이력 보관" 규칙대로 오래된 것을 `docs/archive/`로 옮깁니다.
- **AGENTS.md 표현:** 이 문서에는 지금 지킬 규칙만 씁니다. PR 번호(`#숫자`)와 병합 이력(`병합됐`·`병합되었`·`merged in`)은 쓰지 않고 MACOS_PORT·MAINTENANCE 기록에 남깁니다. 링크 대상과 백틱 코드는 검사하지 않으며, 날짜 라벨(예: `(2026-12-06)`)은 씁니다.

## 작업 분담: Windows와 Mac

2026-10-03부터 두 버전을 다음과 같이 나눠 작업합니다.

| 대상 | 담당 | 범위 |
|---|---|---|
| Windows 버전 | ChatGPT | WinForms UI, `build.ps1`, Windows csproj, Windows 버전 기록 문서 |
| macOS 버전 | 사용자 Mac의 Claude Code | `Mac/` 폴더, Mac 버전(`Mac/AiBurgerClock.Mac.csproj`), [MACOS_PORT](MACOS_PORT.md) 기록 |

- Mac 작업은 main에서 새 브랜치를 만들어 PR로 올립니다. Mac 쪽 검증과 기록은 MACOS_PORT.md에 절을 이어 씁니다.
- **이력 보관(2026-12-06):** 기록 내용과 방식은 그대로 두고 위치만 돌립니다. [MACOS_PORT](MACOS_PORT.md)는 최근 20절만 두고, 그보다 오래된 절은 절 번호·제목을 바꾸지 않고 `docs/archive/MACOS_PORT_<첫절>-<끝절>.md`로 옮깁니다. `MAINTENANCE_*.md`는 최근 버전 것을 루트에 두고 오래된 것은 `docs/archive/`로 옮깁니다(2026-12-24 기준 2.18.0 이상이 루트). 옮길 때는 저장소 전체의 상대 링크·앵커를 함께 고치고, 다른 문서 PR이 열려 있지 않을 때 PR 하나로 합니다. 새 기록은 계속 루트의 MACOS_PORT.md와 새 `MAINTENANCE_*.md`에 씁니다.
- 각 담당은 상대 버전 전용 파일을 고치지 않습니다.
- **공통 원본은 양쪽 모두 고칠 수 있습니다.** Windows와 Mac이 함께 컴파일하는 루트의 공통 C# 원본(`Shared/SharedSources.props` 목록)과 그 검사가 대상입니다. 고칠 때는 반드시 PR로 올립니다.
- 공통 원본을 고친 PR 본문에는 "공통 원본 변경" 절을 두어 바뀐 파일, 동작 변화, 상대 버전에서 확인할 항목을 적습니다.
- Mac 쪽에서 공통 원본을 고치면 `dotnet build -c Release -warnaserror -p:EnableWindowsTargeting=true`로 Windows 컴파일까지 확인합니다. 실제 Windows 검사는 아래 "Windows 검증" 방식으로 ChatGPT가 진행합니다.
- Windows 쪽에서 공통 원본을 고치면 Mac 공통 검사·native smoke 확인을 PR에 요청 항목으로 적습니다. Mac 담당이 그 PR HEAD로 `Mac/build.sh`와 `--smoke-test`를 실행하고 결과를 PR 코멘트로 남깁니다.
- **분리 원칙(2026-10-08):** 필수 로직은 공통 원본에 두고, UI는 각 OS 네이티브(Windows WinForms, Mac AppKit)로 만듭니다. 패널 본문 문구와 표시 판정(톤)도 공통에 둡니다. 색·글꼴·레이아웃·클릭 동작·자동 실행 문구·메뉴 구성은 각 OS가 정합니다. 상세: [MACOS_UI_PLAN](MACOS_UI_PLAN.md).
  - **흐름 변경 규칙(2026-10-09):** 기록·공휴일·시작·종료 흐름을 바꾸는 PR은 상대 호스트 확인 항목을 반드시 적습니다. 이 흐름은 아직 두 호스트(`TrayApplicationContext`, `MacApplication`)에 따로 있어 한쪽만 고쳐질 수 있기 때문입니다(MACOS_UI_PLAN 4-4).
  - **메뉴 항목 예외(2026-10-08, 범위 명확화 2026-10-18):** 상태 창·팝오버의 **Provider 기록 메뉴**처럼 두 OS가 같은 항목을 같은 순서로 보여 줘야 하는 메뉴는 항목의 종류·순서·문구를 공통(`UsageMeasurementFactory.MenuItems` 등)에 둡니다. 메뉴를 만들고 띄우는 코드·단축키·위치·열리는 방식은 각 OS가 맡습니다.
  - **트레이·메뉴바 메뉴(2026-10-18):** Windows 트레이 메뉴와 Mac 메뉴바(오른쪽 클릭) 메뉴의 **구성과 순서는 각 OS가 정하고, 문구 상수(`QuotaRecoveryText.MenuLabel` 등)만 공통**에 둡니다. 새 항목을 더할 때는 공통 문구 상수를 쓰고, 양쪽 호스트가 항목을 따로 만들어도 됩니다. 항목의 의미·기본값(예: 기본 꺼짐)은 PR 본문에 양쪽 확인 항목으로 적습니다.
- **개선 전달:** 개선안은 메인 채팅에서 확정합니다. 확정된 공통 개선은 지시받은 쪽이 공통 원본 PR로 올립니다. 상대 담당은 자기 UI에 맞춰 반영하고, 반영할 수 없는 부분은 이유와 대안을 PR 코멘트로 회신합니다(재검토 회신).
- Mac 버전은 `Mac/AiBurgerClock.Mac.csproj`에서만 바꿉니다. `Version`·`AssemblyVersion`·`FileVersion`·`ApplicationVersion`을 함께 바꿉니다. `AssemblyVersion`은 공식 상태 조회 User-Agent와 CLI 클라이언트 버전에 쓰입니다. `Info.plist`에는 적지 않습니다([Mac/README](Mac/README.md)).

## 기획과 결정: 메인 채팅 (2026-10-28)

기획·우선순위·범위·동작 기준은 사용자의 메인 채팅(claude.ai 프로젝트)에서 정합니다. Windows(ChatGPT)·Mac(Claude Code) 작업 채팅은 사용자가 전달한 지시를 기준으로 구현·검증·기록합니다.

- **작업 채팅이 정하지 않고 보고하는 것:** 지시에 없는 범위 확장(새 기능·Provider·설정), 공통 동작 기준 변경(판정 조건·임계값·조회 정책·알림 조건·문구의 의미), 버전·배포·운영 실행·등록, 되돌리기 어려운 작업, 결과가 달라지는 선택지가 둘 이상인 경우입니다. 선택지와 추천을 적고 멈춥니다.
- **작업 채팅이 스스로 하는 것:** 지시 범위 안의 구현 세부, 검사 추가, 관련 문서 갱신, 같은 범위·같은 기준 안의 리뷰 지적 반영입니다.
- **보고 형식:** 결론 → 변경(PR·HEAD) → 실행한 검증과 수치 → 미확인 → 메인에서 정할 것 순서로 씁니다. 사용자가 이 보고를 메인에 전달합니다.
- **상대 OS 요청:** 확인 항목은 PR 본문·코멘트에 적고, 실제 작업 지시는 사용자가 메인에서 정해 전달합니다.
- 이 문서의 기존 규칙(작업 분담·PR 확인 범위·배포 절차·계정 정보 보호)은 그대로입니다. 전달받은 지시가 이 규칙과 충돌하면 작업 전에 보고합니다.

## 모바일 조회 사이트 (2026-11-02)

- Windows와 사이트가 함께 쓰는 v3 합성 데이터는 [testdata/quota-export-v3/cases.json](testdata/quota-export-v3/cases.json)에 있습니다.
- 아이폰 Safari에서 보는 조회 전용 사이트를 ChatGPT Sites의 개인 비공개 사이트로 운영합니다. 사이트 제작과 수정은 Windows(ChatGPT) 채팅이 맡고, 사이트 소스는 Sites에 있으며 이 저장소에는 없습니다. 사이트 주소는 공개 저장소에 적지 않습니다.
- 사이트는 시간표·공식 상태 판정과 한도 표시 규칙을 TypeScript로 옮겨 쓰며, 화면 하단에 옮긴 기준 커밋을 표시합니다.
- 다음 파일의 판정·문구를 바꾸는 PR은 본문에 **"모바일 사이트 반영 필요"** 항목과 바뀐 규칙을 적습니다: AgentSchedule.cs, UsFederalHolidays.cs, ProviderStatusClient.cs, XaiStatusFeed.cs, Phase2Models.cs(권고 규칙), StatusPanelModel.cs, QuotaPanelModel.cs, QuotaPacing.cs, DisplayFormatting.cs, ApiCreditPanelModel.cs. Provider를 추가·삭제할 때도 같습니다.
- 한도 송신 계약([WINDOWS_QUOTA_EXPORT.md](WINDOWS_QUOTA_EXPORT.md))이나 크레딧 계약([API_CREDITS_EXPORT.md](API_CREDITS_EXPORT.md))을 바꾸는 변경은 Windows 앱과 사이트를 함께 고칩니다. 하위 호환이 깨지면 schemaVersion을 올립니다.
- 해당 PR이 병합되면 메인 채팅에서 사이트 담당 채팅에 반영을 지시합니다. 작업 채팅이 사이트를 직접 고치지 않습니다.
- 공개 저장소 규칙은 사이트에도 적용합니다. 저장소 문서·PR에는 합성 데이터만 쓰고, 사이트에 저장된 실제 한도 값·토큰은 적지 않습니다.

## 작업 흐름: PR과 Windows 검증

Windows 빌드와 검사는 ChatGPT에서 진행합니다. 코드를 고치는 쪽은 PR을 올리고, ChatGPT에서 그 PR로 빌드와 검사를 합니다.

- **PR을 올리는 쪽:** 브랜치에 커밋·푸시하고 PR을 만듭니다. PR 본문에는 자기 환경에서 실제로 확인한 것만 적고, Windows에서 확인할 항목(새 검사, UI 변경 등)을 따로 적습니다.
- **Windows 검증:** ChatGPT에서 PR HEAD로 `build.ps1`, `--self-test`, `--smoke-test` 등을 실행하고 결과를 PR 코멘트로 남깁니다. 후속 수정은 이 결과를 기준으로 판단합니다.
- 아래 버전 기록은 Windows 검증 결과(SDK 버전, assertion 수, 최종 EXE 해시 등)가 필요하므로 PR을 올리는 단계에서는 하지 않습니다.

### PR 확인 범위

| 변경 범위 | 병합 전 확인 |
|---|---|
| 공통 코드 변경 | Windows(`build.ps1`)와 Mac(`Mac/build.sh`) 양쪽에서 빌드·검사 |
| Mac UI만 변경 | Mac에서 빌드·검사 |
| Windows UI만 변경 | Windows에서 빌드·검사 |
| 문서만 변경 | 내용 검토 |

- PR 본문에 위 범위 중 어디에 해당하는지와 실제로 실행한 확인 항목을 적습니다.
- PR을 올리거나 갱신하면 GitHub Actions([pr-checks.yml](.github/workflows/pr-checks.yml))가 저장소 규칙, 공통 검사, Windows 컴파일을 실행합니다. 앱을 실행하는 검사와 Mac 빌드는 포함하지 않으므로 위 표의 확인을 대신하지 않습니다.
- 클라우드에서도 .NET SDK를 설치하면 공통 검사와 Windows 컴파일을 실행할 수 있습니다(verify 스킬 4절). 실행하지 못한 검사는 "미실행"과 이유를 명시합니다.

### 종속 PR 병합 순서 (2026-11-09)

공통 변경 PR(A)이 있고, A의 브랜치를 base로 한 상대 OS PR(B)이 있으면 다음 순서로 병합합니다.

1. B를 A의 브랜치에 먼저 병합합니다.
2. A 브랜치의 최종 HEAD(B 병합 커밋 포함)를 Windows·Mac 양쪽에서 확인합니다.
3. A를 main에 병합합니다.

A만 먼저 main에 넣지 않습니다. 공통 원본이 바뀐 A만 main에 들어가면 main이 상대 OS에서 빌드되지 않는 상태가 됩니다. 병합은 사용자가 하며, 작업 채팅은 순서와 확인할 HEAD를 보고합니다.

## Windows 배포

배포 준비와 실제 교체·운영 실행은 사용자가 승인한 범위를 구분합니다. 테스트 빌드는 기존 고정 before/after 슬롯을 사용하며 운영 등록을 덮어쓰지 않습니다. 알림 등록·해제는 별도 승인과 실제 사용자 컨텍스트가 필요합니다.

**운영 앱 정상 종료·재실행(2026-12-02 사용자 요청):** 테스트·배포 때 Codex는 `AI Burger Clock Quit`과 `AI Burger Clock Run` 대화형 예약 작업으로만 운영 앱을 종료·재실행합니다. 각각 `dist/win-x64/AI Burger Clock.exe`의 `--quit-running`, `--autostart`를 현재 사용자의 로그인 세션에서 낮은 권한으로 실행합니다. [등록·삭제 스크립트](tools/Manage-WindowsRuntimeTasks.ps1)는 별도 지시 후에 적용합니다. `schtasks /run`의 성공은 시작 요청이 접수됐다는 뜻입니다. 종료 작업의 결과가 `0` 또는 `3`이고 실제 운영 프로세스가 없는지 확인한 뒤 다음 단계로 넘어갑니다. 시간 초과나 세션 불일치는 중단 사유이며 강제 종료하지 않습니다. 동일 빌드 재실행 뒤에는 운영 경로의 프로세스가 하나인지, 이전과 같은 대화형 세션 ID·FileVersion·SHA-256인지 확인해 보고합니다. 승인된 교체 뒤 첫 실행은 후보 영수증의 신원과 대조합니다.

**목적별 대화형 작업(2026-12-02 사용자 요청):** 사용자에게 별도 PowerShell 실행을 요청하지 않습니다. 샌드박스 밖 Windows 작업은 검토된 고정 작업 `AI Burger Clock Quit`, `AI Burger Clock Run`, `AI Burger Clock Smoke`, `AI Burger Clock Deploy`로만 수행합니다. 운영 앱의 종료는 `--quit-running`만 사용합니다. 작업이 설치되지 않았으면 중단하고 보고합니다. 등록·삭제는 PR 병합 후 별도 지시가 있을 때만 수행합니다.

**Windows 데스크톱 앱 상시 실행:** Windows의 Claude와 ChatGPT(Codex) 데스크톱 앱은 사용자가 항상 켜 둡니다. 테스트·배포·메인 연계를 포함한 어떤 절차에서도 이 앱들을 종료하거나 사용자에게 종료를 요구하지 않습니다. 자동 종료·재실행의 대상은 AI Burger Clock 운영 앱으로 한정합니다.

**예약 작업 저장소 검사:** Smoke·Deploy 요청과 실제 예약 작업 등록은 작업이 사용할 저장소 루트가 `main`이고 `tools/`·`test-windows.ps1`·`deploy-windows.ps1`·`build.ps1`에 미추적 파일을 포함한 변경이 없을 때만 진행합니다. Smoke는 기본 3회 실행합니다.

1. **준비:** 승인된 범위에서 후보와 영수증을 준비합니다. 배포 준비만 승인된 경우 Deploy를 실행하지 않습니다.
2. **정상 종료:** 실제 운영 EXE의 프로세스·세션 ID·버전·해시를 기록한 뒤 Quit을 요청하고, 예약 작업 완료와 실제 운영 프로세스 부재를 확인합니다. 정상 종료를 확인하지 못했으면 중단합니다.
3. **smoke:** 검토한 PR 산출물·커밋·EXE 해시와 전체 파일 묶음 해시(`PayloadSha256`)를 담은 요청을 작성하고 Smoke 작업을 실행합니다. 요청 ID가 일치하는 결과, 테스트 종료 코드와 매회 로그의 `SMOKE_COMPLETE`를 확인합니다. 테스트가 끝나 운영 경로가 비어 있으면 Run을 요청하고 기존 버전·해시·세션의 단일 프로세스를 확인합니다.
4. **배포:** 영수증 요청으로 Deploy를 실행합니다. 기존 백업·DB/WAL/SHM·등록 대조·교체·복원 기준을 지킵니다. 알림 등록·해제는 별도 승인 범위입니다. 기존 등록 확인과 해제 dry-run을 실제 등록·해제와 구분합니다. 운영 EXE 시작은 Run 작업을 사용합니다.
5. **확인·기록:** 예약 작업 요청 성공과 실제 완료를 구분합니다. 종료 코드, 운영 프로세스 수와 세션 ID, 승인된 FileVersion·SHA-256을 대조합니다. 실제 화면·알림·DB 갱신은 확인한 범위만 적습니다. 실제 계정 값·DB·로그 원문은 공개하지 않습니다. 요청·결과 경로는 [Windows 배포 절차](WINDOWS_DEPLOYMENT.md)를 따릅니다.

**운영 데이터 경로 결정(2026-10-23):** `%LOCALAPPDATA%\AIBurgerClock`를 운영 경로로 계속 사용합니다. 기본 폴더와 `%LOCALAPPDATA%\Packages\OpenAI.Codex_2p2nqsd0c76g0\LocalCache\Local\AIBurgerClock`의 DB는 둘 다 보존하고, LocalCache 쪽은 백업으로만 둡니다. 별도 요청 없이 이관·병합·삭제하거나 운영 경로로 다시 선택하지 않습니다. 작업 디렉터리 변경만으로 데이터 경로가 선택되는 것은 아니며, AppData 가상화·리디렉션 가능성이 있으면 외부 사용자 컨텍스트에서 실제 경로를 확인합니다.

## Mac 배포 (2026-11-05)

- Windows 배포의 외부 실행 규칙은 Codex 앱의 AppData 가상화와 HKCU 레지스트리가 다르게 보이는 문제 때문에 생긴 것이며, Mac에는 적용하지 않습니다. Mac의 Claude Code는 가상화 없이 사용자 계정에서 실행됩니다.
- 메인 채팅이 배포를 지시하면(버전 PR 병합 뒤) Mac 작업 채팅이 진행합니다. main을 최신으로 받고, 저장소 경로에서 `bash Mac/build.sh --quit-running`(승인된 추가 옵션 포함)으로 빌드한 뒤 `open`으로 실행합니다. 메인 채팅의 배포 지시를 "빌드" 절에서 말하는 사용자 허락으로 봅니다.
- 실행 뒤 번들 버전·build, `codesign --verify --deep --strict`, 실행 파일·앱 DLL SHA-256, 프로세스 1개, LaunchServices 등록 수 1을 확인해 MACOS_PORT에 기록합니다. 팝오버의 실제 화면 문구는 사용자 확인으로 따로 적습니다.
- 빌드가 실패하면 실행하지 않고 바로 보고합니다. 특히 `--quit-running`으로 기존 앱이 꺼진 상태라면 그 사실을 같이 보고합니다.

## 공개 저장소: 계정 정보 보호

- **커밋 이메일:** Windows Codex와 Mac Claude Code는 이 저장소에서 새 커밋의 작성자와 커미터 이메일에 해당 GitHub 계정의 `noreply` 주소만 사용합니다. 커밋 메시지와 공동 작성자 표기에도 개인 이메일을 넣지 않습니다.
- 커밋 직전에 실제 커밋과 같은 환경과 Git 옵션으로 `git var GIT_AUTHOR_IDENT`와 `git var GIT_COMMITTER_IDENT`를 확인합니다. 둘 중 하나라도 해당 계정의 `noreply` 주소와 다르거나 확인할 수 없으면 커밋을 중단합니다. 주소와 명령 출력 원문은 공유하지 않고 일치 여부만 보고합니다.
- 이 저장소는 공개 상태입니다. Windows·Mac 담당 모두 PR 본문·코멘트·문서와 첨부 이미지·공개 로그에 **실제 계정의 요금제, 사용률·남은 비율, 리셋·복원 시각, 식별자(계정 ID·이메일 등)를 적지 않습니다.**
- 표시 예시와 렌더 이미지는 실제 계정과 무관한 합성 데이터를 사용하고, **합성 데이터임을 명시합니다.** 실제 계정 화면 캡처나 CLI 원본 출력을 그대로 게시하지 않습니다.
- 실제 조회 검증은 성공/실패, 응답 형식·조회 범위 등 계정 정보가 드러나지 않는 일반화한 결과로 기록합니다. 게시 전 본문·댓글·문서·이미지·로그를 확인하고, 오류 출력 등에 포함된 계정 정보도 제외합니다.

## 작업을 마칠 때: 버전 기록

Windows 버전 작업을 마칠 때는 [VERSION_RECORDS.md](VERSION_RECORDS.md)의 절차(버전 세 필드, 작업 기록 문서, README·CODE_GUIDE·BACKLOG 갱신)를 따릅니다.
