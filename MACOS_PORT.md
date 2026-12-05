# macOS preview 0.1.5 — 소스 준비와 검증 기록

기록일: 2026-10-03 KST. Windows 기준 버전: 2.2.2.

Apple Silicon / macOS 27용 **native AppKit 메뉴바 호스트**를 별도 프로젝트로 준비했다. 기존 Windows WinForms UI·배포본은 유지한다. 앞선 0.1.1의 한 화면 배치·두 계정 한도 수신을 확인한 뒤, 작은 검은 F와 비활성 모니터의 아이콘 누락 보고를 받아 0.1.2에서 20-point 컬러 bitmap으로 수정했다. **0.1.2의 실제 Mac 공통 검사 244,347건·Release `.app`·서명·ARM64 SQLite·native smoke에 이어 일반 컬러 아이콘과 양쪽 메뉴막대 표시까지 확인**했다. OS 알림·재로그인·절전 복귀와 장기 사용은 남아 있다. 앞선 검증은 17~19절, 아이콘 수정은 20절, 새 실제 빌드는 21절, native 검사는 22절, 실제 메뉴막대는 23절에 구분한다. 24절은 이전 빌드에서 bundle 버전이 0.1.0으로 남던 문제의 수정과, 사용자 Mac에서 직접 실행한 첫 로컬 빌드·검사 기록이다. 25절은 PR #12 코드 리뷰 10건의 반영 기록, 26절은 연결 복구·절전 복귀, 27절은 로그아웃 정상 종료와 재로그인 자동 실행 실제 확인, 29절은 알림 권한 확인, 30절은 UI 조작 확인과 Tooltip·ChatGPT 표시 이름·앱 아이콘 수정, 31절은 0.1.3 버전 정리, 32절은 PR #14 병합과 0.1.4 정리, 33절은 PR #15 연결 판정 보완, 34절은 0.1.5 정리, 35절은 main 병합 준비다(28절은 PR #14의 공통 원본 정리).

Mac 개발 도구 준비와 실행 순서는 [Mac/README.md](Mac/README.md)를 따른다.

## 1. 한 저장소, 같은 기능 규칙

영구적인 Windows/Mac 브랜치를 따로 유지하지 않는다. `feature/macos-native`는 개발·검증용 임시 브랜치다. Mac 검증 후 main 병합 여부를 판단하고, 공통 기능 개선은 한 원본에서 두 호스트에 반영한다.

```text
루트의 공통 C# 원본 20개
  ├─ Windows: 기존 WinForms 프로젝트가 직접 컴파일
  ├─ macOS: SharedSources.props로 링크 → AppKit 호스트
  └─ 공통 검사: 같은 원본과 기존 검사들을 링크

UI·알림·자동 실행: OS별 호스트
DB·CLI 로그인: 각 컴퓨터에 따로 유지
```

새 공통 DLL이나 public API를 만들지 않고 소스 링크를 사용했다. 원본 파일을 복사해 독립적인 두 시간표·한도 정책을 유지하지 않는다. UI 프레임워크를 통합하기 위한 MAUI·Avalonia·Electron·WebView는 추가하지 않았다.

## 2. 변경한 기존 파일

| 파일 | 변경 |
|---|---|
| AgentSchedule.cs | Windows ID 유지, macOS에서는 IANA ID를 선택. 업무 구간·공휴일·UTC 비교·캐시 계산은 유지 |
| UsageStore.cs | 기본 DB 경로를 AppPaths에 위임. 한도 캐시는 QuotaJsonContext 사용. schema·migration·SQL은 변경 없음 |
| AccountQuotaClient.cs | Windows .exe 탐색 유지. Mac은 절대 경로·실행 권한·표준 폴더 탐색과 자식 PATH 구성 추가 |
| StatisticsWindow.cs | 기존 계산부를 StatisticsAnalysis.cs로 그대로 분리. Windows 통계 UI는 유지 |
| StatusWindow.cs, AccountQuotaView.cs | 기존 표시 함수를 DisplayFormatting에 위임. Windows 문구·배치·조작은 유지 |
| TrayPresentation.cs | WinForms 창의 표시 함수 의존을 제거하고 공통 formatter 사용 |
| AiBurgerClock.csproj | Mac·공통 검사·artifacts의 C# 파일 제외. Windows 버전·TFM·패키지는 유지 |
| SelfTest.cs | 경로·IANA 시간대·표시·Mac CLI 후보 검사 33건 연결 |
| README.md, CODE_GUIDE.md, BACKLOG.md | preview와 안정판 구분, 소스 지도·준비·미검증 항목 갱신 |

기존 `AccountQuotaPolicy`·파서·monitor·공식 Provider 판정·알림 정책은 변경하지 않았다. Windows의 `ChatGPT` 한도 제목 변경은 여전히 다음 Windows UI 수정 항목이다. Mac preview 소스에는 `ChatGPT` 아래 `Work/Codex`를 적용했다.

## 3. 새 파일

- 공통 보조: `AppPaths.cs`, `DisplayFormatting.cs`, `MacCliPaths.cs`, `StatisticsAnalysis.cs`, `QuotaJsonContext.cs`.
- 검사: `PortablePlatformTests.cs`, `Shared.Tests/Program.cs`, `Shared.Tests/AiBurgerClock.Shared.Tests.csproj`.
- 원본 연결: `Shared/SharedSources.props`.
- Mac 호스트: `Mac/Program.cs`, `Mac/MacApplication.cs`, `Mac/MacStatusIcon.cs`, `Mac/MacStatusWindow.cs`, `Mac/MacStatisticsWindow.cs`, `Mac/MacServices.cs`.
- Mac 빌드·설명: `Mac/AiBurgerClock.Mac.csproj`, `Mac/Info.plist`, `Mac/build.sh`, `Mac/README.md`.
- 이번 기록: `MACOS_PORT.md`.

Windows는 `net10.0-windows` / win-x64, Mac은 `net10.0-macos27.0` / osx-arm64다. 공통 검사 프로젝트는 `net10.0`이다. 직접 NuGet 패키지는 두 호스트와 검사 모두 **Microsoft.Data.Sqlite 10.0.12** 하나다.

## 4. Mac 호스트의 구현 범위

- native F/B 메뉴바 아이콘·공식 상태에 따른 색상·카운트다운.
- Schedule/DST/미국 연방 공휴일, Provider별 공식 상태·독립 권고·공식 페이지 열기.
- ChatGPT의 Work/Codex 및 Claude 공식 CLI 한도·모델별 창·리셋 카운트다운.
- 기존 조회 주기: 기본 6시간, 잔여 0% 초과~10% 미만 1시간, 정확히 0% 15분, 리셋 전후 각 15분 5분. 실패 재시도·수동 Refresh·절전·연결 복구 유지.
- 4종 사용 경험과 선택적 메모, 최근 7일·30일·전체 및 Provider/시간대/Schedule/DST/공식 상태 통계.
- native Schedule/권고 변화 알림, 사용자가 켜는 로그인 실행 옵션.
- 상태·통계 창을 X로 닫은 후 다시 열 수 있도록 native 창 수명을 유지하고 smoke에 재열기 검사를 연결.
- 종료 시 초기화·조회·통계 읽기를 취소/마무리하고 이미 받은 사용자 저장은 기다림.

인증은 각 공식 CLI가 처리한다. Mac 호스트가 Keychain·인증 파일·쿠키·토큰을 읽거나 비공개 usage HTTP를 호출하지 않는다. CLI가 없으면 한도만 조회 불가로 표시한다. Gemini 개인 계정 한도·한도 회복 알림·크레딧·리셋권 사용은 추가하지 않았다.

## 5. 시간대와 데이터

Windows의 `Eastern Standard Time`, `Pacific Standard Time`, `Korea Standard Time`은 유지한다. Mac에서는 `America/New_York`, `America/Los_Angeles`, `Asia/Seoul`을 사용한다. 각 업무일 ET 09:00과 PT 18:00을 해당 OS의 `TimeZoneInfo`로 UTC 변환한다. KST 10/22시 등을 원천 규칙으로 하드코딩하지 않는다.

Windows DB는 기존 `%LOCALAPPDATA%\AIBurgerClock\burgerclock.db`, Mac DB는 다음 위치다.

```text
~/Library/Application Support/AIBurgerClock/burgerclock.db
```

SQLite schema 2와 migration은 그대로다. 공통 검사는 새 임시 DB에서 생성·저장·재오픈·이전 schema 이관·메모·상태·설정·한도 캐시와 1만 건 통계를 확인했다. 실제 Mac 공통 검사에 이어 13절의 최종 `.app` native smoke에서도 SQLite 임시 DB의 생성·기록·읽기와 통계가 통과했다. 일반 사용자 DB의 재시작/장기 사용 검증이나 양쪽 DB 자동 동기화는 별개이며 수행하지 않았다.

## 6. 이번에 실제로 수행한 검증

검증 환경은 Windows / .NET SDK 10.0.401이다. 실제 계정 조회·AI 모델 요청·인증 변경은 하지 않았다.

이번 Windows 회귀 검사는 빌드와 `--self-test`다. 새 WinForms smoke·실제 알림·재로그인을 다시 실행한 것은 아니다. 기존 Windows UI 배치와 자동 시작 코드는 변경하지 않았다.

| 검사 | 결과 | 범위 |
|---|---|---|
| Windows Release, -warnaserror | 경고 0 / 오류 0 | 기존 WinForms 프로젝트 |
| Windows --self-test | 250,741 assertions, exit 0 | 기존 검사 + portable 33건, 임시 DB·가짜 통신 |
| 공통 검사 Release, -warnaserror | 경고 0 / 오류 0 | net10.0 공통 원본 |
| 공통 검사 실행 | 244,338 assertions, exit 0 | Schedule/DST/공휴일·공식 파서·monitor·SQLite·통계·한도 정책·종료 |
| Mac C# 참조 API 컴파일, -warnaserror | 경고 0 / 오류 0 | Mac C# 5개 + 공통 18개, Windows에서 의미/API 검사 |
| Info.plist / build.sh | XML 구문 정상 / UTF-8 no BOM, LF | 파일 형식 검사 |

portable 33건에는 두 OS 데이터 경로, 60시간·음수 카운트다운, offset, 리셋 미제공/경과, IANA 시간대 변환과 Mac CLI 후보 검사가 있다. 2026년 1월/7월, DST 시작 직전 금요일/직후 월요일, 종료 직전 금요일/직후 월요일의 ET/PT 경계를 가짜 시각으로 비교했다. 시스템 시계는 바꾸지 않았다.

Mac 참조 패키지는 공식 `Microsoft.macOS.Ref.net10.0_27.0` 27.0.10722다. Microsoft repository commit `d813e2baef17cd3a2bb5adc1e37610258d01cda3`이 지원 릴리스와 일치하는지 확인했다. 패키지 SHA-256은 `1A307EC95B1EDB28B99289B87B68FFF81050E84B54C37524560C7BE250240614`다. 참조 DLL만 읽어 컴파일했고 앱 프로젝트에 직접 참조·새 패키지·workload를 추가하지 않았다.

이 API 검사에서 nullable·AppKit 바인딩 명칭·obsolete API 문제를 고쳤다. **registrar·네이티브 링크·서명·`.app` 생성·native runtime 검증은 포함하지 않는다.**

로컬 로그는 Git에서 제외한 `artifacts/mac-port/`의 `windows-build-initial.txt`, `windows-self-test.txt`, `shared-build-initial.txt`, `shared-self-test.txt`, `host-api-compile-final.txt`에 있다. 진단용 참조 DLL·C# probe·빌드 결과도 커밋하지 않는다.

## 7. Mac에서 남은 필수 확인

첫 읽기 전용 결과는 macOS 27.0.1 / arm64 / Xcode 27.0이며 `dotnet`은 PATH에서 발견되지 않았다. 이후 사용자가 SDK 10.0.401을 준비했고 `build.sh`의 macos workload 확인과 공통 검사 실행까지 통과했다. 도구 준비와 최종 앱 빌드 성공은 별개이며, 이 Windows 작업에서 도구를 원격으로 설치하거나 Mac 설정을 변경하지 않았다.

1. 완료: .NET SDK 10.0.401 ARM64 / Xcode 27.0 준비와 build.sh의 macos workload preflight 통과. 정확한 설치 workload set의 별도 출력은 받지 않았다.
2. 완료: 0.1.0과 0.1.1의 실제 Mac 공통 검사 244,347건, native Release 빌드, ad-hoc 서명 검사·ARM64 SQLite dylib 포함 확인. 새 빌드는 17절 참조.
3. 완료: 0.1.0과 새 compact layout 검사가 포함된 0.1.1의 `--smoke-test` 종료 코드 0을 확인했다. 새 검사의 임시 DB·4종 이벤트/메모·통계·창 재열기·주입 시각 카운트다운 결과는 18절에 기록한다.
4. 완료: 0.1.1 일반 화면의 한 화면 배치·메뉴바·Schedule·공식 상태·두 계정 한도 표시 확인. 실제 기록/통계 UI 조작·Tooltip·공식 페이지 클릭은 추가 확인.
5. 완료: CLI 설치 후 Mac에서 실제 ChatGPT/Claude 한도 수신 확인. CLI 미발견 실패 표시도 앞선 화면에서 확인했으며 설치 CLI 버전 출력은 받지 않음.
6. 완료: 로그인 옵션 ON·등록 성공 안내, 실제 재로그인 자동 실행과 로그아웃 정상 종료(27절), 등록 해제(사용자 확인), 알림 권한 허용(29절). 실제 알림 배너는 남음.
7. 완료: 연결 복구·절전 복귀 자동 조회(26절), 로그아웃 시 정상 종료(27절). 장시간 실행은 남음.

native smoke는 별도의 GUID 임시 DB만 쓰며 HTTP·계정 CLI·브라우저·알림 권한 요청·로그인 항목 변경을 하지 않는다. 실제 알림/자동 실행을 검증한 것으로 표시하지 않는다.

## 8. 빌드와 배포의 제한

[Microsoft Xcode 27 지원 릴리스](https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.0-10722)의 SDK 10.0.401 / workload set 10.0.401.1 / Xcode 27.0을 기준으로 준비했다. `build.sh`는 설치나 로그인 대신 기존 도구를 확인하고 필요한 경우 종료한다.

Mac은 self-contained `.app`를 목표로 한다. `TrimMode=copy`로 관리 코드 제거 없이 Apple SDK의 플랫폼 처리 경로를 사용한다. 로컬 ad-hoc 서명이며 Developer ID·notarization·설치 프로그램·자동 업데이트는 포함하지 않는다. 다른 Mac에 배포할 때 Gatekeeper/정식 서명을 따로 검토해야 한다.

사용자 Mac에서 실제 생성한 bundle 위치는 다음과 같다. **이 Windows 환경에서 만든 결과가 아니라 사용자가 전달한 Mac 빌드 출력으로 확인했다.**

```text
Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app
```

Mac UI 크기·알림 노출·로그인 등록과 이동된 bundle의 동작은 실제 화면에서 조정할 수 있다. 미검증 preview를 안정판으로 표시하거나 Windows dist를 교체하지 않는다.

## 9. Git 기준점과 Windows 보존

- 개발 브랜치: `feature/macos-native`.
- 검토: [Draft PR #12](https://github.com/hydron75/ai-burger-clock/pull/12). 실제 Mac 검증을 기다리는 상태이며 병합하지 않았다.
- 작업 전 main: `fbcba72f9ad41e23ab2e668352f9f137c5803557`.
- preview 구현·검증 소스 커밋: `2c7e360ff6a9d8cde59a84c38c7ca2cf4faeae89`. 이후 PR 번호·기록만 갱신한 문서 커밋은 코드 변경이 아니다.
- Windows 배포본 버전: 2.2.2, 변경하지 않음.
- 보존한 `dist/win-x64/AI Burger Clock.exe` SHA-256: `56250BAF25C192314B513C02977A2A40A1E1D72836C43B0CF20803C2F98E2A10`.

사용자 DB·레지스트리·자동 시작 경로·실행 중인 앱을 변경하지 않았다. 이번 단계는 배포 교체가 아니므로 DB 백업/복원이나 기존 앱 종료를 요구하지 않았다. 원래 Windows 소스 상태는 위 기준 커밋으로 확인할 수 있다. 기존 변경을 강제로 되돌리는 명령은 실행하지 않는다.

실제 Mac 검증 결과를 받은 뒤 이 기록과 README·CODE_GUIDE·BACKLOG를 갱신하고, 병합·안정판 배포는 별도 판단한다.

## 10. 첫 Mac 빌드의 HTTP 캐시 권한 오류

2026-10-03 KST 첫 사용자 전달 출력에서 SDK 10.0.401 / Xcode 27.0의 빌드 시작을 확인했다. 공통 검사 프로젝트의 NuGet 복원 단계에서 사용자 홈의 `NuGet/http-cache` 접근 거부로 NU1900이 발생했고, 경고를 오류로 처리하는 규칙에 따라 중단됐다. **이 첫 시도에서는 공통 검사의 Mac 실행이나 native 앱 빌드 성공 결과가 없었다.** 이후 재시도 결과는 11절에 기록한다.

직접 확인된 원인은 캐시 경로 접근 거부다. 앞선 관리자 권한 workload 설치가 캐시 소유권에 영향을 줬을 가능성은 있으나 소유자/ACL은 확인하지 않았으므로 확정하지 않는다.

`Mac/build.sh`의 기본 HTTP 캐시를 저장소의 `artifacts/mac-build/nuget-http-cache`로 분리했다. 기존 `NUGET_HTTP_CACHE_PATH`가 지정되어 있으면 보존하고, 캐시 폴더 쓰기 가능 여부를 확인한다. root 실행은 거부하고 일반 사용자로 빌드하도록 안내한다. 이 설정은 빌드 프로세스에만 적용하며 기존 캐시·전역 NuGet 설정·패키지 저장소·권한을 수정하거나 삭제하지 않는다.

취약성 검사와 경고를 오류로 처리하는 정책은 유지했다. Windows 코드·배포본·DB·Mac runtime 소스·앱 버전은 변경하지 않았다. 사용법과 소스 지도, BACKLOG도 같은 수정 범위에 맞췄다. 재시도는 [Mac 안내](Mac/README.md#nu1900--http-캐시-접근-거부)를 따른다. [공식 HTTP 캐시 설정](https://learn.microsoft.com/en-us/nuget/consume-packages/managing-the-global-packages-and-cache-folders).

로컬 검증은 Windows의 Git Bash 5.3.15에서 수행했다. `bash -n Mac/build.sh`와 실제 스크립트의 캐시 블록을 이용한 기본 경로·명시적 경로(공백 포함)·빈 override 3가지 검사, 자식 프로세스 전달을 통과했다. SDK 10.0.401의 `dotnet nuget locals http-cache --list`에서도 지정 경로를 인식했다. 종료 코드는 모두 0이며 로그는 Git에서 제외한 `artifacts/mac-cache/`에 있다. C# 변경이 없어 기존 전체 앱 검사를 반복하지 않았다.

같은 Draft PR #12에 빌드 보완과 문서를 반영했다. 이후 실제 Mac 재시도에서 캐시 오류가 재발하지 않은 것을 확인했고, 최종 빌드 성공 결과는 12절에 남긴다.

## 11. 실제 Mac 공통 검사 통과와 JSON IL2026 보완

2026-10-03 KST 사용자가 `ba908a6`을 받아 재시도한 출력에서 SDK 10.0.401 / Xcode 27.0과 빌드 전용 캐시 사용, **공통 검사 244,338건의 Mac 실행 통과**를 확인했다. NU1900은 재발하지 않았고 managed C# 컴파일은 진행됐지만, 이후 `UsageStore.cs` 26/44행의 reflection 기반 `JsonSerializer.Serialize/Deserialize`가 Apple SDK의 trimming 분석에서 IL2026 두 건으로 실패했다. managed DLL 출력은 최종 `.app` 완성을 의미하지 않는다.

### 변경과 호환성

- `QuotaJsonContext.cs`를 추가하고 `QuotaCache` 및 하위 타입의 직렬화 metadata를 빌드 때 생성한다. `UsageStore`의 저장·읽기는 `JsonTypeInfo`를 받는 overload로 변경했다.
- `Shared/SharedSources.props`에도 연결해 Mac·Windows·공통 검사 모두 같은 원본을 사용한다. 공통 원본은 19개다.
- JSON 필드명·숫자 enum·nullable 값·Unicode·리셋 anchor를 보존한다. `AccountQuota.v1.*` metadata 키와 SQLite schema 2, 데이터 검증·길이 제한은 변경하지 않았다. DB migration·캐시 삭제는 필요하지 않다.
- `AccountQuotaMonitorTests`에 양쪽 Provider의 이전 JSON 읽기, 새 JSON을 이전 reader로 읽기, 저장·재오픈 및 schema/키 보존 검사 9건을 추가했다.
- 새 직접 NuGet 패키지·경고 억제·trimming 비활성화는 없다. Windows 2.2.2와 미출시 Mac preview 0.1.0의 버전은 유지한다.

[Microsoft의 JSON source generation 안내](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation)에 따라 타입 정보를 명시적으로 제공했다. 진단 프로젝트의 ILLink 분석 도구는 SDK의 검사 의존성이며 앱의 직접 패키지 추가가 아니다.

### 이번 수정 후 검증

다음은 **Windows / SDK 10.0.401에서 실행한 결과**다. 위의 사용자 전달 Mac 공통 검사 결과와 구분한다.

| 검사 | 결과 |
|---|---|
| Windows Release, `-warnaserror` | 경고 0 / 오류 0 |
| Windows `--self-test` | 250,750 assertions, exit 0 |
| 공통 Release 실행, warnings-as-errors | 244,347 assertions, exit 0 |
| Mac 호스트 참조 C# 컴파일 + `EnableTrimAnalyzer=true`, `-warnaserror` | 경고 0 / 오류 0; 호스트 5개 + 공통 19개 |
| JSON reflection 비활성화 + trim analyzer 진단 | 10 assertions, exit 0; 이전 JSON→실제 UsageStore→SQLite 저장→새 store 재오픈 |
| 기존 Windows dist EXE SHA-256 | 9절의 해시와 동일 |

reflection 비활성화 진단 프로젝트는 Git에서 제외한 `artifacts/mac-json-check/`에 두었다. 계정 조회·사용자 DB·인증 파일·레지스트리·Windows 배포본은 변경하지 않았다. 이 검증은 macOS native registrar/linker/signing·ARM64 runtime을 실행한 결과가 아니다.

이 수정본의 Mac 재빌드는 이후 성공했으며 결과를 12절에 기록한다. native smoke 결과는 13절에 남긴다. 일반 사용 UI·알림·로그인 항목 검증은 별도로 이어가며 Draft PR #12는 유지하고 main 병합은 하지 않는다.

## 12. 실제 Mac Release bundle 빌드 성공

2026-10-03 KST 사용자가 `302aee8a9d2dda73c9dd79c0612123a25504bac2`를 받아 `bash Mac/build.sh`로 빌드한 출력으로 다음을 확인했다. 이 빌드 시점에는 계정 테스트나 앱 실행 출력을 받지 않았으며, 이후 별도로 전달받은 native smoke 결과는 13절에 기록한다.

| 확인 항목 | 사용자 Mac의 결과 |
|---|---|
| SDK / Xcode | .NET 10.0.401 / Xcode 27.0, build 27A266a |
| 공통 검사 | 244,347 assertions, PASS ALL SHARED |
| native Release | `net10.0-macos27.0` / `osx-arm64`, 성공; `-warnaserror`, 경고·오류 출력 없음 |
| bundle 생성 | `Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app` |
| 로컬 서명 검사 | build.sh의 `codesign --verify --deep --strict` 이후 Bundle 출력까지 도달해 통과 확인 |
| bundle의 SQLite | `Contents/MonoBundle/libe_sqlite3.dylib`, Mach-O 64-bit / arm64 포함 |
| 이전 실패 | NuGet 캐시 접근 거부와 JSON IL2026 두 건 모두 재발하지 않음 |

서명 검사는 로컬 ad-hoc 서명에 한정되며 Developer ID·Apple notarization을 검증한 것이 아니다. SQLite dylib 포함도 최종 `.app`의 runtime 로딩 검증과 다르다. 공통 검사에서는 임시 SQLite DB 생성·저장·재오픈·이관·1만 건 통계와 가짜 Provider/CLI 응답을 검증했으며, 실제 계정 한도 조회가 성공했다는 뜻은 아니다.

이번 후속 작업은 README·CODE_GUIDE·BACKLOG·Mac/README와 이 기록에 확인된 결과를 반영한 **문서 변경만**이다. 앱 코드·버전·패키지·사용자 DB·자동 실행·Windows 배포본은 바꾸지 않았고 추가 설치나 계정 접근도 하지 않았다. 문서만 변경했으므로 통과한 전체 빌드·검사를 Windows에서 반복하지 않았다. PR #12는 실행 검증이 남아 있어 Draft를 유지하며 병합하지 않는다.

다음은 이미 만들어진 실행 파일로 임시 DB native smoke를 실행하는 것이다. 재빌드 없이 저장소 루트에서 다음을 실행하고 출력과 종료 코드를 확인한다.

```sh
"Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app/Contents/MacOS/AI Burger Clock" --smoke-test
echo "검사 종료 코드: $?"
```

성공 기준은 `PASS: native controls/window close-reopen...`와 종료 코드 0이다. 이후 사용자 Mac에서 통과한 결과를 13절에 기록했다. 일반 앱 실행·화면·알림·로그인 항목·Mac CLI·절전/연결 복구는 아직 별도 확인이 필요하다.

## 13. 실제 Mac native smoke 통과

2026-10-03 KST 사용자가 위 bundle의 실행 파일에 `--smoke-test`를 붙여 실행한 뒤 다음 출력을 전달했다. 재빌드 출력은 없으며 검사 대상은 12절에서 생성한 소스 `302aee8a9d2dda73c9dd79c0612123a25504bac2`의 `.app`다.

```text
PASS: native controls/window close-reopen, temporary SQLite, four events/notes, statistics, quota countdown; no account/network/settings changes.
검사 종료 코드: 0
```

### 확인한 범위

- native 메뉴바와 상태/통계 창 생성, 창 닫기 후 메뉴바 동작으로 재열기, Visible 상태와 창 수명 유지.
- 실제 `.app` 실행에서 새 GUID 임시 SQLite DB에 Success/Slow/Error/Interrupted 및 메모 저장·읽기.
- 통계 표본수 `n=4`와 빈 시간대 `No data`, 통계 창 갱신·닫기/재열기.
- 테스트 한도 데이터의 0% 표시. PASS 메시지는 quota countdown을 포함하지만 실제 서버 리셋이나 시간이 흐를 때의 카운트다운 갱신을 검증한 결과는 아니다.
- 종료 경로를 거쳐 프로세스 종료 코드 0 반환.

### 남은 범위와 다음 단계

이 smoke는 임시 DB와 테스트 한도만 사용하며 실제 HTTP·계정 CLI·브라우저·알림 권한 요청·로그인 항목 변경을 하지 않는다. 실제 Provider 응답·Mac CLI 계정 한도·알림 노출·자동 실행·절전/연결 복구·일반 사용자 DB 재시작·장기 사용·화면 가독성은 검증하지 않았다.

이번에도 README·CODE_GUIDE·BACKLOG·Mac/README와 이 기록만 갱신한다. 버전은 Windows 2.2.2 / Mac preview 0.1.0 유지, 소스·패키지·배포본·설정은 변경하지 않았다. 문서 검사 후 같은 `feature/macos-native`와 Draft PR #12에 반영하고 병합하지 않는다. 통과한 빌드/검사를 다시 실행할 필요는 없다.

다음은 `open`으로 기존 `.app`를 일반 실행해 메뉴바 클릭·화면·카운트다운과 Provider/CLI 조회 결과를 확인하는 것이다. 일반 실행은 Mac 전용 사용자 DB와 공식 상태/CLI 조회를 사용한다. 알림 권한은 사용자가 선택하고, 로그인 자동 실행은 `.app`를 고정 위치로 옮긴 뒤 별도 확인한다. 새 소프트웨어를 자동 설치하거나 Windows 인증을 복사하지 않는다.

## 14. 일반 실행 스크린샷과 CLI 탐색 진단

2026-10-03 KST 사용자가 일반 실행 상태 창의 스크린샷을 전달했다. 사용자 이미지 자체는 저장소에 추가하지 않고 다음 관찰만 기록한다.

| 관찰 | 확인 범위 |
|---|---|
| 일반 상태 창 | macOS dark appearance로 렌더링됨. Refresh/Statistics·기록 버튼과 설정 checkbox 표시 |
| Claude / Gemini | 각각 GO, Official 정상 및 관련 서비스 정상/진행 중 장애 없음으로 표시 |
| Status 시각 | Checked 20:19:52 KST / Next check 20:24:52 KST 표시. 이후 반복 조회나 버튼 클릭까지 검증한 것은 아님 |
| ChatGPT / Claude 한도 | 둘 다 공식 CLI 미발견, 성공 시각 없음, 다음 조회 예정 시각 표시. 계정 한도 수신 성공이 아님 |
| 자동 실행 | off, `.app 설치 위치 확인 필요` 표시. 로그인 항목 등록은 아직 별도 확인 전 |
| 공휴일 옵션 | 화면에서는 on으로 표시. 이번 Windows 작업에서 설정을 변경하지 않음 |

`AccountQuotaClient.FindExecutable`과 `MacCliPaths`를 확인했다. GUI 앱의 PATH와 `~/.local/bin`, `/opt/homebrew/bin`, `/usr/local/bin`에서 실행 가능한 절대 경로를 찾으며, 후보가 없으면 인증/사용량 조회 전에 실패한다. 설치 자체가 없거나 셸 전용 설치 경로가 GUI에 안 보이거나 실행 권한이 부족할 수 있어 실제 Mac의 `command -v` 결과가 필요하다. Windows에서 Mac의 설치 상태를 추정해 확정하지 않는다. 토큰·쿠키·인증 파일을 읽거나 소프트웨어를 설치하지 않았다.

상단 Schedule·US 시간과 OpenAI 제목은 이 첫 스크린샷에 보이지 않아 당시에는 판정하지 않았다. 한도 상자의 큰 빈 영역은 기존 고정 높이(108/111 point)와 관련됐다. 이후 CLI 설치 후 화면과 메뉴바를 받아 15절에서 배치 문제를 확인하고 수정했다.

위 표는 CLI 설치 전 관찰이다. 현재 한도 조회가 여전히 실패한다고 해석하거나 CLI 진단을 반복하지 않는다. 일반 창 표시만으로 모든 기능의 회귀 검증 완료나 PR 병합 승인으로 판단하지 않는다.

## 15. CLI 조회 성공과 0.1.1 한 화면 배치 수정

2026-10-03 KST 사용자가 CLI 설치 후 정상 조회된다고 알리고 상태 창의 상단/하단 및 메뉴바 스크린샷을 전달했다. 계정 인증 파일이나 사용자 DB를 읽지 않고 화면과 현재 소스를 비교했다. 이미지 파일은 GitHub에 추가하지 않는다.

### 사용자 화면에서 확인한 기존 0.1.0

| 항목 | 관찰과 한계 |
|---|---|
| Schedule | FULL THROTTLE, 월 22:00 KST 다음 전환, US DST ET UTC-4 / PT UTC-7, Weekend / Extended 표시 |
| 공식 상태 | OpenAI·Claude·Gemini 모두 GO / Official 정상 |
| ChatGPT | Work/Codex 주간 91% 남음, 성공 10-03 20:29 / 다음 10-04 02:29 KST |
| Claude | 세션 91%, 주간 전체 63%, 주간 Fable 98% 남음, 성공 20:29 / 다음 21:54 KST |
| 조회 주기 | Claude 다음 조회는 화면의 약 1시간 38분 리셋 카운트다운에서 15분 전 진입과 맞는 값. 단순 1시간 주기 오류로 판단하지 않음 |
| 메뉴바 | F 아이콘, 상태 창 열기·Refresh·Statistics·Provider 기록/공식 페이지·로그인 설정·종료 메뉴 표시 |
| 로그인 옵션 | 상태 창/메뉴바에서 ON, `자동 실행 설정을 변경했습니다` 안내. 실제 재로그인 실행이나 등록 해제를 검증한 결과는 아님 |
| 문제 | 상단 Schedule·Provider와 하단 전체 한도를 동시에 보려면 전체 창을 스크롤해야 함 |

설치 CLI의 정확한 버전과 실제 OS 알림·절전/연결 복구·장기 실행은 아직 확인하지 않았다. 이 성공을 모든 계정·향후 CLI 버전에서의 동작 보장으로 확대하지 않는다.

### 수정 범위

- 원인: 860 point의 document를 628 point viewport 안에 넣은 전체 scroll 구조, 91 point의 Provider 간격과 108/111 point의 한도 상자.
- 전체 document scroll을 제거하고 **430×660 point** 고정 AppKit 창에 필수 정보를 배치했다. 기존 창 높이 720보다 60 point 작다. 카운트다운과 다음 전환, Checked/Next check는 각각 같은 행에 둔다.
- Provider 간격은 62 point, 이유는 두 줄로 제한하되 Tooltip과 상태 페이지 링크로 전체 내용을 확인한다. 기록 버튼은 유지한다.
- 한도 상자는 폭 402 / 높이 54·74 point, inset 2 point. 일반 Codex 2개 창+조회 정보(3줄)와 Claude 3개 창+조회 정보(4줄)를 위한 공간을 두며 추가 모델별 행/긴 오류만 해당 상자 내부에서 스크롤한다. 한도 행·원문 캐시·조회 시각을 삭제하지 않는다.
- 긴 공휴일·피드백·자동 실행 상태의 원문은 Tooltip에 보존한다. 자동 실행 승인/위치 안내의 짧은 제목만 적용하고 등록 로직/설정 값은 바꾸지 않는다.
- 메뉴바·Refresh·Statistics·기록/페이지 연결·조회 주기·Schedule 정책·SQLite schema 2·의존성은 유지한다. Windows 2.2.2 dist와 설정은 변경하지 않는다.
- Mac만 0.1.1로 올렸다. csproj의 Version/AssemblyVersion/FileVersion과 plist의 0.1.1 / bundle build 2를 맞춘다. Windows 안정판 버전은 유지한다.

### 검증

| 현재 Windows 환경에서 수행 | 결과 |
|---|---|
| `build.ps1` Release / warnings-as-errors | 경고 0 / 오류 0, exit 0 |
| Windows 자체 검사 | 250,750 assertions, exit 0 |
| 공통 검사 Release / warnings-as-errors | 244,347 assertions, exit 0 |
| Mac 참조 C# API + trim analyzer | 경고 0 / 오류 0, exit 0; `.app` 생성이나 native 실행은 아님 |
| 기존 Windows dist | SHA-256 `56250BAF25C192314B513C02977A2A40A1E1D72836C43B0CF20803C2F98E2A10`, 변경 없음 |

native smoke에 `VerifyCompactLayout`을 연결했다. 전체 화면 scroll 부재, 모든 root 컨트롤의 창 경계/겹침, 표준 한도 행을 실제 `NSLayoutManager`로 계산한 높이와 viewport를 비교한다. 기존 임시 DB·통계·창 닫기/재열기 검사는 유지하고, 테스트 시각 1분 경과에서 한도 문자열이 00:15:00→00:14:00으로 줄어드는 검사도 추가했다. 이 새 검사를 Windows에서 실행한 것은 아니며 **이후 실제 Mac에서 통과한 결과는 18절**에 별도로 기록한다.

수정 파일: `Mac/MacStatusWindow.cs`, `Mac/MacApplication.cs`, `Mac/AiBurgerClock.Mac.csproj`, `Mac/Info.plist`, `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `Mac/README.md`, `MACOS_PORT.md`. 새 패키지/소스 파일은 없고 Git 기준점은 작업 전 `bee047f0a67249df67231efa72c69651deba1345`다. 로그·빌드 출력·사용자 DB는 커밋하지 않는다.

### 다음 Mac 확인

현재 앱을 메뉴바 → 종료로 닫고 기존 저장소 루트에서 실행한다. 이미 켜 둔 로그인 자동 실행 옵션과 `.app` 경로는 변경하지 않는다.

```sh
git pull --ff-only
bash Mac/build.sh
```

빌드가 통과한 경우에만 새 bundle의 검사를 실행한다.

```sh
"Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app/Contents/MacOS/AI Burger Clock" --smoke-test
echo "검사 종료 코드: $?"
```

`compact one-screen layout/standard quota rows`가 포함된 PASS와 종료 코드 0을 확인한 뒤 `open`으로 실행해 모든 주요 정보가 함께 보이는지 확인한다. 이 배치 수정본의 재빌드와 새 native smoke는 이후 성공했으며 결과는 17·18절, 일반 상태 창의 한 화면 표시는 19절에 기록한다. 실제 알림/재로그인·절전 복귀는 아직 미완료다. 같은 feature 브랜치와 Draft PR #12에서 진행하며 병합하지 않는다.

## 16. Xcode 선택 경로와 조용한 빌드 중단 보완

2026-10-03 KST 사용자가 소스 `91c32c67e277a5550efd77ca667654ca9cac67b3`을 받은 뒤 빌드 결과가 나오지 않는다고 알렸다. 실제 trace는 `xcodebuild -version`의 빈 출력과 종료 코드 1에서 끝났다. 공통 검사·앱 컴파일을 시작하기 전이므로 새 0.1.1의 빌드 실패를 C# 오류나 앱 실행 실패로 판정하지 않는다.

### 확인된 두 원인

- 환경: Apple 오류는 현재 개발 도구 경로 `/Library/Developer/CommandLineTools`가 전체 Xcode가 아니라는 내용이었다. Xcode 앱 자체의 누락·라이선스 문제나 선택 경로가 바뀐 이유는 이 오류로 확정하지 않는다.
- 스크립트: `task_xcode_version="$(/usr/bin/xcodebuild -version 2>/dev/null)"`가 Apple 오류를 버렸고, `set -e`가 첫 안내 출력보다 먼저 종료했다.

이후 사용자가 `DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer`를 **버전 조회 한 번에만** 적용한 출력에서 Xcode 27.0 / build 27A266a를 확인했다. 따라서 전체 Xcode는 이 경로에 있다. 사용자는 별도로 Command Line Tools 27을 새로 설치했다고 알렸으나 재설치 후 기본 선택 경로 출력은 받지 않았다. 재설치가 기본 선택을 고쳤다고 가정하지 않는다.

### 수정과 경계

`Mac/build.sh`의 시작·Xcode 경로/버전·SDK·workload 단계를 즉시 표시한다. 명령 조회 실패는 원래 stderr와 캡처한 stdout을 보존해 출력하고 명시적 종료 코드 2로 끝낸다. 성공하면 기존 캐시·공통 검사·Release·서명/SQLite 검사로 이어진다.

Xcode 설치·전역 `xcode-select` 변경·라이선스 승인은 하지 않는다. 이미 확인된 전체 Xcode 경로를 호출 시 `DEVELOPER_DIR`로 지정하는 대안을 안내하며 이 실행과 자식 프로세스에만 적용한다. 새 의존성이나 C#·DB schema·UI·한도 조회·배포본 변경은 없다. Windows 2.2.2와 미출시 Mac preview 0.1.1 버전은 그대로다.

수정 파일은 `Mac/build.sh`, `Mac/README.md`, `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, 이 기록 문서다. Git 기준점은 위의 `91c32c6`이며 동일 feature 브랜치/Draft PR #12에 반영한다. 검사 도구와 산출물은 Git에서 제외한 `artifacts/mac-port/`에만 둔다.

### 이번 로컬 검증

- Git Bash에서 `bash -n Mac/build.sh` 구문 검사 통과.
- 실제 스크립트를 source한 격리 fixture에서 Xcode 경로 조회 실패, Xcode 버전 조회 실패/원래 Apple 오류 보존, 잘못된 Xcode 버전, SDK 조회 실패/stdout 보존, workload 조회 실패/stdout 보존, macos workload 없음, 정상 사전 확인의 **7개 경우** 통과.
- 실패 경우는 종료 코드 2이고 공통 검사에 도달하지 않는다. 정상 경우는 가짜 `dotnet run` 경계까지 도달한 뒤 의도적 종료 코드 88로 멈춰 실제 검사·컴파일·네트워크·계정 접근을 막았다. 이 88은 fixture에서만 쓰는 값이며 제품 스크립트 성공 코드가 아니다.
- `build.sh`의 UTF-8 no BOM/LF와 `git diff --check` 확인. C# 변경이 없으므로 이전 15절의 전체 앱 검사를 불필요하게 반복하지 않는다.

이 단계의 로컬 결과는 실제 macOS 빌드가 아니다. 이후 사용자 재빌드가 성공했으며 17절에 구분해 기록한다. 아래는 당시 안내한 재빌드 절차이고, 이미 성공한 설치에서 반복할 필요는 없다.

```sh
git pull --ff-only
/usr/bin/env DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer /bin/bash Mac/build.sh
```

빌드 성공 이후에만 15절의 새 bundle native smoke와 일반 실행으로 이어진다. Command Line Tools를 다시 설치하거나 전역 설정을 바꾸는 단계는 이 대안에 필요하지 않다. [Apple 실행별 개발 도구 선택 안내](https://developer.apple.com/documentation/xcode/configuring-command-line-tools-settings).

## 17. 0.1.1 실제 Mac Release 재빌드 성공

2026-10-03 KST 사용자가 `git pull --ff-only`로 `91c32c6`에서 **`9f805f8fe32d69f088170744cd1cbc7e6ac3ab4d`**를 받은 뒤 실행별 `DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer`를 지정한 `Mac/build.sh` 전체 출력을 전달했다. 새 compact layout 코드가 포함된 0.1.1의 실제 Mac 빌드 결과이며, 앞선 0.1.0 성공 기록과 구별한다.

| 항목 | 사용자 출력에서 확인한 결과 |
|---|---|
| 도구 | Xcode 27.0 / build 27A266a, .NET SDK 10.0.401, macos workload 사전 확인 통과 |
| 해당 실행의 개발 경로 | `/Applications/Xcode.app/Contents/Developer`; 기본 전역 선택 변경 확인은 아님 |
| NuGet HTTP cache | 저장소의 `artifacts/mac-build/nuget-http-cache` 사용 |
| 실제 Mac 공통 검사 | `PASS ALL SHARED: 244,347 assertions` |
| native Release | `net10.0-macos27.0` / `osx-arm64`, `-warnaserror` 성공, 경고·오류 출력 없음; 전체 빌드 18.2초 |
| 로컬 서명 | `codesign --verify --deep --strict` 다음의 SQLite·Bundle 안내까지 도달하여 통과 확인 |
| SQLite | bundle의 `libe_sqlite3.dylib`, Mach-O 64-bit / arm64 포함 |
| 기존 빌드 오류 | 조용한 Xcode 중단·NU1900 캐시 접근 거부·JSON IL2026 재발 없음 |

공통 검사는 Schedule/DST·미국 공휴일·가짜 HTTP 공식 상태·권고/알림 정책·SQLite/실측/통계 1만 건·캐시·한도 파서/조회 주기·가짜 CLI 모니터/재시작/취소·Mac 경로/IANA를 포함한다. 실제 Provider 장애 조회나 계정 조회를 이번 빌드에서 검증한 것은 아니다.

생성된 최종 bundle:

```text
/Users/hydron/ai-burger-clock/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app
```

빌드는 정상 완료됐다. 이 빌드 결과를 받은 시점에는 native smoke가 아직 다음 단계였으며, 이후 새 native smoke가 통과한 결과는 18절에 기록한다. 당시 안내한 아래 검사는 이미 생성된 bundle을 사용하므로 문서 업데이트나 재빌드가 필요하지 않았다.

```sh
"/Users/hydron/ai-burger-clock/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app/Contents/MacOS/AI Burger Clock" --smoke-test
echo "검사 종료 코드: $?"
```

`compact one-screen layout/standard quota rows`를 포함한 PASS / 종료 코드 0을 확인하면 일반 실행으로 주요 정보의 동시 표시와 가독성을 확인한다. 이후 일반 화면까지 확인한 결과는 19절에 기록한다. 실제 알림·재로그인·절전 복귀·장기 사용은 계속 별도 항목이다. 이번 기록 갱신은 Markdown 문서만 변경하며 Windows 2.2.2 / Mac 0.1.1 버전, C#·DB·설정·배포본은 바꾸지 않는다. OS 동작 검증은 아직 남아 있어 Draft PR #12를 유지하며 main 병합은 하지 않는다.

## 18. 0.1.1 새 native smoke 통과

2026-10-03 KST 사용자가 17절에서 만든 bundle에 `--smoke-test`를 붙여 실행한 결과를 전달했다. 검사 대상 소스는 **`9f805f8fe32d69f088170744cd1cbc7e6ac3ab4d`**, Mac preview 0.1.1이다. 문서 갱신 때문에 다시 빌드한 결과가 아니며 이전 0.1.0 검사 성공을 대신 기록한 것도 아니다.

```text
PASS: native controls/window close-reopen, compact one-screen layout/standard quota rows, temporary SQLite, four events/notes, statistics, injected quota countdown; no account/network/settings changes.
검사 종료 코드: 0
```

실제 AppKit 메뉴바·상태/통계 창의 생성과 닫기/재열기, 전체 상태 창 스크롤 부재·컨트롤 경계/겹침, 일반 Codex 3줄/Claude 4줄의 실제 글꼴 높이를 확인했다. GUID 임시 SQLite의 4종 이벤트/메모·표본수/No data, 가짜 0% 한도와 주입 시각 1분 경과 카운트다운도 통과했다.

계정 CLI·HTTP·인증 파일·브라우저·알림 권한 요청·로그인 항목 설정 변경을 하지 않는 검사다. 따라서 실제 계정 조회, 실제 한도 리셋·시간 경과, OS 알림 노출·재로그인 자동 실행·절전 복귀를 새로 검증한 것으로 해석하지 않는다.

다음으로 이미 만든 bundle을 일반 실행하도록 안내했다. 이 실행은 Mac 전용 사용자 DB와 기존 설정에 따른 공식 상태/설치 CLI 조회를 사용한다. 이후 새 일반 화면을 받아 주요 정보가 함께 보이는 것을 확인한 결과는 19절에 기록한다.

```sh
open "/Users/hydron/ai-burger-clock/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"
```

새 코드·패키지·버전·DB schema·Windows dist 변경 없이 README·CODE_GUIDE·BACKLOG·Mac 안내와 이 기록만 갱신한다. Draft PR #12는 남은 OS 동작 검증 대기 상태로 유지한다.

## 19. 0.1.1 일반 상태 창과 메뉴바 확인

2026-10-03 KST 사용자가 0.1.1의 새 native smoke 통과 후 일반 앱의 전체 상태 창과 메뉴바 스크린샷을 전달했다. 검사/빌드 대상과 같은 `9f805f8` bundle이며 이미지는 관찰 근거로만 읽고 GitHub에는 올리지 않는다.

전체 창에서 Schedule·전환 카운트다운/다음 전환·US DST/ET/PT offset·Weekend 표시, OpenAI/Claude/Gemini 세 Provider의 GO/Official 정상·이유·기록 버튼, ChatGPT 제목/Work-Codex 한도와 Claude 세션/주간 전체/모델별 한도, 마지막/다음 조회·Refresh/Statistics·공휴일/자동 실행 checkbox를 **상하 스크롤 없이 함께 확인**했다. 기존 0.1.0처럼 상단과 하단을 나눠 확인해야 하는 문제는 이 일반 화면에서 재현되지 않았다.

메뉴바의 F 아이콘, 현재 Schedule·카운트다운, 상태 창/Refresh/Statistics, Provider 기록/공식 상태 링크, 공휴일·로그인 자동 실행·로그인 항목 설정·종료 메뉴도 표시됐다. 공휴일·로그인 자동 실행은 상태 창과 메뉴바 모두 체크 상태였다. 자동 실행 체크가 보인다는 사실만으로 실제 재로그인 실행까지 검증한 것으로 보지 않는다.

새 일반 화면에서 두 계정 한도와 성공 조회 시각도 표시되었다. 이번 화면의 계정 사용률 수치는 추가로 공개 기록하지 않으며 스크린샷·계정 데이터 파일도 업로드하지 않는다. 정상/GO 표시 역시 해당 시점의 앱 화면 관찰이며 별도의 장애 시나리오 재검증은 아니다.

이번 배치 수정의 **실제 Mac Release·공통 검사·새 native smoke·일반 한 화면 표시 확인을 완료**했다. 실제 링크/기록 메뉴/Tooltip 조작, 일반 사용자 DB 재시작·OS 알림·재로그인·절전/연결 복구·장기 사용은 별도 항목이다. 추가 코드 변경이나 재빌드는 하지 않고 확인 결과만 동일 feature 브랜치/Draft PR #12와 안내 문서에 반영한다.

## 20. 0.1.2 메뉴바 아이콘 크기·색상 수정과 다중 모니터 재검증

2026-10-03 KST 사용자는 듀얼 모니터에서 다른 아이콘은 양쪽 메뉴막대에 흰색으로 보이지만 Burger Clock만 활성 모니터에 표시된다고 알렸다. 비활성 모니터에서는 실제로 아이콘이 없다고 추가 확인했으므로 단순 대비 부족으로 설명하지 않는다. 메뉴막대 이미지에서도 주변보다 작은 검은 F가 보였고 크기 확대를 요청했다. 이미지는 관찰 자료로만 읽으며 저장소에 올리지 않는다.

### 확인한 코드와 수정

- 기존 코드는 `f.circle.fill`/`b.circle.fill` 시스템 심볼과 `ContentTintColor`를 사용했지만 화면에서는 작은 검은 F가 보였다. 심볼 부재 시 title fallback인지, tint/메뉴막대 복제 문제인지 native 관측 없이 확정하지 않는다. 모니터 포커스에 따라 항목을 숨기는 코드도 없다.
- 새 `MacStatusIcon`은 20-point 이미지에 지름 19-point 상태색 원과 중앙의 흰색 F/B를 CoreGraphics/CoreText로 직접 그린다. 바깥 배경은 투명하다. 20×20px와 40×40px 표현 모두 논리 크기 20×20 point이며 `Template=false`다. 색상은 기존 `TrayPresentation`을 그대로 사용한다.
- 표준 정사각 status item을 만들고 `ImageOnly`/`NSImageScale.None`으로 표시한다. 버튼 tint・시스템 심볼에는 의존하지 않는다. 화면별 중복 항목이나 모니터 polling・OS 설정 변경은 추가하지 않는다.
- 앱이 최종 NSImage를 보유하고 상태색/문자가 바뀔 때만 교체한다. 새 그림을 버튼에 넣은 뒤 이전 그림을 Dispose하고 종료 때 마지막 그림도 정리한다. 공식 retain 계약상 기존 `using`만으로 원인을 확정할 수는 없다.
- 새 native smoke는 두 문자×네 색의 1x/2x 픽셀 RGB・alpha・흰 글자・크기와 버튼 이미지 보존을 검사한다. 기존 창・임시 SQLite・4종 이벤트・메모・통계・카운트다운 검사를 유지한다. 새 PASS에는 `20pt color menu icon/1x-2x pixels`가 포함된다.
- Mac 버전만 0.1.2 / bundle build 3으로 맞췄다. Windows 2.2.2・공통 원본・DB schema 2・NuGet 의존성・조회 주기・자동 실행 경로・dist는 변경하지 않는다.

기존 수정 파일은 `Mac/MacApplication.cs`, `Mac/AiBurgerClock.Mac.csproj`, `Mac/Info.plist`, `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `Mac/README.md`, `MACOS_PORT.md`이며 새 소스는 `Mac/MacStatusIcon.cs`다. SDK-style Mac 프로젝트가 새 파일을 자동 포함하고 Windows 프로젝트는 기존 `Mac/**/*.cs` 제외 규칙을 유지한다. 작업 전 Git 기준점은 `be29b06421007cda935b4849869857eaeb0faecd`다. 검증 소스는 동일 `feature/macos-native` / Draft PR #12의 이번 변경이며, GitHub 갱신 때 실제 커밋을 확인한다. 기존 배포본 교체가 없으므로 사용자 DB・EXE 백업 작업도 하지 않는다.

### 여기서 수행한 검증

SDK 10.0.401, Windows 환경:

| 검사 | 결과 |
|---|---|
| Windows Release, warnings-as-errors | 경고 0 / 오류 0 / exit 0 |
| Windows 자체 검사 | 250,750 assertions / exit 0 |
| net10.0 공통 검사 | 244,347 assertions / exit 0 |
| 공식 Microsoft.macOS 27.0.10722 참조 API + trim analyzer | Mac 호스트 6개 + 공통 19개, 경고 0 / 오류 0 / exit 0 |

로그 위치는 Git에서 제외한 `artifacts/mac-icon/`이며 실제 계정・사용자 DB・레지스트리・Mac 설정・앱 배포본은 건드리지 않는다. 참조 컴파일에서 발견한 RGB 인수의 double/NFloat 불일치는 float 입력으로 수정하고 일반 NuGet audit 설정으로 다시 컴파일해 통과했다. Mac workload를 설치하거나 참조 DLL을 실행하지 않았다.

### 남은 실제 Mac 확인

이 수정의 최초 준비 당시에는 실제 Mac 빌드와 native pixel smoke를 실행하지 않았다. **이후 21절에서 0.1.2의 실제 `.app` 빌드, 22절에서 새 native pixel smoke PASS, 23절에서 일반 컬러 아이콘과 양쪽 메뉴막대 표시를 확인했다.** 앞선 0.1.1 성공과 별도의 새 실행 근거다. 사용자 Mac에서 누락 해소는 확인했지만 정확한 원인까지 확정하지는 않는다.

1. 완료: 소스 `dd3f596`에서 기존과 같은 bundle 경로로 0.1.2를 빌드했다. 전체 Xcode 경로는 실행별 `DEVELOPER_DIR`로 지정했다. 문서-only 후속 갱신 때문에 다시 빌드하지 않는다.
2. 완료: 새 bundle의 `--smoke-test`가 위 새 PASS 문구를 출력했다. shell 종료 코드의 별도 출력은 없었으며 실제 메뉴막대 확인은 이 검사와 구분한다. 계정・HTTP・설정 변경 없는 임시 데이터 검사다.
3. 아이콘 확인 완료: 일반 앱의 커진 초록색 원/흰색 F와 양쪽 메뉴막대 표시를 사용자 화면과 직접 확인으로 검증했다. 메뉴 클릭/링크 조작은 별도 항목이며 이번 화면만으로 새 검증 완료로 바꾸지 않는다.
4. 이번 아이콘 문제는 사용자 Mac에서 검증 완료다. 별도 OS 알림・재로그인・절전/연결 복구・장기 사용과 PR 병합은 아직 완료하지 않았으므로 Draft PR #12는 유지한다.

공식 API 근거: [Retina 이미지 표현](https://developer.apple.com/library/archive/documentation/GraphicsAnimation/Conceptual/HighResolutionOSX/Optimizing/Optimizing.html), [NSImageRep logical size](https://developer.apple.com/documentation/appkit/nsimagerep/size), [representation retain](https://developer.apple.com/documentation/appkit/nsimage/addrepresentation(_:)), [사용 SDK 바인딩](https://github.com/dotnet/macios/blob/d813e2baef17cd3a2bb5adc1e37610258d01cda3/src/appkit.cs). 이 계약은 실제 메뉴막대 복제 버그 해결을 보증하지 않는다.

## 21. 0.1.2 실제 Mac Release 빌드 성공

2026-10-03 KST 사용자가 `git pull --ff-only`로 소스 **`dd3f596bf58f40016b2095867de428bf0b9b80a9`**를 받은 뒤 `Mac/build.sh`의 전체 결과를 전달했다. 새 `MacStatusIcon.cs`와 0.1.2 버전이 들어 있는 실제 Mac 빌드이며, 앞선 0.1.1의 성공이나 Windows 참조 컴파일과 구별한다.

| 확인 항목 | 실제 출력에서 확인한 결과 |
|---|---|
| 개발 도구 | 실행별 `/Applications/Xcode.app/Contents/Developer`, Xcode 27.0 / build 27A266a |
| .NET | 안정판 SDK 10.0.401, macos workload 사전 확인 통과 |
| NuGet 캐시 | 기존 빌드 전용 `artifacts/mac-build/nuget-http-cache` 사용 |
| 공통 검사 | `PASS ALL SHARED: 244,347 assertions` |
| native Release | `net10.0-macos27.0` / `osx-arm64`, warnings-as-errors 성공, 경고·오류 출력 없음, 전체 빌드 16.4초 |
| bundle/서명 | 최종 `.app` 경로 출력. `set -e` 스크립트가 `codesign --verify --deep --strict` 이후 단계까지 정상 도달 |
| SQLite | bundle의 `libe_sqlite3.dylib`, Mach-O 64-bit dynamically linked shared library / arm64 |

이 빌드 출력으로 `.app` 생성·서명·ARM64 SQLite 포함을 확인했다. 빌드만으로 새 아이콘 픽셀·실제 메뉴막대 외관·비활성 모니터 표시를 검증한 것은 아니다. 픽셀 검사의 별도 실행 결과는 이후 22절에 기록한다. 빌드 스크립트의 공통 검사는 가짜 HTTP/CLI와 임시 SQLite를 사용하며 실제 계정 조회 성공이나 사용자 DB 동작 확인으로 확대하지 않는다.

현재 bundle은 `/Users/hydron/ai-burger-clock/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app`이다. 앱이 실행 중이면 종료하고 이 bundle의 `--smoke-test`를 실행한다. `20pt color menu icon/1x-2x pixels`가 들어 있는 PASS와 종료 코드 0을 받은 뒤 일반 실행의 외관·양쪽 모니터 표시를 확인한다. 이 단계에서 코드·계정·로그인 설정을 자동 변경하지 않는다.

최초 검사 시도는 실행 명령 뒤에 `echo` 명령이 같은 줄로 붙어 지원 옵션 안내만 출력했다. native smoke가 시작된 결과가 아니므로 성공/실패 검증으로 집계하지 않는다. 실행 명령만 별도 한 줄로 다시 요청했다.

이 빌드 결과를 기록한 후속 커밋은 문서만 갱신했다. Windows 2.2.2 / Mac 0.1.2 버전, C#·DB·배포본은 그대로여서 bundle을 다시 빌드하지 않았다. 당시 다음 단계였던 native pixel smoke는 이후 22절에서 PASS했으며 다중 모니터와 별도 OS 동작 확인이 남아 Draft PR #12를 유지한다.

## 22. 0.1.2 아이콘 native smoke PASS

2026-10-03 KST 사용자가 21절에서 생성한 bundle의 실행 명령만 별도 한 줄로 실행해 다음 출력을 전달했다. 재빌드나 추가 코드 변경 없이 새 `dd3f596` 아이콘 코드의 실제 Mac 실행 근거를 받았다.

```text
PASS: native controls/window close-reopen, 20pt color menu icon/1x-2x pixels, compact one-screen layout/standard quota rows, temporary SQLite, four events/notes, statistics, injected quota countdown; no account/network/settings changes.
```

두 Schedule 문자×네 상태색의 1x/2x RGB·투명도·흰 글자 픽셀·논리/픽셀 크기와 버튼 이미지, compact layout·창 재열기·임시 SQLite·4종 이벤트/메모·통계·주입 카운트다운 검사를 통과했다. shell의 종료 코드 숫자는 별도로 출력되지 않았다. 소스의 PASS 경로는 `ExitCode = 0`으로 설정하지만 이를 별도로 관측한 종료 코드로 기록하지 않는다.

**일반 메뉴막대의 외관·모니터별 항목 표시·실제 OS 알림/재로그인/절전 복귀 검증은 아니다.** 검사에서는 HTTP·계정 CLI·사용자 DB·로그인 항목을 사용하거나 변경하지 않았다. 실제 계정 수치를 추가로 공개하지 않는다.

이 PASS 이후 일반 실행의 외관·양쪽 메뉴막대를 별도로 확인했고 그 결과는 23절에 기록한다. 새 실패나 소스 변경 없이 native smoke·빌드 검사를 반복하지 않는다. 이번에도 문서와 기존 Draft PR #12의 기록만 갱신하며 Windows 2.2.2 / Mac 0.1.2 버전·C#·DB·배포본은 변경하지 않는다.

## 23. 0.1.2 실제 컬러 아이콘과 양쪽 메뉴막대 확인

2026-10-03 KST 새 native smoke PASS 후 사용자가 일반 실행 스크린샷과 "정상적으로 아이콘 표시되는 것 확인....양쪽다 표시됨"이라는 확인을 전달했다. 새 코드를 다시 수정하거나 빌드하지 않고 21·22절의 0.1.2 bundle을 사용한 후속 확인이다.

- 스크린샷에서 주변 아이콘과 비슷한 크기의 초록색 원과 중앙의 흰색 F를 확인했다. 작은 검은 F였던 종전 모습과 구별된다.
- 양쪽 모니터 메뉴막대 표시를 사용자가 직접 확인했다. 첨부 한 장은 한 메뉴막대의 외관 근거이며 양쪽 표시의 근거는 사용자 확인이다.
- 사용자 Mac mini / macOS 27.0.1 / arm64 환경에서 기존 크기·색상·비활성 모니터 누락 문제의 해소를 확인했다. 정확한 내부 원인을 이미지 수명 하나로 확정하거나 모든 Mac 환경에 일반화하지 않는다.
- 일반 화면에서 관찰한 상태는 초록색 F다. B·주황·빨강·회색의 실제 서비스 전환을 이번 화면으로 검증한 것은 아니며 8개 문자/색 조합은 22절의 주입 native 검사로 구분한다.

이번 요청의 아이콘 수정은 이 환경에서 검증 완료다. 스크린샷 원본·계정 값은 GitHub에 올리지 않고 확인 사실만 문서와 기존 Draft PR #12에 기록한다. Windows 2.2.2 / Mac 0.1.2 버전, 앱 코드·의존성·사용자 DB·자동 실행 설정·배포본은 바꾸지 않으며 재빌드·검사 반복은 필요 없다. 실제 OS 알림·재로그인·절전/연결 복구·장기 사용과 PR 병합은 별도 남은 항목이다.

## 24. 0.1.2 bundle 버전 미반영 수정과 첫 로컬 Mac 검증

2026-10-03 KST부터 사용자 Mac mini(macOS 27.0.1 / arm64)에서 Claude Code로 직접 빌드·검사한다. 이전 절까지는 사용자가 전달한 출력을 기록했지만, 이 절은 **같은 Mac에서 명령을 직접 실행하고 종료 코드를 관측한 결과**다. 저장소는 GitHub `hydron75` 계정 인증으로 push까지 가능함을 `git push --dry-run`으로 확인했다.

### 발견한 문제

작업 전 HEAD `ddae35d780c7c83bfa81e6d6026894122822600c`를 그대로 빌드한 bundle의 `Contents/Info.plist`는 **`CFBundleShortVersionString` 0.1.0 / `CFBundleVersion` 1**이었다. 소스의 `Mac/Info.plist`는 0.1.2 / 3이었고, DLL·실행 파일·`_CodeSignature`는 새로 갱신됐지만 `Info.plist`와 `obj/.../AppManifest.plist`만 0.1.0 첫 빌드 시각에 머물러 있었다.

- 원인: Microsoft.macOS.Sdk 27.0.10722의 `_CompileAppManifest`는 `_CompileAppManifest.inputs`(MSBuild 속성 목록)·글꼴·partial manifest만 Inputs로 쓴다. 원본 `Info.plist` 파일은 Inputs에 없어서, plist의 버전만 바꾼 증분 빌드는 "최신 상태"로 건너뛴다. `-v:d` 빌드 로그에서 `_CompileAppManifest`와 `_WriteAppManifest`가 모두 건너뛰어지는 것을 확인했다.
- 영향: 같은 `bin/Release` 경로를 재사용한 **0.1.1·0.1.2 bundle은 Finder·시스템 정보에서 0.1.0 / 1로 표시됐을 것**이다. 17·21절의 빌드 출력은 버전 값을 출력하지 않아 당시에는 드러나지 않았다. plist에서 바뀐 키는 두 버전 값뿐이므로 아이콘·한 화면 배치·조회 등 C# 코드의 검증 결과에는 영향이 없다. 실측 기록의 앱 버전은 assembly 버전(0.1.2)을 쓰므로 DB에도 영향이 없다.

### 수정 (소스 `66fb8689043154e8bf6b1fafe04f9c317b2f0ec1`)

| 파일 | 변경 |
|---|---|
| `Mac/AiBurgerClock.Mac.csproj` | `ApplicationDisplayVersion=$(Version)`, `ApplicationVersion=3` 추가. SDK가 inputs 파일에 기록하는 속성이라 값이 바뀌면 manifest를 다시 만든다. 버전은 csproj 한 곳에서 관리한다 |
| `Mac/Info.plist` | `CFBundleShortVersionString`·`CFBundleVersion` 제거 |
| `Mac/MacApplication.cs` | native smoke가 `NSBundle.MainBundle`의 `CFBundleShortVersionString`과 assembly 버전을 비교하고, 다르면 FAIL. PASS 문구 앞에 `bundle version` 추가 |

Mac 버전은 **0.1.2 / build 3 그대로**다. 원래 의도한 값이 이번에 실제 bundle에 반영된 것이며 기능 변경은 없다. Windows 2.2.2·공통 원본 19개·DB schema·NuGet 의존성·자동 실행 경로는 바꾸지 않았다. 새 소스 파일이 없어 CODE_GUIDE의 파일 수도 그대로다.

### 직접 수행한 검증

Xcode 27.0 / build 27A266a(실행별 `DEVELOPER_DIR`), .NET SDK 10.0.401(`/usr/local/share/dotnet`), macos workload 27.0.10722. 실행 중이던 일반 앱은 정상 종료(Quit) 후 검사했고 검사 뒤 새 bundle로 다시 실행했다.

| 검사 | 수정 전 `ddae35d` | 수정 후 `66fb868` |
|---|---|---|
| `Mac/build.sh` 종료 코드 | 0 | 0 (clean 없이 증분 빌드) |
| 공통 검사 | `PASS ALL SHARED: 244,347 assertions` | 같음 |
| native Release | 경고 0 / 오류 0, 15.6초 | 경고 0 / 오류 0, 14.8초 |
| `codesign --verify --deep --strict` | 통과 | 통과 |
| SQLite | `libe_sqlite3.dylib` Mach-O 64-bit arm64 | 같음 |
| bundle 버전 | **0.1.0 / 1** | **0.1.2 / 3** |
| `--smoke-test` | PASS, 종료 코드 0 | `PASS: bundle version, native controls/...`, **종료 코드 0** |

음성 검사: 수정 후 bundle을 scratch 폴더에 복사해 `CFBundleShortVersionString`을 0.1.0으로 바꾸고 ad-hoc 재서명한 뒤 실행하자 `FAIL: Bundle version 0.1.0 does not match app version 0.1.2.` / 종료 코드 1이 나왔다. 복사본은 검사 뒤 삭제했다. 로그는 Git에서 제외한 `artifacts/mac-local/`에 있다.

같은 자리에서 읽기 전용으로 로그인 항목 등록도 확인했다. `sfltool dumpbtm`에 `com.hydron75.aiburgerclock`가 `enabled, allowed`로 등록돼 있다. 등록 상태 확인일 뿐 실제 재로그인 실행 검증은 아니다.

### 남은 항목

OS 알림 노출·실제 재로그인 자동 실행·절전/연결 복구·장기 사용과 main 병합은 7절 그대로 남아 있다. Draft PR #12를 유지한다.

## 25. PR #12 코드 리뷰 지적 사항 반영

2026-10-04 KST, 별도 Claude Code 세션이 `ddae35d` 기준으로 PR #12를 코드만 읽고 리뷰해 10건을 지적했다. 이 Mac에서 현재 코드(`9a678ec`)와 대조해 10건 모두 해당함을 확인했다. Mac 파일만으로 고칠 수 있는 범위는 소스 **`50668fa2b6cf35410a2177e369dcab66562b9cd9`**에서 반영했다. 공통 원본으로 옮기는 부분(5·7번)은 Windows 파일도 바꿔야 해서 AGENTS.md의 작업 분담 규칙에 따라 보류했다.

| # | 지적 | 처리 |
|---|---|---|
| 1 | smoke 초기화 실패 catch에서 `Terminate(null)`를 바로 호출해, 초기화를 기다리는 종료 처리와 서로 기다리며 멈출 수 있음 | 종료 요청을 메인 스레드에 예약(`BeginInvokeOnMainThread`). `RunSmokeAsync`와 같은 방식 |
| 2 | DB·공휴일 설정 읽기 실패 시 `StatusMonitor`·`AccountQuotaMonitor`를 만들지 않아 세 Provider가 UNKNOWN으로 남음 | Windows처럼 공휴일 보정 OFF + "공휴일 설정 확인 실패 · 보정 OFF" 안내 후 조회는 계속. smoke에서는 그대로 실패 처리 |
| 3 | 공휴일 설정 저장 직후 `RefreshDisplay(false)`가 동시에 들어온 권고 변화를 알림 없이 소비 | `RefreshDisplay(false, notifyProviders: true)`. Windows `RefreshStatus(false, notifyProviders: true)`와 같은 규칙 |
| 4 | 1초 타이머가 기본 run-loop 모드에만 있어 메뉴바 메뉴를 연 동안 카운트다운·전환 알림이 멈춤 | `NSRunLoopMode.Common`에 등록 |
| 5 | Mac은 기본 `HttpClient` | Windows와 같은 `SocketsHttpHandler`(쿠키 끔, 연결 재사용 10분, 연결 제한 5초, gzip/deflate)와 요청 제한 `StatusMonitor.RequestTimeout`. **공통 파일로 옮기는 것은 보류** |
| 6 | 한도 표시를 매초 다시 써서 스크롤·선택이 풀림 | 내용이 바뀔 때만 다시 쓰고 내부 스크롤 위치 유지. 24시간 미만 리셋 카운트다운은 초 단위라 그 동안은 매초 바뀜(Windows와 같음) |
| 7 | 알림 문구·연결 복구 1분 제한을 Windows에서 복사, 문구가 이미 달라짐 | 문구를 Windows와 같게 맞춤. 1분 제한 값은 원래 같음. **공통 파일로 옮기는 것은 보류** |
| 8 | 버전이 csproj·`Info.plist`·코드의 `"0.1.2"` 기본값 세 곳에 있음 | `Info.plist`는 24절에서 제거. 코드 기본값을 없애고 `AppVersion` 한 곳에서 assembly 버전을 읽음 |
| 9 | 메모 2,000자, 알림 없이 잘리고 이모지 중간이 잘릴 수 있음 | Windows와 같은 1,000자(UTF-16), 문자 경계에서 자르고 잘렸으면 상태 창에 안내 |
| 10 | `--smoke-test`가 아닌 인수가 있으면 종료 코드 2로 조용히 끝남 | 일반 실행은 추가 인수를 무시. smoke는 지금처럼 `--smoke-test` 하나만 허용 |

변경 파일은 `Mac/MacApplication.cs`, `Mac/MacStatusWindow.cs`, `Mac/Program.cs`다. 새 파일·패키지·공통 원본 변경은 없고, Windows 2.2.2와 Mac 0.1.2 / 3 버전도 그대로다.

### 직접 수행한 검증

Xcode 27.0 / 27A266a, .NET SDK 10.0.401. 실행 중이던 앱은 Quit 후 검사했고 검사 뒤 다시 실행했다.

| 검사 | 결과 |
|---|---|
| `Mac/build.sh` | 종료 코드 0, 공통 검사 244,347건, native Release 경고 0 / 오류 0, 15.2초 |
| 서명·버전 | `codesign --verify --deep --strict` 통과, bundle 0.1.2 / 3 |
| `--smoke-test` | `PASS: bundle version, menu-tracking countdown timer, 1,000-char note limit, native controls/...`, **종료 코드 0** |
| 타이머 음성 검사 | 타이머를 기존 `CreateRepeatingScheduledTimer`로 임시로 되돌리면 smoke가 `FAIL: The countdown timer stopped while a menu was tracking events.` / 종료 코드 1. 원래 코드로 복원 후 위 PASS |
| 인수 처리 | `--smoke-test echo`는 안내 출력 후 종료 코드 2. `open … --args -AppleLanguages "(ko)"` 일반 실행은 정상 시작 |

새 smoke 검사는 실제 메뉴를 클릭하지 않는다. 대신 메인 run loop를 메뉴 추적과 같은 `EventTracking` 모드로만 돌려 타이머가 실행되는지 본다. 메모 검사는 999자+🍔(1,001 UTF-16) → 999자, 1,000자 유지, 짧은 메모 유지를 확인한다.

**실행으로 재현하지 않은 것:** 1·2번의 DB 초기화 실패, 3번의 공휴일 저장과 장애 알림이 겹치는 상황, 6번의 실제 스크롤 위치 유지, 9번의 안내 문구 표시. 실패를 주입할 경로가 없어 코드와 Windows 구현의 대조로 확인했다.

### 보류: 공통 원본으로 옮기기 (5·7번)

HTTP 설정과 알림 문구·연결 복구 제한을 루트 공통 파일로 옮기면 Windows의 `TrayApplicationContext.cs`도 바뀐다. AGENTS.md의 작업 분담 규칙에 따라 별도 PR의 "공통 원본 변경" 절로 알리고 Windows 검증을 받는 작업으로 남긴다. 지금은 두 버전의 값과 문구가 같다.

## 26. 연결 복구·절전 복귀 실제 확인

2026-10-04 KST 00:15~00:22, 사용자 Mac mini에서 소스 `cb0d42e`(코드는 `50668fa`와 같음)의 0.1.2 bundle을 일반 실행한 상태로 확인했다. 사용자가 네트워크와 잠자기를 직접 조작했다. 판정에는 다음 세 가지를 썼다.

- 시스템 로그: `configd`, `pmset -g log`
- 앱 프로세스의 `com.apple.network` 로그
- 사용자 DB 복사본: 공식 상태 `ProviderStatusCache.CheckedAtUtc`, 계정 한도 `AccountQuota.v1.*`의 `SuccessfulAtUtc`

DB는 원본을 직접 열지 않고 scratch 폴더로 복사해 읽었다. 이 Mac은 유선 USB LAN(`en8`, 기본 경로)과 Wi-Fi(`en1`)가 동시에 연결돼 있다. 정상 조회 주기는 공식 상태 5분, 계정 한도 6시간이다.

### 연결 복구

| 시각 | 네트워크 (`configd`) | 앱 반응 (DB) |
|---|---|---|
| 00:15:47.7 | Wi-Fi 끔, 유선은 연결 유지 | 00:15:48 공식 상태·계정 한도 모두 성공 |
| 00:16:09.0 | 유선 LAN 해제 → 모든 연결 끊김 | 조회 없음 (`IsAvailable=false`는 무시하는 설계) |
| 00:17:07.8 | 유선 재연결, IP·DNS 수신 | 00:17:09 공식 상태 성공. 계정 한도 성공 기록은 없음 |
| 00:18:47.0 | Wi-Fi 재연결 | 00:18:47 공식 상태·계정 한도 모두 성공 |

- **결과: 통과.** 네트워크 변화 뒤 1~2초 안에 다시 조회했다. 연속 이벤트 간격은 80초·99초로 1분 제한 안쪽에서 막힌 경우는 없었다.
- **관찰 1:** .NET의 `NetworkAvailabilityChanged`는 연결이 모두 끊겼다가 돌아올 때만이 아니라 인터페이스 하나가 바뀔 때도 `IsAvailable=true`로 발생했다. Wi-Fi만 꺼도 조회가 일어났다.
- **관찰 2:** 유선 재연결 직후의 계정 한도 조회는 성공 기록이 없다. 같은 시각(00:17:08)에 codex·claude 프로세스 로그가 몰려 있어 CLI 조회는 시도된 것으로 보인다. DNS가 막 잡힌 시점이라 실패했다고 추정한다. 실패 내용은 메모리 상태에만 있고 DB에 남지 않아 원인은 확인하지 못했다. 다음 Wi-Fi 연결 때 바로 성공했다.
- **개선 후보:** 연결 복구 직후 몇 초 기다린 뒤 조회하면 관찰 2를 줄일 수 있다. Windows도 같은 로직이라 공통 개선 후보로 BACKLOG에 남긴다.

### 절전 복귀

| 시각 | 전원 (`pmset -g log`) | 앱 반응 |
|---|---|---|
| 00:20:50 | 사용자가 Apple 메뉴 → 잠자기 | — |
| 00:21:04 | `Entering Sleep state` | — |
| 00:21:16 | `DarkWake` (Wi-Fi/네트워크 패킷), 유선 링크 재협상 → `network changed` | 앱이 네트워크 요청 (연결 복구 경로) |
| 00:22:05 | `DarkWake to FullWake … due to UserActivity` (사용자가 깨움) | 00:22:05~07 공식 상태 세 곳·계정 한도 둘 모두 성공 |

- **결과: 통과.** 화면을 깨운 직후 0~2초 안에 공식 상태와 계정 한도를 모두 다시 조회했다.
- **절전 복귀 경로로 판단한 근거:**
  - 00:22:00~00:22:15 사이 `configd`의 `network changed`가 0건이다.
  - 직전 네트워크 이벤트(00:21:16)에서 49초밖에 지나지 않아, 연결 복구 경로였다면 1분 제한에 걸렸을 시점이다.
  - 공식 상태 5분·계정 한도 6시간 주기와도 맞지 않는다.
  - 따라서 이 조회는 `NSWorkspace.DidWakeNotification` 경로로 판단한다.
- **관찰:** Mac이 잠자기 중에도 네트워크 DarkWake로 잠깐 깨어나 연결 복구 경로가 실행될 수 있다(00:21:16). DarkWake 때는 `DidWakeNotification`이 오지 않고, 사용자가 화면을 깨울 때(FullWake) 온다.

### 남은 항목

- **확인 범위:** 이번 확인은 1분 남짓의 짧은 절전과 수동 네트워크 조작 한 번씩이다. 긴 절전(수 시간), VPN 전환, 덮개 닫기는 확인하지 않았다.
- **아직 남은 OS 확인:** OS 알림 노출과 실제 재로그인 자동 실행·해제, 정상 종료 메뉴, 장기 사용.
- **변경 없음:** 이번 기록은 문서만 바꾼다. 앱 코드·버전·DB는 바꾸지 않았다.

## 27. 로그아웃 정상 종료와 재로그인 자동 실행 실제 확인

2026-10-04 KST 00:25~00:28, 사용자가 로그아웃과 다시 로그인을 두 번 했다. 대상은 26절과 같은 0.1.2 bundle(코드 `50668fa`)이다. 판정에는 `loginwindow`·`launchservicesd` 시스템 로그, 앱 PID와 시작 시각, 사용자 DB 복사본의 조회 시각을 썼다. 로그인 항목은 시험 전후 모두 `sfltool dumpbtm`에서 `enabled, allowed`였다.

| 단계 | 1회차 | 2회차 |
|---|---|---|
| 로그아웃 시작 (`StartGUIAppsQuit`) | 00:25:44.3 | 00:27:43.6 |
| 앱 종료 요청 | 00:25:47.5 (PID 29808) | 00:27:46.303 (PID 34880) |
| 앱 종료 | 로그아웃 완료(00:25:47.975) 전 | 00:27:46.35~46.46 (`QUITTING: pid=34880`) |
| 로그아웃 완료 (`LogoutComplete`) | 00:25:47.975 | 00:27:46.830 |
| 로그인 인증 완료 | 00:26:18.5 | 00:28:08.6 |
| 앱 자동 실행 | 00:26:28.3 | 00:28:09.7 (PID 35748, 시작 00:28:09) |

- **로그인 시 자동 실행: 통과.**
  - 두 번 모두 `loginwindow`가 로그인 항목 경로(`LaunchItemsInSharedFileListRef … performAutolaunch, launching: …/AI Burger Clock.app`)로 앱을 띄웠다.
  - macOS의 "윈도우 다시 열기" 재실행 목록에는 이 앱이 없었다. 따라서 이번 실행은 `SMAppService.MainApp` 로그인 항목 때문이다.
  - 사용자도 메뉴바에 앱이 다시 표시되는 것을 확인했다.
- **로그아웃 때 정상 종료: 통과.**
  - `loginwindow`는 앱을 강제 종료(kill)하지 못하는 앱으로 판정하고 quit 이벤트를 보냈다(`Could not kill AI Burger Clock, sending a quit event`). 앱은 `ApplicationShouldTerminate` → `StopAsync` 경로로 약 0.05~0.15초 만에 스스로 종료했다.
  - 로그아웃 지연·중단 메시지는 없었다. 이 결과는 일반 메뉴의 "종료"와 같은 종료 경로를 실제 OS 이벤트로 확인한 것이다.
- **시작 직후 조회: 통과.** 2회차 실행 2~5초 뒤인 00:28:12~14에 공식 상태 세 곳과 계정 한도 두 곳 모두 성공 기록이 남았다.

### 확인하지 않은 것

- 재부팅 후의 자동 실행. 이번 확인은 로그아웃과 다시 로그인뿐이다.
- 로그인 항목 해제: 사용자가 별도로 자동 실행 체크를 끄고 다시 로그인하면 실행되지 않고, 다시 켜면 실행되는 것을 확인했다고 알려 왔다(2026-10-04). 지난 1일의 `backgroundtaskmanagementd` 로그에서 이 앱의 등록 해제 기록은 찾지 못해, 시스템 로그로 따로 확인하지는 못했다.
- 앱을 다른 위치로 옮겼을 때 등록이 유지되는지.
- 로그아웃 때 진행 중인 저장 작업이 남아 있는 경우의 종료. 이번에는 대기 작업이 없을 때의 종료만 봤다.

이번 기록은 문서만 바꾼다.

## 28. 공통 원본 정리와 연결 복구 지연 조회 (별도 PR)

25절에서 보류한 공통 파일 정리와 26절의 공통 개선 후보를 `feature/macos-native` 대상의 별도 PR로 진행했다. Windows 전용 파일의 호출부는 사용자 승인에 따라 이번에 한해 Mac 담당이 수정했고, 실제 Windows 검사는 AGENTS.md 규칙대로 Windows 담당에 요청한다.

### 공통 원본 변경

| 파일 | 변경 | 동작 변화 |
|---|---|---|
| `NetworkRefreshScheduler.cs` (신규, 공통 원본 20번째) | 네트워크 변화 뒤 재조회 스케줄러 | **있음.** 아래 참조 |
| `ProviderStatusClient.cs` | `CreateHttpHandler()` / `CreateHttpClient()` 추가 | 없음. 두 OS가 이미 같은 값을 쓰던 것을 한 곳으로 옮김 |
| `TrayPresentation.cs` | `TransitionNotification()` / `ProviderNotification()` 추가 | 없음. 25절에서 맞춘 문구를 한 곳으로 옮김 |
| `MonitorTests.cs` (공통 검사) | HTTP 설정·알림 문구·스케줄러 검사 11건 추가 | — |
| `Shared/SharedSources.props` | 새 공통 원본 연결 | — |

연결 복구 조회의 바뀐 동작:

- **이전:** 네트워크가 사용 가능해지면 즉시 조회했다. 직전 조회에서 1분이 지나지 않았으면 그 변화는 버렸다.
- **이후:**
  - 변화 뒤 **5초 기다렸다가** 조회한다.
  - 기다리는 동안 또 바뀌면 마지막 변화에서 다시 5초를 센다.
  - 조회는 여전히 1분에 한 번이다. 다만 1분 안에 생긴 변화도 버리지 않고 1분이 되는 시점으로 미뤄 한 번 조회한다. 그래서 연속 변화가 끝난 마지막 네트워크 상태는 항상 조회된다.
- **이유:** 26절에서 유선 재연결 직후의 계정 한도 CLI 조회가 성공하지 못했다. 1분 안의 변화를 버리면, 재연결 직후 실패한 조회를 다음 정기 조회 때까지 회복하지 못할 수 있었다.
- **변하지 않는 것:** 절전 복귀(Windows `PowerModeChanged`, Mac `DidWakeNotification`)와 수동 Refresh는 지연 없이 즉시 조회한다.

### 호스트 변경

- Windows `TrayApplicationContext.cs`:
  - `CreateHttpClient()`와 두 알림 문구 함수를 사용한다.
  - `TryClaimNetworkRefresh`·`NetworkRefreshMinimumInterval`·`lastNetworkRefreshTick`을 지우고 스케줄러를 사용하며, 종료 때 스케줄러를 정리한다.
  - 공휴일 보정 알림 문구는 Windows 전용이라 그대로 둔다.
- Windows `TrayPresentationTests.cs`: 기존 1분 제한 검사 3건을 지운다. 같은 내용은 공통 `MonitorTests`가 확인한다.
- Mac `MacApplication.cs`: Windows와 같은 공통 함수와 스케줄러를 사용하도록 바꾼다.

### 이 Mac에서 수행한 검증

| 검사 | 결과 |
|---|---|
| Windows 대상 컴파일 `dotnet build AiBurgerClock.csproj -c Release -warnaserror -p:EnableWindowsTargeting=true` | 경고 0 / 오류 0 (실행 검사 아님) |
| `Mac/build.sh` | 종료 코드 0, 공통 검사 **244,358건**(+11), native Release 경고 0 / 오류 0 |
| 서명·smoke | `codesign` 통과, `--smoke-test` PASS / 종료 코드 0 |
| 변형 검사 | 5초 대기를 빼면 `First network change refreshes after the settle delay` 실패. 1분 안 변화를 버리는 이전 방식으로 되돌리면 `A change within a minute is deferred to the one-minute limit, not dropped` 실패. 원복 후 244,358건 통과 |

스케줄러 검사는 가짜 시계와 가짜 대기를 쓴다. 첫 변화 5초 뒤 조회, 1분 안 변화는 1분 시점으로 연기, 대기 중 변화는 마지막 변화 5초 뒤 한 번으로 합침, 종료 뒤에는 조회 없음을 확인한다.

### Windows에서 확인할 항목

1. `build.ps1`: 경고·오류 0, `--self-test` 종료 코드 0. Windows 검사 수는 공통 +11, `TrayPresentationTests` −3으로 바뀐다.
2. `--smoke-test`: 전환·Provider 풍선 알림 문구와 기존 `HolidayUiChecks`(공휴일 문구 포함)가 그대로 통과하는지.
3. 실제 Windows에서 네트워크 어댑터를 끊었다 다시 연결하면 약 5초 뒤 공식 상태·계정 한도가 다시 조회되는지(선택).

### Mac 실제 확인 (2026-10-04 00:47)

PR 코드로 빌드한 앱(PID 39587)으로 확인했다. 사용자가 Wi-Fi를 먼저 끄고 유선을 뽑았다가, 다시 연결했다.

| 시각 | 네트워크 (`configd`) | 앱 반응 |
|---|---|---|
| 00:47:20.5 | Wi-Fi 끔 (유선은 연결 유지) | 변화 감지, 5초 대기 시작 |
| 00:47:22.1 | 유선 해제 → 모든 연결 끊김 | — |
| 00:47:27.1 | — | 대기 끝, 조회. 연결이 없어 공식 상태 세 곳 DNS 실패(Unknown), 계정 한도 성공 기록 없음 |
| 00:47:28.6~34.6 | 유선·Wi-Fi 재연결, DNS 복구 | 1분 제한 안이라 버리지 않고 00:48:27로 연기 |
| **00:48:27~28** | — | **공식 상태 세 곳·계정 한도 두 곳 모두 성공** |

- **결과:** 재연결 뒤 변화가 버려지지 않고 1분 시점에 한 번 조회되어 모두 회복했다. 사용자도 화면에서 갱신을 확인했다.
- **이전 방식이었다면:** 00:47:20 변화에서 즉시 조회한 뒤, 재연결 변화는 1분 안이라 버렸을 것이다. 그러면 다음 정기 조회까지 Unknown과 이전 한도가 남는다(공식 상태 최대 5분, 계정 한도는 실패 재시도 15분).
- **남는 약점:** 첫 변화가 "일부 연결이 끊긴 것"이면, 5초 뒤 실제로는 연결이 하나도 없어 조회가 실패하고 약 1분 동안 Unknown으로 보일 수 있다.
- **추가 개선 후보(이번 PR 범위 밖):** 대기 끝에 연결이 없으면 조회하지 않고 1분 제한도 쓰지 않는 방법이 있다. 그러면 재연결 5초 뒤 바로 조회한다.

### 아직 하지 않은 것

- Windows 실행 검사 전체.

### Windows 검증과 병합

- **Windows 검증(ChatGPT, 2026-10-04):** PR HEAD `7abc69a46dcb908d77c96088ca37ef27ea4f6c2f`에서 실행했다. [PR 코멘트](https://github.com/hydron75/ai-burger-clock/pull/14#issuecomment-5971116094)
  - 기준 `a60fefd`와 비교했다.
  - SDK 10.0.401, Release 경고 0 / 오류 0.
  - 자체 검사 250,750 → 250,758건(+8: MonitorTests +11, TrayPresentationTests −3), 두 커밋 모두 종료 코드 0.
  - `--smoke-test` 종료 코드 0. HolidayUiChecks·전환/Provider 알림 경로·Refresh·모의 절전 복귀 통과.
  - 실제 어댑터 차단·재연결과 배너의 시각적 노출은 미수행.
- **병합 충돌 정리:** 그사이 바뀐 `feature/macos-native`를 PR 브랜치에 병합했다(rebase 없음). `BACKLOG.md`·`MACOS_PORT.md`는 양쪽 내용을 모두 살렸다. `Mac/MacApplication.cs`는 공통 `ProviderNotification`을 쓰도록 정리했다.
- **표시 이름 인자 추가:** 30절의 ChatGPT 표시 이름이 Mac 알림 제목에서 유지되도록, 공통 `TrayPresentation.ProviderNotification`에 선택 인자 `displayName`을 추가했다. 기본값은 enum 이름이라 Windows 동작은 같다. 공통 검사 1건을 추가했다.
- **병합 전 검증(이 Mac):** Windows 대상 컴파일 경고 0 / 오류 0, `Mac/build.sh` 종료 코드 0(공통 검사 244,361건), `codesign` 통과, smoke PASS / 종료 코드 0.
- **Windows 재검증 범위:** 병합 정리 뒤 Windows 쪽 변경은 공통 함수의 선택 인자 1개와 공통 검사 1건뿐이다. Windows 실행 검사는 PR #12 최종 검증 때 함께 한다.

## 29. macOS 알림 권한 확인

2026-10-04 KST 00:5x, 시스템 설정 → 알림을 읽기 전용으로 확인했다. 설정은 바꾸지 않았다.

| 항목 | 값 |
|---|---|
| 응용 프로그램 알림 목록 | `AI Burger Clock` 등록됨 |
| 알림 허용 | 켬 |
| 표시 위치 | 데스크탑·알림 센터·잠금 화면 모두 체크 |
| 알림 스타일 | 임시(배너) |
| 미리보기 / 그룹 | 기본 설정 / 자동 |
| 알림 요약 | 켬 (macOS 기본값으로 보임) |

- **결과:** 앱의 `UNUserNotificationCenter` 권한 요청이 허용된 상태다. 실제 배너가 화면에 뜨는지는 다음 Schedule 전환(2026-10-05 월 22:00 KST)이나 Provider 권고 변화 때 확인한다.
- **관찰:** 알림 목록의 앱 아이콘이 빈 아이콘이다. bundle에 앱 아이콘이 없어서다(`CFBundleIconFile`·`Resources`의 아이콘 없음). 메뉴바 아이콘과는 별개이며, Finder와 로그인 항목 목록에도 같은 빈 아이콘이 보인다. 개선 후보로 BACKLOG에 남긴다.

## 30. UI 조작 확인과 Tooltip·표시 이름·앱 아이콘 수정

2026-10-04 KST 00:58, 사용자가 상태 창을 직접 조작해 확인했다. 화면 제어 도구는 Dock에 없는 메뉴바 전용 앱을 대상으로 잡지 못해 사용자가 조작했다.

| 항목 | 결과 |
|---|---|
| Provider 설명 Tooltip | **문제:** 나타났다 금방 사라져 내용 확인이 어려움 |
| Provider 제목 `↗` 공식 상태 링크 | 정상으로 브라우저에서 열림 |
| Statistics 열기·닫기·재열기 | 정상 |
| 사용 경험 기록 | 실제 사용자 DB에 1건 저장(OpenAI · Slow), 상태 창에 `OpenAI · Slow 저장됨 (00:58 KST)` 표시 |

사용자 요청: 화면의 Provider 이름 중 "OpenAI"만 회사 이름이고 Claude·Gemini는 제품 이름이니 "ChatGPT"로 바꾼다. 앱 아이콘도 추가한다(29절 관찰).

### 수정

| 항목 | 원인 / 내용 | 파일 |
|---|---|---|
| Tooltip이 금방 사라짐 | 상태 창은 1초마다 `Update`되며, 그때마다 바뀌지 않은 `ToolTip`·텍스트도 다시 지정했다. AppKit은 Tooltip을 다시 지정하면 떠 있던 Tooltip을 닫는다. 표시 시간 문제가 아니므로, 값이 바뀔 때만 지정하도록 고쳤다(`SetText`·`SetTip`). 메뉴바 아이콘 Tooltip도 바뀔 때만 지정한다. 다만 메뉴바 Tooltip은 카운트다운이 들어 있어 매초 바뀐다 | `Mac/MacStatusWindow.cs`, `Mac/MacApplication.cs` |
| OpenAI → ChatGPT | 화면에 보이는 이름만 바꾼다. 상태 창 제목, 메뉴바 메뉴, 기록 창 제목, 저장 안내, Provider 알림 제목, 통계 창 행, 메뉴바 Tooltip이 대상이다. `ProviderKind.OpenAI`, DB에 저장되는 값, 공식 상태 주소는 그대로다 | `Mac/MacStatusWindow.cs`(`ProviderName`), `Mac/MacApplication.cs`, `Mac/MacStatisticsWindow.cs` |
| 공통 Tooltip 표시 이름 | 공통 `TrayPresentation.Tooltip`에 선택 인자 `displayName`을 추가했다. 기본값은 enum 이름이라 Windows 동작은 같다 | `TrayPresentation.cs`, 검사 `PortablePlatformTests.cs` +2 |
| 앱 아이콘 | 초록 그라데이션 바탕에 흰 시계 테두리와 F를 그렸다. 10개 크기를 `Mac/tools/make-app-icon.swift`로 생성해 `Mac/Assets.xcassets/AppIcon.appiconset`에 두고 csproj에 `<AppIcon>AppIcon</AppIcon>`을 지정했다. `actool`이 만든 부분 Info.plist가 매니페스트 입력이라, 증분 빌드에서도 `CFBundleIconFile`·`CFBundleIconName`이 반영됐다 | `Mac/AiBurgerClock.Mac.csproj`, 신규 `Mac/tools/make-app-icon.swift`, `Mac/Assets.xcassets/**` |

### 검증

| 검사 | 결과 |
|---|---|
| `Mac/build.sh` | 종료 코드 0. 공통 검사 244,349건(+2, Tooltip 표시 이름). native Release 경고 0 / 오류 0 |
| bundle | `Resources/AppIcon.icns`·`Assets.car`, Info.plist `CFBundleIconFile`/`CFBundleIconName` = `AppIcon`. 버전 0.1.2 / 3. `codesign` 통과 |
| `--smoke-test` | PASS / 종료 코드 0. 레이아웃 검사에 OpenAI 행 제목이 "ChatGPT "로 시작하는지 추가 |
| 시스템 아이콘 | `NSWorkspace.icon(forFile:)`로 추출하니 macOS가 둥근 사각형으로 마스킹한 초록 시계·F 아이콘이 나왔다 |

**실행으로 확인하지 않은 것:**
- Tooltip이 이제 사라지지 않는지는 사용자가 다시 확인해야 한다. 원인 코드는 고쳤지만, Tooltip이 떠 있는 상태를 자동 검사로 재현할 방법은 없다.
- 알림 설정·Finder·로그인 항목에 새 아이콘이 반영되는 시점은 macOS 아이콘 캐시에 따라 늦을 수 있다.

**공통 PR #14와의 관계:** PR #14는 Provider 알림 문구를 공통 함수 `ProviderNotification(ProviderKind, …)`로 옮긴다. 이 브랜치에 병합할 때 Mac 알림 제목이 다시 "OpenAI"가 되지 않도록 표시 이름을 넘기게 맞춘다.

### 30-1. 한도 Tooltip과 구간 구분 (후속)

사용자 재확인 결과, Provider 설명의 Tooltip은 이제 유지됐다. 개인 한도 상자의 Tooltip은 여전히 금방 사라졌다. 또 서비스 상태와 한도 구간을 구분하고, 제목을 크게 해 달라는 요청을 받았다.

- **한도 Tooltip:**
  - 원인: 한도 상자는 24시간 미만 리셋 카운트다운이 초 단위라 텍스트가 매초 실제로 바뀐다. 그때마다 텍스트 교체와 스크롤 위치 복원이 일어나 텍스트 뷰에 붙은 Tooltip이 닫힌다.
  - 수정: Tooltip을 바뀌지 않는 바깥 상자(`NSScrollView`)와 "ChatGPT"·"Claude" 소제목으로 옮겼다. 스크롤 위치는 실제로 움직였을 때만 복원한다.
- **구간 구분:**
  - 창 높이를 660 → 720 point로 늘렸다.
  - Schedule, 서비스 상태, 개인 계정 잔여 한도, 하단 버튼 사이에 구분선(`NSBox` separator) 3개를 넣었다.
  - "서비스 상태" 제목을 새로 넣었고, "개인 계정 잔여 한도" 제목은 12 → 15 point로 키웠다(두 제목 모두 15 point 굵게).
- **검증:** `Mac/build.sh` 종료 코드 0(공통 검사 244,349건, 경고·오류 0), `codesign` 통과. smoke PASS / 종료 코드 0이며, 구분선을 포함한 모든 컨트롤의 경계·겹침 검사와 한도 행 높이 검사가 새 배치에서도 통과했다.
- **사용자 확인 필요:** 한도 Tooltip이 이제 유지되는지와 새 배치의 외관.

### 30-2. 한도 설명을 ⓘ 버튼으로 이동 (후속)

30-1의 상자 Tooltip은 사용자 재확인에서도 금방 사라졌다. 상자 안 텍스트가 매초 바뀌는 동안에는 상자 위 어느 위치의 Tooltip도 유지되지 않는 것으로 판단했다. 그래서 설명을 바뀌지 않는 컨트롤로 옮겼다.

- "ChatGPT"·"Claude" 한도 소제목 옆에 ⓘ 버튼(`info.circle` 심볼)을 두었다.
- ⓘ에 마우스를 올리면 Tooltip이 나오고, 누르면 같은 설명이 팝오버로 뜬다. 팝오버는 바깥을 누를 때까지 유지된다. 소제목에도 같은 Tooltip을 둔다.
- 효과가 없던 상자 Tooltip은 지웠다.
- smoke 레이아웃 검사에 다음을 추가했다: 두 ⓘ 버튼의 심볼·설명 존재, 팝오버 열림·닫힘. PASS 문구에 `quota info popover`가 붙는다.
- 검증: `Mac/build.sh` 종료 코드 0(공통 검사 244,349건, 경고·오류 0), `codesign` 통과, smoke PASS / 종료 코드 0.
- 사용자 확인 필요: ⓘ의 Tooltip과 팝오버가 실제로 보기 좋은지.

## 31. 0.1.3 버전 정리

2026-10-04 KST, 사용자가 한도 ⓘ의 Tooltip과 팝오버가 잘 보인다고 확인했다(30-2절). 0.1.2 이후 사용자에게 보이는 변경을 묶어 Mac 버전을 **0.1.3 / build 4**로 올렸다. Windows 2.2.2·DB schema·NuGet 의존성은 그대로다.

0.1.3에 들어간 변경:

| 절 | 내용 |
|---|---|
| 24 | bundle 버전을 csproj에서 관리하고 smoke에서 확인 |
| 25 | PR #12 리뷰 10건 반영: 초기화 실패, 공휴일 저장 알림, 메뉴 타이머, HTTP 설정, 한도 표시, 알림 문구, 메모 1,000자, 추가 인수 |
| 30 | 상태 창 Tooltip 유지, 화면 표시 이름 ChatGPT, 서비스 상태·한도 구간 제목과 구분선(창 430×720), 한도 ⓘ 팝오버, 앱 아이콘 |

PR #14(28절)의 공통 원본 정리와 연결 복구 지연 조회는 아직 이 브랜치에 병합되지 않아 0.1.3에 포함되지 않는다.

### 빌드와 검사 (이 Mac)

| 항목 | 결과 |
|---|---|
| 소스 | `8e8d9b8edb0af8c7c88914dfb207c1581072f8cc` (`feature/macos-native`) |
| 도구 | Xcode 27.0 / 27A266a, .NET SDK 10.0.401, macos workload 27.0.10722 |
| `Mac/build.sh` | 종료 코드 0, 공통 검사 244,349건, native Release 경고 0 / 오류 0, 15.4초. clean 없이 증분 빌드 |
| bundle | `Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app`, `CFBundleShortVersionString` 0.1.3, `CFBundleVersion` 4, `CFBundleIconFile` AppIcon, 크기 124M |
| 서명 | `codesign --verify --deep --strict` 통과(ad-hoc) |
| `--smoke-test` | PASS / 종료 코드 0 (bundle 버전 검사 포함) |
| SHA-256 실행 파일 | `21dc4094e52580f05801559a83862db2fe3f7d0755c25109198394b87218a477` (`Contents/MacOS/AI Burger Clock`) |
| SHA-256 앱 DLL | `2e12980246365a1b63c06a8a8b8d53e86d58bfa41a2909f0d20f2e21c4c4467d` (`Contents/MonoBundle/AI Burger Clock.dll`) |

0.1.2에서 csproj 대신 `Info.plist`만 바꾸던 방식이었다면, 이번 증분 빌드에서도 버전이 반영되지 않았을 것이다. 24절 수정 뒤에는 증분 빌드에서 바로 0.1.3 / 4가 반영됐다.

앱은 같은 경로의 새 bundle로 다시 실행했다. 로그인 항목은 경로 기준이라 그대로 유지된다.

## 32. PR #14 병합과 0.1.4 정리

2026-10-04 KST, Windows 검증(28절)을 확인한 뒤 PR #14를 `feature/macos-native`에 병합했다(merge commit `efdbf5d204bf5fa766663db01fc2a8226aebff46`). 병합된 bundle은 PR #14를 포함하지 않는 0.1.3 기록(31절)과 구분되도록 Mac 버전을 **0.1.4 / build 5**로 올렸다.

0.1.4에 추가된 것(0.1.3 대비):
- HTTP 설정과 전환·Provider 알림 문구가 공통 함수로 옮겨졌다. 동작 변화는 없다.
- 연결 복구 조회가 5초 대기, 연속 변화 합침, 1분 제한 안 변화의 연기로 바뀌었다(26·28절의 실제 Mac 확인 포함).
- Mac Provider 알림 제목이 공통 함수를 거쳐서도 "ChatGPT"로 나온다(`displayName` 인자).

| 항목 | 결과 |
|---|---|
| 소스 | `63d9ec769550f6140fac2af448bdceec74d12588` |
| `Mac/build.sh` | 종료 코드 0, 공통 검사 244,361건, native Release 경고 0 / 오류 0, 15.2초(증분) |
| Windows 대상 컴파일 | 병합 정리 직후(`dfd599c`) 경고 0 / 오류 0. 실행 검사는 아님 |
| bundle | 0.1.4 / 5, `CFBundleIconFile` AppIcon, 124M, `codesign` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `b2342350e64860cb3cf5e41e26054dfde7d88b6e5ffc2c22e097a80b84252f31` |
| SHA-256 앱 DLL | `fa0e37c190800006182ae1f44e4c2a28b23d7df367bec8b10ab3580c86831073` |

앱은 같은 경로의 0.1.4 bundle로 다시 실행했다. 장기 사용 확인은 이 bundle로 이어 간다.

## 33. 연결 복구: 연결이 없을 때 조회 건너뛰기 (별도 PR)

28절 Mac 실제 확인에서 남은 약점을 고쳤다. 첫 변화가 "여러 연결 중 하나가 끊긴 것"이면, 5초 대기가 끝났을 때는 연결이 하나도 없을 수 있다. 그때 조회가 실패하고 1분 제한까지 차지해, 재연결 뒤 약 1분 동안 Unknown(회색)으로 보였다.

### 공통 원본 변경

| 파일 | 변경 | 동작 변화 |
|---|---|---|
| `NetworkRefreshScheduler.cs` | 대기가 끝날 때 쓸 수 있는 연결이 있는지 확인한다(아래 2차 수정으로 판정 기준 변경). 연결이 없으면 조회하지 않고 1분 제한도 쓰지 않는다. 확인 함수는 검사용으로 주입할 수 있다 | **있음:** 연결이 없을 때의 실패 조회가 사라지고, 재연결 5초 뒤 바로 조회한다 |
| `MonitorTests.cs` | 공통 검사 8건 추가 | — |

Windows·Mac 호스트 파일은 바꾸지 않았다. 두 호스트 모두 기본 연결 확인 함수를 그대로 쓴다.

### 이 Mac에서 수행한 검증

| 검사 | 결과 |
|---|---|
| 공통 검사 | 244,365건(+4) 통과 |
| 변형 검사 | 연결 확인을 빼면 `No refresh when every network is down after the settle delay` 실패. 건너뛴 시도가 1분 제한을 차지하게 바꾸면 `A skipped offline refresh does not take the one-minute slot…` 실패. 원복 후 통과 |
| Windows 대상 컴파일 | 경고 0 / 오류 0 (실행 검사 아님) |
| `Mac/build.sh` / smoke | 종료 코드 0 / PASS·종료 코드 0, `codesign` 통과 |

### Mac 실제 확인에서 찾은 결함과 수정

**1차 시도(01:55, `3b43254`):** Wi-Fi를 끄고 1초 뒤 유선을 뽑았는데도 대기 종료(약 01:55:45.7) 때 조회가 실행됐다. 15초 요청 제한시간 뒤 공식 상태 세 곳이 Unknown이 됐다(01:56:01.7).

- **원인:** .NET `NetworkInterface.GetIsNetworkAvailable()`이 macOS에서 사실상 항상 `true`다. 이 Mac의 인터페이스를 .NET으로 나열하니 `utun0`~`utun6`(형식 Unknown)이 링크 로컬 IPv6만 가진 채 항상 Up이었고, 그 때문에 "사용 가능"으로 판정됐다.
- **수정(`8dfe887`):** "Up이고 루프백·터널이 아니며, 링크 로컬이 아닌 IPv4/IPv6 주소(`169.254.x.x`·`fe80::` 제외)를 가진 인터페이스가 있는가"로 판정한다. 판정은 인터페이스 목록을 받는 순수 함수로 분리했고, 관찰한 macOS 구성(utun만 Up)을 포함한 공통 검사 4건을 더했다. 목록을 읽지 못하면 이전처럼 조회한다.
- **수정 후 검증:** 공통 검사 244,369건(PR 기준 대비 +8), Windows 대상 컴파일 경고 0 / 오류 0, `Mac/build.sh`·smoke 종료 코드 0. 연결된 상태에서 실제 인터페이스로 판정하면 `true`.

**2차 시도(01:59, `8dfe887`):** 통과.

| 시각 | 네트워크 (`configd`) | 앱 반응 |
|---|---|---|
| 01:59:13.6 | Wi-Fi 끔 (유선은 연결) | 변화 감지, 5초 대기 |
| 01:59:15.2 | 유선 해제 → 모든 연결 끊김 | — |
| 01:59:18.6 | — | 대기 종료, 쓸 수 있는 연결 없음 → **조회 건너뜀**(앱 네트워크 로그 없음, Unknown 없음) |
| 01:59:37.0~42.9 | 유선·Wi-Fi 재연결 | 마지막 변화 기준 5초 대기 |
| **01:59:47~49** | — | **공식 상태 세 곳·계정 한도 두 곳 모두 성공** |

28절의 같은 조작에서는 실패 조회와 약 1분의 Unknown이 있었다. 이번에는 둘 다 없이 재연결 5초 뒤 회복했다.

### 남은 확인

- **Windows 실행 검증(ChatGPT, 2026-10-04):** HEAD `a954f9a1da200e03193e43a2d38ebb6c577269b5`, 기준 `637c93c`. [PR 코멘트](https://github.com/hydron75/ai-burger-clock/pull/15#issuecomment-5971499405)
  - Release 경고 0 / 오류 0.
  - 자체 검사 250,761 → 250,769건(MonitorTests +8, 전체 +8), 두 커밋 모두 종료 코드 0.
  - smoke 종료 코드 0(PASS 121건).
  - 읽기 전용 어댑터 관측: Hyper-V `vEthernet` 0개. Up 상태인 VPN·WAN Miniport에는 판정 대상 주소가 없었다.
  - 실제 네트워크 차단·재연결은 미수행.
  - 이전 HEAD `3b43254`의 결과(+4)는 이번 판정 구현의 근거로 쓰지 않았다.
- **병합:** PR #15를 `feature/macos-native`에 병합했다(merge commit `919c2a9c84630fa01b769993b19460a4bed1d5d1`).

## 34. 0.1.5 정리

2026-10-04 KST, PR #15(33절)를 병합한 bundle을 **0.1.5 / build 6**으로 정리했다. 0.1.4 대비 바뀐 점은 연결 복구 조회가 대기 종료 때 쓸 수 있는 연결이 없으면 건너뛰는 것 하나다. 판정 기준은 Up, 루프백·터널 아님, 링크 로컬이 아닌 주소 있음이다. Windows 2.2.2·DB schema·NuGet 의존성은 그대로다.

| 항목 | 결과 |
|---|---|
| 소스 | `53ae21fea7d9ebc7a3796ed7aa1d197a21aa53d4` |
| `Mac/build.sh` | 종료 코드 0, 공통 검사 244,369건, native Release 경고 0 / 오류 0, 16.9초(증분) |
| bundle | 0.1.5 / 6, 124M, `codesign` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `ce2a24203ec6dfad99cb41ba85a92beac7b93d455f3f67c5b7d45ebf253dfadb` |
| SHA-256 앱 DLL | `6583bec7c1caea797b2a3178722e3b6fd3592c156c3b6e56a121dc086fa4c650` |

앱은 같은 경로의 0.1.5 bundle로 다시 실행했다. 장기 사용 확인은 이 bundle로 이어 간다.

## 35. main 병합 준비

2026-10-04 KST, 사용자 결정으로 남은 OS 확인을 기다리지 않고 PR #12의 main 병합 절차를 진행한다. 아래 항목은 **미확인 상태로 병합**하며, 문제가 생기면 사용자가 별도로 수정을 요청한다.

| 항목 | 상태 |
|---|---|
| 실제 macOS 알림 배너 노출 | 미확인. 권한은 허용(29절). 다음 Schedule 전환은 2026-10-05 22:00 KST |
| 장기 사용(며칠 연속 실행) | 미확인. 0.1.5 bundle로 계속 실행 중 |
| 재부팅 후 자동 실행 | 미확인. 로그아웃·재로그인은 확인(27절) |

PR #12는 공통 원본 외에 Windows 파일도 바꾼다. `AiBurgerClock.csproj`, `TrayApplicationContext.cs`, `StatusWindow.cs`, `StatisticsWindow.cs`, `AccountQuotaView.cs`, `SelfTest.cs` 등이며, 앞선 Mac 이식 작업과 PR #14에서 바뀌었다. 그래서 main 병합 전에 PR #12 최종 HEAD를 main(`2297cbe`)과 비교하는 Windows 검증을 요청한다. Windows 버전(2.2.2)과 Windows dist는 이 병합으로 바뀌지 않는다.

### 35-1. Draft 해제 뒤 Codex 리뷰 반영

Draft를 해제하자 Codex 자동 리뷰가 `6681109`에 P2 지적 2건을 남겼다. 둘 다 반영했다.

| 지적 | 처리 |
|---|---|
| 메뉴바 아이콘 Tooltip이 초 단위 카운트다운 때문에 매초 바뀌어, 읽기 전에 닫힌다 | 공통 `TrayPresentation.Tooltip`에 선택 인자 `minutePrecision`, 공통 `DisplayFormatting.FormatRemainingMinutes`를 추가했다. Mac 메뉴바 Tooltip은 `전환까지 HH:MM`만 보여 1분에 한 번만 바뀐다. 기본값은 지금처럼 초까지 보여 Windows 트레이는 그대로다 |
| README가 현재 0.1.5 bundle을 "새 bundle은 0.1.2 / build 3"으로 적었다 | 당시 버전으로 구분하고 현재 bundle 0.1.5 / build 6을 명시했다 |

- **검사:** 공통 검사 3건을 추가했다(244,371건). 분 단위 형식, 같은 분 안 두 시각의 Tooltip 동일, 기본값은 초를 보여 달라짐을 확인한다.
- **검증:** Windows 대상 컴파일 경고 0 / 오류 0, `Mac/build.sh` 종료 코드 0, `codesign` 통과, smoke PASS / 종료 코드 0.
- **버전:** 0.1.5 / 6을 유지한다. 34절의 SHA-256은 소스 `53ae21f` 기준이고, 지금 실행 중인 bundle은 이 수정이 들어간 더 새 소스다. 최종 bundle 기록은 main 병합 때 정리한다.
- **Windows 재검증:** PR HEAD가 바뀌었으므로 최종 Windows 검증은 새 HEAD로 요청한다.

### 35-2. main 대비 Windows 최종 검증과 병합

**Windows 최종 검증(ChatGPT, 2026-10-04):** PR HEAD `b9d07c958553c3b65c04bb3ddb4f8c9c2d20e788`와 main `2297cbed93916eafd9d94aff3ea8f76ba2c68264`에서 각각 새로 실행했다. [PR 코멘트](https://github.com/hydron75/ai-burger-clock/pull/12#issuecomment-5973882081)

- Release 경고 0 / 오류 0. 자체 검사 250,708 → 250,771건(+63), 두 커밋 모두 실제 프로세스 ExitCode 0.
- 검사 그룹별 차이:
  - MonitorTests +20, AccountQuotaMonitorTests +9, PortablePlatformTests +37(신규)
  - TrayPresentationTests −3: 기존 Windows 1분 제한 검사를 공통 스케줄러 검사로 옮겼다.
  - 나머지 그룹은 같다.
- smoke: 두 커밋 모두 종료 코드 0, PASS 121건, `BalloonTipShown` 15회.
- **Windows 화면:** smoke가 저장한 PNG 10쌍이 main과 바이트 단위로 같다. Windows UI 변경은 없다. Provider 표시는 `OpenAI`, 한도 제목은 `Work / Codex` 그대로다.
- 기존 Windows dist SHA-256은 검증 전후 같았다.
- 미수행: 실제 네트워크 단절·재연결, 실제 절전·재부팅, 실계정 조회, 알림 배너 수동 확인.

**같은 검증에서 지적된 검사 결함과 수정:** 공통 `MonitorTests`의 첫 스케줄러 타이밍 검사가 연결 여부를 주입하지 않았다. 그래서 기본 `HasUsableNetwork()`가 실행 PC의 실제 인터페이스를 읽었고, 오프라인 PC에서는 자체 검사가 실패할 수 있었다.
- 이 Mac에서 연결 없음(`() => false`)을 주입하자 `First network change refreshes after the settle delay`가 실패해 지적을 확인했다.
- 수정: 그 검사에 `networkAvailable: () => true`를 주입했다. 검사 수는 같다(244,371건).
- Windows 대상 컴파일은 경고 0 / 오류 0이다.
- 앱 코드는 바뀌지 않아 Windows 실행 재검증은 생략하고 main에 병합한다.

**최종 Mac bundle (0.1.5 / build 6):** 앱 소스 `b9d07c9`. 이후 커밋은 공통 검사 1줄과 문서뿐이라 앱 바이너리는 같다.

| 항목 | 값 |
|---|---|
| 경로 | `Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app` |
| 버전 | 0.1.5 / 6, `codesign` 통과, 124M |
| SHA-256 실행 파일 | `fa5dfff2e836f31fef42c41a2a353e6d9a64d280d3047816256c691a500a4c2b` |
| SHA-256 앱 DLL | `6bbdc3abcd2c7f7f032eb96056a7a1b62aa3ae826671d93f6a374da14f05097c` |

34절의 SHA-256(`53ae21f`)은 35-1절 Codex 리뷰 반영 전 bundle이다. 위 값이 main 병합 시점의 최종 bundle이다.

## 36. 0.2.0: 메뉴바 팝오버와 새 아이콘

2026-10-08 KST. [MACOS_UI_PLAN](MACOS_UI_PLAN.md) 4절의 PR 1~6으로 Mac 메뉴바 UI를 상태 창에서 팝오버로 바꾸고 **0.2.0 / build 7**로 정리했다. Windows 2.2.3·DB schema·NuGet 의존성은 그대로다.

| PR | 내용 |
|---|---|
| [#21](https://github.com/hydron75/ai-burger-clock/pull/21)·[#23](https://github.com/hydron75/ai-burger-clock/pull/23) | 공통 `ProviderNames`·`StatusPanelModel`·`QuotaPanelModel`·`UsageMeasurementFactory`·`FeedbackText`와 Windows 문구 골든 검사 |
| [#24](https://github.com/hydron75/ai-burger-clock/pull/24) | 왼쪽 클릭 팝오버, 오른쪽 클릭 짧은 메뉴, 상태 창 제거. 카드 오른쪽 클릭 기록 메뉴와 메모 흐름, 한도 줄 Tooltip, 불투명 배경과 라이트/다크 톤 색, 열자마자 활성·키 윈도우, 한도 영역 높이 맞춤 |
| [#26](https://github.com/hydron75/ai-burger-clock/pull/26) | 카드 전체 클릭·hover, 한도 Provider별 박스와 글자 시작 x 정렬(결정 9), 화면 높이 맞춤 |
| [#27](https://github.com/hydron75/ai-burger-clock/pull/27) | `build.sh`가 실행 중인 같은 bundle을 덮어쓰지 않음 |
| PR 6(이 절) | 메뉴바 아이콘: 흰 원(다크 메뉴바는 어두운 원)에 주의도 색 글자 F/B와 같은 색 1.5pt 테두리(결정 5-4). 0.2.0 / 7 |

- **아이콘 구현**
  - 그리기 핸들러 이미지가 메뉴바의 외형에서 매번 그립니다. 밝은 메뉴바는 흰 원, 어두운 메뉴바는 어두운 원(#2C2C2E)입니다. 화면마다 메뉴바 밝기가 달라도 각자 맞게 그려집니다.
  - 글자·테두리 색은 팝오버 톤 색(`Tone*.colorset`)의 라이트/다크 값입니다.
  - 미리 구운 비트맵을 쓰지 않습니다.
- **한도 표시**: Windows의 "한도 보기" 전환은 넣지 않고 항상 표시한다(결정 10, MACOS_UI_PLAN 3-3).

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `8d63c5a`(main `fa83f49` 기준). 빌드한 작업 트리의 Mac 코드와 같다 |
| Shared.Tests | `PASS ALL SHARED: 244,658 assertions` |
| `Mac/build.sh --quit-running` | 실행 중이던 0.1.5 계열 앱(PID 70975, 사용자 허락)을 종료 요청으로 닫은 뒤 빌드. 종료 코드 0, 공통 검사 244,658건, native Release 경고 0 / 오류 0 |
| bundle | 0.2.0 / 7, 124M, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `b31bbd13d38dd7f60b3b34cae4f3b3de29df1b6aa9e2ff77804450d6f1c91c0f` |
| SHA-256 앱 DLL | `9c1c2304b429dee9ce730790004a4cbd2ba04b520724bc4facd5ce1a9b40cbee` |

smoke 출력:

```text
PASS: bundle version, menu-tracking countdown timer, 20pt menu icon white/dark disc + color glyph light/dark 1x-2x pixels (glyph contrast min 4.9:1), left/right/control-click routing, right-click menu, popover open/close/reopen, shared panel text/record menu/quota lines, popover activation not checked (macOS did not grant activation without a user click), tone contrast >= 4.5:1 light+dark (min 4.7:1), card text x = quota box text x (20pt; titles 12pt), whole-card click/quota boxes read-only, popover 380x673pt (this screen usable 936pt; 1280x800 fits; 1024x640 591pt with quota area 96pt scrolling), 1,000-char note limit, temporary SQLite, four events/notes via shared factory, statistics, injected quota countdown; no account/network/settings changes.
```

- 아이콘 픽셀 검사
  - 아이콘 이미지 **하나**를 라이트·다크 외형에서 1x·2x로 그려 봅니다. 확인 항목은 모서리 투명, 원 색, 글자 색, 글자 대비 4.5:1 이상(최소 4.9:1)입니다.
  - 같은 이미지로 그리므로, 라이트에서 캐시된 그림이 다크 메뉴바에 남으면 실패합니다.
- 빌드 후 같은 경로의 0.2.0 bundle로 앱을 다시 실행했다.

### 수행하지 않은 검증(사용자 확인 대상)
- 실제 메뉴바의 아이콘 표시: 밝은 메뉴바(밝은 배경화면), 다크 모드, 비활성 화면 메뉴바, 두 화면 동시 표시. 이 Mac의 화면 기록 권한이 없어 스크린샷을 찍지 못했다.
- 외형 전환(라이트↔다크) 때 아이콘이 다시 그려지는지.
- 팝오버의 실제 활성화(사용자 클릭 시), OS 알림 배너, 장기 사용, 재부팅 후 자동 실행.

## 37. 0.2.1 정리

2026-10-09 KST. Windows 2.2.4 배포 뒤, 0.2.0(36절, #28) 이후 main에 병합된 변경 중 Mac 앱에 들어가는 것을 **0.2.1 / build 8**로 정리했다. 새 기능은 없고 문구 수정·내부 정리·진단 로그뿐이라 패치 버전으로 올렸다. DB schema·NuGet 의존성·`.app` 경로·자동 실행 설정은 그대로다.

**Mac 앱에 들어간 변경**

| PR | 내용 | 사용자에게 보이는 변화 |
|---|---|---|
| [#32](https://github.com/hydron75/ai-burger-clock/pull/32) | 공통 `StatisticsText`. Mac 통계 창이 Windows와 같은 문구를 씀 | 통계 창 설명 3줄·읽기 실패 문구가 Windows 문구로 바뀜. 빈 상태 안내가 `No data · 메뉴바 팝오버의 Provider 카드를 오른쪽 클릭해 사용 경험을 기록하세요.`로 바뀜(0.2.0에서 없어진 메뉴바 기록 하위 메뉴를 가리키던 문구 수정) |
| [#33](https://github.com/hydron75/ai-burger-clock/pull/33)·[#35](https://github.com/hydron75/ai-burger-clock/pull/35) | 공통 매초 판정 엔진 `StatusTicker`(7a)와 Mac 전환(7a-m) | 없음(전환·Provider 알림, 아이콘 색, 팝오버는 같음). 같은 Provider가 판정에 두 번 들어오면 첫 값을 쓰고 통합 로그(subsystem `com.hydron75.aiburgerclock`, category `display`)에 남김 |
| [#37](https://github.com/hydron75/ai-burger-clock/pull/37) | Provider 카드 Tooltip 빈 항목 숨기기(공통 `StatusPanelModel`, 결정 14) | Tooltip에서 값이 없는 `관련:`·`사건:`·`사건 ID:`·`마지막 알려진 상태:` 줄과 끝 빈 줄이 사라짐 |

Mac 앱에 들어가지 않는 변경: #29(계획 문서), #31(공통 검사 정리), #34·#36·#38·#39·#40(Windows 화면·흐름·2.2.4 배포).

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `d98bdccd217ad5e4af5e00643e71a0537f788a18`(main `8b8a67c` + 버전 변경) |
| 도구 | Xcode 27.0, .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 250,875 assertions` |
| `Mac/build.sh --quit-running` | 실행 중이던 0.2.0 앱(PID 9634, 사용자 허락)을 종료 요청으로 닫은 뒤 빌드. 종료 코드 0, 공통 검사 250,875건, native Release 경고 0 / 오류 0 |
| bundle | 0.2.1 / 8, 124M, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `b5344241bca78f9f3a6cb88600ab3d5b9f93c788ceb720bc1ad89c0ea749e6e6` |
| SHA-256 앱 DLL | `2cac89ee5417ba58f03e9ad602072ceb987ece2044074b6f6cf6534073ecf93b` |

smoke 출력:

```text
PASS: bundle version, menu-tracking countdown timer, 20pt menu icon white/dark disc + color glyph light/dark 1x-2x pixels (glyph contrast min 4.9:1), left/right/control-click routing, right-click menu, popover open/close/reopen, shared panel text/record menu/quota lines, popover activation not checked (macOS did not grant activation without a user click), tone contrast >= 4.5:1 light+dark (min 4.7:1), card text x = quota box text x (20pt; titles 12pt), whole-card click/quota boxes read-only, popover 380x673pt (this screen usable 1026pt; 1280x800 fits; 1024x640 591pt with quota area 96pt scrolling), 1,000-char note limit, temporary SQLite, four events/notes via shared factory, display decisions via StatusTicker (no first alert, provider alert, transition only, icon reuse, duplicate kept-first + logged once), statistics (shared text, explanation fits, Mac empty-state hint), injected quota countdown; no account/network/settings changes.
```

- 빌드 뒤 같은 경로의 0.2.1 bundle로 앱을 다시 실행했다(PID 38684).
- 앞서 확인된 것
  - #35(7a-m) 화면 확인: 사용자가 전환 알림, 공휴일 토글 알림, 아이콘 색, Tooltip, 팝오버 갱신, 통합 로그(`log show`·`log stream`)를 정상으로 확인했다(#35 대화 기록).
  - #37 Tooltip: Windows 검증에서 실제 WinForms 컨트롤 문자열로 확인했다. Mac은 smoke가 카드 Tooltip이 공통 모델 결과와 같은지 검사한다.
- smoke의 중복 Provider 검사는 실행할 때마다 통합 로그에 한 줄을 남긴다(프로세스는 smoke 실행). 정상 앱 프로세스는 중복 경고를 남기지 않는다.

### 수행하지 않은 검증
- 0.2.1 bundle로 Mac Provider 카드 Tooltip과 통계 창을 눈으로 확인하는 일(사용자 확인 대상).
- 실제 공식 상태 변화에 따른 Provider 알림, 장기 사용, 재부팅 후 자동 실행.

## 38. Gemini(agy) 한도 박스 후속

2026-10-09 KST. #30(Windows 담당, 공통 코드)으로 Gemini(Antigravity) 한도가 공통 `AccountQuotaMonitor`에 들어왔다. Mac 팝오버는 공통 `QuotaPanelModel.Sections`를 그대로 박스로 만들어서, Gemini는 ChatGPT·Claude 다음 세 번째 박스로 자동 표시된다. #30 Mac 확인([코멘트](https://github.com/hydron75/ai-burger-clock/pull/30#issuecomment-6071703373))에서 나온 Mac 쪽 후속을 이 절에서 처리했다.

### 조회 방식과 설치 경로
- agy 조회
  - `agy --version`이 1.3.1 이상·2.0 미만 안정 버전일 때만 `agy -p /usage --output-format json --print-timeout 20s`를 셸 없이 절대 경로로 실행한다. 자동 업데이트는 끈다.
  - `Gemini Models` 그룹의 5시간·주간 창만 쓴다. 정상 종료·SUCCESS·빈 대화 ID·0턴·토큰 0을 확인한다.
- 실행 파일 탐색(`MacCliPaths.Candidates`): 앱 PATH 항목 + 고정 `~/.local/bin`, `/opt/homebrew/bin`, `/usr/local/bin`. 셸 프로필은 읽지 않는다.
- **제약**: Finder·로그인 항목 실행은 launchd 기본 PATH(`/usr/bin:/bin:/usr/sbin:/sbin`)라, 위 세 폴더 밖에 설치한 `agy`는 찾지 못한다(Codex·Claude도 같음). 터미널에서 `open`으로 실행하면 터미널 PATH가 넘어가서 이 문제가 드러나지 않는다.
- #30 확인 때 이 Mac 결과
  - agy 1.3.2(`~/.local/bin/agy`) 실제 조회가 성공했다. 앱 캐시 값이 `agy -p /usage` 결과와 같았다.
  - `env -i`로 PATH를 `/usr/bin:/bin:/usr/sbin:/sbin`만 준 실행에서도 시작 8초 안에 세 계정 모두 조회에 성공했다.
  - Finder 더블클릭·로그인 항목 실행 자체로 확인하지는 않았다.

### 한도 영역 높이
- 세 박스의 표준 높이는 270pt인데 한도 영역 상한이 240pt여서, 큰 화면에서도 Gemini 박스 아래 30pt를 스크롤해야 보였다.
- `MacStatusPanel.MaximumQuotaHeight`를 **240 → 300pt**로 올렸다.

| 화면 | 이전(상한 240) | 이후(상한 300) |
|---|---|---|
| 이 Mac(사용 가능 936pt) | 735pt, 한도 240/270pt 스크롤 | **765pt, 스크롤 없음** |
| 1280×800(사용 가능 751pt) | 735pt, 한도 240/270pt 스크롤 | 751pt, 한도 256/270pt 스크롤, 잘림 없음 |
| 1024×640(사용 가능 591pt) | 591pt, 한도 96/270pt 스크롤 | 591pt, 한도 96/270pt 스크롤 |

- 화면이 짧으면 지금처럼 한도 영역만 줄여(최소 90pt) 스크롤하고 나머지는 잘리지 않는다(#26).

### smoke 변경
- 주입 한도를 ChatGPT·Claude·**Gemini** 세 개로 바꿨다(Gemini 5시간·주간 두 창).
- 기존 검사가 세 박스에 그대로 적용된다: 공통 모델 문구·범위 줄(`Antigravity · Gemini 모델`)·Tooltip, 박스 글자 시작 x, 클릭·메뉴 없음, 이 화면에서 한도 영역 = 박스 높이(스크롤 없음).
- "1280×800에서 스크롤 없음" 기대는 세 박스에서는 맞지 않아 **"1280×800에서 잘리지 않음"**으로 바꿨다. 결과 출력에 그 화면의 한도 영역 높이를 함께 남긴다.

### 이 Mac에서 수행한 검증
| 항목 | 결과 |
|---|---|
| 기준 | main `7e1342d`(#30 병합 `4695a55` 포함) |
| Shared.Tests | `PASS ALL SHARED: 251,070 assertions` |
| `Mac/build.sh --quit-running` | 실행 중이던 0.2.1 앱(PID 863, 사용자 허락)을 종료 요청으로 닫은 뒤 빌드. 종료 코드 0, 경고 0 / 오류 0 |
| `--smoke-test` | PASS / 종료 코드 0. `three quota boxes incl. Gemini, popover 380x765pt (this screen usable 936pt; 1280x800 751pt not cut off, quota area 256pt; 1024x640 591pt with quota area 96pt scrolling)` |

- 빌드 뒤 같은 경로의 앱을 다시 실행했다. 버전은 0.2.1 그대로다(이 절은 버전을 올리지 않음).
- 수행하지 않은 검증: 실제 팝오버의 세 박스 모양(사용자 확인 대상), Finder·로그인 항목 실행의 실제 agy 조회.

## 39. 메뉴바 강제 표시 증상 (원인 미확정, 재부팅 후 해소)

2026-10-09 KST, 사용자 환경에서 관찰. **재발하면 그때 조사한다.**

- **증상**: 전체 화면 모니터를 클릭해 포커스를 옮기면, 숨어 있어야 할 macOS 메뉴바가 강제로 나타났다. 다른 모니터를 클릭하면 사라졌다.
- **발생 환경**: 모니터 두 개. 한쪽에서 Windows App(RDP)을 전체 화면으로 사용. 최근 빌드(0.2.x) 작업 이후 처음 알아챘다.
- **경과**
  - AI Burger Clock을 종료해도 그대로였다. 확인 시점에 AI Burger Clock 인스턴스는 0개였다(시험용 smoke·최소 PATH 인스턴스 포함).
  - 재부팅 직전까지 실행 중인 앱을 하나씩 모두 종료해도 계속 재현됐다.
  - **재부팅 후 해소**됐다. 재부팅 뒤에는 AI Burger Clock 0.2.1(로그인 항목)과 Codex Computer Use 서비스가 함께 실행 중이어도 증상이 없었다.
- **의심했던 후보와 확인 결과**

  | 후보 | 확인 결과 |
  |---|---|
  | #24 앱 활성화 처리(`ActivateIgnoringOtherApps` + 팝오버 키 윈도우) | 호출 지점은 팝오버 열기(아이콘 클릭, 메모 창 뒤 재열기), 메모 NSAlert, 통계 창뿐이다. 모두 사용자 조작이고 매초 경로에는 없다. #24 이후 0.2.1까지 활성화·창 순서 관련 코드 변경은 없었다 |
  | #28 메뉴바 아이콘 동적 그리기 | 그리기 핸들러는 그리기만 한다. 이미지는 주의도·Schedule 상태가 바뀔 때만 교체하고 Tooltip은 분 단위다. 활성화·창 생성은 없다 |
  | 매초 상태 갱신 | 판정(`StatusTicker`)과 아이콘·Tooltip 갱신뿐이다. 팝오버가 닫혀 있으면 패널 갱신도 하지 않는다 |
  | 시험용 인스턴스 잔존 | 확인 시점에 0개였다. smoke는 실행되는 몇 초 동안 팝오버를 열어 활성화를 가져가므로, 그 사이 메뉴바가 잠깐 보였을 수는 있다. 지속 증상은 설명하지 못한다 |
  | 기타 | 같은 시기 ChatGPT의 Codex Computer Use 클라이언트(`SkyComputerUseClient`, UIElement)가 여러 개 실행 중이었다. 메뉴바·Spaces 시스템 설정은 기본값이었다(읽기만 함) |

- **판단**: 앱을 모두 종료해도 남고 재부팅으로 풀린 점으로 보아, 특정 앱의 실행 상태보다 macOS 전체 화면 Space·메뉴바 상태(WindowServer·Dock)가 꼬였던 것으로 본다. 처음 원인은 확정하지 못했다.
- **2026-10-22 재발과 재현 결과:** 알림 모양 작업(#85) 중 임시 사본의 `--smoke-test`를 18:52~19:07 사이 22번 반복 실행하는 동안 같은 증상이 다시 생겼고, 로그아웃으로 풀었다(앱은 모두 종료된 뒤였다). 오른쪽 모니터에서 RDP(Windows App)를 전체 화면으로 쓰는 환경이었다. 실행마다 맨 앞 프로세스가 Windows App, AI Burger Clock, Claude 사이를 1~3번 오갔다(WindowServer `SetFrontProcessWithInfo`). 19:20~19:22에 전체 화면 RDP를 띄우고 3번 재실행한 결과 1·2번째는 증상이 없었고, 3번째에서 **앱이 포커스를 가져갈 때 메뉴바가 나타났다가 앱이 종료되자 같이 사라졌다(정상 동작)**. 사용자 해석: 포커스가 옮겨질 때마다 메뉴바가 나타났다 숨겨지는데, 이를 반복하다 숨김이 빠지면 앱이 사라져도 메뉴바만 남아 고착된다. 고착 자체는 이 3번으로 재현하지 못했다. 원인 호출은 smoke가 실제 앱과 같이 호출하는 `ActivateIgnoringOtherApps`(팝오버)·`Activate`+`MakeKeyAndOrderFront`(통계 창)이다. 대응은 [60절](#60-smoke가-포커스를-가져가지-않게-하기).
- **재발 시 조사 순서(제안)**
  1. 전체 화면 모니터를 클릭하는 순간 앞으로 나오는 앱을 기록한다: `while true; do printf '%s  ' "$(date +%T)"; lsappinfo info -only name "$(lsappinfo front)" | cut -d'"' -f2; sleep 0.5; done`
  2. `killall Dock`으로 Dock만 다시 시작해 본다.
  3. 로그아웃·재로그인한다.
  4. 그래도 남으면 AI Burger Clock 버전별 비교 빌드(0.1.5 `71272d2` / #24 직후 `a35e631` / 0.2.0 `aa8dd50` / 0.2.1 `e9504bc`)를 별도 worktree에서 하나씩 실행해 비교한다.

## 40. 0.3.0 정리

2026-10-09 KST. 0.2.1(37절, #41) 이후 Mac 앱에 들어간 변경을 **0.3.0 / build 9**로 정리했다. Gemini 한도 표시가 새 기능이라 둘째 자리를 올렸다. DB schema(2)·NuGet 의존성·`.app` 경로·자동 실행 설정은 그대로다. Gemini 한도 캐시는 기존 metadata에 새 키(`AccountQuota.v1.Gemini`)로 추가되며, 기존 Codex·Claude 캐시는 그대로 읽힌다.

**Mac 앱에 들어간 변경**

| PR | 내용 | 사용자에게 보이는 변화 |
|---|---|---|
| [#30](https://github.com/hydron75/ai-burger-clock/pull/30) | 공통: Gemini(Antigravity) 계정 한도. 공식 `agy` CLI 1.3.1 이상·2.0 미만, `agy -p /usage` JSON의 `Gemini Models` 그룹 5시간·주간 | 팝오버 한도 구간에 **Gemini 박스** 추가(제목 `Gemini`, 범위 줄 `Antigravity · Gemini 모델`). 조회 주기·실패 재시도·이전 값 표시는 Codex·Claude와 같음 |
| [#42](https://github.com/hydron75/ai-burger-clock/pull/42) | Mac: 한도 영역 상한 240 → 300pt, smoke 세 박스, README agy 조회·설치 경로 제약, 38·39절 기록 | 큰 화면에서 세 박스가 스크롤 없이 보임. 짧은 화면은 한도 영역만 스크롤 |

Mac 앱에 들어가지 않는 변경: `7e1342d`(BACKLOG 문서). #30의 Windows 화면 파일들.

- 0.3.0 기준 설치 경로 제약(38절): Finder·로그인 항목으로 실행하면 `~/.local/bin`, `/opt/homebrew/bin`, `/usr/local/bin` 밖의 `agy`·`codex`·`claude`는 찾지 못한다.
- 메뉴바 강제 표시 증상(39절)은 원인 미확정으로 남아 있고, 0.3.0에서 관련 코드는 바뀌지 않았다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `59002bddae4135aface198515378104667eba270`(main `4c344e2` + 버전 변경) |
| 도구 | Xcode 27.0, .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 251,070 assertions` |
| `Mac/build.sh --quit-running` | 실행 중이던 앱(PID 8601, 사용자 허락)을 종료 요청으로 닫은 뒤 빌드. 종료 코드 0, 공통 검사 251,070건, native Release 경고 0 / 오류 0 |
| bundle | 0.3.0 / 9, 124M, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `06e85a2eafec4b6688a89240a7201e714687f9244e2f0ff0fa96b75346cd7424` |
| SHA-256 앱 DLL | `7894bbdac9c645ca98b15ceea8fa1329c078dd044277a1168eee64f0fbdca0d5` |

smoke 출력:

```text
PASS: bundle version, menu-tracking countdown timer, 20pt menu icon white/dark disc + color glyph light/dark 1x-2x pixels (glyph contrast min 4.9:1), left/right/control-click routing, right-click menu, popover open/close/reopen, shared panel text/record menu/quota lines, popover activation not checked (macOS did not grant activation without a user click), tone contrast >= 4.5:1 light+dark (min 4.7:1), card text x = quota box text x (20pt; titles 12pt), whole-card click/quota boxes read-only, three quota boxes incl. Gemini, popover 380x765pt (this screen usable 936pt; 1280x800 751pt not cut off, quota area 256pt; 1024x640 591pt with quota area 96pt scrolling), 1,000-char note limit, temporary SQLite, four events/notes via shared factory, display decisions via StatusTicker (no first alert, provider alert, transition only, icon reuse, duplicate kept-first + logged once), statistics (shared text, explanation fits, Mac empty-state hint), injected quota countdown; no account/network/settings changes.
```

- 빌드 뒤 같은 경로의 0.3.0 bundle로 앱을 다시 실행했다(PID 12827).
- 앞서 확인된 것
  - #30 확인: agy 1.3.2 실제 조회 성공, 앱 캐시가 `agy -p /usage` 결과와 같음, 최소 PATH 실행에서도 조회 성공(38절).
  - #42: 사용자가 팝오버의 세 박스 모양·스크롤 없음·글자 정렬을 실제 화면으로 확인했다(2026-10-09).

### 수행하지 않은 검증
- Finder 더블클릭·로그인 항목 실행 자체에서의 실제 agy 조회(최소 PATH 실행으로 대신 확인).
- agy 1.3.1·2.x·미설치·인증 필요 상황의 실제 기기 확인(공통 검사로만 확인).
- 장기 사용, 재부팅 후 자동 실행, OS 알림 노출.

## 41. ChatGPT 한도 박스에 주간 행만 표시되는 원인과 요금제 필드 확인

2026-10-10 KST. 앱 변경 없음, 코드 수정 없음. 공개 저장소이므로 계정별 값(요금제 이름·사용률·리셋 시각·식별자)은 적지 않고 일반화해서 기록한다([AGENTS.md](AGENTS.md#공개-저장소-계정-정보-보호)).

**증상**: ChatGPT(Work/Codex) 한도 박스에 주간 행 하나만 보이고 5시간 행이 없다.

**원인**: 앱이 아니라 서버 응답이다. **주간 창만 반환하는 요금제에서는 `secondary`가 null이고 `primary`가 주간 창(`windowDurationMins` 10080)이다.** 5시간 창이 있는 요금제에서는 두 창이 오고 두 행이 표시된다.
- 파서(`AccountQuotaParsers.ParseCodexBucket`)는 `primary`·`secondary`를 모두 읽고 없거나 null인 슬롯만 건너뛴다. 라벨은 슬롯 위치가 아니라 `windowDurationMins`로 붙인다(300은 5시간, 10080은 주간).
- 패널 모델(`QuotaPanelModel.Section`)은 받은 창마다 한 행을 필터 없이 만든다.
- 단일 창·`primary` null+`secondary` 주간 fixture는 `AccountQuotaTests`에 이미 있다. 2.2.0 실측 기록(ACCOUNT_QUOTAS.md)도 "주간 1개"로, 이 현상은 처음부터 같았다.

**확인 방법**(실제 값은 기록하지 않음)
1. 앱 DB에 저장된 한도 캐시를 읽어 저장된 창 수를 확인했다(읽기 전용, 임시 복사본 사용).
2. 앱과 같은 프로토콜(`initialize` → `initialized` → `account/rateLimits/read`)로 `codex app-server`를 한 번 직접 조회했다. 모델 요청은 일어나지 않았다.
3. 파서·모델 코드와 저장소 기록을 대조했다. 사용자가 제공한 요금제 표(주간만 있는 요금제와 5시간+주간이 있는 요금제)와도 일치한다. 이 표는 OpenAI 공식 문서로 따로 확인하지 않았다.

**정정**: 처음에는 "리셋 뒤 미사용이라 5시간 창이 응답에서 빠진다"고 추정했으나 틀렸다. 캐시의 이전 리셋 기록을 5시간 창의 흔적으로 잘못 읽은 것이다.

**Provider별 요금제(구독 종류) 필드**: 앱이 쓰는 조회 명령의 응답을 읽기 전용으로 확인했다.

| Provider | 응답에 구독 종류가 있나 | 근거 |
|---|---|---|
| ChatGPT(Codex) | 있음 | `rateLimits`와 `rateLimitsByLimitId` 버킷에 요금제 필드(`planType`)가 있다. 앱 파서는 읽지 않고 버린다. 이 계정 한 개로는 가능한 값의 종류를 알 수 없다 |
| Claude | 없음 | `/usage`(stream-json)에 요금제 키가 없다. 본문은 "구독을 쓰고 있다"는 문장뿐이고 `usage.service_tier`는 API 등급이라 구독과 무관하다 |
| Gemini(agy) | 없음 | `/usage` JSON에 요금제 필드가 없다. 설명문에 "개인 등급에 연결된 주간 한도"라는 일반 문장만 있다 |

- Claude 요금제는 별도 명령(`claude auth status`)이 필요하다. 이 명령은 로그인 계정 정보를 읽어 앱의 "토큰·Keychain·쿠키를 읽지 않는다" 원칙과 충돌할 수 있어 실행하지 않았다.
- 조회는 모두 앱 명령 그대로의 읽기 전용이다: Codex `account/rateLimits/read`, Claude `/usage`, agy `/usage`. 확인용 출력은 키 구조와 구독·종류 관련 필드만 보았다.

**결론**
- 앱 코드·문구 수정은 필요 없다. 5시간 창이 없을 때의 안내 문구도 넣지 않는다.
- 요금제 표시는 사용자 결정으로 **차후 개선 과제**로 남긴다([BACKLOG](BACKLOG.md#보류-후보-한도-박스-요금제-표시와-cli-설치-경로-지정)).

## 42. 0.4.0: 한도 사용량 막대

2026-10-10 KST. Windows가 올린 공통 변경 [#45](https://github.com/hydron75/ai-burger-clock/pull/45)(사용한 비율 기준 표시·간략 리셋·Provider별 상세 하나, main `7a72174`)를 Mac 팝오버에 반영해 **0.4.0 / build 10**으로 올렸다. 표시 기능이 새로 생겨 둘째 자리를 올렸다. DB schema(2)·NuGet 의존성·`.app` 경로·자동 실행 설정·조회 코드는 그대로다. **공통 원본 변경은 없다(Mac 파일만).**

**#45 병합 전 Mac 담당이 한 일**: #45 브랜치에 Mac smoke 기대값만 맞췄다(`5f0c4e5` 세 곳, `e85a439` Gemini 5시간 행). 공통 문구가 바뀔 때마다 Mac 쪽에서 확인한 결과는 #45 코멘트에 남아 있다.

**Mac 앱에 들어간 변경**

| 항목 | 내용 | 사용자에게 보이는 변화 |
|---|---|---|
| 제목 | `MacStatusPanel`이 `QuotaPanelModel.AccessibleName`을 쓴다 | `개인 계정 잔여 한도` → `개인 계정 사용량`(행은 이미 `사용` 기준) |
| 사용량 막대 | `QuotaLine.UsedPercent`로 행마다 읽기 전용 막대(`UsageBarView`, 높이 5pt) | 0%는 빈 막대, 100%는 가득, 그 사이는 최소 2pt. 값이 없는 행에는 막대가 없다 |
| 색 | Windows와 같은 Provider 대표색(ChatGPT `#10A37F`, Claude `#D97757`, Gemini `#4285F4`), 이전·경과 값은 회색 톤 | 라이트·다크 모두 패널 배경 대비 3:1 이상(smoke 최소 3.1:1) |
| 상세 | `QuotaSectionText.Detail` 하나를 박스·제목·범위·행·막대·성공/다음 줄에 같은 Tooltip으로 바인딩 | 박스 어디에 올려도 같은 Provider 상세가 나온다 |
| 높이 | 한도 영역 상한 300 → 340pt | 팝오버 380×821pt(이전 765pt). 큰 화면은 스크롤 없음, 1280×800은 한도 영역 256pt 스크롤 |

- 막대는 클릭·hover·메뉴가 없다. 행 글자의 정렬 사각형 x에서 시작하고 박스 글자 폭만큼 차지한다(결정 9). 행 글자가 같은 정보를 읽어 주므로 접근성 요소에서는 뺐다.
- 라벨의 프레임 x는 글자 시작보다 2pt 왼쪽이라, 막대와 글자의 정렬은 프레임이 아니라 정렬 사각형으로 검사한다.
- smoke에 제목, 막대 값·채움·색·정렬, 이전/경과 회색과 값 없음, Provider 상세 하나, 막대 대비 3:1 검사를 추가했다. 기대값 변경은 #45에서 이미 맞췄다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `762f6f49aae92fdf5e3ce2ed2699875e380e6ef3`(main `7a72174` + 코드 커밋) |
| 도구 | Xcode 27.0(27A266a), .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 251,144 assertions`(main `67ec31b`의 251,070건 대비 +74는 #45의 공통 검사) |
| `Mac/build.sh --quit-running` | 실행 중이던 0.3.0 앱을 사용자 허락으로 종료 요청해 닫은 뒤 빌드. 경고 0 / 오류 0 |
| bundle | 0.4.0 / 10, 124M, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `1a6cdf50f0870a65cd4e65d13384058f9b3d80bfd87745dcb25b1c27c756f01f` |
| SHA-256 앱 DLL | `8d70b209a4f4ad9d2b82ddb7738c378638a3a3a31b642368483d3b470f532e28` |

smoke 출력(요약): 제목·막대(0% 빈 막대/100% 가득, 대표색 라이트·다크 최소 3.1:1, 이전·경과 회색, 값 없음 막대 없음)·Provider 상세 하나·세 박스, 팝오버 380×821pt(이 화면 사용 가능 936pt, 1280×800 751pt 잘림 없음·한도 영역 256pt, 1024×640 591pt·한도 영역 96pt 스크롤). 활성화는 macOS가 사용자 클릭 없이 허용하지 않아 검사하지 않았다.

- 개발 확인: 오프스크린 렌더로 라이트·다크 배치(막대 위치·여백·행 겹침 없음)를 확인했다. 오프스크린 렌더는 색을 화면과 다르게 변환하므로 색 판단은 smoke의 대비 계산을 기준으로 한다.
- 빌드 뒤 같은 경로의 0.4.0 bundle로 앱을 다시 실행했다.

### 수행하지 않은 검증
- 사용자 직접 확인: 라이트·다크 모드에서 막대 모양과 색, Tooltip 실제 hover 표시.
- 실제 계정 조회 값으로 본 막대, 한도 리셋·복원 시점, 다중 모니터, 짧은 화면에서 스크롤할 때의 막대.
- Finder 더블클릭·로그인 항목 실행, 재부팅 후 자동 실행, 장기 사용, OS 알림 노출(40절과 같음).

## 43. 0.4.1 정리

2026-10-10 KST. 0.4.0(42절, #46) 이후 Mac 앱에 들어간 변경을 **0.4.1 / build 11**로 정리했다. 변경은 모두 공통 원본으로 들어온 [#48](https://github.com/hydron75/ai-burger-clock/pull/48)(OpenAI 상태 판정 개선)이며 **Mac 파일(`Mac/`의 C#)은 바뀌지 않았고 버전만 올렸다.** DB schema(2)·NuGet 의존성·`.app` 경로·자동 실행 설정은 그대로다. 새 진단 정보는 기존 `AppMetadata`에 키 `ProviderStatusDiagnostics.v1.<Provider>`로 추가되며 기존 캐시·이력은 그대로 읽힌다.

**Mac 앱에 들어간 변경**

| PR | 내용 | 사용자에게 보이는 변화 |
|---|---|---|
| [#48](https://github.com/hydron75/ai-burger-clock/pull/48) | 공통: 공식 상태 응답의 "수신 성공"과 "사건 범위 판정"을 분리한다. OpenAI는 `summary.json`과 `components.json`을 함께 받아 summary에서 빠진 Codex 구성 요소를 보완하고, 같은 구성 요소의 상충 관측은 정상 값으로 장애를 덮지 않는다. 판정 진단(수신 시각·판정 실패 이유·범위 미확인 사건·과거 판정 시각)을 저장하고 재시작 때 복원한다 | 아래 목록 |

사용자에게 보이는 변화(Provider 카드와 Tooltip):
- 카드 Official 줄 끝에 `마지막 확인 MM-dd HH:mm KST`가 붙는다. 공식 응답을 마지막으로 정상 수신한 시각이며 서비스 정상이나 서버 데이터의 최신성을 보증하지 않는다.
- **응답은 받았지만 사건 범위를 판정하지 못하면 `UNKNOWN / CHECK`**이고 STALE이 아니다. 마지막 확인 시각은 갱신된다. component 연결이 없고 관련성을 입증하는 제목도 없는 공개 사건은 현재 장애로 주장하지 않고 정상으로도 단정하지 않으며 Tooltip의 `범위 미확인 사건`에 따로 표시한다. 확인된 장애가 함께 있으면 HOLD/STOP이 우선한다.
- STALE은 **수신 실패**(HTTP 오류·시간 초과·본문 중단·크기 제한 위반)가 이전 수신 성공에서 15분 이상 이어질 때만 나온다. 이때 지난 장애 제목을 현재 장애로 남기지 않는다.
- Tooltip이 구분해 보여 준다: `현재 판정` / `최근 조회 시도` / `마지막 확인(응답 수신)` / `최근 응답 수신 실패 이유` / `최근 판정 실패 이유`(현재 판정과 같은 문장이면 생략) / `마지막 확인 당시 상태`(시각을 모르면 `(시각 미상)`, 마지막 확인과 같으면 시각 생략) / `확인된 사건` / `범위 미확인 사건`. 빈 선택 항목은 숨긴다.
- 전체 Provider 갱신은 기본 공개 요청 5개이고, OpenAI incidents fallback이 필요하면 6개다. 응답별 4MiB, Provider별 15초 제한은 그대로다.

**Mac 화면 영향**
- 팝오버는 380×821pt 그대로다. Mac 카드는 확인 시각을 Official 줄 끝에 붙이므로 줄 수가 늘지 않고(Windows는 별도 줄), 가장 긴 줄이 305/336pt라 말줄임이 없다. 1280×800에서 잘리지 않고 1024×640에서는 한도 영역만 스크롤하는 것도 그대로다.
- Mac smoke 기대값은 수정이 필요 없었다. #48 확인 결과는 PR 코멘트([1](https://github.com/hydron75/ai-burger-clock/pull/48#issuecomment-6095636250), [2](https://github.com/hydron75/ai-burger-clock/pull/48#issuecomment-6095764419))에 남아 있다.
- Windows 2.4.0([#47](https://github.com/hydron75/ai-burger-clock/pull/47))과 2.4.1([#49](https://github.com/hydron75/ai-burger-clock/pull/49))은 Windows 버전·문서 변경이라 Mac 앱에 들어가지 않는다. Mac/README는 함께 쓰는 Windows 버전을 2.4.1로 적는다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `62d207abedf347105238c1a049eea2474e15c35e`(main `8b2845a` + 버전 변경) |
| 도구 | Xcode 27.0(27A266a), .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 251,240 assertions`(0.4.0의 251,144건 대비 +96은 #48의 공통 검사) |
| `Mac/build.sh --quit-running` | 실행 중이던 0.4.0 앱을 사용자 허락으로 종료 요청해 닫은 뒤 빌드. 경고 0 / 오류 0 |
| bundle | 0.4.1 / 11, 124M, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `01022a2e0dd84d0bd454a6fa276a1e4e872143fa2160f803a0ce762cb6481cae` |
| SHA-256 앱 DLL | `866bf4288e66910ee84ce4fa4f075eeeb895a13ae60d479493be68dc6af86ead` |

smoke 출력(요약): 42절과 같은 항목이 모두 통과했다(제목·사용량 막대·Provider 상세 하나·세 박스, 팝오버 380×821pt, 1280×800 751pt 잘림 없음·한도 영역 256pt, 1024×640 591pt·한도 영역 96pt 스크롤). 활성화는 macOS가 사용자 클릭 없이 허용하지 않아 검사하지 않았다.

- 빌드 뒤 같은 경로의 0.4.1 bundle로 앱을 다시 실행했다.
- 앞서 #48 확인에서 본 것: 실제 공식 상태 수신 결과로 ChatGPT 카드가 STALE이 아니라 CHECK로 표시되고 마지막 확인 시각이 갱신된다. Tooltip의 구분 표시와 `(시각 미상)`·중복 줄 생략도 실제 저장된 판정으로 확인했다(임시 사본에서 렌더, 실제 클릭 화면은 아님).

### 수행하지 않은 검증
- 실제 팝오버를 클릭해 본 화면과 hover Tooltip 표시(사용자 확인 대상).
- 수신 실패·STALE 전환의 실제 네트워크 단절·재연결, 과거 판정 시각이 `(시각 미상)`에서 채워지는 전환.
- 장기 사용, 재부팅 후 자동 실행, OS 알림 노출(40절과 같음).

## 44. 0.5.0: 한도 막대의 시간 층·경계선과 VoiceOver 비교 문구

2026-10-15 KST. Windows가 올린 공통 변경 [#52](https://github.com/hydron75/ai-burger-clock/pull/52)(마지막 성공 조회 시점에 고정한 시간 비율·사용량 비교, main `9716a1c`)를 Mac 막대에 반영해 **0.5.0 / build 12**로 올렸다. 표시 기능이 새로 생겨 둘째 자리를 올렸다. DB schema(2)·NuGet 의존성·`.app` 경로·자동 실행 설정·조회 코드는 그대로다. **공통 원본 변경은 없다(Mac 파일만).**

**#52 병합 전 Mac 담당이 한 일**: 이 Mac에서 공통 검사·빌드·smoke를 두 차례 확인하고 [PR 코멘트](https://github.com/hydron75/ai-burger-clock/pull/52#issuecomment-6187337048)로 남겼다. smoke 기대값 수정은 필요하지 않았다. 후속 계획(시간 층·VoiceOver)과 `QuotaLine.ComparisonText` 제안은 그 코멘트에 있다.

**Mac 앱에 들어간 변경**

| 항목 | 내용 | 사용자에게 보이는 변화 |
|---|---|---|
| 시간 층 | `UsageBarView`가 공통 `QuotaLine.ElapsedPercent`로 `바탕(track) → Provider 시간 층 → 사용 층 → 경계선` 순서로 겹쳐 그린다. 계산·문구는 재구현하지 않는다 | 연한 면이 조회 당시 시간 위치까지, 진한 면이 사용량이다. 진한 면이 선보다 길면 시간보다 빠르게, 짧으면 느리게 쓴 것이다 |
| 경계선 | 1pt 선이 항상 맨 위에 그려진다. 0%와 100%에서도 막대 안쪽에 머문다. 사용량이 시간보다 크거나 같아도 표시한다 | 시간 위치를 나타내는 세로 선 |
| 숨김 | `ElapsedPercent`가 null이거나 행이 Muted(이전·리셋 경과)이면 시간 층과 선을 그리지 않고 지금 모양을 유지한다 | 5시간 0%, 리셋 미제공, 이전 값, 리셋 경과, 창 길이 미확인 등에서는 기존 막대 그대로 |
| 색 | 면 색을 라이트·다크 각각 패널 배경에서 계산한다. 시간 층은 트랙과 사용 층 각각 1.5:1, 선은 인접 면 3:1(모자라면 반대 명암 테두리) | Provider 대표색의 연한 면. 라이트 모드의 트랙은 Windows 흰 패널 트랙(약 9% 검정, 232)에 맞춰 이전보다 약간 밝아졌다 |
| VoiceOver | 값이 있는 한도 행은 **막대가 행의 유일한 접근성 요소**다. 막대의 접근성 이름이 `행 문구. 시간 경과 …%. 균등 사용 기준…. N분 전 기준`이고 행의 텍스트 필드는 접근성에서 숨긴다. 비교가 숨겨진 행은 행 문구만 읽는다. 값이 없는 행(조회 대기·실패)은 텍스트 필드 그대로다. 분 단위로 바뀔 때만 다시 지정한다 | 행 하나로 사용량과 비교를 함께, 한 번만 읽는다 |
| 높이 | 막대 5pt, 행 수, 정렬은 그대로 | 팝오버 380×821pt 변화 없음 |

- 시간 층 색은 사용 색을 트랙에 섞은 농도를 25%에서 시작해 두 대비 목표를 모두 만족하는 값으로 고른다. 목표를 만족하는 농도가 없으면 시간 층은 생략하고 선과 문구만 남긴다(기본 세 Provider와 회색 톤은 라이트·다크 모두 만족).
- 극소 사용량의 기존 최소 2pt 표시와 선의 위치는 별개다. 선은 항상 실제 시간 비율에 있다.
- VoiceOver 문구는 공통 `Detail`을 파싱하지 않고 `ComparisonText`를 쓴다.
- 처음에는 행의 텍스트 필드에 접근성 라벨을 붙였으나, 정적 텍스트는 보이는 문구가 이미 값(AXValue)이라 라벨과 함께 읽는 환경에서 행이 두 번 읽힐 수 있다는 리뷰 지적([#53](https://github.com/hydron75/ai-burger-clock/pull/53))을 받아 막대를 행의 단일 요소로 바꿨다(역할은 레벨 표시기). 텍스트 필드는 레이아웃을 만들 때 한 번 명시적으로 숨긴다. 표준 텍스트 필드는 접근성 요소 속성이 기본값으로 읽혀 기본 상태에 기댈 수 없어서다.

smoke 추가 검사: 경계선 위치(폭×시간 비율)와 0%·거의 100% 끝점, 숨김 상태(이전·리셋 경과·리셋 미제공·창 길이 미확인·5시간 0%)에서 시간 층·선·말하기 접미가 없음, 라이트·다크의 시간 층·선 대비(NSColor 휘도로 독립 검사), 행의 VoiceOver 요소(행마다 하나) 이름 = 행 문구 + 비교, 텍스트 필드는 숨김. 팝오버 높이·화면 맞춤 검사는 그대로다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `67d23f85f1e6b7112e5b94e0abfbb258ae0e51fe`(main `9716a1c` + 코드 커밋 `fd07230` + 리뷰 수정 `67d23f8`) |
| 도구 | Xcode 27.0(27A266a), .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 251,519 assertions`(0.4.1의 251,240건 대비 +279는 #52의 공통 검사) |
| `Mac/build.sh --quit-running` | 경고 0 / 오류 0 |
| bundle | 0.5.0 / 12, 124M, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `55a99232b1e1c0f468885360589677dfae749960012d01d6003ce4621e749c41` |
| SHA-256 앱 DLL | `17d01991d7da6c085d5e7789856d1ea041268d955e77e1a49d45b7b0f4e04452` |

smoke 출력(요약): 42절과 같은 항목에 더해 시간 층(시간 층 대비 최소 1.5:1, 선 최소 3.1:1 라이트·다크, 선 위치·끝점, 숨김 상태, 행의 말하기 = 문구 + 비교)이 통과했다. 팝오버 380×821pt, 1280×800 751pt 잘림 없음·한도 영역 256pt, 1024×640 591pt·한도 영역 96pt 스크롤. 활성화는 macOS가 사용자 클릭 없이 허용하지 않아 검사하지 않았다.

- 빌드 뒤 같은 경로의 0.5.0 bundle로 앱을 다시 실행했다.
- 개발 확인: 오프스크린 렌더로 사용 < 시간, 사용 > 시간, 0%·100% 끝점, 숨김 상태를 눈으로 확인했다(배치·겹침 순서). 오프스크린 렌더는 색을 화면과 다르게 변환하므로 색은 대비 계산을 기준으로 한다.

### 수행하지 않은 검증
- **사용자 직접 확인 대상:** 라이트·다크 모드에서 시간 층·선의 모양과 색, 짧은 화면의 한도 영역 스크롤.
- **실제 VoiceOver 읽기:** 행이 한 번만 읽히는지와 읽는 순서, 레벨 표시기 역할 안내가 어색하지 않은지는 이 환경에서 확인하지 못했다. 접근성 요소 구성(행마다 하나, 이름 = 행 문구 + 비교)은 smoke가 확인한다.
- **고대비(대비 높이기) 설정:** 이번 범위에서 별도 팔레트를 만들지 않았다. 계산된 색과 선으로 같은 대비 목표를 만족시킨다.
- 실제 계정 조회 값으로 본 막대, 한도 리셋·복원 시점, 다중 모니터, 장기 사용, 재부팅 후 자동 실행, OS 알림 노출(40·42절과 같음).

## 45. 0.5.1: 다크 모드 Gemini 막대 색

2026-10-15 KST. 0.5.0 확인 중 "다크 모드에서 Gemini 주간 막대의 시간 층이 진하게 보여, 시간이 거의 다 지났을 때 사용량이 가득 찬 것처럼 읽힌다"는 보고를 받아 원인을 계산하고 **0.5.1 / build 13**으로 고쳤다. 공통 원본·Windows·라이트 모드는 변하지 않는다.

**원인(계산값, 다크 패널 `#1E1E1E`, 트랙 `#3E3E3E`)**

| Provider | 시간 층 농도 | 시간 층↔트랙 | 시간 층↔사용 층 | 트랙↔사용 층 | 시간 층 채도(max−min) |
|---|---|---|---|---|---|
| ChatGPT | 35% | 1.51 | 2.22 | 3.34 | 51 |
| Claude | 33% | 1.51 | 2.27 | 3.43 | 43 |
| Gemini(이전) | 38% | 1.52 | **1.98** | **3.00** | **67** |

- 시간 층은 "트랙과 1.5:1을 만족하는 최소 농도"로 정해서 세 Provider의 시간 층 밝기(휘도 0.098~0.099)는 같다. **농도를 낮추면 1.5:1 기준을 어기고, 높이면 사용 층에 가까워진다.** 그래서 농도 조정으로는 해결되지 않는다.
- Gemini 사용 색(`#4285F4`)이 세 색 중 가장 어두워 트랙↔사용 층 폭이 가장 좁고(3.00), 같은 밝기에서 채도가 가장 높은 파랑이라 사용 층의 파랑과 같은 계열로 읽혔다. 라이트 모드의 시간 층↔사용 층은 Gemini 1.93으로 오히려 가장 커서 해당 없다.

**검토한 안과 결정**

| 안 | 내용 | Gemini 시간 층↔사용 층 | 결정 |
|---|---|---|---|
| **A** | 다크 모드 Gemini 사용 색을 `#5091F7`로 밝게(ChatGPT·Claude와 같은 휘도 단계) | 1.98 → **2.28**(다른 둘 2.22·2.27) | **채택** |
| B | 시간 층 채도를 ChatGPT 수준으로 제한(휘도 유지) | 1.99 | 보류 |
| C | 시간 층을 사용 층보다 낮은 가운데 띠로 | 색 대비 그대로, 모양으로 구분 | 보류 |

**변경**
- `Assets.xcassets`에 `BarGemini` 색(라이트 `#4285F4`, 다크 `#5091F7`)을 추가하고 `MacControls.QuotaBarColor`가 Gemini에 이 색을 쓴다. ChatGPT·Claude 색과 라이트 모드 Gemini 색은 그대로다.
- 결과(다크): 트랙↔사용 층 3.43, 시간 층 농도 32%(`#445979`), 시간 층↔트랙 1.50, 시간 층↔사용 층 2.28. 면 대비 1.5:1 기준은 유지된다.
- smoke에 Gemini 색의 라이트/다크 값과 "다크 모드 시간 층↔사용 층 2.0:1 이상(자체 목표, 최소 2.2:1)" 검사를 추가했다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 앱 소스 | `50d62299e7a7bee15c0cc4e5e88ed03721c87620`(#55 브랜치 HEAD = main `d21499ae5a2661d00353cced2966c92eb245fbcb` + 코드 커밋 `f503fac1cd5e6db6f2d05ae6048608f2e65b6fce` + 문서 커밋). 이 번들은 #55 병합 `c85c1f38bbb487d07eba85a7e6d0c375a5e166de`의 Mac 코드와 같다 |
| Shared.Tests | `PASS ALL SHARED: 251,519 assertions`(공통 변경 없음) |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle 0.5.1 / 13(저장소 밖 임시 사본) |
| `--smoke-test` | PASS / 종료 코드 0. 팝오버 380×821pt 그대로. 막대 대비 최소 3.1:1, 다크 시간 층↔사용 층 최소 2.2:1 |
| 저장소 경로 `Mac/build.sh --quit-running` | 실행 중이던 0.5.0 앱을 사용자 허락으로 종료 요청해 닫은 뒤 빌드. 경고 0 / 오류 0, bundle 0.5.1 / 13, 124M, `codesign --verify --deep --strict` 통과, `--smoke-test` PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `9ea914e674bd61108d94a21d661e729ecb5188c1c03a6421824b4932993d87bd` |
| SHA-256 앱 DLL | `b36f486b73577741c457dc1788dbd54885051462a5ddb975ef3177b71ec45386` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.5.1 bundle로 앱을 다시 실행했다(수행함) |

### 수행하지 않은 검증
- **사용자 직접 확인:** 다크 모드에서 Gemini 막대(시간 층과 사용 층의 구분).
- 실제 계정 값으로 본 막대, 다중 모니터, 실제 VoiceOver 읽기(44절과 같음).

## 46. 0.6.0: 한도 회복 알림 연결

2026-10-16 KST. 범위: **Mac UI만 변경**(공통 코드·Windows 파일 변경 없음). 2.5.1 이후 main에 추가되어 Windows 2.6.0에 배포된 기능(#59, main `92f589e975a27648617f0fc1683c03762b37c5ce`)의 `QuotaRecoveryNotifications`·`QuotaRecoveryText`·설정 키 `QuotaRecoveryNotificationsEnabled`를 그대로 쓰고, Mac은 메뉴·알림 전달·메인 스레드 전환·종료 정리만 연결했다. **Mac 버전은 0.6.0 / build 14**(사용자 결정, `Mac/AiBurgerClock.Mac.csproj`의 `Version`·`AssemblyVersion`·`FileVersion`·`ApplicationVersion`), 함께 쓰는 Windows는 2.6.0이다. 이 절의 사용량·행 이름은 모두 합성 데이터이며 실제 계정 값·CLI 원문·사용자 DB는 쓰지 않았다.

### 연결 방식

| 항목 | 구현 |
|---|---|
| 메뉴 | 오른쪽 클릭 메뉴의 `한도 회복 알림`(체크 항목, 기본 꺼짐; Refresh 다음, 로그인 항목 설정 위. Windows 트레이 메뉴의 Statistics 아래·자동 실행 위와 같은 상대 순서이며 Statistics는 Mac 팝오버에 있다). 이름·설명은 공통 `QuotaRecoveryText`. 팝오버와 높이(821pt)는 그대로 |
| 설정 | `UsageStore.Get/SetQuotaRecoveryNotificationsEnabledAsync`. 누락 = 꺼짐, 읽기 오류 = 꺼짐 + 피드백. 저장 실패 시 기존 설정·체크 유지. 저장은 `pendingWrites`에 넣어 종료 전에 끝낸다 |
| 입력 | `AccountQuotaMonitor.Succeeded`만 구독. `Changed`(캐시·조회 시작·실패)는 판정에 쓰지 않는다 |
| 콜백 | 폴링 task에서 Provider 게이트를 잡은 채 호출되므로 종료 여부 확인 + 큐에 넣기 + `BeginInvokeOnMainThread`만 하고 반환. 조회·`StopAsync`를 기다리지 않는다 |
| 순서 | 성공 관측을 큐로 하나씩 전달한다(`Changed`처럼 합치지 않음). 한 번에 여러 개가 쌓여도 소진→회복 쌍이 사라지지 않는다 |
| 무효화 | 토글 때 epoch 증가·대기 알림·큐 비움·`Reset()`. 전달된 뒤에도 epoch와 종료 여부를 다시 확인한다. 저장이 끝난 뒤에도 같은 정리를 한다 |
| 우선순위 | 시간표 전환·공식 상태·공휴일 알림을 먼저 요청하고 한도 알림은 단조 시계 기준 6.5초 뒤. Provider별 1개, 최대 3개만 보관 |
| 대기 알림 폐기 | 새 성공 때마다, 그리고 표시 직전에 창 ID·기간·100% 미만·리셋 경과·이전값 여부를 다시 확인해 틀리면 버린다 |
| 알림 | 기존 `MacNotifications.Show`. 권한 거부·전달 실패는 조회·앱 동작을 막지 않고 표시만 건너뛴다. 거부 상태에서 켜면 배너가 나오지 않는다고 안내 |
| 종료 | `ApplicationShouldTerminate`에서 모니터를 기다리기 전에 구독 해제·대기열 폐기(`Detach`). 종료 중에는 관측·토글을 받지 않는다 |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.0(27A266a), .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 251,744 assertions`(공통 변경이 없어 #59 검증 때와 같음) |
| 앱 소스 | `a438f4ae527a1aefe54dd2fe9539f01076bb9dba`(main `92f589e975a27648617f0fc1683c03762b37c5ce` + #60 커밋). 이 소스의 빌드·smoke 결과 |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle 0.6.0 / 14, 124M |
| `--smoke-test` | PASS / 종료 코드 0. 팝오버 380×821pt 그대로, 1280×800 잘림 없음. 위 코드 커밋 단계에서 저장소 밖 임시 사본으로 3회 반복해 모두 통과했다 |
| 저장소 경로 `Mac/build.sh --quit-running` | 사용자 허락으로 실행 중이던 0.5.1 앱에 종료 요청해 닫은 뒤 빌드(정상 종료). 경고 0 / 오류 0, 같은 경로의 bundle로 smoke PASS / 종료 코드 0 |
| SHA-256 실행 파일 | `bdf5586d8842eb3d8054a2aec9c6782430f890a7a8aadbe62cd1d3720eb4303a` |
| SHA-256 앱 DLL | `4717aa81ac72433cc557684e1755d26efb300feb396452f38ed16dd0b549b3d9` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.6.0 bundle로 앱을 다시 실행했다(수행함) |

smoke 추가 항목(합성 응답·임시 DB, 알림 권한 요청·실제 배너 없음): 앱 컨트롤러의 메뉴 연결·기본 꺼짐·공통 이름/설명, 꺼짐에서 무알림, 켜기 저장·체크·피드백, 켠 뒤 첫 성공 무알림, 소진→회복 한 번(제목·일반 본문), 같은 순번·같은 값 무중복, 재소진 뒤 재알림, 기존 알림 뒤 6.5초 대기(경계 −1ms/0ms), 재소진·기간 변경 후 복귀·조회 실패 이전값·토글 때 대기 알림 폐기, 토글 중 큐에 있던 관측 무효화·재활성 후 과거 회복 무재생, 재시작 시 저장된 켜짐 복원·첫 성공 무알림, 종료 중 관측·토글 무시, 설정 저장 실패(비동기·동기 예외)의 기존 설정·체크 유지, 읽기 실패 시 꺼짐+피드백, 알림 거부 안내·전달 실패 후 조회/표시 계속, 실제 `AccountQuotaMonitor`와 가짜 클라이언트로 콜백이 메인 스레드 밖에서 즉시 반환(메인 스레드를 막은 상태에서도)·두 관측이 합쳐지지 않고 순서대로 처리·`Detach` 뒤 무시·`StopAsync` 정상 종료.

확인 방법 점검: 임시 사본에서 일부러 (1) 큐를 합쳐 처리, (2) 기존 알림 우선 간격 제거로 바꿨을 때 smoke가 각각 실패하는 것을 확인한 뒤 되돌렸다. (대기 알림 무효화를 한 곳에서 빼면 표시 직전 검사가 같은 결과를 막아 단독으로는 실패하지 않는다. 두 검사는 의도한 이중 방어다.)

### 수행하지 않은 검증
- **실제 OS 배너 육안 확인:** smoke는 알림 권한을 요청하지 않고 표시 요청 판정만 확인한다. 실제 배너 노출·집중 모드·알림 허용 상태별 모양은 사용자 확인 대상이다.
- **실제 계정 조회:** 실제 CLI 응답으로 소진→회복을 겪어 본 것이 아니다(합성 응답만).
- 다중 모니터·장시간 사용·재부팅 후 자동 실행(이전 절과 같음).

## 47. Gemini 모델 전용 주간 행(#62) 확인과 smoke 시나리오

2026-10-16 KST. 범위: **Mac 검사만 추가**(앱 코드·공통 코드·Mac 버전 변경 없음). Windows가 올린 공통 변경(#62, Gemini 묶음 뒤에 모델 전용 주간 행을 추가)의 Mac 표시를 확인하고 native smoke에 시나리오를 넣었다. 이 절의 모델 이름·비율·시각은 모두 합성 데이터이며 실제 계정 값은 쓰지 않았다.

### smoke에 추가한 검사 (`Mac/MacGeminiModelRowSmoke.cs`)

| 항목 | 기대 |
|---|---|
| 기존 두 행 응답 | 전체 막대 7개, 팝오버 높이 변화 없음(하위 호환) |
| 5시간·주간·모델 주간 세 행 | 세 행의 문구·막대가 모두 있고 전체 막대 8개, 12% 행은 보이는 채움 |
| 행 문구 | 모델 행도 `주간 <모델 이름>  N% 사용 · 약 … 후 리셋`, 공통 주간 행 형식은 그대로 |
| VoiceOver | 행 문구 + 공통 비교 문구 + 기준 시각 순서이고 문구 모양이 주간 행과 같음 |
| 시간 층 | 모델 행은 시간 층과 1pt 경계선이 보이고 5시간 0% 행은 계속 숨김 |
| 높이 | 세 행에서 팝오버가 소폭만 커지고(0 초과 40pt 이하) 한도 영역은 340pt를 넘지 않음. 네 행은 팝오버를 더 키우지 않고 안에서 스크롤 |
| 화면 맞춤 | 1280×800, 1024×640에서 팝오버가 잘리지 않고 한도 영역이 행 전체를 담은 스크롤 창임 |
| 긴 모델 이름 | 레이아웃이 깨지지 않고(행 겹침 없음, 막대 8개) 접근성 문구는 전체가 읽힘 |

### 측정값 (합성 fixture, 이 Mac의 화면)

| Gemini 박스 | 막대 | 팝오버 | 1280×800 | 1024×640 |
|---|---:|---:|---|---|
| 5시간 + 주간 | 7 | 380×821pt | 751pt | 591pt |
| + 모델 주간 1개 | 8 | 380×835pt(+14pt) | 751pt | 591pt |
| + 서로 다른 모델 2개 | 9 | 380×835pt | 751pt | 591pt |

한도 영역은 최대 340pt라서 내용이 326pt에서 349pt(세 행)·372pt(네 행)로 늘어도 팝오버는 835pt에서 멈추고 나머지는 한도 영역 안에서 스크롤한다.

### 관찰: 긴 모델 이름 (지금은 고치지 않음)

- 한도 행은 한 줄이고 넘치면 오른쪽 끝을 `…`로 줄인다. 공통 `ShortLabel`은 이름을 80자까지 허용한다.
- 행 폭(336pt) 기준으로 `주간 Gemini 4 Argon` 행은 약 228pt가 필요해 여유가 있다. 합성한 52자 이름은 약 402pt가 필요해 `N% 사용 · 약 N일 후 리셋` 꼬리가 잘린다. 대략 40자 안팎부터 잘릴 것으로 추정한다.
- 막대·Provider 상세 Tooltip·VoiceOver 문구는 전체를 유지하므로 정보가 사라지지는 않는다. 현재 모델 이름은 영향을 받지 않는다.
- smoke는 잘림 여부를 단정하지 않고 레이아웃이 깨지지 않는지만 검사한다. 해결(행 줄바꿈 허용, 이름만 줄이기 등)은 표시 규칙이 바뀌는 사항이라 Windows와 정한 뒤 별도로 한다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| Shared.Tests | `PASS ALL SHARED: 251,842 assertions`(PR 본문과 일치, Mac 변경은 검사 파일뿐) |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과(저장소 밖 임시 사본, 실행 중인 앱은 그대로) |
| `--smoke-test` | PASS, 실제 종료 코드 0(2회). 위 시나리오 포함, 기존 항목·팝오버 380×821pt 그대로 |
| 확인 방법 점검 | 기대 막대 수를 일부러 틀리게 한 임시 사본에서 smoke가 종료 코드 1로 실패하는 것을 확인(저장소에는 반영하지 않음) |

### 수행하지 않은 검증
- 팝오버 화면 육안 확인, 클릭·Tooltip·실제 VoiceOver 음성 읽기. 위 수치는 AppKit 레이아웃 계산값이다.
- 실제 OS 알림 배너와 재부팅·절전.

## 48. 조회 진단 기록(#63) native smoke 시나리오

Windows PR #63(HEAD `a1302e28066036ae5f45383038795d74281def7c`)이 Gemini 미사용 창의 잦은 조회 방지와 함께 조회 진단 기록(`QuotaPollingDiagnosticLog`)과 Claude 리셋 기준 흔들림 정리를 공통 원본에 추가했다. Mac 릴리스 빌드는 trimming과 source-generated JSON을 쓰므로 Windows 검사와 별개로 같은 기록이 실제로 써지는지 native smoke에 시나리오를 추가했다. 변경은 Mac 검사 파일과 이 기록뿐이다(앱 코드·공통 원본·Windows 파일·버전은 그대로).

### 시나리오 (`Mac/MacPollingDiagnosticSmoke.cs`)

합성 응답과 가짜 시계, 임시 SQLite 옆 진단 파일 경로만 사용한다. 실제 `AccountQuotaMonitor.RefreshOnceAsync` 경로를 거친다.

| 확인 | 기대 |
|---|---|
| 예약 이유 | Regular · ResetPeriod · ResetEntry · Exhausted · FailureRetry가 기록된다 |
| 선택된 리셋 | ResetPeriod·ResetEntry에서 해당 리셋이 기록되고 Regular는 비어 있다 |
| 시각 | 시도·기록·다음 조회 시각이 정책 계산과 일치한다(정기 +6시간, 구간 5분, 진입 = 리셋−15분, 소진 +15분) |
| 실패 | Succeeded=false, 연속 실패 1, 다음 조회 +15분 |
| 1분 이내 흔들림 | 40회 조회 후 기존 기준 위에 더해지는 기준이 2개(양 끝) 이하 |
| 연속 이동 | 40초씩 이동하는 리셋은 하나로 뭉치지 않고 구간이 보존된다 |
| 제한 | 300회 조회 후 정확히 256건, 128KiB 이하, 최신 항목이 시간순, 임시 파일 잔존 없음 |
| 저장 필드 | 시각·이유·선택 리셋·성공 여부·연속 실패·기준 개수의 9개뿐 |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| Shared.Tests | `PASS ALL SHARED: 252,562 assertions` |
| 빌드 | 경고 0 / 오류 0(저장소 밖 임시 사본, 실행 중인 앱은 그대로) |
| `--smoke-test` | PASS, 실제 종료 코드 0. 측정값: 흔들림 정리 후 기준 +2개, 40초 이동 구간 15개 유지, 256건 71.5KiB |

시나리오를 처음 돌렸을 때 세 번 실패했으나 모두 시나리오의 기대값 오류(이전 단계의 기준이 남아 있음, 이전 기준 개수를 빼지 않음)였고 PR 쪽 결함이 아니었다. 고친 뒤 통과했다. 확인 방법의 민감도는 이 실패들로 확인했을 뿐, 별도의 의도적 오류 주입은 하지 않았다.

### 수행하지 않은 검증
- 실제 앱이 `logs/quota-polling-diagnostics.json`을 쓰는지는 실행 중인 앱이 이 코드 이전 빌드여서 보지 못했다. 다음 Mac 버전(0.7.0) 빌드 뒤 며칠 실행한 진단 파일로 조회 간격을 확인한다.
- 이 파일에는 선택된 리셋 시각이 들어 있으므로 공개 저장소·코멘트에 올리지 않는다.

## 49. 0.7.0 정리

2026-10-16 KST. 범위: **Mac 버전·문서만 변경**(Mac 앱 코드, 공통 원본, Windows 파일은 그대로). 0.6.0 이후 main에 들어가 Windows 2.7.0에 배포된 공통 변경 두 가지를 Mac 앱에 포함하는 버전 정리다. Mac 화면 코드는 두 변경 모두 바뀌지 않았고, Mac 검사(smoke)만 늘었다.

### 0.6.0 이후 Mac 앱에 들어간 변경

| PR | 내용 | Mac 쪽 변경 | 기록 |
|---|---|---|---|
| #62 | Gemini 모델 전용 주간 한도 행(`5시간` → `주간` → `주간 {묶음 이름}`) | 없음(공통 행을 기존 한도 행 코드가 그림). smoke 시나리오 추가(`Mac/MacGeminiModelRowSmoke.cs`) | 47절 |
| #63 | Gemini 미사용(사용 0%) 창의 리셋을 빠른 조회 기준에서 제외, 구형 Gemini 캐시 정리, Claude 리셋 기준 1분 이내 흔들림 정리, 조회 예약 진단 기록 | 없음. smoke 시나리오 추가(`Mac/MacPollingDiagnosticSmoke.cs`) | 48절 |

버전은 `Mac/AiBurgerClock.Mac.csproj`에서 0.7.0 / `0.7.0.0` / build 15로 올렸다. Mac/README는 0.7.0 절을 추가하고 함께 쓰는 Windows 버전을 2.7.0으로 고쳤으며, Gemini 조회 범위 설명에 모델 전용 주간 행과 사용 0% 창 예외를 반영했다(47절 이후 남겨 둔 항목). BACKLOG는 2.5.0 보류 항목의 "Mac 시간층·VoiceOver 연결은 Mac 담당 후속 PR이다"를 "Mac 0.5.0(#53)으로 반영됐다"로 고쳤다. #59 항목의 같은 취지의 문구는 Windows 기록에서 이미 #60 병합 완료로 고쳐져 있었다.

### Git 기준점

| 기준 | 커밋 |
|---|---|
| 작업 전 main(Windows 2.7.0 배포 기록) | `e15301ef69e7ed12c3202bd66bd40112ea4d7dba` |
| #62 병합 | `bbeb12eeaac62ee20b204ce6159f378f0fbf0846` |
| #63 병합 | `3757a9eef93d21a1a3254a342a46a96b3baf5c8c` |
| 0.7.0 버전·README·BACKLOG 커밋(빌드한 앱 소스) | `4b6508242d2dc58c8a2398d600c372a73d884fe8` |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.0(27A266a), .NET SDK 10.0.401 |
| Shared.Tests | `PASS ALL SHARED: 252,562 assertions`(Windows 2.7.0 배포 기록의 공통 수와 같음) |
| 앱 소스 | `4b6508242d2dc58c8a2398d600c372a73d884fe8`(위 표). 문서만 다른 이후 커밋은 컴파일 대상이 아니다 |
| 저장소 경로 `Mac/build.sh --quit-running` | 사용자 허락으로 실행 중이던 앱(#63 최초 HEAD 빌드)에 종료 요청해 닫은 뒤 빌드(정상 종료). 경고 0 / 오류 0 |
| bundle | 버전 0.7.0 / build 15, `codesign --verify --deep --strict` 통과, 124M |
| `--smoke-test` | PASS / 종료 코드 0. 팝오버 380×821pt(모델 행 없음) 그대로, Gemini 모델 행(7→8→9 막대, 821→835pt)·조회 진단 시나리오 포함 |
| SHA-256 실행 파일 | `609d6a9dd0abb4e2fcb16b19d0e7085c52a5fe790b015c1caeafa0e49543273a` |
| SHA-256 앱 DLL | `0fd0a411f4f638007892580eb4311ae5d09517a3542b361cbe9391c48dfd26ad` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.7.0 bundle로 앱을 다시 실행했다(수행함) |

### 실행한 앱에서 처음 본 것 (일반화한 결과)

- 새 앱을 처음 실행하자 조회 진단 파일(`~/Library/Application Support/AIBurgerClock/logs/quota-polling-diagnostics.json`)이 만들어졌다. 시작 직후 세 Provider가 한 번씩 성공해 기록이 3건(Regular 2건, ResetEntry 1건), 크기는 1KiB 미만, 필드는 문서의 9개였다. Mac 릴리스 빌드(trimming)에서 실제로 써진다는 첫 확인이다. 값(시각)은 공개하지 않는다.
- 0.6.0 이후 #63 최초 HEAD를 1시간 관찰했을 때 새 agy 로그 파일은 약 12개에서 1개로 줄었다(#63 코멘트). 이 판단은 짧은 관찰이고, 진단 보완을 포함한 0.7.0의 장기 결과가 아니다.

### 다음 확인

- 0.7.0을 며칠 실행한 뒤 진단 파일로 Provider별 예약 간격·이유별 건수를 확인한다. 이 파일은 다음 예약의 이력이지 실행 트리거의 이력이 아니므로(수동 Refresh·절전 복귀는 별도), 일반화한 간격과 건수만 기록하고 파일 원문과 실제 시각은 올리지 않는다.

### 수행하지 않은 검증
- 팝오버 화면 육안 확인, 실제 VoiceOver 음성 읽기, 실제 모델 전용 주간 한도가 있는 응답에서의 화면(현재 계정 응답에 따라 다름). 공통 검사와 합성 smoke로 확인했다.
- 실제 OS 알림 배너, 재부팅·절전, 장시간 조회 횟수 감소(진단 파일로 이후 확인).
- 긴 모델 이름의 한 줄 꼬리 잘림은 47절의 관찰 그대로이며 고치지 않았다.

## 50. 계정 한도 기본 조회 간격 1시간(#68) 확인과 smoke 기대값 갱신

2026-10-18 KST. Windows PR #68(공통 변경: Codex·Claude·Gemini 계정 한도의 기본 조회 간격 6시간 → 1시간, 예약 이유 구분)을 병합 전에 이 Mac에서 확인했다. 검증한 PR HEAD는 `e030b5ce87f5bfbb1e79ec7c8bbe9c6989eb190d`이다. 이 절을 담은 커밋은 Mac 검사 파일(`Mac/MacPollingDiagnosticSmoke.cs`), `Mac/README.md`, 이 기록만 바꾼다(앱 코드·공통 원본·Windows 파일·Mac 버전은 그대로).

### 기대값 갱신 (Mac 검사)

| 파일 | 변경 |
|---|---|
| `Mac/MacPollingDiagnosticSmoke.cs` | 정상 예약의 다음 조회 기대값을 `+6시간` → `+1시간`. 사용 90%는 `Regular`, 90% 초과(90.5%·99.9%)는 `LowRemaining`이며 다음 조회는 둘 다 +1시간이고 선택 리셋은 없음을 확인하는 시나리오 추가. 세 Provider 상세가 `기본 1시간`·`사용 90% 초과~100% 미만은 1시간`을 담고 `기본 6시간`이 없으며, Gemini에만 `사용 0% 창의 리셋은 ... 제외` 안내가 있음을 확인 |
| `Mac/README.md` | 조회 간격 설명을 현재 정책(기본 1시간, 사용 90% 초과 1시간, 100% 15분, 리셋 구간 5분, 실패 15분부터 최대 1시간)으로 정정. 0.7.0은 6시간이었음을 명시 |

`MacApplication.cs`와 `MacGeminiModelRowSmoke.cs`의 `NextCheckUtc: now.AddHours(6)`은 화면 표시용 fixture 값이지 정책 기대값이 아니므로 바꾸지 않았다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| Shared.Tests | `PASS ALL SHARED: 253,241 assertions`(PR 본문과 일치) |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과(저장소 밖 임시 사본, 실행 중인 앱은 그대로) |
| `--smoke-test` (PR HEAD 그대로) | **실패, 종료 코드 1**: `Polling diagnostics: regular entry must record ... (next = +6h)`. 기대값이 바뀐 기준 때문에 실패(제품 결함 아님) |
| `--smoke-test` (위 갱신 후) | PASS / 종료 코드 0. 팝오버 380×821pt 그대로, 1280×800 751pt·1024×640 591pt 잘림 없음, #62 모델 행(7→8→9 막대)·#63 진단 시나리오 포함 |
| 확인 방법 점검 | 90.5% 기대 이유를 일부러 `Regular`로 바꾼 임시 사본에서 smoke가 종료 코드 1로 실패하는 것을 확인(저장소에는 반영하지 않음) |

### 도구 환경 주의

- 이 Mac의 Xcode가 27.1(27A9275)로 올라가 있고 설치된 .NET macOS 워크로드(27.0.10722, 사용 가능한 최신)는 Xcode 27.0을 요구해서, 평소처럼 `Mac/build.sh`를 실행하면 `E0191`(Xcode 버전 불일치) 오류로 멈춘다. 이 확인은 임시 사본에서 환경 변수 `ValidateXcodeVersion=false`(워크로드가 제공하는 검사 해제 스위치)를 주고 빌드했다. 같은 조건으로 #67 시점 main을 빌드해 smoke가 통과하는 것을 먼저 확인했다(기준선 동일).
- 저장소의 `build.sh`·csproj·시스템 설정은 바꾸지 않았다. Xcode 27.0 재설치 또는 워크로드 갱신 여부는 사용자 결정이며, 그 전까지 저장소 경로의 일반 빌드(`--quit-running` 포함)는 같은 오류로 실패한다.

### 수행하지 않은 검증
- 팝오버 화면 육안, 실제 VoiceOver 음성, OS 알림 배너, 실제 계정 조회(합성 데이터만 사용).
- 장시간 실행에서 1시간 간격이 실제로 지켜지는지와 조회 횟수 증가의 영향(`agy` 로그 개수, 진단 파일)은 이 PR 병합과 Mac 버전 빌드 뒤 진단 파일로 확인한다.

## 51. `Mac/build.sh --allow-xcode-mismatch`

2026-10-18 KST. 범위: **Mac만 변경**(`Mac/build.sh`, `Mac/README.md`, 이 기록). 앱 코드·공통 원본·Windows 파일·Mac 버전은 그대로이고, 실행 중인 앱은 건드리지 않았다.

### 배경

Xcode가 27.1(27A9275)로 올라갔는데 설치된 .NET macOS 워크로드(27.0.10722, 2026-10-18 기준 받을 수 있는 최신)는 Xcode 27.0을 요구해 `Mac/build.sh`가 `E0191`로 멈춘다. 워크로드 갱신으로는 해결되지 않고(NuGet에 27.1용 매니페스트·팩·워크로드 세트가 없음), 사용자는 워크로드의 27.1 지원을 기다리기로 했다. 그 사이 Mac 버전을 배포해야 할 수도 있어 버전 검사만 건너뛰는 옵션을 기본 꺼짐으로 넣었다. 검증은 계속 저장소 밖 임시 사본에서 같은 옵션으로 한다.

### 동작

| 항목 | 내용 |
|---|---|
| 옵션 | `--allow-xcode-mismatch`. 기본 꺼짐. `--quit-running`과 함께 사용 가능 |
| 효과 | 켜고 두 버전이 다르면 `dotnet build`에 `-p:ValidateXcodeVersion=false`만 추가. 경고를 오류로 취급, 서명 검증, 그 밖의 검사는 그대로 |
| 터미널 | `지원되지 않는 Xcode 조합으로 빌드합니다. smoke와 실제 동작을 확인한 뒤 사용하세요.` + Xcode(build), 워크로드와 요구 Xcode, .NET SDK, git 커밋 + 기록 안내. 성공하면 끝에 기록하라는 참고 문구 |
| 로그 | `artifacts/mac-build/xcode-mismatch.log`(Git 제외)에 시작 한 줄과 종료 코드 한 줄. 빌드 실패도 종료 코드로 남음 |
| 불필요하게 켠 경우 | 두 버전이 같으면 검사를 건너뛰지 않고(플래그 없이) 알림과 로그 한 줄 |
| 요구 버전 | 설치된 macOS SDK 팩의 `Microsoft.macOS.Sdk.Versions.props`(`RecommendedXcodeVersion`)에서 읽고 워크로드처럼 major.minor로 정규화해 비교(`27.0.1` → `27.0`). 읽지 못하면 `unknown`으로 기록하고 요청대로 건너뜀 |
| Xcode major | 옵션이 없으면 기존 `Xcode 27` 사전 검사 그대로. 옵션을 켠 경우에만 더 높은 major(예: 28)를 통과시키고 로그에 "major가 27이 아님"을 덧붙임. 더 낮은 Xcode는 통과시키지 않음 |
| 기록 규칙 | 이 옵션으로 만든 빌드를 실제로 쓰면 MACOS_PORT에 옵션 사용 사실과 Xcode·워크로드 버전을 적는다(Mac/README) |

### 이 Mac에서 수행한 검증 (저장소 밖 임시 사본, 실행 중인 앱은 그대로)

| 시나리오 | 결과 |
|---|---|
| 알 수 없는 옵션 | 두 옵션 설명을 보이고 종료 코드 2 |
| 옵션 없이 빌드(Xcode 27.1 + 워크로드 27.0.10722) | 지금처럼 `E0191`로 종료 코드 1, 로그 파일 만들지 않음 |
| `--allow-xcode-mismatch` | 경고(터미널)와 로그 2줄(시작, 종료 코드 0), 경고 0 / 오류 0, bundle 서명 통과, 그 bundle의 `--smoke-test` 종료 코드 0, 성공 뒤 기록 안내 |
| `--allow-xcode-mismatch --quit-running` | 파싱·빌드 성공(종료 코드 0), 로그 2줄 추가 |
| 옵션을 켠 채 빌드 실패(일부러 넣은 문법 오류) | 종료 코드 1이 로그에 남고 성공 안내는 나오지 않음 |
| 판정 함수 | 27.0/27.0 → unneeded, 27.1/27.0 → bypass, 27.1/없음 → unknown, 설치된 팩에서 요구 버전 27.0 읽음, 팩이 없으면 빈 값 |
| 요구 버전 정규화(Codex 리뷰 반영) | 합성 props `27.0`→27.0, `27.0.1`→27.0, `27.1.2.3`→27.1, `27`→27.0 |
| Xcode major 사전 검사(Codex 리뷰 반영, 함수 단위) | Xcode 27.x → ok, 28.0: 옵션 없음 → blocked / 옵션 있음 → allowed, 26.4·빈 값: 옵션과 무관하게 blocked |

### 수행하지 않은 검증
- 두 버전이 같은 상태에서 옵션을 켠 end-to-end 실행과 Xcode 28 환경 실행(이 Mac은 Xcode 27.1 하나뿐). 판정 함수 단위로만 확인했다.
- 이 옵션으로 만든 빌드의 장시간 사용과 배포 교체. 실제로 쓰게 되면 위 기록 규칙에 따라 해당 절에 적는다.

## 52. 0.8.0 정리

2026-10-18 KST. 범위: **Mac만 변경**(Mac 앱·검사·문서·버전). 공통 원본과 Windows 파일은 바꾸지 않았다. Windows 2.8.0에 배포된 공통 변경 두 가지를 Mac 앱에 포함한다: 계정 한도 기본 조회 간격 1시간(#68)과 한도 조기 초기화 알림(#70). #70은 Mac 확인 전에 병합됐으며 병합된 main 기준의 사후 확인과 후속 계획은 [#70 코멘트](https://github.com/hydron75/ai-burger-clock/pull/70#issuecomment-6246060606)에 있다.

### 연결 방식

| 항목 | 구현 |
|---|---|
| 컨트롤러 | 회복 알림 컨트롤러를 확장해 `MacQuotaNotifications`(구 `MacQuotaRecovery`, 파일명 변경)로 회복과 조기 초기화를 함께 처리. 같은 응답의 두 후보를 Provider별 배너 하나로 합치려면 한 곳에서 판단해야 하기 때문 |
| 설정 | 두 설정은 각자 저장 API(`QuotaRecoveryNotificationsEnabled`, `QuotaEarlyResetNotificationsEnabled`)·메뉴 항목·epoch를 가진다. 한쪽을 토글해도 다른 쪽의 대기 알림·기준은 유지(Windows 호스트와 같은 계약). 기본 꺼짐, 누락 = 꺼짐, 읽기 오류 = 꺼짐 + 안내, 저장 실패 시 기존 설정·체크 유지 |
| 메뉴 | 오른쪽 클릭 메뉴: Refresh / 한도 회복 알림 / **한도 조기 초기화 알림** / 로그인 항목 설정 열기… / 종료. 이름·설명은 공통 `QuotaEarlyResetText`. 팝오버와 높이(821pt)는 그대로 |
| 입력 | `AccountQuotaMonitor.Succeeded`만 구독. 콜백은 종료 확인 + 큐에 넣기 + `BeginInvokeOnMainThread`만 하고 반환(회복 알림 때 계약 그대로). 큐 항목은 두 epoch와 `ContinuityId`가 담긴 관측을 그대로 전달 |
| 판정 | 공통 `QuotaRecoveryNotifications`와 `QuotaEarlyResetNotifications`를 각각 호출. 한 종류의 epoch만 바뀌었으면 그 종류만 건너뜀 |
| 배너 | 공통 `QuotaNotificationText.Combine` 결과를 기존 `MacNotifications.Show`로 전달. 기존 알림 뒤 6.5초, Provider별 최신 요약 하나 |
| 대기 알림 폐기 | 새 성공 때마다, 그리고 표시 직전에 재검증: 실패/이전 값, `ContinuityId` 변경, 창 구성·길이 변경, 재소진, 리셋이 보인 위치에서 벗어남, 90분 경과, 설정 끔, 종료. 조회가 진행 중이면 보류(Windows와 같음) |
| Provider 상세 | 엔진의 `Recent`를 `MacStatusPanel.Update/Verify`의 선택적 인자로 받아 `QuotaPanelModel.Sections`에 전달. 툴팁이 곧 상세 문구이므로 VoiceOver는 기존 경로. 행·막대·팝오버 크기는 그대로 |
| 종료 | `ApplicationShouldTerminate`에서 모니터를 기다리기 전에 `Detach`(두 epoch 증가, 큐·대기 폐기) |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), .NET SDK 10.0.401, .NET macOS 워크로드 27.0.10722/10.0.100(이 워크로드가 요구하는 Xcode는 27.0) |
| **빌드 옵션** | **`bash Mac/build.sh --allow-xcode-mismatch --quit-running`** — Xcode 버전 검사를 건너뛴 지원되지 않는 조합이다(PR #69의 기록 규칙). 사용자 허락으로 실행 중이던 0.7.0 앱에 종료 요청해 닫은 뒤 저장소 경로에서 빌드(정상 종료). 로컬 로그 `artifacts/mac-build/xcode-mismatch.log`에 시작과 종료 코드 0 기록 |
| 앱 소스 | `5fa995d0d35e4ce60f7bc911167146e310b7dc84`. 이 소스의 빌드·smoke 결과 |
| Shared.Tests | `PASS ALL SHARED: 254,302 assertions`(공통 변경 없음, #70 사후 확인과 같음) |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle 0.8.0 / 16, 124M |
| `--smoke-test` | PASS / 종료 코드 0. 팝오버 380×821pt 그대로, 1280×800 751pt 잘림 없음. 기존 시나리오(#62 모델 행, #63 진단, #68 1시간, 회복 알림)와 새 시나리오 모두 포함 |
| SHA-256 실행 파일 | `913a296c06bf5c6f66bcdf41b036caf5f9d5f29f7debb0108e5407614c81130b` |
| SHA-256 앱 DLL | `e73e8714fc353615d3a4286600210f66c775afdadd67ff0e81088e86c64eec42` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.0 bundle로 앱을 다시 실행했다(수행함). 설정 DB에 조기 초기화 키가 없어 꺼짐 상태로 시작 |
| 기준선 | 같은 도구 조합(옵션 사용)으로 만든 직전 main(#70 병합 `2a4b581`)의 smoke가 통과했음을 사후 확인에서 먼저 확인 |

smoke 추가 항목(합성 응답·임시 DB·가짜 시계, 알림 권한 요청·실제 배너 없음):

- **엔진(Mac 빌드 안, 실제 `AccountQuotaMonitor` 포함, 40개)**: 감지, 10%·20%p 경계, 정상 리셋·미사용 0%·리셋 흔들림·90분·창 구성 변경 제외, 실패 직후 억제, 회복과 조기 초기화의 한 배너 통합, 배너에 숫자 없음.
- **컨트롤러**: 오른쪽 클릭 메뉴에서 회복 알림 바로 다음 항목·공유 이름/설명·기본 꺼짐·독립 저장, 켠 뒤 첫 성공 무알림, 배너 하나와 최근 기록, 회복+조기 초기화 한 배너(다른 창이 회복되면 안내 한 번, 같은 창이면 중복 없음), 각각 단독, 기존 알림 먼저와 6.5초 경계, 대기 알림 폐기(실패·연속성 변경·창 변경·재소진·90분), 조회 진행 중 보류, 최신 한 건, 종류별 토글 격리와 재켜기 시 재생 없음, 재시작 시 기록 초기화, 종료 중 무시, 저장·읽기 실패, 권한 거부 안내, 전달 실패 격리.
- **패널**: 기록이 해당 Provider 상세(툴팁)에만 나타나고 행 문구·읽기 문구·막대 수·팝오버 크기는 변하지 않음.

확인 방법 점검(저장소 밖 임시 사본에서 의도적 오류를 넣었다가 되돌림): (1) 대기 알림 재검증에서 `ContinuityId` 비교를 빼면 "끊긴 조회 순서는 대기 배너를 버려야 한다"에서, (2) 조기 초기화 토글이 회복 대기 알림까지 버리게 하면 "조기 초기화를 끄면 회복 부분과 기록을 유지해야 한다"에서 smoke가 종료 코드 1로 실패했다.

### 수행하지 않은 검증
- **사용자 직접 확인이 필요한 것**: 실제 OS 배너(집중 모드·알림 허용 상태별 모양), 오른쪽 클릭 메뉴의 실제 모양·체크 표시, Provider 상세 툴팁의 실제 모양, 실제 VoiceOver 음성.
- 실제 계정 조회로 조기 초기화를 겪어 본 것이 아니다(합성 응답만).
- 정상 지원 환경(Xcode 27.0 또는 27.1을 지원하는 워크로드)에서의 빌드. 이 빌드는 위 옵션으로 만든 것이며 워크로드가 27.1을 지원하면 다시 확인한다.
- 장시간 사용·재부팅 후 자동 실행(이전 절과 같음), 1시간 간격의 장기 실측.

## 53. 0.8.1 정리

2026-10-19 KST. 범위: **Mac만 변경**(버전·문서). 공통 원본과 Windows 파일은 바꾸지 않았다. 0.8.0 이후 main에 들어온 변경을 하나의 유지보수 빌드로 묶는다. 화면·메뉴·알림 문구·설정에는 변화가 없다.

### 0.8.0 이후 변경

| 항목 | 내용 |
|---|---|
| #74 | 회복·조기 초기화 대기 알림의 표시 직전 재검증 판정을 공통 `QuotaPendingAlertPolicy`로 옮김. Mac `MacQuotaNotifications.Current`는 그 함수만 호출하고 복제 판정은 삭제(`42ff9ae`, 병합 `8529df4`). 큐·토글·전달·6.5초 간격은 그대로 |
| #75 | 문서만 변경(조회 트리거 진단 후보 정리). 코드 영향 없음 |
| .NET 도구 | SDK 10.0.401 → **10.0.402**, 런타임 10.0.12 → **10.0.13**을 사용자가 설치. 번들에 들어가는 런타임이 바뀜(아래 확인) |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), **.NET SDK 10.0.402**, 런타임 10.0.13(`Microsoft.NETCore.App`·`AspNetCore.App`; 10.0.12도 함께 설치돼 있음), .NET macOS 워크로드 27.0.10722/10.0.100(이 워크로드가 요구하는 Xcode는 27.0). 워크로드 최신은 아직 27.0.10722이며 27.1 지원은 없음 |
| **빌드 옵션** | **`bash Mac/build.sh --allow-xcode-mismatch --quit-running`** — Xcode 버전 검사를 건너뛴 지원되지 않는 조합이다(PR #69의 기록 규칙). 사용자 허락으로 실행 중이던 0.8.0 앱에 종료 요청해 닫은 뒤 저장소 경로에서 빌드(정상 종료). 로컬 로그 `artifacts/mac-build/xcode-mismatch.log`에 SDK 10.0.402로 시작과 종료 코드 0 기록 |
| 앱 소스 | `92cc78a2d4c389e27b5ba8ecf3e20281ea08a64e`(버전 변경 커밋, main `cc5f56d` 기반). 이 소스의 빌드·smoke 결과 |
| 임시 사본 선검증 | 같은 main `cc5f56d`를 저장소 밖 임시 사본에서 SDK 10.0.402로 먼저 검증: Shared.Tests 254,388 PASS, 빌드 경고 0/오류 0, `--smoke-test` 종료 코드 0(실행 중이던 앱은 건드리지 않음) |
| Shared.Tests | `PASS ALL SHARED: 254,388 assertions`(빌드 스크립트 안의 실행 포함) |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle 0.8.1 / 17, 124M |
| `--smoke-test` | PASS / 종료 코드 0, FAIL 0. 팝오버 380×821pt 그대로. 기존 회복·조기 초기화·진단·1시간 정책 시나리오 포함 |
| 번들 런타임 | 번들 `System.Private.CoreLib.dll`의 버전 문자열이 0.8.0 번들은 10.0.12, 0.8.1 번들은 **10.0.13** |
| SHA-256 실행 파일 | `5e63cab5fefc4bc0afb29af6c4861e68da62f7ecde6a3c88198bf7a70f09cf07` |
| SHA-256 앱 DLL | `7672754f3effa456732d2adc5a0ab270d4d1277903f456afae6c00074c79efa0` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.1 bundle로 앱을 다시 실행했다(수행함). 설정 DB는 건드리지 않음 |

### 수행하지 않은 검증
- 정상 지원 환경(Xcode 27.1을 지원하는 워크로드)에서의 옵션 없는 빌드: 워크로드 27.1 지원이 아직 없다.
- 실제 OS 배너·집중 모드·오른쪽 클릭 메뉴 모양·Provider 상세 툴팁 모양·VoiceOver 음성, 실제 계정 조회로 조기 초기화를 겪어 본 것(합성 응답만).
- 장시간 사용·재부팅 후 자동 실행.

### 개발 환경 점검 자동화(저장소 밖)
CLI 자동 업데이트 스크립트(launchd 매일 06:10)가 .NET SDK 새 버전·macOS 워크로드 새 버전·설치된 Xcode를 지원하는 워크로드를 조회하고 알림만 띄운다(설치 없음). 2026-10-19 06:10 첫 실행에서 SDK 10.0.402 알림이 한 번 기록됐고 확인은 정상 종료했다. 이 스크립트는 저장소 파일이 아니라 사용자 홈에 있다.

## 54. 0.8.2 정리

> **정정(2026-10-20, 56절):** 아래 표의 0.8.2 번들 SHA-256은 빌드 직후 값이다. 이후 #80 작업 중 저장소 경로에서 `dotnet build`를 직접 실행해 **디스크의 0.8.2 번들이 작업 중 코드로 덮어써졌다**(번들 버전 문자열은 그대로 0.8.2). 그 번들과 아래 해시는 더 이상 일치하지 않으며, 0.8.3 번들로 대체했다. 56절 참고.

2026-10-20 KST. 범위: **Mac만 변경**(버전·문서). 공통 원본과 Windows 파일, 앱 코드는 바꾸지 않았다. 사용자가 .NET macOS 워크로드를 27.0.10742로 올려 **`--allow-xcode-mismatch` 없이** 정상 조합으로 빌드한 첫 기록이다. 앱 동작·화면·메뉴·알림·설정은 0.8.1과 같다.

### 0.8.1 이후 변경

| 항목 | 내용 |
|---|---|
| 워크로드 | .NET macOS 워크로드 27.0.10722 → **27.0.10742/10.0.100**(2026-10-19 게시, Microsoft, `dotnet/macios`). 사용자가 `sudo dotnet workload update`로 설치 |
| 요구 Xcode | 이전 워크로드는 Xcode 27.0, **27.0.10742는 27.1**(매니페스트 `recommendedVersion`과 설치된 SDK 팩의 `RecommendedXcodeVersion`이 모두 27.1). 설치된 Xcode 27.1과 맞아 버전 검사가 통과한다 |
| 빌드 방식 | 0.8.0·0.8.1은 지원되지 않는 조합을 `--allow-xcode-mismatch`로 건너뛴 빌드였고, 0.8.2는 **옵션 없이** 빌드 |
| 코드 | Mac 앱 소스·공통 원본 변경 없음(main `8cab110`과 동일, 버전·문서만) |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), **.NET SDK 10.0.402**, 런타임 10.0.13, **.NET macOS 워크로드 27.0.10742/10.0.100**(워크로드 세트 10.0.402.1, 설치 원본 SDK 10.0.400 표시, 요구 Xcode 27.1; Microsoft의 [Xcode 27.1 지원 릴리스](https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.1-10018)가 이 macOS 팩 버전을 포함) |
| **빌드 방식** | **옵션 없이 `bash Mac/build.sh --quit-running`**. `--allow-xcode-mismatch`를 쓰지 않았고 Xcode 불일치 경고·E0191 없음. `artifacts/mac-build/xcode-mismatch.log`에 이번 빌드의 항목이 추가되지 않았다(마지막 항목은 0.8.1 때의 것). 사용자 허락으로 실행 중이던 0.8.1 앱에 종료 요청해 닫은 뒤 저장소 경로에서 빌드(정상 종료) |
| 임시 사본 선검증 | main `8cab110`을 저장소 밖 임시 사본에서 **옵션 없이** 먼저 검증: `build.sh` 종료 코드 0, 경고 0/오류 0, Shared.Tests 254,388 PASS, 서명 통과, `--smoke-test` 종료 코드 0, 팝오버 380×821pt(실행 중이던 앱은 그대로) |
| 앱 소스 | `b4d2a01ce5b76e9284fb03e5141bafd47eb2c245`(버전 변경 커밋, main `8cab110` 기반) |
| Shared.Tests | `PASS ALL SHARED: 254,388 assertions` |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle 0.8.2 / 18, 124M |
| `--smoke-test` | PASS / 종료 코드 0, FAIL 0. 팝오버 380×821pt 그대로. 회복·조기 초기화·진단·1시간 정책 시나리오 포함 |
| 번들 런타임 | 번들 `System.Private.CoreLib.dll` 버전 문자열 10.0.13(0.8.1과 같음) |
| SHA-256 실행 파일 | `9f4bc1e8530cb75aff1dec251e5b3ed740d7e14ec1aae120b851617af0975135` |
| SHA-256 앱 DLL | `b8b4b59784c8dab5fcb77d7012d85481b5de1bba384c7d50b1b5b7f7dd0e5559` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.2 bundle로 앱을 다시 실행했다(수행함). 설정 DB는 건드리지 않음 |

### 수행하지 않은 검증
- 실제 OS 배너·집중 모드·오른쪽 클릭 메뉴 모양·Provider 상세 툴팁 모양·VoiceOver 음성, 실제 계정 조회로 조기 초기화를 겪어 본 것(합성 응답만).
- 장시간 사용·재부팅 후 자동 실행.
- 워크로드가 바뀐 뒤의 실제 계정 조회·알림 동작은 smoke(합성 데이터) 범위로만 확인했다.

### 이전 워크로드로 되돌리는 방법
이전 27.0.10722는 Xcode 27.0을 요구하므로 되돌리면 Xcode 27.1에서 다시 `--allow-xcode-mismatch`가 필요하다. 워크로드 세트 설치라면 `sudo dotnet workload update --version <이전 워크로드 세트 버전>`(예: 이전 세트 10.0.401.1), 매니페스트 방식이라면 `sudo dotnet workload install macos --from-rollback-file`에 이전 버전을 적은 롤백 파일을 쓴다. 되돌린 뒤 `dotnet workload list`로 매니페스트 버전을 확인한다. 되돌리기는 실제로 수행하지 않았다.

### 개발 환경 점검 자동화
CLI 자동 업데이트 스크립트의 .NET 점검(저장소 밖, 06:10)이 2026-10-20 실행에서 이 워크로드를 `Xcode 지원 워크로드`로 알렸고(알림 종류가 로그에 기록됨), 같은 버전은 다시 알리지 않는다.

## 55. 한도 행 이름/값 분리(#80) Mac 전환

2026-10-20 KST. 범위: **Mac 전환(코드·검사·문서)**. 공통 원본은 Windows가 #80에서 바꾼 것을 그대로 쓰고 Mac이 공통 파일을 고치지 않았다. Mac 버전(0.8.2)과 배포 앱은 바꾸지 않았다. 공통 `QuotaLine.NameText`·`ValueText`·`ReadingText`와 `DisplayFormatting.MiddleEllipsis`를 Mac 행에 연결한다.

### 변경

| 항목 | 내용 |
|---|---|
| 행 | `MacStatusPanel`의 한도 행을 한 줄 텍스트 대신 `QuotaRowView`(이름·값 두 텍스트)로 바꿈. 값은 AppKit 11pt 글꼴로 실제 폭(`IntrinsicContentSize`)을 먼저 재서 전체 폭을 확보하고, 남은 폭(6pt 간격 제외)과 같은 측정 함수를 공통 `MiddleEllipsis`에 넘겨 **이름만** 줄임. 기존 `Text`·Provider 상세는 파싱하지 않음. 분리 값이 없는 행(대기·실패)은 기존처럼 한 줄 말줄임 |
| VoiceOver | 막대가 행 하나의 접근성 요소이고 이름·값 텍스트는 숨김. 읽기 문구는 `ReadingText ?? Text`를 **한 번**만 쓰고 `ComparisonText`를 다시 붙이지 않음(`SpokenRow`) |
| 크기 | 행 높이는 기존 한 줄 라벨과 같게 맞춤. 행·막대 수와 팝오버 크기(821pt)는 그대로 |
| smoke | 새 `MacQuotaRowSmoke`: 값 전체 보존, 이름 가운데 생략(앞·뒤 보존), 이모지/ZWJ/국기/결합문자의 요소 경계, 99.9·100%·이전 표시·리셋 미제공 값, 읽기 문구 한 번·전체 이름 포함, 팝오버 높이·행·막대 수 불변. 패널 `Verify`가 행마다 분리·측정을 다시 확인. 폴더를 환경 변수(`AIBURGERCLOCK_SMOKE_IMAGES`)로 줄 때만 합성 PNG 저장(`MacQuotaRowImages`) |

### 검증 (이 Mac, 옵션 없는 빌드, 임시 사본, 소스 `4dc2043`)

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), .NET SDK 10.0.402, .NET macOS 워크로드 27.0.10742(요구 Xcode 27.1). `--allow-xcode-mismatch` 사용 안 함 |
| Shared.Tests | `PASS ALL SHARED: 254,543 assertions` |
| `Mac/build.sh` | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0, FAIL 0. 팝오버 380×821pt 그대로, 새 시나리오 12행(값 전체 보존·이름 7건 가운데 생략) 포함 |
| 변이 검사 | `SpokenRow`에 비교 문장을 다시 붙이면 "읽기 문구와 다름"으로, 이름이 값 폭을 빼지 않으면 "이름이 값을 뺀 남은 폭의 중간 생략이 아님"으로 smoke가 종료 코드 1로 실패 |
| 화면 | 합성 이름의 전후 PNG 6개(`docs/reviews/quota-row-name-layout-20261020/mac-{before,after}-{short,long,unicode}.png`). 같은 합성 데이터, 같은 하니스 |

### 수행하지 않은 검증
- 실제 VoiceOver 낭독, 실제 계정 화면, 글꼴 배율·화면 배율 변경(팝오버 폭과 글꼴이 고정이라 코드에서 바뀌는 입력이 없어 합성 검사만), 시스템 설정의 큰 글자.
- 스크롤 막대 폭이 다른 환경(overlay가 아닌 항상 표시 스크롤러): 행 폭은 상자 텍스트 폭으로 고정돼 있어 코드상 영향이 없지만 별도 화면 확인은 하지 않았다.
- 이 변경은 배포 앱에 반영하지 않았다(실행 중인 앱은 이전 빌드).

## 56. 0.8.3 정리

2026-10-20 KST. 범위: **Mac만 변경**(버전·문서). 공통 원본과 Windows 파일, 앱 코드는 이 PR에서 바꾸지 않았다. 0.8.2 이후 main에 들어온 #80(한도 행 이름/값 분리, Mac 전환 [55절](#55-한도-행-이름값-분리80-mac-전환))의 화면 변경을 실제 앱에 반영한다.

### 화면 변경 (#80)

| 항목 | 내용 |
|---|---|
| 값 | 사용률·이전 표시·리셋(값)은 항상 **전체 폭**으로 보임. 이전에는 긴 이름이 끝에서 말줄임되며 값이 가려질 수 있었음 |
| 이름 | 남은 폭에 맞춰 **가운데만** 줄임(공통 `MiddleEllipsis`, 앞·뒤 유지, 이모지·ZWJ·결합문자 경계 보존) |
| **짧은 이름도 값 오른쪽 정렬** | 이름이 짧아도 값이 행의 오른쪽 끝에 정렬됨(이름 바로 뒤에 붙지 않음). 사용자에게 보이는 변화이며 Windows와 같은 구성 |
| VoiceOver | 행의 읽기 문구(이름 전체·값·시간 비교)를 한 번 읽음. 화면에서 줄어든 이름도 전체가 읽힘 |
| 그대로 | 행·막대 수, 팝오버 크기(380×821pt), 조회·알림·캐시 정책 |

### 0.8.2 번들이 작업 코드로 덮어써졌던 일과 정정

- **무슨 일:** #80 Mac 전환 작업 중 컴파일 확인을 위해 저장소 경로에서 `dotnet build Mac/AiBurgerClock.Mac.csproj -c Release`를 직접 실행했다. 이 명령은 `Mac/build.sh`의 실행 중 앱 보호가 없어 같은 bundle(`Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app`)을 덮어썼다. 당시 실행 중이던 0.8.2 앱 프로세스는 메모리의 기존 코드로 계속 동작했으나, **디스크의 번들은 커밋 전 작업 코드**가 됐다(번들 버전 문자열은 0.8.2 그대로). 이는 "배포 앱을 교체하지 않는다"는 지시를 어긴 것이다.
- **영향:** 0.8.2 절(54절)에 적은 번들 해시(실행 파일 `9f4bc1e8…`, DLL `b8b4b597…`)는 덮어쓴 번들과 일치하지 않았다. 덮어쓴 번들의 해시 앞부분은 실행 파일 `29ed06d1…`, DLL `93fb6ea3…`였다. 이 번들로 앱을 다시 실행했다면 작업 코드가 떴을 것이다(실행하지 않음).
- **복구하지 않고 대체:** 0.8.2를 같은 해시로 되돌리지 않고(빌드는 경로·시각 차이로 바이트 단위 재현되지 않음을 임시 사본에서 확인), 이 0.8.3 번들로 대체했다. 0.8.2 소스는 `b4d2a01`(코드)로 남아 있다.
- **재발 방지:** 저장소 경로에서 `dotnet build`를 직접 실행하지 않는다는 규칙을 [AGENTS.md](AGENTS.md) 빌드 절과 [Mac/README](Mac/README.md)의 "실행 중인 앱이 있을 때"에 추가했다. 컴파일·빌드·smoke는 임시 사본에서 `Mac/build.sh`로 하고, 실제로 쓸 앱만 저장소 경로에서 `build.sh --quit-running`으로 빌드한다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), **.NET SDK 10.0.402**, .NET macOS 워크로드 27.0.10742/10.0.100(요구 Xcode 27.1) |
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본 검증) 후 `bash Mac/build.sh --quit-running`(저장소 경로). `--allow-xcode-mismatch` 사용 안 함, 불일치 경고·E0191 없음. `artifacts/mac-build/xcode-mismatch.log`에 이번 빌드 항목이 추가되지 않음 |
| 앱 소스 | `1d3664dc841b0580c0959f7da2ffaeee928f23ca`(버전 변경 커밋, main `a42cefd` 기반) |
| 임시 사본 선검증 | 같은 커밋을 저장소 밖 임시 사본에서 옵션 없이 검증: Shared.Tests 254,543 PASS, 경고 0/오류 0, 서명 통과, `--smoke-test` 종료 코드 0, FAIL 0, 팝오버 380×821pt, 새 한도 행 smoke 12행 포함 |
| 저장소 경로 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.8.3 / 19**, 124M. 사용자 허락으로 실행 중이던 앱에 종료 요청(정상 종료) 후 빌드 |
| `--smoke-test` | 저장소 경로 번들로도 종료 코드 0, FAIL 0 |
| SHA-256 실행 파일 | `c4d615d06f9fda0ac9c04f7032919464f1ee3463db7748d2fa91919499f2ff8d` |
| SHA-256 앱 DLL | `466841be0f0cc1cd3d8f7763310df295516b705fc4b4b7815ee099ba9f46da3e` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.3 bundle로 앱을 다시 실행했다(수행함) |

### 수행하지 않은 검증
- 실제 VoiceOver 낭독, 실제 계정 화면, 시스템 큰 글자·화면 배율, 항상 표시 스크롤러 환경(55절과 같음).
- 장시간 사용·재부팅 후 자동 실행.

## 57. 주간 조기 초기화 판정 단순화(#82) Mac 확인·전환

2026-10-20 KST. 범위: **Mac 확인·전환(Mac 코드·검사·문서)**. 공통 원본은 Windows가 #82에서 바꾼 것을 그대로 쓰고 Mac이 고치지 않았다. **Mac 버전(0.8.3)과 실행 중인 앱·저장소 경로 번들은 바꾸지 않았다**(빌드·검사는 모두 저장소 밖 임시 사본). 공통 규칙은 [QUOTA_EARLY_RESET_NOTIFICATIONS](QUOTA_EARLY_RESET_NOTIFICATIONS.md)에 있고, 여기는 Mac 연결과 검증만 적는다.

### 공통 변경에서 Mac이 받는 것

| 항목 | 내용 |
|---|---|
| 판정 | 주간(10,080분)·모델 전용 주간 창만, 직전 성공의 예정 리셋이 5분 넘게 남았고 사용량이 **엄격히 감소**하면 후보. 20%p·10%·90분·리셋 변경 조건 제거, 5시간 창 제외. 회복 알림은 그대로 |
| 캐시 | 모니터가 `PreviousSuccess`(조회 전 마지막 성공)를 전달. 앱을 다시 시작한 뒤 첫 성공은 캐시와 비교, 설정 OFF→ON 뒤 첫 성공은 기준만 설정 |
| 판정 기록 | 조회마다 한 줄 `logs/quota-early-reset-decisions-v1.jsonl`(256건·128KiB, 사용률·리셋 시각·이름 없음). 호스트가 같은 줄을 `Alert`/`Excluded`와 고정 사유로 한 번 마무리 |
| 호환 | `Observe`는 `Evaluate`의 호환 wrapper로 남고 `QuotaObservation`의 새 필드는 선택. Mac 소스는 그대로 컴파일됨 |

### Mac 변경

| 항목 | 내용 |
|---|---|
| 컨트롤러 | `MacQuotaNotifications.Process`가 `Evaluate`를 호출하고 결과를 `monitor.RecordEarlyResetDecision`으로 기록(smoke는 생성자의 `recordDecision`으로 가로챔). 기존 흐름은 그대로: `Succeeded` 콜백은 종료 확인 + 큐 + `BeginInvokeOnMainThread`만 하고, 조회·Stop을 동기 대기하지 않음 |
| 기록 사유 | 판정 결과(엔진의 고정 사유), 종료·콜백 중 종료 = `HostUnavailable`, 큐에 있는 동안 설정이 바뀜 = `SettingChangedBeforeEvaluation`, `Detach`로 버려진 대기 응답 = `HostUnavailable`. 모니터가 호스트 없이 끝난 응답도 `HostUnavailable` |
| 그대로 | 배너·메뉴명·저장 피드백·독립 설정·회복과 한 배너 합침·대기열·6.5초 간격·최근 상세 1건·VoiceOver·막대/행/팝오버 높이. 메뉴 설명 한 줄만 공통 `MenuDetail`의 새 문구 |
| README | 조기 초기화 알림 설명(알리는 때·한계)과 판정 기록 안내를 새 규칙으로 갱신. 규칙 변화는 이 변경을 포함해 빌드한 앱부터 적용된다고 명시 |

### smoke 변경 (모두 합성 데이터·가짜 시계)

- **엔진(59개)**: 주간 fixture로 교체. 60→5, 17→0(4일 넘게 남음), 10.1%, 1%p 감소, 같은 리셋 시각, 30초 리셋 변경, 간격 제한 없음(91분·30시간)이 모두 후보. 사용량 같음·증가·0%→0%, 이전 리셋 5분 이내(5.1분은 후보), 이미 지난 예정 리셋, 5시간 창, 창 길이·구성 변경, 연속성 ID 변경, 중복 순번, OFF는 제외. 고정 사유(`Alert`·`UsageNotDecreased`·`NotBeforeScheduledReset`·`WindowSetChanged`·`NoWeeklyWindow`·`ContinuityChanged`·`DuplicateObservation`·`NoPreviousSuccess`·`Disabled`)를 확인. 캐시 17%→첫 성공 0%는 후보, 토글 뒤 같은 입력·다른 연속성 캐시·0%→0%는 제외. 실제 `AccountQuotaMonitor`가 `PreviousSuccess`와 세대를 전달하는지와 실패 뒤 연속성 단절 확인.
- **컨트롤러**: 주간 1%p 감소(리셋 그대로)와 5시간 창 제외, 회복 5시간·실패 뒤 회복, 한 배너 합침(다른 창은 5시간 fixture), 대기 배너 폐기에서 90분 만료를 **제거**(91분 뒤에도 사실이면 표시)하고 이전 예정 리셋 경과·사용량 재상승 폐기를 추가, 재시작 캐시 vs 토글, 결정 사유 기록(OFF=`Disabled`, 첫 성공=`NoPreviousSuccess`, 알림=`Alert/Alert`, 같은 값=`UsageNotDecreased`, 종료·토글·`Detach` 사유).
- **결정 기록 통합**: 실제 모니터(임시 SQLite, 가짜 시계)와 Mac 컨트롤러로 5번 조회 → 행 5개가 `NoPreviousSuccess`/`Alert`/`UsageNotDecreased`/`ReadFailed`/`ContinuityChanged`로 한 번씩 마무리되고, 필드는 9개 고정, 사용률·시각·창 이름·임시 파일 없음, 배너는 알림 행 하나에 한 건.
- **폴링 진단 smoke**: `logs` 폴더에 예약 진단 파일과 새 판정 기록 파일만 허용(임시 파일이 남지 않았는지는 그대로 확인). 새 파일이 생기며 기존 검사가 실패하던 것을 고쳤다.

### 검증 (이 Mac, 옵션 없는 빌드, 임시 사본, 소스 `fca97e12c780dfd41724762845482e90fdf43bab`)

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), .NET SDK 10.0.402, .NET macOS 워크로드 27.0.10742(요구 Xcode 27.1). `--allow-xcode-mismatch` 사용 안 함 |
| Shared.Tests | `PASS ALL SHARED: 255,041 assertions` |
| `Mac/build.sh` | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | PASS / 종료 코드 0, FAIL 0, 팝오버 380×821pt 그대로, 한도 행 이름/값·Gemini 모델·회복 시나리오 포함 |
| **symlink fixture** | **실제로 실행됨(SKIP 아님).** 이 Mac의 임시 폴더(`$TMPDIR`)에서 링크 생성이 가능했고 공통 검사 출력에 `SKIP` 줄이 0개였다. 실제 링크로 기존 기록의 append·update 거부와 대상 파일 불변까지 검증됨(NTFS reparse가 아니라 macOS symlink 기준) |
| 변이 검사 | 판정 기록 호출 제거, 사용량 조건을 20%p로 되돌림, 설정 변경 사유 기록 제거 → 각각 smoke가 종료 코드 1로 실패 |
| 실행 중인 앱 | 0.8.3 번들·실행 파일 해시(56절 기록, `c4d615d0…`)와 저장소 경로 번들은 변경 없음 |

### 수행하지 않은 검증
- 실제 계정 응답, 실제 OS 배너·집중 모드, 실제 VoiceOver 낭독, 장시간 사용·절전 복귀·재시작 공백(캐시 비교는 합성 캐시로만).
- 사용량 감소가 서버 보정인지 실제 초기화인지 구분하는 것은 공통 PR의 설명대로 이번 규칙으로 판별할 수 없다.
- Mac 앱에 반영하지 않았다(새 빌드·배포 없음). 규칙 변화는 다음 Mac 빌드부터 적용된다.

### 후속: 종료 중 늦은 성공 콜백의 판정 기록 보존 (리뷰 P2, `72e4921`)

- **문제:** `AccountQuotaMonitor`가 `Succeeded` 호출 목록을 이미 복사한 뒤 `Detach()`가 구독을 해제하고 `monitor`를 비우면, 늦게 실행된 `OnSucceeded`의 `HostUnavailable` 기록이 대상 없이 사라졌다. 콜백은 정상 반환하므로 공통 모니터의 대체 기록도 실행되지 않아 그 조회의 행이 `NotEvaluated`로 남을 수 있었다.
- **수정(Mac 파일만):** 구독마다 응답을 만든 모니터를 보관하는 `Subscription`을 두고, 큐 항목(`Handoff`)이 자기 구독을 가진다. 콜백·큐 항목·`Detach`는 현재 모니터가 아니라 **그 응답의 구독**으로 행을 `Excluded/HostUnavailable`로 마감한다. 활성 구독 확인(`Detach`는 구독 종료 표시를 먼저 하고 큐를 비움)과 enqueue 사이의 틈은 항목을 한 번만 처리하는 `TryClaim`과 enqueue 뒤 재확인으로 막았다. 엔진은 계속 메인 스레드에서만 쓰이고, 기록·`post`·종료를 기다리는 동안 hand-off lock을 잡지 않는다(lock 없음).
- **구독 수명 구분:** 다른 모니터로 다시 붙이거나 같은 모니터에 다시 붙여도 옛 구독의 늦은 응답은 평가·알림·큐 적재 없이 닫히기만 하며 새 구독과 섞이지 않는다. 같은 모니터의 새 응답은 모니터가 주는 `PreviousSuccess`(공통 규칙)로 한 번 비교되고, 그 알림은 새 응답의 것이다.
- **회귀 smoke(실제 임시 모니터·logger):** 컨트롤러보다 먼저 등록한 핸들러로 조회를 붙잡아 호출 목록을 복사시킨 뒤 `Detach()`하고 풀어, (1) 원래 파일의 행이 `NotEvaluated`가 아니라 `HostUnavailable`로 마감되는지, (2) 다른 모니터 재연결 때 옛 로그만 닫히고 새 로그가 비어 있는지, (3) 같은 모니터 재연결 때 옛 응답이 알림 없이 닫히는지, (4) 정상 경로가 그대로 한 번씩 평가·기록하는지 확인한다. 옛 동작(현재 모니터로 기록)을 되살리면 (1)이 `NotEvaluated`로 실패하고, 구독 확인을 모두 빼면 평가가 일어나 실패한다.

## 58. 0.8.4 정리

2026-10-20 KST. 범위: **Mac만 변경**(버전·문서). 공통 원본·Windows 파일·앱 코드는 이 PR에서 바꾸지 않았다(main `b45e221`과 코드 동일). [57절](#57-주간-조기-초기화-판정-단순화82-mac-확인전환)에서 확인·전환한 #82를 실제 앱에 반영한다. Windows는 #82를 아직 배포하지 않았으므로(Windows 2.8.0 유지) 이 규칙은 Mac 앱에 먼저 적용된다.

### 0.8.3 이후 변경 (#82)

| 항목 | 내용 |
|---|---|
| 규칙 | 주간(10,080분)·모델 전용 주간 창에서, 직전 성공의 예정 리셋이 5분 넘게 남았는데 원본 사용량이 **엄격히 감소**하면 조기 초기화 후보. 20%p·10%·90분·리셋 변경 조건은 없어졌고 5시간 창은 제외. 회복 알림은 그대로. 알림 문구·메뉴 이름·기본 꺼짐·독립 설정은 그대로이고 메뉴 설명 한 줄만 새 규칙 |
| 캐시 비교 | 모니터가 조회 전 마지막 성공(`PreviousSuccess`)을 전달해, 앱을 다시 시작한 뒤 첫 성공도 저장된 마지막 성공과 비교한다. 설정 OFF→ON 뒤 첫 성공은 기준만 설정 |
| 판정 기록 | 조회마다 한 줄 `logs/quota-early-reset-decisions-v1.jsonl`(256건·128KiB, 사용률·리셋 시각·창 이름 없음). Mac 컨트롤러가 `Evaluate` 결과를 `Alert`/`Excluded`와 고정 사유로 한 번 마무리 |
| 늦은 종료 콜백 | 모니터가 호출 목록을 복사한 뒤 `Detach`가 일어나도 그 응답의 구독(모니터)으로 행을 `HostUnavailable`로 닫는다(평가·알림 없음). 다른 모니터·같은 모니터 재연결에서도 섞이지 않음 |
| 공통 후속 | 모니터의 시계 예외 시 provider gate 반환, 검사 경쟁 조건 수정(Windows 담당) |
| 이 이전 동작의 원인 | 이전 규칙에서는 사용량이 20%p 미만으로 줄어든 주간 초기화가 알림 대상이 아니었다. 이 변경으로 그런 초기화도 알림 대상이 된다 |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), **.NET SDK 10.0.402**, .NET macOS 워크로드 27.0.10742/10.0.100(요구 Xcode 27.1) |
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본) 후 `bash Mac/build.sh --quit-running`(저장소 경로). `--allow-xcode-mismatch` 사용 안 함, 불일치 경고·E0191 없음 |
| 앱 소스 | `7d202d0fabfa873044eb05793ae90f0261bda706`(버전 변경 커밋, main `b45e221` 기반) |
| 임시 사본 선검증 | 같은 커밋: Shared.Tests 255,062 PASS, 경고 0/오류 0, 서명 통과, `--smoke-test` 종료 코드 0, FAIL 0, 팝오버 380×821pt, 엔진 59개·결정 기록 통합·늦은 콜백 회귀 시나리오 포함. #82의 Shared.Tests 22회 반복·smoke 3회 결과는 #82 코멘트 |
| 저장소 경로 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.8.4 / 20**, 124M. 사용자 허락으로 실행 중이던 0.8.3 앱에 종료 요청(정상 종료) 후 빌드 |
| `--smoke-test` | 저장소 경로 번들로도 종료 코드 0, FAIL 0 |
| SHA-256 실행 파일 | `a4c40bfc7517dbfdfa2dee12f398aa28de01c7724e44ab705444d474ebd3457c` |
| SHA-256 앱 DLL | `9bc926aae5bac37fefa300a5989ea8a43a7806f96e76fe3dc1a1ea1c0cc0e729` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.4 bundle로 앱을 다시 실행했다(수행함). 실제 데이터 폴더에 판정 기록 파일이 생기고 첫 조회 3건이 저장된 캐시와 비교돼 각각 `Excluded/UsageNotDecreased`로 기록됐다(필드는 9개 고정, 값 없음) |

### 수행하지 않은 검증
- 실제 OS 배너·집중 모드, 실제 VoiceOver 낭독, 실제 계정에서 새 규칙으로 조기 초기화 알림이 뜨는 것(합성 응답만).
- 사용량 감소가 서버 보정인지 실제 초기화인지의 구별은 이 규칙으로 불가(공통 PR 설명).
- 장시간 사용·절전 복귀 공백.

## 59. 알림 모양: 메뉴바 아이콘 그림과 Level 배지

2026-10-22 KST. 범위: **Mac 파일만**(`Mac/`). 공통 원본·Windows 파일은 바꾸지 않았고, 알림 문구·조건·간격·설정과 앱 버전(0.8.4 / 20)도 그대로다. 버전은 병합 뒤 별도 PR(0.8.5 / build 21)에서 올린다. 저장소 경로 빌드와 실행 중인 앱 교체는 하지 않았다.

### 문제와 결정

Mac 알림은 종류와 관계없이 앱 번들 아이콘(초록 "F")만 보여, HOLD·BURGER TIME 알림도 정상 상태처럼 보였다. 알림 왼쪽의 앱 아이콘은 알림마다 바꿀 수 없으므로(알림 내용에 그 속성이 없음), 오른쪽 첨부 그림으로 상태를 보이고 앱 아이콘은 중립으로 바꾼다. 사용자 승인 결정: Info/Warning은 그림 모서리 배지, 한도 알림은 파란 ↻ 하나, 앱 아이콘은 같은 PR의 별도 커밋, 버전은 병합 뒤 별도 PR.

| 알림 종류 | 첨부 그림 | 배지(Windows `ToolTipIcon` 기준) | threadIdentifier |
|---|---|---|---|
| 시간표 전환 → FULL THROTTLE | 그 시점 메뉴바 아이콘 | Info | `aiburgerclock.status` |
| 시간표 전환 → BURGER TIME | 메뉴바 아이콘 | Warning | `aiburgerclock.status` |
| Provider 정상화 | 메뉴바 아이콘 | Info | `aiburgerclock.status` |
| Provider HOLD·STOP | 메뉴바 아이콘 | Warning | `aiburgerclock.status` |
| 공휴일 설정 알림 | 메뉴바 아이콘 | Info | `aiburgerclock.status` |
| 한도 회복·조기 초기화 | 파란 ↻ 원(상태 색과 다름) | Info | `aiburgerclock.quota` |

- **메뉴바와 일치:** `ApplyTick`의 `result.Appearance`를 메뉴바 이미지와 알림 그림의 단일 원본으로 쓴다. 틱 밖의 알림(공휴일)은 직전 틱이 저장한 값을 쓰고, 첫 틱 전에는 그림 없이 보낸다. 그림은 `MacStatusIcon.Draw`(메뉴바와 같은 코드)를 6픽셀/포인트로 키워 그려, 메뉴바 아이콘 검사와 같은 스케일에서 1×1 칸 평균색이 ±0.03 안에서 같다.
- **PNG 색:** 장치 RGB 비트맵에 그린 뒤 sRGB로 변환해 저장한다(태그 없는 PNG는 다른 감마로 읽힌다). 라이트·다크는 보내는 시점의 시스템 화면 모드를 따른다. 이미 보낸 알림은 모드를 바꿔도 그림이 바뀌지 않는다.
- **임시 파일:** 앱 캐시 폴더 `notification-images/`에 알림마다 한 파일을 쓰고 접수 직후 지운다. 앱 시작 때 폴더를 비우고 20개를 넘으면 오래된 것부터 지운다.
- **첨부 실패:** 그림 생성·파일 쓰기·첨부 생성이 실패하거나 시스템이 첨부 때문에 요청을 거부하면 같은 알림을 그림 없이 한 번만 다시 보낸다(같은 식별자). 그림 없는 알림도 거부되면 지금처럼 피드백 문구 한 번만 표시한다.
- **앱 아이콘:** `Mac/tools/make-app-icon.swift`로 석탄색 바탕 + 흰 시계(바늘 10:10, 글자 없음)로 다시 생성했다. Windows는 `ApplicationIcon`이 없고 트레이 아이콘만 상태 색 원+F/B를 그리므로, 색은 상태에만 쓰는 규칙이 두 OS에서 같다.

### 바뀐 파일

| 구분 | 파일 |
|---|---|
| 수정 | `Mac/MacApplication.cs`, `Mac/MacServices.cs`, `Mac/MacStatusIcon.cs`, `Mac/tools/make-app-icon.swift`, `Mac/Assets.xcassets/AppIcon.appiconset/*`(10개), `Mac/README.md` |
| 신규 | `Mac/MacNotificationImages.cs`, `Mac/MacNotificationImageSmoke.cs`, `docs/reviews/mac-notification-images-20261022/notification-pictures.png`(합성 예시) |
| 문서 | `CODE_GUIDE.md`(Mac 파일 수 14에서 16), 이 절 |

### 이 Mac에서 수행한 검증(임시 사본에서만)

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), .NET SDK 10.0.402, macOS 워크로드 27.0.10742(최신과 같음) |
| 빌드 방식 | `git` 작업 트리를 임시 사본(rsync)으로 옮겨 **옵션 없이** `bash Mac/build.sh`. 저장소 경로에서 `dotnet build`·`build.sh`는 실행하지 않음 |
| Shared.Tests | 255,062건 PASS(공통 코드 변경 없음) |
| 빌드 | 경고 0 / 오류 0, 서명 통과 |
| `--smoke-test` | 종료 코드 0, FAIL 0. 새 시나리오: 종류→배지·thread 표(Windows 규칙을 코드로 고정), 모든 시간표·attention·라이트/다크의 그림이 메뉴바 아이콘과 일치(칸 평균색 ±0.03), 배지 색, 파란 ↻의 대비 4.5:1 이상과 상태 색과의 거리, 가짜 전송 9건(첨부·thread·그림 없는 대체·재시도·실패 보고 1회), 임시 파일 삭제·개수 상한·시작 시 비우기, `StatusTicker` 틱마다 알림 그림의 appearance = 메뉴바 appearance(HOLD→정상화→BURGER TIME) |
| 변이 검사 | 일부러 깨뜨린 5가지(알림에 이전 appearance 사용, 정상화를 Warning으로, 재시도 제거, 임시 파일 미삭제, 한도 알림 thread 변경)를 모두 smoke가 잡았다(임시 사본에서만) |
| main 병합 뒤 재확인(#87 방식) | 이 PR에 `main`(#87: smoke가 앱을 활성화하지 않음, 전체 화면 가드)을 merge한 `ed9b4f1`에서 임시 사본 빌드(경고 0 / 오류 0, Shared.Tests 255,062건 PASS) 후 smoke **1회**. 전체 화면 RDP(Windows App, 디스플레이 2)가 떠 있는 상태에서 실행해 종료 코드 0, 가드가 `Windows App … display 2`를 감지해 `SKIP: 6 screen checks …`와 `PASS with 6 screen checks SKIPPED (not verified)`를 출력했다. 알림 그림 검사와 틱별 appearance 일치 검사는 창을 열지 않는 검사라 건너뛰지 않고 통과했다. 맨 앞 앱은 실행 전후 Windows App 그대로였고 사용자 확인: 화면 이상 없음 |
| 전체 화면 앱 없이 최종 확인 | 같은 방식으로 #85 HEAD `21b9893`을 임시 사본에서 빌드(경고 0 / 오류 0, Shared.Tests 255,062건 PASS)하고, 전체 화면 앱이 없음을 확인한 뒤 smoke **1회**: 종료 코드 0, SKIP 없이 `PASS`. 팝오버 열기·닫기·다시 열기와 통계 창 표시·닫기·다시 열기 6건을 포함해 전체 통과했고, 앱을 활성화하지 않고 열었다(`popover opens without activating the app`). 알림 그림·배지·thread·임시 파일·첨부 실패 대체 검사도 통과. 사용자 확인: 화면 이상 없음 |

### 수행하지 않은 검증
- 실제 배너에서의 모양(배지 크기·어두운 화면 가독성), 알림 센터의 묶음 표시, 집중 모드.
- 시스템이 접수한 뒤 첨부 파일을 옮기는지 복사하는지(앱은 어느 쪽이든 접수 직후 자기 파일을 지움).
- 새 앱 아이콘이 알림 센터·Finder에 바로 반영되는지(아이콘 캐시).
- 저장소 경로 빌드와 실행 중인 앱의 교체(이 PR은 하지 않음). 0.8.5 / build 21 버전 PR 때 빌드하고 해시를 기록한다.

## 60. smoke가 포커스를 가져가지 않게 하기

2026-10-22 KST. 범위: **Mac 파일만**(`Mac/`)과 규칙 문서(AGENTS.md). 공통 원본·Windows 파일·앱 버전(0.8.4 / 20)은 바꾸지 않았다. 저장소 경로 빌드와 실행 중인 앱 교체는 하지 않았다. 배경: [39절](#39-메뉴바-강제-표시-증상-원인-미확정-재부팅-후-해소)의 2026-10-22 재발.

| 항목 | 내용 |
|---|---|
| 활성화 제거(smoke만) | 팝오버의 `ActivateIgnoringOtherApps`·`MakeKeyWindow`, 통계 창의 `Activate`·`MakeKeyAndOrderFront`를 `smoke`일 때 건너뛴다(통계 창은 `OrderFront`만). 실제 앱의 아이콘 클릭 동작은 코드 경로가 그대로다 |
| 전체 화면 가드 | `Mac/MacScreenGuard.cs`: 화면에 보이는 다른 앱의 layer 0 창이 한 디스플레이를 덮으면(창 이름·크기만 읽음, 캡처 없음) 창을 여는 검사 6건을 건너뛰고 `SKIP:` 줄과 `PASS with N screen checks SKIPPED (not verified)`로 표시한다. 종료 코드는 0 |
| 건너뛰어도 하는 검사 | 팝오버 레이아웃(창 없이 내용 보기에 팝오버 크기를 주어 계산)과 통계 창 내용·문구. 나머지 smoke 전체 |
| 시험용 | `AIBURGERCLOCK_SMOKE_SCREEN=skip`으로 가드를 강제해 건너뛰는 경로를 전체 화면 앱 없이 시험 |
| 규칙 | AGENTS.md 빌드 절: smoke는 한 작업에 마지막 확인 1~2회, 반복 디버깅은 앱을 띄우지 않는 검사로 |

### 이 Mac에서 수행한 검증(임시 사본에서만)

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1, .NET SDK 10.0.402, macOS 워크로드 27.0.10742(최신과 같음), 옵션 없이 `bash Mac/build.sh` |
| 빌드 | Shared.Tests 255,062건 PASS, 경고 0 / 오류 0 |
| 가드 기하 | 전체 화면 RDP가 떠 있는 상태에서 같은 계산의 읽기 전용 스크립트가 해당 창을 "디스플레이 2"로 잡았고, 전체 화면 앱을 내린 뒤에는 "없음"이었다. 앱 안의 가드(`MacScreenGuard`) 자체는 전체 화면 앱이 떠 있는 상태로 실행해 보지 않았다 |
| smoke 1(전체 화면 앱 없음, 일반) | 종료 코드 0, `PASS`, SKIP 없음. 활성화 없이 팝오버·통계 창 검사 통과. 사용자 확인: 화면 이상 없음 |
| smoke 2(`AIBURGERCLOCK_SMOKE_SCREEN=skip`) | 종료 코드 0, `SKIP: 6 screen checks …`와 `PASS with 6 screen checks SKIPPED (not verified)`. 창을 열지 않고 나머지 검사 통과. 사용자 확인: 화면 이상 없음 |
| 실행 횟수 | 앱을 띄우는 smoke는 위 2번. 개발 중 반복 실행은 없었다 |

### 수행하지 않은 검증
- 전체 화면 앱이 실제로 떠 있을 때 앱 안의 가드가 감지해 건너뛰는 실행(사용자 환경에서 창을 열지 않는 안전한 경로이지만 이번에는 실행하지 않음).
- 메뉴바가 남는 고착이 이 변경으로 없어졌는지는 확인할 수 없다(고착 자체를 재현하지 못함). 호출을 줄인 변경이다.
- 실제 앱에서 아이콘 클릭 시 활성화·키보드 동작은 코드가 그대로라 다시 확인하지 않았다.
- 알림 모양 PR(#85)도 같은 파일 끝에 절(59)을 추가해, 병합 순서에 따라 이 절과 작은 충돌이 날 수 있다.

## 61. 0.8.5 정리

2026-10-22 KST. 범위: **Mac만 변경**(버전·문서). 이 PR은 앱 코드를 바꾸지 않고 `Mac/AiBurgerClock.Mac.csproj`의 버전(0.8.5 / 0.8.5.0 / 0.8.5.0, build 21)과 문서만 바꾼다. 공통 원본·Windows 파일은 0.8.4 이후 바뀌지 않았다(main `c700e58`·`0914427` 기준 코드는 #85·#87의 Mac 파일뿐).

### 0.8.4 이후 변경

| PR | 내용 | 기록 |
|---|---|---|
| #85 | 알림에 그 시점의 메뉴바 아이콘 그림과 Info/Warning 배지를 첨부, 시간표·상태 알림과 한도 알림을 threadIdentifier로 분리, 한도 알림은 파란 ↻ 그림, 중립 앱 아이콘(글자·상태 색 없음). 알림 문구·조건·간격·설정은 그대로 | [59절](#59-알림-모양-메뉴바-아이콘-그림과-level-배지) |
| #87 | 개발용 `--smoke-test`가 앱을 활성화하거나 키 포커스를 가져가지 않고, 전체 화면 앱이 디스플레이를 덮으면 창을 여는 검사 6건을 SKIP으로 표시. 실제 앱의 아이콘 클릭 동작은 그대로 | [39절](#39-메뉴바-강제-표시-증상-원인-미확정-재부팅-후-해소), [60절](#60-smoke가-포커스를-가져가지-않게-하기) |

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), **.NET SDK 10.0.402**, .NET macOS 워크로드 27.0.10742/10.0.100(최신과 같음) |
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본) 후 `bash Mac/build.sh --quit-running`(저장소 경로, 사용자 허락). `--allow-xcode-mismatch` 사용 안 함 |
| 앱 소스 | `3ec41cb8fcbb7942c5ec2c77e875f49e97135f61`(버전 변경 커밋, main `0914427` 기반) |
| 임시 사본 선검증 | 같은 소스: Shared.Tests 255,062 PASS, 경고 0 / 오류 0, 번들 0.8.5 / 21. 전체 화면 앱이 없는 상태에서 `--smoke-test` **1회**: 종료 코드 0, SKIP 없이 `PASS`(팝오버·통계 창 6건 포함) |
| 저장소 경로 빌드 | 경고 0 / 오류 0, Shared.Tests 255,062 PASS, `codesign --verify --deep --strict` 통과, bundle **0.8.5 / 21**, 125M. 사용자 허락으로 실행 중이던 0.8.4 앱(PID 41185)에 종료 요청(정상 종료) 후 빌드. 이 경로 번들로는 smoke를 따로 실행하지 않았다(앱을 띄우는 smoke는 임시 사본 1회) |
| SHA-256 실행 파일 | `588d722eea6a6fb6c797f386c824b6885ce74a2398aef042e320e5efb303f022` |
| SHA-256 앱 DLL | `5b1e0dd75bd69630f425c9b270d9933c9218dfddf914c2ee4f9790af9ce131cb` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.5 bundle로 앱을 다시 실행했다(PID 51445). 실제 데이터 폴더·DB·판정 기록 파일은 그대로 이어서 사용 중이다 |

### 수행하지 않은 검증
- 실제 알림 배너에서의 모양(배지 크기·어두운 화면 가독성), 알림 센터의 묶음 표시, 새 앱 아이콘의 알림 센터·Finder 반영(아이콘 캐시): 사용자가 실제 알림으로 확인할 항목.
- 시스템이 접수한 뒤 첨부 파일을 옮기는지 복사하는지.
- 전체 화면 앱이 떠 있는 상태에서 smoke 가드가 SKIP으로 건너뛰는 동작은 #85 병합 후 확인에서 검증했고(59절), 메뉴바 고착이 없어졌는지는 재현하지 못해 확인할 수 없다.
- 장시간 사용·절전 복귀 공백.

## 62. 전체 코드 리뷰의 Mac 항목 5건 수정

2026-10-22 KST. 범위: **Mac 파일·문서만**(공통 원본·Windows 파일·앱 버전 0.8.5 / 21은 바꾸지 않음). 다른 세션의 정적 분석(main `ae7d707` 기준)에서 나온 Mac 항목 5건을 항목마다 **합성 검사로 실패를 먼저 재현한 뒤** 고쳤다. 5건 모두 재현됐고 지적은 맞았다. 이 변경이 담긴 앱은 아직 빌드·배포하지 않았다(저장소 경로 빌드·앱 교체 없음).

| 항목 | 재현 | 수정 |
|---|---|---|
| **MAC-01** 알림 권한을 시작 때만 읽음 | 합성 검사(`MacNotificationPermissionSmoke`)에서 거부 → 시스템 설정에서 허용 → 다음 알림이 `Show()`에서 계속 버려짐(수정 전 로직으로 FAIL: `after allowing in System Settings the notification was still dropped until restart`) | 판정을 AppKit 없는 `MacNotificationPermission`으로 분리. 꺼져 있으면 **보내기 전에 `GetNotificationSettings`로 다시 읽고** 허용이면 그 알림을 보낸다. 앱이 다시 활성화될 때(`DidBecomeActive`)도 읽어 `Denied` 상태를 갱신하고, 켜 둔 권한이 꺼진 것을 발견하면 안내를 한 번만 한다. 아직 결정 전(`NotDetermined`)은 거부로 보지 않는다 |
| **BUILD-04** 요구 Xcode를 디스크의 가장 높은 SDK 팩으로 판단 | 가짜 DOTNET_ROOT(팩 두 개: 27.1을 요구하는 낮은 버전·27.5를 요구하는 높은 버전)와 프로젝트 평가 값 27.1을 흉내 낸 가짜 `dotnet`으로 수정 전 `build.sh`가 `27.5`를 돌려줌 | `dotnet msbuild AiBurgerClock.Mac.csproj -getProperty:RecommendedXcodeVersion -restore:false`(평가만, 빌드·복원 없음)의 값을 쓴다. 평가 실패·형식 오류는 값 없음(기존 "unknown" 처리) |
| **BUILD-03** 빌드 중 시작된 앱을 덮어쓸 수 있음 | 수정 전 `build.sh`에는 Shared.Tests와 컴파일 사이에 실행 중 앱 확인이 없음(순서 검사 FAIL, 239→240줄) | 실행 중 앱 확인을 `task_ensure_app_not_running` 함수로 만들어 처음과 `dotnet build` 직전, 두 번 호출한다. 기존 확인·종료 요청 흐름은 그대로 |
| **BUILD-06** 버전 안내가 두 필드만 | Mac/README의 안내문에 `Version`·`ApplicationVersion`만 있음(AGENTS.md는 네 필드) | `Version`·`AssemblyVersion`·`FileVersion`·`ApplicationVersion` 네 필드를 안내 |
| **TEST-05** "40초 drift"가 실제로는 100초 간격 | smoke 항목에 연속 리셋 간격 검사를 더하자 `100 s`로 FAIL(조회 시계가 매번 60초 전진하는데 기준 리셋을 루프 안에서 `T()`로 다시 잡았음) | 기준 리셋을 루프 밖에 고정. 실제 40초 간격에서 앵커 15개 유지(이전과 같은 값), 범위 8~64 안 |

### 바뀐 파일

`Mac/MacNotificationPermission.cs`·`Mac/MacNotificationPermissionSmoke.cs`(신규), `Mac/MacServices.cs`, `Mac/MacApplication.cs`(smoke에 합성 검사 연결), `Mac/MacPollingDiagnosticSmoke.cs`, `Mac/build.sh`, `Mac/tools/check-build-script.sh`(신규, 빌드·앱 없이 BUILD-03·04를 가짜 `dotnet`·가짜 실행 파일로 확인), `Mac/README.md`, `CODE_GUIDE.md`, 이 절.

### 이 Mac에서 수행한 검증(임시 사본에서만)

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), .NET SDK 10.0.402, macOS 워크로드 27.0.10742(최신과 같음) |
| 앱을 띄우지 않는 검사 | 임시 .NET 콘솔 하네스(공통 원본 + 위 두 Mac smoke 파일만 컴파일, 임시 폴더)로 조회 진단 검사와 알림 권한 합성 검사를 **수정 전 FAIL → 수정 후 PASS**로 반복 확인(40초 drift 앵커 15개, 반복 3회 동일). `bash Mac/tools/check-build-script.sh`: 수정 전 `build.sh`로 6건 FAIL, 수정 후 ALL PASS |
| 빌드 | `bash Mac/build.sh --allow-xcode-mismatch`(옵션이 필요하지 않다는 알림이 나와 새 Xcode 조회를 실제로 통과함, Shared.Tests 255,062건 PASS, 경고 0 / 오류 0). 앞서 같은 소스의 옵션 없는 빌드도 같은 결과 |
| `--smoke-test` | **1회**, 종료 코드 0. 실행 때 전체 화면 RDP(Windows App, 디스플레이 2)가 떠 있어 가드가 창을 여는 6건을 SKIP하고 `PASS with 6 screen checks SKIPPED (not verified)`로 끝남. 알림 권한 합성 검사 6개 시나리오와 조회 진단(40초 drift 포함)은 통과. 6건은 이 PR이 바꾸지 않은 코드 경로(59·60절에서 전체 통과 기록) |

### 수행하지 않은 검증
- 실제 알림 센터에서 거부 → 시스템 설정 허용 → 알림이 오는지, 앱을 다시 활성화했을 때의 안내(`GetNotificationSettings`·`DidBecomeActive` 연결)는 합성 검사 밖이라 직접 확인하지 않았다. 새 앱을 빌드한 뒤 사용자 확인이 필요하다.
- `build.sh`의 실제 `--quit-running`·재확인 흐름 전체(검사는 함수 단위와 줄 순서)와 사용자 환경에서의 `-getProperty` 평가는 임시 사본 빌드에서 한 번씩만 통과를 확인했다.
- 6건의 창 smoke는 이번 실행에서 SKIP이다(전체 화면 앱 위).
- 저장소 경로 빌드·앱 교체는 하지 않았다. 앱 버전은 올리지 않았다.

## 63. 공통 리뷰 수정(#91)의 Mac 확인·WIN-07 Mac 전환

2026-10-22 KST. 범위: **Mac 파일·문서만**(공통 원본·Windows 파일·앱 버전은 바꾸지 않음). 대상: Draft PR #91(`codex/shared-review-regressions`)의 공통 변경(CORE-01·02·04, WIN-07 공통 `QuotaPanelModel.LayoutKey`, TEST-02·03). 같은 브랜치에 Mac 커밋을 더했다(#90 병합 main을 먼저 merge). 저장소 경로 번들·실행 중인 앱은 건드리지 않았다.

### WIN-07의 Mac 전환

| 항목 | 내용 |
|---|---|
| 재현(수정 전) | `MacQuotaLayoutKeySmoke`(합성 ID, 패널을 만들되 **보이지 않고 활성화도 없음**)를 수정 전 `MacStatusPanel.UpdateQuotas`로 실행하면 Codex 두 행 `a:primary`·`b:primary` → 한 행 `a:primary,b:primary`에서 `KeyNotFoundException`(Windows와 같은 증상). 키가 같아 박스를 다시 만들지 않고 낡은 행에 새 ID를 찾았다. 같은 검사의 다른 시나리오도 수정 전 로직으로 각각 실패를 확인했다: 두 박스 ↔ 구분자가 든 ID 한 박스(`KeyNotFoundException`), 대기 박스(자리표시 행) ↔ 창 없는 조회(낡은 행이 남음) |
| 수정 | `UpdateQuotas`가 `QuotaPanelModel.Sections(...)` 결과로 `QuotaPanelModel.LayoutKey(sections)`를 키로 쓴다(기존 쉼표·`|` join 제거). controls 재구성·텍스트 갱신·VoiceOver·스크롤 흐름은 그대로 |
| 수정 후 | 17번의 갱신(쉼표·구분자·Unicode ID, 두 행↔한 행, 두 박스↔한 박스, 대기↔창 없음, 순서 바꿈)에서 예외 없이 패널의 박스 수·행 ID가 모델과 같다. 값·문구만 바뀔 때 박스 뷰가 그대로(재구성 없음) |

### 이 Mac에서 수행한 검증(임시 사본에서만)

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), .NET SDK 10.0.402, macOS 워크로드 27.0.10742(최신과 같음), 옵션 없이 `bash Mac/build.sh` |
| Shared.Tests | **255,197건 PASS, 20회 반복 모두 PASS·실패 0**(약 11초씩). 이 스위트에 service monitor 139건·quota 레이아웃 키 49건이 포함된다. 출력에 SKIP 표기는 없었다 |
| 빌드 | 경고 0 / 오류 0 |
| `--smoke-test` | **1회**, 전체 화면 앱 없음 확인 뒤 실행: 종료 코드 0, SKIP 없이 `PASS`(팝오버·통계 창 6건 포함 전체). 새 `quota layout key` 시나리오 17갱신 포함. 사용자 확인: 화면 이상 없음 |

### 수행하지 않은 검증
- CORE-01·02(Provider 상태 판정)·CORE-04(임시 SQLite 배타 잠금 복구)·TEST-02·03(monitor 검사)은 공통 검사로 Mac에서도 통과했고, 별도 Mac UI 검사는 없다.
- 실제 계정·운영 DB·실제 장애 공지, 저장소 경로 번들 실행·팝오버의 실제 한도 화면(합성 검사만), 장시간 운영.

## 64. 0.8.6 정리

2026-10-22 KST. 범위: **Mac만 변경**(버전·문서). 이 PR은 앱 코드를 바꾸지 않고 `Mac/AiBurgerClock.Mac.csproj`의 버전(0.8.6 / 0.8.6.0 / 0.8.6.0, build 22)과 문서만 바꾼다. 0.8.5 이후 병합된 #90·#91의 Mac·공통 변경이 이 빌드에 처음 담긴다.

### 0.8.5 이후 변경

| PR | 내용 | 기록 |
|---|---|---|
| #90 | MAC-01 알림 권한을 보내기 직전과 앱 활성화 때 다시 읽음(거부 → 시스템 설정 허용 후 재시작 없이 알림), BUILD-03·04·06(`build.sh`·README), TEST-05(40초 간격 검사) | [62절](#62-전체-코드-리뷰의-mac-항목-5건-수정) |
| #91 | Mac: 한도 상자 재구성 키를 공통 `QuotaPanelModel.LayoutKey`로 전환(WIN-07). 공통(앱에 포함): CORE-01·02 Provider 상태 판정, CORE-04 사용 기록 DB 잠금 복구 | [63절](#63-공통-리뷰-수정91의-mac-확인win-07-mac-전환) |

알림 문구·조건·간격·설정, 화면·메뉴 구성, 조회 정책, 캐시 형식은 바뀌지 않았다.

### 이 Mac에서 수행한 검증

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.1(27A9275), **.NET SDK 10.0.402**, .NET macOS 워크로드 27.0.10742/10.0.100(최신과 같음) |
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본) 후 `bash Mac/build.sh --quit-running`(저장소 경로, 사용자 허락). `--allow-xcode-mismatch` 사용 안 함 |
| 앱 소스 | `6a47da67db1a247cda5676c9cab2c4808f3b604f`(버전 변경 커밋, main `8d2882b` 기반) |
| 임시 사본 선검증 | 같은 소스: Shared.Tests 255,197 PASS, 경고 0 / 오류 0, 번들 0.8.6 / 22, `codesign` 통과. 전체 화면 앱을 내린 상태에서 `--smoke-test` **1회**: 종료 코드 0, SKIP 없이 `PASS`(팝오버·통계 창 6건, 알림 권한 6개 시나리오, 한도 레이아웃 키 17갱신 포함). 사용자 확인: 화면 이상 없음 |
| 저장소 경로 빌드 | 경고 0 / 오류 0, Shared.Tests 255,197 PASS, `codesign --verify --deep --strict` 통과, bundle **0.8.6 / 22**, 125M. 사용자 허락으로 실행 중이던 0.8.5 앱(PID 51445)에 종료 요청(정상 종료) 후 빌드. 이 경로 번들로는 smoke를 실행하지 않았다(앱을 띄우는 smoke는 임시 사본 1회) |
| SHA-256 실행 파일 | `6c02e098dab655d176db9aab4f5ac34d03e913287b0754b2910fef05039e3dd0` |
| SHA-256 앱 DLL | `7f2109192136be3fe5b639e886f628f30d4531b0644fd2e358d3673f5e872590` |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.6 bundle로 앱을 다시 실행했다(PID 61306). 실제 데이터 폴더·DB·판정 기록 파일은 그대로 이어서 사용 중이다 |

### 수행하지 않은 검증
- MAC-01의 실제 동작: 실제 알림 센터에서 거부 → 시스템 설정 허용 → 알림이 오는지, 앱을 다시 활성화했을 때의 안내(합성 검사 밖).
- 알림 배너의 **어두운 화면 가독성**(사용자가 어두운 화면을 쓰지 않아 확인하지 않음).
- 팝오버의 실제 한도 화면(합성 검사만), CORE-01·02·04의 실제 서비스·운영 DB 동작, 장시간 사용·절전 복귀 공백.

### 사용자 확인으로 갱신된 항목 (2026-10-23~24)
앞서 "수행하지 않은 검증"에 있던 아래 항목은 이 빌드를 실행한 뒤 사용자가 실제 화면에서 확인했다(시각·계정 값은 기록하지 않는다).
- **새 앱 아이콘 반영:** 알림 왼쪽 앱 아이콘이 석탄색 시계로 보인다. 처음에는 옛 초록 "F"가 보였다. 같은 번들 ID의 낡은 LaunchServices 등록 38개(과거 임시 사본 빌드·smoke에서 쌓임)가 원인으로 추정되며(추론), 등록을 1개(현재 번들)로 정리하고 아이콘 캐시를 비운 뒤 새 아이콘이 나왔다. 재발 방지는 [AGENTS.md](AGENTS.md)의 임시 사본 등록 해제 규칙과 [65절](#65-087-정리)의 측정을 따른다.
- **오른쪽 상태 그림·Info/Warning 배지:** 정상으로 보인다.
- **알림 센터 묶음 표시:** 한도 알림(파란 ↻)과 시간표 알림이 따로 묶여 표시된다.
- **조기 초기화(한도) 알림:** 실제로 파란 ↻ 그림의 알림이 도착하는 것을 확인했다. 이 알림의 접수 기록(OS 알림 서비스 로그)과 앱의 판정 기록(`Alert`)이 서로 맞는다. 판정 기록·접수 기록은 OS 배너가 보였다는 증거가 아니며, 보였는지는 사용자 확인이다.

## 65. 0.8.7 정리

2026-10-26 KST. 범위: **Mac만 변경**(버전·문서). 앱 코드는 바꾸지 않는다. `Mac/AiBurgerClock.Mac.csproj`의 버전(0.8.7 / 0.8.7.0 / 0.8.7.0, build 23)과 문서(`Mac/README.md`, `AGENTS.md`, 이 문서)만 바뀐다. 이유는 **.NET 10.0.14**(2026-10-25 공개, 정기 일정 밖 긴급 보안 업데이트) 반영이다. 이 앱은 .NET 런타임을 번들에 포함(`SelfContained=true`)하므로 SDK를 올리고 **다시 빌드해야** 번들 런타임이 바뀐다.

### .NET 10.0.14 확인 (공식 `releases.json`·릴리스 노트, 읽기 전용)
- 10.0.14는 SDK 10.0.403이 포함하는 런타임이며 `security: true`, CVE 4건이다. 이번 긴급 릴리스의 직접 원인은 Brotli 디코더 범위 밖 쓰기(CVE-2026-111497)이고, 다른 3건 중 Linux tarball 소유권(CVE-2026-114148)과 Blazor 디버거(CVE-2026-102870)는 이 앱과 무관하다. SocketAsyncEventArgs(CVE-2026-70197)는 10월 13일 릴리스의 불완전했던 수정을 보완한 것이다.
- **이 앱의 노출 경로:** 앱의 HTTP 핸들러는 자동 압축 해제를 GZip·Deflate로만 켠다(`ProviderStatusClient.cs`의 `AutomaticDecompression`). 저장소 코드에서 Brotli·`System.IO.Compression` 직접 사용은 찾지 못했다. 번들에 Brotli 라이브러리는 포함돼 있다. 이는 코드 검색에 근거한 판단이며 취약점 평가는 아니다.
- **Windows:** 이 PR은 Windows 파일·공통 원본을 바꾸지 않는다. Windows 본체는 framework-dependent이므로 설치된 .NET Desktop Runtime을 사용자가 갱신하면 된다.

### 도구 변경 (사용자가 직접 실행)
| 항목 | 이전 | 이후 |
|---|---|---|
| .NET SDK | 10.0.402 | **10.0.403**(사용자가 공식 설치 파일로 설치) |
| workload set(`dotnet workload list`의 "워크로드 버전") | 10.0.402.1 | **10.0.403** |
| Mono 팩 `MonoAOTCompiler.Task`·`MonoTargets.Sdk` | 10.0.13, 9.0.21 | **10.0.14, 9.0.22** |
| macOS 워크로드 매니페스트 | 27.0.10742 | 27.0.10742(변화 없음) |
| Xcode | 27.1 | 27.1(`RecommendedXcodeVersion`도 27.1) |

SDK 10.0.403 설치 직후 `dotnet workload list`가 "워크로드를 확인하는 동안 문제가 발생했습니다. `dotnet workload update`를 실행하세요"를 출력했다. 원인은 새 SDK가 Mono 매니페스트 10.0.114를 가져왔는데 그 팩(10.0.14·9.0.22)이 설치돼 있지 않았기 때문으로 **추정**한다(추론; `--print-download-link-only`로 필요한 팩 목록을 설치 없이 확인했고, 경고 자체는 읽기 전용 조사에서 재현하지 못했다). 사용자가 `sudo dotnet workload update`를 실행했고 위 표대로 정리됐으며 경고는 사라졌다. 그 뒤 더 새로운 macOS 워크로드는 없었다.

### 이 Mac에서 수행한 검증
| 항목 | 결과 |
|---|---|
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본) 후 `bash Mac/build.sh --quit-running`(저장소 경로, 사용자 허락). `--allow-xcode-mismatch` 사용 안 함 |
| 앱 소스 | `421c24ad459bc4842d729fd3188b1265e8e404ce`(버전 변경 커밋, main `311f7b5` 기반) |
| 임시 사본 선검증 | 경고 0 / 오류 0, Shared.Tests 255,197 PASS, 번들 0.8.7 / 23, `codesign` 통과. 전체 화면 앱을 내린 상태에서 `--smoke-test` **1회**: 종료 코드 0, SKIP·FAIL 없이 `PASS`. 사용자 확인: 화면 이상 없음 |
| 저장소 경로 빌드 | 경고 0 / 오류 0, Shared.Tests 255,197 PASS, `codesign --verify --deep --strict` 통과, bundle **0.8.7 / 23**, 125M. 사용자 허락으로 실행 중이던 0.8.6 앱(PID 61306)에 종료 요청(정상 종료) 후 빌드. 이 경로 번들로는 smoke를 실행하지 않았다 |
| **번들 런타임** | `System.Private.CoreLib` 버전: 이전 번들 **10.0.1326.50504**(10.0.13) → 새 번들 **10.0.1426.52326**(10.0.14). 빌드 참조의 런타임 팩도 10.0.13 → 10.0.14(15건) |
| SHA-256 실행 파일 | `700f0e9c4f03d881bc00494b573924656aa76ef68c6924cc00d890832694afb4` |
| SHA-256 앱 DLL | `da17e4645dae3d229ed6f03d1b153639b2d7773e659ada7d9f2a16c8a304d91c` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 앱 실행 | 빌드 뒤 같은 경로의 0.8.7 bundle로 앱을 다시 실행했다(PID 70965). 실제 데이터 폴더·DB·판정 기록 파일은 그대로 이어서 사용 중이다 |

### LaunchServices 등록 수 측정 (임시 사본, 같은 번들 ID)
`lsregister -dump | grep -c 'identifier:.*com.hydron75.aiburgerclock'`로 센 값이다.

| 단계 | 등록 수 |
|---|---|
| 시작 전(저장소 경로의 실행 중 앱만) | 1 |
| 임시 사본 **빌드만** 한 뒤 | **1**(임시 사본 경로 등록 없음) |
| 임시 사본에서 `--smoke-test` **실행 뒤** | **2**(임시 사본 경로가 등록됨) |
| `lsregister -u "<사본>/…/AI Burger Clock.app"` 뒤 | 1 |

- 결론: 등록은 **빌드가 아니라 임시 사본의 앱을 실행할 때** 생긴다. 규칙 한 줄을 [AGENTS.md](AGENTS.md)의 Mac smoke 항목 아래에 추가했다. 별도 스크립트는 만들지 않았다.
- `Mac/tools/check-build-script.sh`가 임시 폴더에 만드는 가짜 번들 경로가 식별자 없이 경로만 등록된 기록 2건(이미 지워진 경로; 생긴 시점은 확인하지 않았다)이 남아 있어 같은 방법(`-u`)으로 해제했다. 저장소 `Mac/obj/…/codesign`의 경로 전용 기록 2건은 존재하는 경로라 그대로 뒀다.

### 수행하지 않은 검증
- 10.0.14 런타임으로 장시간 실행했을 때의 동작(실행 직후만 확인했다). 앱 코드와 동작 변화는 없다.
- 이전 항목: MAC-01 실제 동작, 알림 배너 어두운 화면 가독성([64절](#64-086-정리) 참고).

## 66. xAI 공식 상태 카드(#98)의 Mac 전환

2026-10-27 KST. PR #98(`codex/xai-status-provider`, 공통 코드 + Windows 연결)의 Mac 전환·확인이다. **버전은 올리지 않는다**(0.8.7 / build 23 그대로). 공통 원본·Windows 파일은 고치지 않았고 `Mac/`의 네 파일만 바꿨다. 이 절의 화면 이미지는 합성 데이터이며 실제 계정·Provider 상태가 아니다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 PR HEAD(전환 전) | `387058dfd42b27d5ba5d160e372ea1505c2858e7` |
| Mac 전환 커밋(앱 코드) | `01cee08d8398a8398ec78ebd6ff8bff10bd4da66` |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742, Xcode 27.1(옵션 없는 빌드) |

### 공통 코드 확인
- 임시 사본(`git worktree`)의 Shared.Tests: **291,074건 PASS**, 종료 코드 0. PR 최신 코멘트의 값과 같다(차이 없음).
- 공통 코드에서 Mac이 막히는 문제는 찾지 못했다. 공통 파일은 바꾸지 않았다.
- Mac은 Provider 카드를 `Enum.GetValues<ProviderKind>()`로 만들기 때문에 enum에 `Xai`가 들어오면 카드는 자동으로 생긴다. 고쳐야 했던 것은 그 뒤의 고정 가정이다(아래).

### 바꾼 것
| 위치 | 변경 |
|---|---|
| `MacStatusPanel` 카드 간격 | 마지막 카드 뒤 간격이 `Gemini` 고정이었다 → 마지막 Provider 기준 |
| `MacStatusPanel` xAI 사용량 링크 | 제목 오른쪽에 `ProviderStatusPages.XaiUsageLabel`. 링크 사각형 안의 클릭은 `ProviderStatusPages.XaiUsage`(Grok 대시보드)만, 그 밖의 카드 클릭은 `ProviderStatusPages.Get(Xai)`(상태 페이지)만 연다(카드의 클릭 인식기가 위치로 대상을 고른다). 링크는 한도 값을 읽지 않는다. VoiceOver에는 링크 역할·이름·설명(`한도 값은 앱에서 조회하지 않습니다`)을 가진 요소이며 누르기 동작이 있다 |
| `MacStatusPanel` 화면 맞춤 | 네 카드가 되면 1024×640에서 한도 영역 최소 높이(90pt)를 지켜도 팝오버가 잘린다(세 카드 때 한도 영역 96pt). 패널 전체를 오버레이 스크롤 뷰에 넣고, **한도 영역 축소로도 안 맞을 때만** 패널 전체가 스크롤된다(한도 영역은 전체 높이 유지, 스크롤러는 하나). 평소와 큰 화면은 모양이 같다 |
| `MacApplication` | 사용량 링크 연결(`OpenXaiUsage`, 상태 페이지 요청과 따로 센다) |
| smoke | 세 Provider 기대값 → 네 Provider, 아래 표의 새 검사 |

### smoke 새 검사와 결과
임시 사본 `bash Mac/build.sh`(경고 0 / 오류 0) 후 `--smoke-test`: **PASS / 종료 코드 0**. 창을 여는 검사 6건까지 포함해 SKIP 없이 통과한 최종 실행은 아래 "실행 횟수와 건너뜀"의 6번째 실행이다(소스 `97e902be1908b4cacd3b3e331947ee37379f3fb9`, `Windows App` 창이 덮지 않은 상태에서 임시 사본을 새로 빌드). 합성 데이터이며 실제 계정·네트워크는 쓰지 않는다.

| 검사 | 결과 |
|---|---|
| 카드 4개(ChatGPT·Claude·Gemini·xAI), xAI만 링크 보유 | 통과 |
| 카드 클릭 / 링크 클릭 / VoiceOver 누르기의 대상 분리(한 번의 클릭이 한 곳만 엶), 링크 없는 카드는 모든 클릭이 카드 클릭 | 통과 |
| 두 주소가 고정 공식 주소(`https://status.x.ai/`, `https://grok.com/dashboard`) | 통과 |
| xAI 카드 상세 = 공통 상세(대상 제품 줄·사용량 주소·한도 미조회 안내·정확한 해제 문구 `해결 표시 없이 피드에서 사라짐(24시간 경과로 해제)`), 가장 긴 권고 라벨에서도 제목 안 잘림 | 통과 |
| 링크 글자색 대비 4.5:1(라이트·다크, 패널 배경·호버 카드) | 통과(전체 최소 4.7:1) |
| 팝오버 380×885pt(이 화면 사용 가능 936pt) | 통과 |
| **1280×800**: 751pt 안에 들어가고 한도 영역 192pt가 스크롤. 제목·네 카드·링크·한도 영역·Refresh·확인 시각·기록 안내·두 옵션 모두 스크롤로 전부 보임 | 통과 |
| **1024×640**: 591pt 안에 들어가고 패널 전체(885pt)가 스크롤(한도 영역은 326pt 전체 높이). 같은 항목이 모두 스크롤로 보임 | 통과 |
| 앱의 알림 경로(`StatusTicker` → `ApplyTick`): xAI 확인된 장애 1건 알림, 24시간 만료만으로 정상화되면 알림 없음, 이후 새 장애와 명시적 해결은 각각 알림(해결 알림 제목 `xAI 정상화`, 본문 `Grok·Cursor·Grok Bot: …`) | 통과 |
| 기존 검사(Gemini 모델 행·한도 행·조기 초기화·진단 등) | 통과(Gemini 모델 행 885→899pt, 1280×800·1024×640 잘림 없음) |

### 실행 횟수와 건너뜀 (확인되지 않은 것)
- 앱을 띄운 smoke는 임시 사본에서 **6회** 실행했다(한도 안에서 쓰려던 1~2회를 넘겼다). 1~5회: FAIL 3회는 검사 쪽 오류였다(링크가 카드 안쪽인지 보는 기준이 글자 상자 여백을 빼먹음 2회, 알림 검사의 권고 값 기대 오류 1회 — 앱 동작 문제가 아니었다). 디버깅 3회는 `AIBURGERCLOCK_SMOKE_SCREEN=skip`으로 창을 열지 않는 모드였고, 5회째 PASS는 다른 디스플레이를 `Windows App` 창이 덮고 있어 `MacScreenGuard`가 창을 여는 검사 6건(팝오버 열기·닫기·다시 열기, 통계 창 표시·닫기·다시 열기)을 SKIP했다.
- **6회째(2026-10-27, 소스 `97e902be1908b4cacd3b3e331947ee37379f3fb9`, 임시 사본 새 빌드 경고 0 / 오류 0): PASS / 종료 코드 0, SKIP 없음.** 위 6건을 포함해 팝오버를 실제로 띄워 열기·닫기·다시 열기와 통계 창 표시·닫기·다시 열기가 통과했다. 위 표의 값(885pt, 1280×800 751pt·한도 영역 192pt, 1024×640 591pt·패널 885pt 스크롤, 모든 컨트롤 도달)은 5회째와 같다. 팝오버는 앱을 활성화하지 않고 열렸다(활성화·키 상태는 사용자 클릭 확인 대상).
- 실제 마우스로 링크를 누르는 동작, 실제 VoiceOver 낭독과 이동은 확인하지 않았다(클릭은 같은 라우팅 함수를 위치로 호출, VoiceOver는 속성과 누르기 동작만 검사).
- 실제 xAI 공식 피드에 대한 Mac 앱의 조회는 하지 않았다(smoke는 네트워크를 쓰지 않는다). 소실 시각의 재시작 보존·24시간 경계는 공통 검사(Mac에서 291,074건)가 임시 SQLite로 확인한 범위다.
- 앱을 실제 경로로 다시 빌드·실행하지 않았다. 실행 중인 앱은 0.8.7 그대로다.

- 이후 0.8.8 실제 실행에서 사용자가 xAI 카드 표시와 링크·카드 클릭을 직접 확인했다([67절](#67-088-정리)). VoiceOver는 계속 미확인이다.

### 화면 이미지 (합성)
smoke의 선택 기능(`AIBURGERCLOCK_SMOKE_IMAGES`)으로 큰 화면·1280×800·1024×640(위·아래)의 합성 이미지를 만들어 눈으로 확인했다. xAI 카드의 장애는 만든 예시다. 이미지는 저장소에 올리지 않았다.

## 67. 0.8.8 정리

2026-10-27 KST. 범위: **Mac만 변경**(버전·문서). 앱 코드는 바꾸지 않는다. `Mac/AiBurgerClock.Mac.csproj`의 버전(0.8.8 / 0.8.8.0 / 0.8.8.0, build 24)과 문서(`Mac/README.md`, 이 문서)만 바뀐다. 이유는 main에 병합된 **PR #98(xAI 공식 상태 카드)의 Mac 코드**(66절)를 배포하는 것이다. Windows는 2.8.4로 같이 병합됐다(PR #99; Windows 배포·검증은 Windows 쪽 기록이다).

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `d2dea23`(PR #99 병합) — #98 병합 커밋 `ee9f2d07d0b827c0992b7c3b8155a9bc5ae15c71` 포함 |
| 버전 변경 커밋(앱 소스) | `18e04c157db21ac73812819ee604c26b784684f1` |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742, Xcode 27.1(옵션 없는 빌드; 시작 시 새 워크로드·Xcode 지원 변화 없음 확인) |

### 이 Mac에서 수행한 검증
| 항목 | 결과 |
|---|---|
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본) 후 `bash Mac/build.sh --quit-running`(저장소 경로, 사용자 허락). `--allow-xcode-mismatch` 사용 안 함 |
| 임시 사본 선검증 | 경고 0 / 오류 0, Shared.Tests **291,074건 PASS**, 번들 0.8.8 / 24. 전체 화면 앱을 내리고 앱 창이 디스플레이를 덮지 않게 한 상태에서 `--smoke-test` **1회**: 종료 코드 0, **SKIP 없음**(창을 여는 검사 포함). 팝오버 380×885pt, 1280×800 751pt·1024×640 591pt 잘림 없음, 모든 컨트롤 도달 |
| 저장소 경로 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.8.8 / 24**, 125M. 사용자 허락으로 실행 중이던 0.8.7 앱(PID 1522)에 종료 요청(정상 종료) 후 빌드. 이 경로 번들로는 smoke를 실행하지 않았다 |
| 번들 런타임 | `System.Private.CoreLib` 버전 **10.0.1426.52326**(10.0.14, 0.8.7과 같음) |
| SHA-256 실행 파일 | `54bd7b1d38c73990805f12e2f52225b0bef046e22aca34047b66894c7b444fcb` |
| SHA-256 앱 DLL | `676a0792310d13290ae0c688b63adf64f2385d12fde06b00a43d9ae899951424` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 앱 실행 | 빌드 직후에는 앱을 실행하지 않았고, 사용자가 `open`으로 직접 실행했다(PID 37754, 2026-10-27 22:40 시작). 실행 뒤 같은 경로의 실행 파일·앱 DLL SHA-256이 위 값과 **일치**, 번들 0.8.8 / 24. 사용자 확인: **정상** |

### LaunchServices 등록 수 (임시 사본, 같은 번들 ID)
임시 사본에서 smoke를 실행한 뒤 등록 수는 2였고, 삭제 전에 `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"`로 해제해 1로 돌아왔다(사본 경로 기록 0건 확인).

### 사용자 확인 (0.8.8 실제 실행, 2026-10-27)
사용자가 위 새 번들을 실행해 직접 확인했다. **사용자 확인:** xAI 카드가 표시되고, 사용량 보기 링크 클릭과 카드 클릭이 모두 정상이다. 앱이 실제 xAI 공식 상태를 조회해 카드로 보여 주는 것까지를 이 확인의 범위로 본다(조회 결과의 내용은 기록하지 않는다).

### 수행하지 않은 검증
- 실제 VoiceOver 낭독과 이동([66절](#66-xai-공식-상태-카드98의-mac-전환) 참고). smoke는 링크의 접근성 속성과 누르기 동작만 검사했다.
- 소실 시각의 재시작 보존·24시간 경계의 Mac 앱 안 확인(공통 검사의 범위).
- 장시간 사용(실행 직후 사용자 확인만 했다). 이전 항목: MAC-01 실제 동작, 알림 배너 어두운 화면 가독성([64절](#64-086-정리) 참고).

## 68. 0.8.9 정리

2026-10-29 KST. 범위: **Mac만 변경**(버전·문서). 앱 코드는 바꾸지 않는다. `Mac/AiBurgerClock.Mac.csproj`의 버전(0.8.9 / 0.8.9.0 / 0.8.9.0, build 25)과 문서(`Mac/README.md`, 이 문서)만 바뀐다. 이유는 main에 병합된 **PR #106(공식 상태 정상화 알림 본문에 Provider 이름 추가)의 공통 문구**를 Mac 번들에 싣는 것이다. 알림 제목만으로는 Provider를 알기 어려웠던 경험(2026-10-28)에서 나온 변경이며, 문구는 공통 원본(`TrayPresentation.ProviderNotification`)이라 Mac 코드는 바뀌지 않았다. Windows는 2.8.6으로 같이 병합됐다(PR #107; Windows 배포·검증은 Windows 쪽 기록이다).

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `52dfd0a`(PR #107 병합) — #106 병합 커밋 `7c165aa` 포함 |
| #106 Mac 확인 | PR HEAD `e03a22a2e0801d9c7651b2fbd00eec650aa2572e`에서 Shared.Tests 291,077건·빌드·smoke 1회 PASS, [PR 코멘트](https://github.com/hydron75/ai-burger-clock/pull/106#issuecomment-6472780295) |
| 버전 변경 커밋(앱 소스) | `8a9c6208c1dfe575a0084558cd77cf37ff00bd34` |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742, Xcode 27.1(옵션 없는 빌드; 시작 시 새 워크로드·Xcode 지원 변화 없음 확인) |

### 이 Mac에서 수행한 검증
| 항목 | 결과 |
|---|---|
| **빌드 방식** | **옵션 없이** `bash Mac/build.sh`(임시 사본) 후 `bash Mac/build.sh --quit-running`(저장소 경로, 사용자 허락). `--allow-xcode-mismatch` 사용 안 함 |
| 임시 사본 선검증 | 경고 0 / 오류 0, Shared.Tests **291,077건 PASS**, 번들 0.8.9 / 25. 전체 화면 앱을 내리고 다른 앱 창이 디스플레이를 덮지 않게 한 상태에서 `--smoke-test` **1회**: 종료 코드 0, SKIP·FAIL 없음(창을 여는 검사 포함) |
| 저장소 경로 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.8.9 / 25**. 사용자 허락으로 실행 중이던 0.8.8 앱(PID 37754)에 종료 요청(정상 종료) 후 빌드 |
| 번들 런타임 | `System.Private.CoreLib` 버전 10.0.1426대(10.0.14, 0.8.8과 같음) |
| SHA-256 실행 파일 | `3c74555486cef10382d53135127583b51d0c20784595b3905a733f3a46428537` |
| SHA-256 앱 DLL | `734acfb467f5c6952d23c6192858a0605c67c905f2494893fc76aaf817ebfaf9` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 앱 실행 | 빌드 직후에는 앱을 실행하지 않았고, 사용자가 `open`으로 직접 실행했다(PID 2803, 2026-10-29 00:49 시작, 프로세스 1개). 실행 뒤 같은 경로의 실행 파일·앱 DLL SHA-256이 위 값과 **일치**했고 번들은 0.8.9 / 25다 |

### LaunchServices 등록 수 (임시 사본, 같은 번들 ID)
임시 사본에서 smoke를 실행한 뒤 등록 수는 2였고, 삭제 전에 `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"`로 해제해 1로 돌아왔다.

### 사용자 확인 (0.8.9 실제 실행, 2026-10-29)
사용자가 위 새 번들을 실행해 화면이 정상임을 확인했다. 실행 뒤 LaunchServices 등록 수는 1이다.

### 수행하지 않은 검증
- 실제 알림 센터·배너에서 새 정상화 본문(Provider 이름으로 시작)이 표시되는 모습. smoke는 합성 범위이며, 실제 정상화 알림은 공식 상태가 문제에서 돌아올 때만 나간다.
- 장시간 사용(실행 직후 사용자 확인만 했다). 이전 항목: 실제 VoiceOver 낭독과 이동([66절](#66-xai-공식-상태-카드98의-mac-전환) 참고), 소실 시각의 재시작 보존·24시간 경계의 Mac 앱 안 확인, MAC-01 실제 동작, 알림 배너 어두운 화면 가독성([64절](#64-086-정리) 참고).

## 69. 0.8.10 정리

2026-11-05 KST. 범위: **Mac만 변경**(버전·문서). 앱 코드는 바꾸지 않는다. `Mac/AiBurgerClock.Mac.csproj`의 버전(0.8.10 / 0.8.10.0 / 0.8.10.0, build 26)과 문서(`Mac/README.md`, `BACKLOG.md`, 이 문서)만 바뀐다. 이유는 main에 병합된 **PR #115(xAI 상태 목록 갱신)의 공통 원본 `XaiStatusFeed.cs`**를 Mac 번들에 싣는 것이다. xAI 호환 JSON의 구성 요소 목록에서 Review Agents가 빠지고 Third-party models가 생겨, 진행 중인 장애가 없는데도 필수 구성 요소 누락으로 xAI 카드가 CHECK가 되던 문제를 고친다(Windows는 별도 버전·배포로 진행하며 그 기록은 Windows 쪽이다).

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `1257baac698cc1ff0e9c76c23826738e9ff98e9a`(PR #115 병합) |
| #115 Mac 확인 | PR HEAD `593f916d8620490afb75e0c01afb6dec0d6f05aa`에서 Shared.Tests 291,104건(main `ee68dbf` 291,077건 대비 +27, xAI 그룹 389→416건)·임시 사본 빌드·smoke 1회 통과 |
| 버전 변경 커밋(앱 소스) | `3e9933d15d79dfa7508a9fd0ac19494020f5277a` |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742(요구 Xcode 27.1), **Xcode 27.2 (27B52)**. 받을 수 있는 최신 macOS 워크로드 매니페스트는 27.0.10742 그대로(2026-11-05 확인) |

### 이 Mac에서 수행한 검증
| 항목 | 결과 |
|---|---|
| **빌드 방식** | `bash Mac/build.sh --allow-xcode-mismatch`(임시 사본). 옵션 없이는 E0191("requires Xcode 27.1. The current version of Xcode is 27.2")로 멈춘다. 옵션 사용 기록은 사본의 `artifacts/mac-build/xcode-mismatch.log`(Git 제외)에 남았고 종료 코드 0이다. 저장소 경로 빌드는 이 PR에서 하지 않았다 |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.8.10 / 26**, 번들 `System.Private.CoreLib` 10.0.1426대(0.8.9와 같음) |
| Shared.Tests | **291,104건 PASS**(PR #115 HEAD와 같음; `build.sh`가 실행) |
| smoke 2회(임시 사본) | 두 번 모두 종료 코드 0, FAIL 없음, 출력 동일. **다만 두 번 모두 Windows App의 전체 화면 창이 디스플레이 2를 덮고 있어 창을 여는 검사 6건(팝오버 열기·닫기·다시 열기, 통계 창 표시·닫기·다시 열기)을 건너뛰었다**(`PASS with 6 screen checks SKIPPED (not verified)`). 나머지(번들 버전, 아이콘 픽셀, 클릭 라우팅, 오른쪽 클릭 메뉴, 공통 패널 문구, 네 Provider 카드(xAI 포함), xAI 알림·24시간 소실·해결 알림 규칙 등)는 통과했다 |
| **smoke 3회째(임시 사본을 다시 만듦; 앱 소스는 같고 문서만 다른 `9a4ef2ed411cc708c0f70e22e0041bbafd6e61e4`)** | 사용자가 Windows App 전체 화면을 해제한 뒤 실행: 종료 코드 0, **SKIP 0건·FAIL 0건**, 출력은 `PASS: bundle version, …`(건너뛴 검사 문구 없음). 앞의 두 번에서 건너뛴 창을 여는 검사 6건(팝오버 열기·닫기·다시 열기, 통계 창 표시·닫기·다시 열기)이 이번에는 실행되어 통과했다. 이 빌드도 경고 0 / 오류 0, Shared.Tests 291,104건 PASS, `codesign` 통과, `--allow-xcode-mismatch` |
| SHA-256 실행 파일(임시 사본) | `bb95cf8774ce68e131a34a55b2c6351dd6320e753d4c9b2dbd66c59104b90ed8` |
| SHA-256 앱 DLL(임시 사본) | `5c8a0b1c4a9bb1ba4a04a6ec8b5f15b05b9fbe2e30ac823d9491cdbe3ad39021` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 실제 공개 상태 조회(#115 확인 때) | xAI 공개 출처 4곳을 읽는 임시 프로브(저장소 밖)로 main 코드는 `Unknown`("필수 구성 요소 누락"), PR 코드는 `Operational`("정상 · 진행 중 장애 없음")이었다. 계정 조회·DB 접근 없음 |

3회째 임시 사본 빌드(`9a4ef2e`)의 SHA-256은 실행 파일 `09bc2e2ca6586615271cc66307167a4ee5e70d44fda09798582aa58b7ba5a128`, 앱 DLL `970ecd0bf2cd81383d4ae4ead508272e172a532b3b7244ceb3c27ab4355eecf6`이다. 같은 앱 소스여도 빌드 사본마다(경로, 빌드 때의 git 커밋) 값이 달라 첫 빌드의 값과 다르다.

위 SHA-256은 **임시 사본 빌드**의 값이다. 저장소 경로 빌드의 값은 아래 "저장소 경로 빌드와 교체"에 있다.

### 저장소 경로 빌드와 교체 (사용자 수행, 2026-11-05 21시대)
사용자가 PR #116 병합(main `dbbb86bf017b77ffb3b1beb7dc64be8d34873581`) 뒤 저장소 경로에서 직접 `bash Mac/build.sh --quit-running --allow-xcode-mismatch`로 빌드하고 `open`으로 실행했다. 이 작업의 확인은 사용자가 알린 뒤 읽기 전용으로만 했다(앱·설정 변경 없음).

| 항목 | 결과 |
|---|---|
| 빌드 기록 | `artifacts/mac-build/xcode-mismatch.log`(Git 제외): 21:12:08 옵션 사용(`Xcode 27.2 (27B52), macos workload 27.0.10742/10.0.100 requires Xcode 27.1, .NET SDK 10.0.403, git dbbb86b`), 21:12:44 `exit 0` |
| 번들 | `CFBundleShortVersionString` **0.8.10**, `CFBundleVersion` **26**, `codesign --verify --deep --strict` 통과, `System.Private.CoreLib` 10.0.1426대(0.8.9와 같음) |
| 프로세스 | **1개**(PID 72431, 21:13:28 시작, 경로는 위 저장소 경로 번들). 빌드 종료(21:12:44) 뒤에 시작했다 |
| SHA-256 실행 파일 | `e85506d540438829f8e68af45e59ba877589fd306a1d36373d647e0b05165519` |
| SHA-256 앱 DLL | `b90435e1076371322e4ff5d7a5623a0f04c4d01e4d1744a1a3195872d3a76b16` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | `lsregister -dump`에서 번들 ID `com.hydron75.aiburgerclock`의 등록 수 = **1**(저장소 경로 번들). 저장소 안 `Mac/obj/.../codesign` 경로 두 개는 기존 빌드 부산물이다 |

임시 사본 빌드의 값(위 표)과 다른 것은 정상이다. 같은 앱 소스여도 빌드 경로와 빌드 때의 git 커밋(`dbbb86b`)이 다르기 때문이다.

### 사용자 확인 (0.8.10 실제 실행, 2026-11-05)
사용자가 위 새 번들을 실행한 뒤 팝오버의 xAI 카드를 확인해 **"정상, 진행중 장애 없음"**으로 표시됨을 알렸다(사용자의 전달 문구이며 화면 문구 전체를 옮겨 적은 것은 아니다. 공통 판정의 정상 문구는 "정상 · 진행 중 장애 없음(공식 사건 피드 기준)"이다). 같은 날 실제 공개 상태 조회에서 옛 코드는 "필수 구성 요소 누락"으로 CHECK, 새 코드는 정상이었던 결과와 일치한다. 화면 캡처는 남기지 않았다.

### LaunchServices 등록 수 (임시 사본, 같은 번들 ID)
임시 사본(첫 빌드와 3회째 재빌드 모두)에서 smoke를 실행한 뒤 등록 수는 각각 2였고, 삭제 전에 `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"`로 해제해 1로 돌아왔다. 임시 worktree는 삭제했다.

### 수행하지 않은 검증
- 실행 뒤 장시간 동작. 저장소 경로 빌드의 실행 파일·앱 DLL은 실행 직후의 읽기 전용 확인만 했다(실행 중 파일과 디스크 파일의 대조는 같은 경로의 번들이 빌드 뒤 21:13에 시작됐다는 시각으로 갈음했다).
- 옵션 없는 빌드(Xcode 27.2를 지원하는 워크로드 이후, [BACKLOG](BACKLOG.md)). 알림 센터 실제 표시와 장시간 사용, 실제 VoiceOver 낭독, 알림 배너 어두운 화면 가독성은 이전 절의 미확인 항목 그대로다.

## 70. Grok 주간 크레딧(PR #122)의 Mac 전환

2026-11-09 KST. PR #122(`codex/grok-weekly-quota`, 공통 코드 + Windows 연결)의 Mac 전환(PR B)이다. **버전은 올리지 않는다**(0.8.10 / build 26 그대로). 공통 원본과 Windows 파일은 고치지 않았고 `Mac/`의 파일과 이 문서·이미지만 바꿨다. 이 절의 화면 이미지는 모두 **합성 데이터**이며 실제 계정의 요금제·사용률·리셋 시각이 아니다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 PR A HEAD(전환 전) | `22e942a0063861e8251e774bf68b2393f3c608f7` |
| main(작업 시작) | `4e3cd29929cc07b204d5bd2ede38d0da4154e219` |
| Mac 전환 커밋(앱 코드) | `da3a933`(박스·색·스크롤·smoke), `17c536bbc9d3a1cc050a08c2c6a10a1e96ae89a0`(진단 v2 이름 반영) |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742(요구 Xcode 27.1), **Xcode 27.2 (27B52)**. 이 작업의 빌드는 `--allow-xcode-mismatch`(임시 사본)로 했다 |

### 공통 코드 확인
- 임시 사본 `bash Mac/build.sh --allow-xcode-mismatch`: 경고 0 / 오류 0. Shared.Tests **291,755건 PASS**, PR A 본문의 값과 같다(차이 없음). PR A는 Windows가 심볼릭 링크 검사 1건을 건너뛴다고 적었고, 이 Mac 실행에서는 건너뛴 검사가 없다.
- 공통 코드에서 Mac이 막히는 문제는 찾지 못했다. 공통 파일은 바꾸지 않았다. PR A 수정 요청 없음.
- 공통 `AccountQuotaMonitor`가 모든 `QuotaProvider`를 도므로 enum에 `Xai`가 들어오면 xAI 한도 박스는 자동으로 생긴다. 고친 것은 그 뒤의 고정 가정이다(아래).

### 바꾼 것(Mac)
| 위치 | 변경 |
|---|---|
| 한도 박스 | xAI 박스 1개, 행 1개(`주간 크레딧`, 창 id `grok:weekly-credits`). 행 문구·이전 값 표시는 공통(`QuotaPanelModel`)이 만든 그대로 쓴다 |
| 막대 색 | `MacControls.QuotaBarColor(Xai)`: 라이트 `#202020`, 다크 `#EBEBEB`(Windows와 같은 기준, `BarXai` 컬러셋). 기존 `_ =>` 분기가 Gemini 파랑이라 xAI가 파랗게 보이던 것을 막는다 |
| 이전 값 막대 | xAI만 회색 `#808080`(`BarXaiPrevious`). 기존 이전 값 색(Muted: 라이트 `#606060`, 다크 `#A8A8A8`)은 xAI 현재 값 색과 가까워(대비 라이트 2.6:1, 다크 1.99:1) 헷갈린다. `#808080`은 xAI 현재 값 색과 패널 배경 모두에서 라이트·다크 3:1 이상이다. 조회 없음은 막대가 없다(문구 행만) |
| 팝오버 높이 | 한도 영역 최대 340pt 유지. 세 박스(≈326pt)는 그대로 들어가고 네 박스는 한도 영역 안에서 스크롤한다. 팝오버 전체 높이는 한도 영역 상한이 정한다 |
| VoiceOver | 막대가 행의 요소 하나: 이름 = 공통 행 문구 + 시간 경과 비교, 설명(툴팁·도움말) = 공통 xAI 상세(제품·주간 크레딧·모든 시각 KST). 도움말도 툴팁과 같은 문구임을 smoke가 확인한다 |
| smoke | 한도 박스 4개, 막대 7→8(모델 행 fixture 8/9/10), 진단 검사를 PR A의 v2 파일 이름·`Version 2`로, 옛 v1 파일이 그대로 남는지, xAI 자체 항목(정기 1시간·리셋 구간 10분·최소 10분 문구), `MacXaiQuotaSmoke` 신규 |
| 합성 이미지 | `AIBURGERCLOCK_SMOKE_IMAGES`로 `mac-xai-quota-{light,dark}-{current,previous,none}.png` 생성(`MacQuotaRowImages.RenderXaiQuota`) |

### 이 Mac에서 수행한 검증
| 항목 | 결과 |
|---|---|
| smoke 1회째 | FAIL: `Polling diagnostics: no diagnostic file was written`. 원인은 PR A가 진단 파일을 v2 이름(`quota-polling-diagnostics-v2.json`, 버전 2, `quota-early-reset-decisions-v2.jsonl`)으로 옮겼는데 Mac smoke가 v1 이름을 쓴 것(Mac 쪽 smoke 수정으로 해결, 앱 동작 문제 아님) |
| smoke 2회째(소스 `17c536b`, 임시 사본 새 빌드 경고 0 / 오류 0) | **PASS / 종료 코드 0, SKIP 0건·FAIL 0건**. 창을 여는 검사 포함. xAI 박스 4개·막대 8개, 막대 색·대비(라이트·다크), 이전 값·실패·대기·100% 행, 한도 영역 상한과 모든 박스의 스크롤 도달, 1280×800·1024×640 잘림 없음 |
| 실행 파일 SHA-256(임시 사본) | `464b6e5188d8243039beac0a6bfb8d78807de622d9bb602d868a757a0e3f7ab4` |
| 앱 DLL SHA-256(임시 사본) | `287efb707ac21d7423ddc6e2bbd1d0a01e6f7380220e0d68d9b071a8a7ce065f` |
| 실제 조회 1회 | PR A와 같은 인자(`grok --no-auto-update agent --no-leader stdio`)로 `initialize` → headless `authenticate` → `_x.ai/billing`: **성공, 0.8초, CLI 종료 코드 0**. 값은 기록하지 않았다 |
| 짧은 PATH(Finder 실행 방식) | `PATH=/usr/bin:/bin:/usr/sbin:/sbin`에서 PR A의 `MacCliPaths` 후보 8개 중 처음 존재하는 것은 `~/.grok/bin/grok`. 같은 PATH로 실제 `AccountQuotaClient`가 읽기에 성공(1.1초, 창 1개·id·10,080분 일치, 값 범위 정상). 읽기 뒤 남은 `grok` 프로세스 0개 |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u`로 임시 사본 해제 후 1(아래 정리 참고) |

### 화면 이미지 (합성)
라이트·다크의 현재 값(37%)·이전 값·조회 없음. 값·시각은 모두 만든 예시다. 네 박스가 한도 영역(340pt) 안에서 스크롤되므로, 이미지는 xAI 박스가 보이도록 한도 영역을 맨 아래까지 내린 상태다. 맨 위 상태는 smoke가 별도로 확인한다.

| | 라이트 | 다크 |
|---|---|---|
| 현재 값 | ![라이트 현재 값](docs/images/grok-weekly-mac/mac-xai-quota-light-current.png) | ![다크 현재 값](docs/images/grok-weekly-mac/mac-xai-quota-dark-current.png) |
| 이전 값 | ![라이트 이전 값](docs/images/grok-weekly-mac/mac-xai-quota-light-previous.png) | ![다크 이전 값](docs/images/grok-weekly-mac/mac-xai-quota-dark-previous.png) |
| 조회 없음 | ![라이트 조회 없음](docs/images/grok-weekly-mac/mac-xai-quota-light-none.png) | ![다크 조회 없음](docs/images/grok-weekly-mac/mac-xai-quota-dark-none.png) |

### 수행하지 않은 검증
- 실제 Mac 앱(저장소 경로 빌드)에서 xAI 박스를 보는 것. 이 PR은 임시 사본 검증까지이며 배포는 하지 않았다. 실제 계정 화면 캡처는 남기지 않았다.
- 실제 VoiceOver 낭독과 이동(속성·문구만 smoke로 검사).
- 한도 영역 스크롤의 실제 마우스·트랙패드 조작(smoke는 스크롤 위치를 코드로 옮겨 모든 박스가 보이는지 확인).
- 장시간 자동 조회(10분 간격 최소 규칙은 공통 검사와 진단 smoke가 가짜 시계로 확인한 범위).
- 옵션 없는 빌드(Xcode 27.2를 지원하는 워크로드 이후).

## 71. 0.9.0 정리

2026-11-09 KST. 범위: **Mac만 변경**(버전·문서). 앱 코드는 바꾸지 않는다. `Mac/AiBurgerClock.Mac.csproj`의 버전(0.9.0 / 0.9.0.0 / 0.9.0.0, build 27)과 문서(`Mac/README.md`, 이 문서)만 바뀐다. 이유는 main에 병합된 **PR #122(Grok 주간 크레딧 공통 원본 + Windows 연결, Mac 전환 PR #123 포함)** 를 Mac 번들에 싣는 것이다([70절](#70-grok-주간-크레딧pr-122의-mac-전환)).

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `526e6c9`(PR #122 병합; 전체 해시는 `git log`로 확인) |
| 버전 변경 커밋(앱 소스) | `99542d0b2d0d3c92b11760d57c1aa9734a38c2d1` |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742(요구 Xcode 27.1), **Xcode 27.2 (27B52)**. 받을 수 있는 최신 macOS 워크로드 매니페스트는 27.0.10742 그대로(2026-11-09 `dotnet workload update --print-download-link-only` 확인) |

### 이 Mac에서 수행한 검증 (임시 사본, 배포 전)
| 항목 | 결과 |
|---|---|
| **빌드 방식** | `bash Mac/build.sh --allow-xcode-mismatch`(임시 사본). 옵션 사용 이유는 Xcode 27.2와 워크로드 27.0.10742의 불일치이며 종료 코드 0. 저장소 경로 빌드는 이 PR에서 하지 않았다 |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.9.0 / 27** |
| Shared.Tests | **291,755건 PASS**(PR #122 본문·70절과 같음; `build.sh`가 실행) |
| smoke 1회(임시 사본) | 종료 코드 0, **FAIL 0건**. **다만 Windows App의 창이 디스플레이 2를 덮고 있어 창을 여는 검사 6건(팝오버 열기·닫기·다시 열기, 통계 창 표시·닫기·다시 열기)을 건너뛰었다**(SKIP 출력, 확인되지 않음). 나머지(번들 버전, 아이콘 픽셀, 클릭 라우팅, 공통 패널 문구, 한도 박스 네 개와 xAI 박스, 진단 v2 등)는 통과했다. 앱 소스는 70절의 smoke 2회째(SKIP 0, 창 검사 포함 통과)와 같고 달라진 것은 버전뿐이다 |
| **smoke 2회째(임시 사본을 다시 만듦; 앱 소스는 같고 문서만 다른 `9a45901d13266f7e2d336cff7b47575cefe70ce6`)** | 사용자가 Windows App 창을 내린 뒤 실행: 종료 코드 0, **SKIP 0건·FAIL 0건**, 출력은 `PASS: bundle version, …`(건너뛴 검사 문구 없음). 앞의 1회에서 건너뛴 창을 여는 검사 6건이 이번에는 실행되어 통과했다. 이 빌드도 경고 0 / 오류 0, Shared.Tests 291,755건 PASS, `codesign` 통과, bundle 0.9.0 / 27, `--allow-xcode-mismatch` |
| SHA-256 2회째 실행 파일(임시 사본) | `b1371ff2140a9223ad397d8ef46d0d1947a9b8b6775e274ccef7028311b2059a` |
| SHA-256 2회째 앱 DLL(임시 사본) | `fe3dcc43cc97e480cefd8c06ea14b5f5b951708351c7543cb99a97be6de28b21` |
| SHA-256 실행 파일(임시 사본) | `376f949f48099232439035a38b5b14734b30fb95ca155600af1ce1fc6aab80e8` |
| SHA-256 앱 DLL(임시 사본) | `919e71643ca7d0cb2242e58bc6ed18cc7b187c0dcfd45d6859617e9c4f994c76` (`Contents/MonoBundle/AI Burger Clock.dll`) |

위 SHA-256은 **임시 사본 빌드**의 값이다. 같은 앱 소스여도 빌드 경로와 빌드 때의 git 커밋이 다르면 값이 달라진다. 저장소 경로 빌드의 값은 배포 뒤 이 절에 이어 쓴다.

### LaunchServices 등록 수 (임시 사본, 같은 번들 ID)
1회째·2회째 모두 smoke 실행 뒤 등록 수는 2였고, 삭제 전에 `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"`로 해제해 1로 돌아왔다. 임시 worktree는 삭제했다.

### 저장소 경로 빌드와 교체 (Claude Code 수행, 2026-11-09 10시대)
메인 채팅의 "배포 진행" 지시(PR #124 병합 뒤, main `d41ed1fc33f142efa2400254edc528d0da0f5206`)에 따라 AGENTS.md "Mac 배포" 절 순서로 진행했다. 저장소 경로에서 `bash Mac/build.sh --quit-running --allow-xcode-mismatch`로 빌드하고 `open`으로 실행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 실행 중이던 0.8.10 앱(PID 72431) 1개. `--quit-running`이 종료를 요청했고 정상 종료됐다 |
| 빌드 기록 | `artifacts/mac-build/xcode-mismatch.log`(Git 제외): 10:00:23 옵션 사용(`Xcode 27.2 (27B52), macos workload 27.0.10742/10.0.100 requires Xcode 27.1, .NET SDK 10.0.403, git d41ed1f`), 10:01:02 `exit 0`. 받을 수 있는 최신 워크로드 매니페스트는 27.0.10742 그대로(같은 날 확인) |
| 빌드 | 경고 0 / 오류 0, Shared.Tests **291,755건 PASS**(`build.sh`가 실행) |
| 번들 | `CFBundleShortVersionString` **0.9.0**, `CFBundleVersion` **27**, `codesign --verify --deep --strict` 통과, `System.Private.CoreLib` 10.0.1426대(0.8.10과 같음) |
| 프로세스 | **1개**(PID 46321, 10:01:09 시작, 경로는 저장소 경로 번들). 빌드 종료(10:01:02) 뒤에 시작했다. 실행 20초 뒤에도 1개이고 남은 `grok` 프로세스는 0개 |
| SHA-256 실행 파일 | `d95ed527a694c3ca9ad602d17df6a9235048698af5133e324f2375ebf09dc61d` |
| SHA-256 앱 DLL | `e4493e39f791df06bb745703dd458c13ddc168c9ef14b813258165896abd0506` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | `lsregister -dump`에서 번들 ID `com.hydron75.aiburgerclock`의 등록 수 = **1**(저장소 경로 번들) |
| 진단 파일(이름·갱신 시각만 확인) | 실행 직후 `logs/`에 v2 파일(`quota-polling-diagnostics-v2.json`, `quota-early-reset-decisions-v2.jsonl`)이 새로 생겼고, 옛 v1 파일은 09:30 그대로(수정되지 않음). 내용은 열지 않았다 |

임시 사본 빌드의 값(위 표)과 다른 것은 정상이다. 같은 앱 소스여도 빌드 경로와 빌드 때의 git 커밋(`d41ed1f`)이 다르기 때문이다. 이 작업은 실행 직후의 읽기 전용 확인만 했다(앱·설정 변경 없음, 실제 값은 열지 않음).

### 사용자 확인
0.9.0 팝오버의 xAI 박스를 사용자가 확인했다(2026-11-09, 저장소 경로 빌드 실행 뒤): **정상**. `주간 크레딧` 행에 사용률과 초기화까지 남은 시간이 표시된다. 실제 값은 기록하지 않는다. 이 확인은 사용자의 눈으로 본 결과이며 Claude Code가 화면을 확인한 것이 아니다.

### 수행하지 않은 검증
- ~~창을 여는 검사 6건(위 1회째 SKIP)~~: 2회째에서 SKIP 0으로 확인했다.
- ~~저장소 경로 빌드·실행·팝오버의 실제 xAI 박스 확인~~: 배포 단계에서 빌드·실행을 했고 xAI 박스는 위 "사용자 확인"으로 확인했다. 실제 VoiceOver 낭독과 장시간 동작은 이전 절의 미확인 항목 그대로다.
- 옵션 없는 빌드(Xcode 27.2를 지원하는 워크로드 이후, [BACKLOG](BACKLOG.md)).

## 72. xAI 상태 카드의 사용량 보기 링크 제거(PR #128의 Mac 전환)

2026-11-09 KST. 범위: **Mac UI만 변경**(공통 원본·Windows 파일 변경 없음). 버전은 올리지 않았고 배포하지 않았다(다음 Mac 버전에서 함께 나간다).

### 기준
| 항목 | 값 |
|---|---|
| 기준 브랜치 | `codex/remove-xai-usage-link` (Windows PR [#128](https://github.com/hydron75/ai-burger-clock/pull/128), HEAD `ab0e07ee5d780c4bb1556dedaff528fb3a13293a`, 작업 전 main `1e04f42bb3333b520eebcc99459a3f7ff8857644`) |
| 이 PR의 base | 위 브랜치(Draft). #128이 먼저 병합되면 base를 main으로 바꾼다 |
| 이유 | #128이 공통 상수 `ProviderStatusPages.XaiUsage`·`XaiUsageLabel`을 지우고, 상세에서 `사용량 보기` 줄과 `공유 주간 한도 값은 조회하지 않습니다.` 줄도 뺐다. 이 브랜치에서는 Mac 원본이 삭제된 멤버를 참조해 빌드가 깨진다 |

### 바꾼 것(Mac)
| 파일 | 변경 |
|---|---|
| `Mac/MacStatusPanel.cs` | `UsageLink` 클래스, `HeadingGap`, 제목 줄 가로 스택, `CardView`의 링크 위치 판정(`SetLink`·`LinkRect`·`Route`), `ClickCard`·`PressUsageLink`, `VerifyUsageLink`, 스크롤 점검의 링크 대상을 지웠다. 생성자의 `openXaiUsage` 인자도 없어졌다. xAI도 다른 카드처럼 제목 폭이 `ContentWidth − 카드 여백×2` 하나다 |
| `Mac/MacApplication.cs` | `OpenXaiUsage`·`xaiUsageRequests`, 링크 글자색 대비 검사, 링크 클릭 smoke를 지웠다. xAI 카드가 상태 페이지만 여는지, 상세에 `사용량 보기`·`grok.com/dashboard`·옛 한도 미조회 줄이 **없는지**를 검사한다 |
| `Mac/MacQuotaLayoutKeySmoke.cs` | 패널 생성자 호출에서 링크 콜백 인자를 뺐다 |
| `Mac/MacStatusPanel.cs` (smoke 전용) | 네 카드의 크기 요약 `CardGeometry()`, 라이트·다크 고정 그리기(`SetSmokeAppearance`가 앱 외형도 맞춤) |
| `Mac/MacQuotaRowImages.cs` | 네 카드 합성 이미지를 라이트·다크로 만든다 |
| `Mac/README.md` | 사용량 보기 링크가 0.9.0 배포본에만 있고 다음 버전에서 없어진다고 적었다 |

새 검사: **네 카드의 제목 폭·카드 폭·카드 높이가 같고 카드 사이 간격이 같다**(xAI 사건 카드와 가장 긴 권고 문구 상태에서도). 이 값이 어긋나면 smoke가 실패한다.

유지하는 것: 카드 전체 클릭이 공식 상태 페이지를 여는 동작(xAI는 `https://status.x.ai/`), Provider 기록 메뉴, 카드 접근성 이름·버튼 역할.

### 이 Mac에서 수행한 검증 (임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| Shared.Tests | **291,755건 통과**(#128 본문의 공통 291,755건과 같음) |
| `Mac/build.sh --allow-xcode-mismatch` | 경고 0·오류 0, Shared.Tests 291,755건 통과, 번들 0.9.0 / 27, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | 2회 모두 종료 코드 0, SKIP 0(1회째는 캡처 외형 수정 전, 2회째가 최종 소스) |
| 네 카드 크기 | 모두 352×58pt, 제목 340×16pt. 가장 긴 사건 문구 상태에서도 같음 |
| SHA-256 실행 파일(임시 사본) | `86b4da4762ed8bd2bad877a263d602a78109fafdaeb0a9b0baf7c255f5441166` |
| SHA-256 앱 DLL(임시 사본) | `01c8ecbf5dcd67053f03ca85c22f1b44b06b58d4ecf599389a48e5aef8725fd4` |

임시 사본 빌드의 값이라 저장소 경로 빌드와 다르다. LaunchServices 등록은 smoke 뒤 2였고 삭제 전 `lsregister -u`로 해제해 1로 돌아왔다.

### 화면 이미지 (합성)
이 이미지는 **합성 데이터**다. 한도 값은 smoke 안의 고정 예시이고, 화면의 시각은 실행 시각에서 만든 예시다(계정 조회 값이 아님). xAI 카드의 사건 문구도 만든 예시다.

| 라이트 | 다크 |
|---|---|
| ![라이트 네 카드](docs/images/xai-link-removed-mac/mac-xai-cards-light.png) | ![다크 네 카드](docs/images/xai-link-removed-mac/mac-xai-cards-dark.png) |

다크 이미지는 오프스크린 캡처에서 보조 글자색(제목 위 줄, 카드 셋째 줄)이 보이지 않는다. 앱 화면의 문제가 아니라 캡처 방식의 한계로 보이나, 실제 다크 화면의 해당 줄은 이 세션에서 눈으로 확인하지 않았다.

### 수행하지 않은 검증
- 실제 Mac 앱(저장소 경로 빌드)의 팝오버 확인과 배포. 버전을 올리지 않았다.
- 실제 VoiceOver에서 별도 링크가 사라지고 카드 버튼 동작이 남는지(속성은 smoke로 검사).
- 다크 캡처의 보조 글자 누락 원인 확인(캡처 한계로 추정).
- 모바일 사이트 반영은 #128 본문의 항목이며 이 PR 범위가 아니다.

## 73. 상태 카드·한도 상세의 공통 틀과 고정 폭 팁(PR #130의 Mac 전환)

2026-11-09 KST. 범위: **Mac UI만 변경**(공통 원본·Windows 파일 변경 없음). 버전은 올리지 않았고 배포하지 않았다(다음 Mac 버전에서 함께 나간다).

### 기준
| 항목 | 값 |
|---|---|
| 기준 브랜치 | `codex/quota-detail-template` (Windows PR [#130](https://github.com/hydron75/ai-burger-clock/pull/130), HEAD `df2e8e1d9144278552f5dad002a27ab102f569f7`, Draft) |
| 이 PR의 base | 위 브랜치(Draft). #130이 먼저 병합되면 base를 main으로 바꾼다 |
| 공통 변경 | `QuotaPanelModel.ProviderDetail`(한도 상세): 제목 → 범위 → 리셋 예정 → 시간·사용량 비교 → (조기 초기화) → 조회 상태 → 조회 주기 + `참고:` → 마지막 줄, 빈 값도 구역 유지. `StatusPanelModel.Detail`(상태 카드 툴팁): 조작 → 현재 판정 → 대상(모든 Provider) → 조회 상태 → 사건(`진행 중 사건: 없음` 포함) → 출처(URL 한 줄에 하나, `[응답 수신]` 생략, `[수신 실패]` 유지) |
| 공통 문구 | Mac은 공통 모델의 문자열을 그대로 쓴다. 바꾼 문구 때문에 깨진 Mac 기대값은 없었다(아래 검증) |

### 바꾼 것(Mac)
| 파일 | 변경 |
|---|---|
| `Mac/MacDetailTip.cs` (신규) | 상세를 **바깥 폭 320pt 고정**으로 보이는 팁. 줄바꿈은 Windows와 같은 규칙으로 직접 한다: 공백에서만 나누고(한국어 단어·`Apps/연결` 같은 경로도 통째로 다음 줄로), 줄보다 긴 단어(URL 등)만 글자 묶음 단위로 나눈다. 높이만 본문에 따른다. 커서가 0.6초 머물면 나타나고 클릭·키·스크롤·25초 뒤·팝오버 닫힘에 사라진다 |
| `Mac/MacStatusPanel.cs` | 상태 카드와 한도 박스는 시스템 툴팁(`NSView.ToolTip`) 대신 이 팁을 쓴다. 카드·박스 하나가 상세 하나를 갖고(추적 영역이 안의 줄·막대까지 덮는다) 줄·막대에는 시스템 툴팁이 없다. VoiceOver에는 시스템 툴팁이 주던 도움말을 `AccessibilityHelp`로 카드·박스·막대에 같은 글로 준다 |
| `Mac/MacDetailTipSmoke.cs` (신규) | 아래 새 검사 |
| `Mac/MacApplication.cs`, `Mac/MacXaiQuotaSmoke.cs`, `Mac/MacQuotaRowImages.cs` | 새 smoke 연결, 막대의 팁 확인 이름 변경, 합성 캡처(8장) |
| `Mac/README.md` | 새 구역 순서와 고정 폭 팁 설명 |

시스템 툴팁은 그대로 두는 곳: 시간표 줄, 하단 안내, 휴일·자동 실행 선택지, 메뉴바 아이콘, 메뉴 항목.

### 폭을 고정한 이유와 확인하지 못한 것
- 시스템 툴팁은 폭을 정할 수 없고 가장 긴 줄을 따라 달라진다(Windows 기본 ToolTip에서 ChatGPT 1,624px ~ xAI 2,337px 차이가 난 것과 같은 구조). Mac의 시스템 툴팁이 실제로 Provider마다 다른 폭으로 나오는지는 **측정하지 못했다**: 마우스를 움직이지 않는 합성 이벤트로는 시스템 툴팁이 나타나지 않았고(작은 시험 앱으로 확인), 실제 커서를 옮기는 방식은 쓰지 않았다. 그래서 폭을 맞추는 쪽을 택했다.
- 이 변경은 Mac 상세의 표시 방식을 바꾼다(시스템 툴팁 → 팁 창). 되돌리려면 `CardView.Detail` 대신 `SetTip`을 쓰면 된다.

### 새 검사 (`MacDetailTipSmoke`, 합성 데이터)
- 네 상태 카드 × 네 한도 박스: 카드·박스가 공통 모델의 상세 문자열을 그대로 갖는다. 줄·막대에는 시스템 툴팁이 없고 박스·막대의 VoiceOver 도움말이 같은 글이다.
- 각 상세와 스트레스 입력(260자 URL, 긴 한국어 문장, 이모지·결합 문자): 바깥 폭 = 320pt, 가장 넓은 줄 ≤ 본문 폭(304pt), 글자 누락 0(공백 제외 글자 수가 같음), 텍스트 레이아웃이 그린 줄 수 = 직접 나눈 줄 수(어느 줄도 넘쳐 다시 감기지 않음), 한 줄에 들어가는 단어는 쪼개지지 않음.
- 팝오버가 실제로 떠 있을 때: 네 카드·네 박스의 팁을 실제로 띄워 폭이 모두 같고(320pt) 화면 안에 들며 숨기면 사라진다.

### 이 Mac에서 수행한 검증 (임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| 검증한 소스 | 코드 커밋 `c72dfb5dca63d7e88262cf0bd4f88d5787ab8abf`(이후 커밋은 문서·이미지만) |
| Shared.Tests | **291,898건 통과**(#130 본문의 공통 291,898건과 같음) |
| `Mac/build.sh --allow-xcode-mismatch` | 경고 0·오류 0, 번들 0.9.0 / 27, `codesign --verify --deep --strict` 통과 |
| `--smoke-test` | 최종 소스에서 종료 코드 0, **SKIP 0**, 새 검사 통과: 카드 4 + 박스 4가 320pt 고정 폭, 가장 큰 팁 높이 453pt, 8개 팁을 실제로 띄워 같은 폭·화면 안·제거 확인. **실행은 3회**였다(이 작업의 기준 1~2회를 넘음): 앞의 2회는 새 검사가 실패해 일찍 끝난 실행이다(1회째 줄바꿈이 `·`·`/`에서도 끊기던 것을 공백 우선 규칙으로 고침, 2회째 팁 위치 계산에서 CGRect의 위·아래를 거꾸로 쓴 것을 고침) |
| SHA-256 실행 파일(임시 사본) | `96b9150f2646b9bcc8c910d600829620ed6617d79f7205f61d739e91267bc1ab` |
| SHA-256 앱 DLL(임시 사본) | `88ffecfa3ffe6d84a71b4a53757877908280473e0611c5100407ba365e2a8162` |

임시 사본 빌드의 값이라 저장소 경로 빌드와 다르다. LaunchServices 등록은 smoke 뒤 2였고 삭제 전 `lsregister -u`로 해제해 1로 돌아왔다. 임시 worktree는 삭제했다.

### 화면 이미지 (합성)
이 이미지는 **합성 데이터**다. 사건·URL·한도 값은 smoke 안에서 만든 예시이고(260자 합성 URL 포함), 화면의 시각은 실행 시각에서 만든 예시다(계정 조회 값이 아님). 라이트 외형, 바깥 폭은 모두 320pt(이미지 640px, @2x)이고 높이만 다르다.

| Provider | 상태 카드 툴팁 | 한도 상세 |
|---|---|---|
| ChatGPT(Codex) | ![](docs/images/quota-detail-template-mac/mac-detail-status-OpenAI-light.png) | ![](docs/images/quota-detail-template-mac/mac-detail-quota-Codex-light.png) |
| Claude | ![](docs/images/quota-detail-template-mac/mac-detail-status-Claude-light.png) | ![](docs/images/quota-detail-template-mac/mac-detail-quota-Claude-light.png) |
| Gemini | ![](docs/images/quota-detail-template-mac/mac-detail-status-Gemini-light.png) | ![](docs/images/quota-detail-template-mac/mac-detail-quota-Gemini-light.png) |
| xAI | ![](docs/images/quota-detail-template-mac/mac-detail-status-Xai-light.png) | ![](docs/images/quota-detail-template-mac/mac-detail-quota-Xai-light.png) |

### 수행하지 않은 검증
- 실제 마우스로 올렸을 때의 표시 지연·위치·사라지는 시점(클릭·스크롤·키·25초)과 시스템 툴팁과의 체감 차이. smoke는 팁을 코드로 띄워 폭·위치·제거만 확인한다.
- 실제 VoiceOver의 도움말 낭독(속성 값은 smoke로 검사).
- 다크 외형의 팁 모습, 다른 해상도·여러 화면에서의 위치.
- 저장소 경로 빌드·배포(버전을 올리지 않았다).
- 모바일 사이트 반영은 #130 본문의 항목이며 이 PR 범위가 아니다.

### 화면보다 긴 상세 (PR #130 Codex 리뷰 `discussion_r4511584366` 반영)
2026-11-09 KST. 범위: **Mac UI만 변경**(`Mac/MacDetailTip.cs`, `Mac/MacDetailTipSmoke.cs`). 버전은 올리지 않았다. 지적: 상세가 화면 사용 높이보다 길면(Gemini 다중 모델 창은 파서가 최대 64개까지 받는다, 긴 오류·출처 문구) 팁이 위치만 옮기고 높이는 그대로여서 일부가 화면 밖으로 나가고, 마우스 입력을 받지 않고 스크롤에 닫혀 잘린 내용을 볼 방법이 없었다.

**Windows 확인(코드 읽기, 실행 안 함):** `QuotaDetailPopup.Place`가 팝업 높이를 작업 영역 높이(− 간격)로 제한하고, `AutoScroll`로 세로 스크롤바를 켠다. `WM_NCHITTEST`는 스크롤바가 보일 때만 입력을 받고(`HTTRANSPARENT`을 돌려주지 않음) 그렇지 않으면 아래 카드로 통과시킨다. `StatusDetailController`는 포인터가 카드나 팝업 위에 있으면 유지하고, 팝업을 벗어나면 마우스 호버 시간 뒤 닫으며, 휠 메시지(0x020A)는 닫힘 대상이 아니라 팝업 위 휠 스크롤이 된다. 즉 Windows는 넘친 내용을 볼 수 있게 설계돼 있다. 25초 수명은 스크롤 중에도 그대로 적용된다. 실제 Windows에서 비활성 팝업 위 휠이 동작하는지는 이 Mac에서 확인하지 못했다.

**Mac 변경(Windows와 같은 방식):**
- 팁 높이를 팁이 뜨는 화면의 사용 가능 영역(`VisibleFrame`) 높이에서 위아래 여백 4pt씩을 뺀 값으로 제한한다. 맞는 상세는 이전과 같다(폭 320pt, 높이는 내용대로, 마우스 입력 없음).
- 넘치는 상세만 팁 안의 `NSScrollView`에 담는다. 오버레이 스크롤러라 본문 폭(304pt)은 그대로이고, 뜰 때 스크롤러를 잠깐 보여 준다. 이때만 팁 창이 마우스 입력(휠·스크롤러)을 받는다.
- 넘치는 팁은 카드에서 팁으로 커서를 옮겨도 유지된다: 카드나 팁을 벗어나면 0.6초 뒤, 커서가 둘 다 밖일 때만 제거한다(Windows의 `leave` 타이머와 같음). 팁 안의 휠·클릭은 닫지 않고, 팁 밖의 클릭·휠·키와 25초 수명은 이전처럼 닫는다.

**새 검사(합성):** 합성 Gemini 창 64개 + 300자 오류의 상세(2,159pt)를 600pt 한도로 배치해 높이 제한(프레임 600pt, 넘침 표시)·맨 위(오프셋 0)·맨 끝(오프셋 = 최대, 마지막 줄 보임)을 확인하고, 화면 안에 드는 상세는 스크롤하지 않음을 확인한다. 팝오버가 떠 있으면 같은 상세를 실제 팁으로 띄워 폭 320pt·화면 안·스크롤 가능·끝까지 스크롤을 확인한다. 이번 실행에서 팁은 사용 영역 960pt 안에서 952pt 높이였고 1,209pt까지 스크롤됐다.

| 항목 | 결과 |
|---|---|
| 검증한 소스 | 코드 커밋 `b51ed82`(이 절의 문서는 이후 커밋) |
| Shared.Tests | **291,898건 통과**(#130과 같음) |
| `Mac/build.sh --allow-xcode-mismatch`(임시 사본) | 경고 0·오류 0 |
| `--smoke-test` | **1회**, 종료 코드 0, SKIP 0, 위 새 검사 통과 |
| LaunchServices | smoke 뒤 `lsregister -u`로 해제, 등록 수 1, 임시 worktree 삭제 |

임시 사본 해시는 이번에 따로 남기지 않았다(배포 빌드가 아님).

**수행하지 않은 검증:** 실제 마우스 휠로 팁 안을 스크롤하는 느낌, 스크롤러 끌기(비활성 팁 창이 첫 클릭을 받는지), 카드→팁 커서 이동 중 깜빡임, 여러 화면·다른 해상도·다크 외형의 긴 팁, VoiceOver로 긴 팁 읽기. smoke는 코드로 팁을 띄우고 스크롤 위치를 직접 지정해 확인한다.

## 74. smoke가 전체 화면 앱이 없는 디스플레이에 창을 열기

2026-11-09 KST. 범위: **smoke만**(`Mac/MacScreenGuard.cs`, `Mac/MacApplication.cs`의 smoke 경로, `Mac/MacStatisticsWindow.cs`의 `PlaceOn`). 앱의 실제 동작(상태 항목 클릭, 팝오버·통계 창 표시)은 바뀌지 않는다. 버전은 올리지 않았다. 배경: [39절](#39-메뉴바-강제-표시-증상-원인-미확정-재부팅-후-해소)·[60절](#60-smoke가-포커스를-가져가지-않게-하기)의 전체 화면 가드.

### 원인 확인 (코드 읽기 + 읽기 전용 측정)
- 이전 가드(`MacScreenGuard.Find`)는 **어느 디스플레이든** 다른 앱의 layer 0 창이 한 디스플레이를 통째로 덮으면 6건을 모두 건너뛰었다. 디스플레이를 고르지 않았다.
- 팝오버는 `statusItem.Button`에 붙어 그 버튼 창이 있는 디스플레이에 열린다. 이 환경(2560x1080pt 두 대, 왼쪽이 메뉴 막대 디스플레이)에서 상태 항목 버튼의 디스플레이는 **디스플레이 2(오른쪽)** 였고, 이전 smoke 뒤에도 같았다. 즉 Windows App이 전체 화면으로 덮은 디스플레이가 바로 팝오버가 열릴 디스플레이였고, 가드의 판정(디스플레이 2가 덮임)은 이 점에서 정확했다. 상태 항목이 왜 그 디스플레이에 있는지(macOS가 정함)는 확인하지 않았다.
- 통계 창은 `NSWindow.Center()`로 시스템이 고르는 디스플레이에 열렸다.
- 따라서 창을 어디에 열지만 바꾸면 되고, 판정(창 이름·크기만 읽음, 캡처 없음)은 그대로 쓴다.

### 바꾼 것 (smoke 경로만)
| 항목 | 내용 |
|---|---|
| 디스플레이 선택 | `MacScreenGuard.Choose`: 덮인 디스플레이를 모두 구한 뒤 ① 상태 항목의 디스플레이가 비어 있으면 그곳(앱 실제 위치와 같음) ② 아니면 메뉴 막대 디스플레이(Screens[0]), 그다음 나머지 중 처음 빈 디스플레이를 고른다. **모든 디스플레이가 덮였을 때만** 이전처럼 SKIP하고 원인을 출력한다 |
| 팝오버 | 상태 항목의 디스플레이가 덮였으면 고른 디스플레이 오른쪽 위에 smoke 전용 투명 비활성 창(22x22pt, 마우스 무시)을 만들어 팝오버를 거기에 붙인다. 닫기→상태 항목 클릭 경로(`StatusItemClicked`→`ShowPanel`)도 같은 앵커를 쓴다. 검사 끝에 이 창을 닫는다 |
| 통계 창 | smoke에서만 고른 디스플레이 가운데로 옮긴다(`PlaceOn`) |
| 확인 | 팝오버 창과 통계 창이 고른 디스플레이에 실제로 떴는지 검사하고 아니면 실패한다 |
| 출력 | `SCREEN: …` 한 줄: 고른 디스플레이 번호·크기, 이유, 덮여서 건드리지 않은 디스플레이와 그 앱 |
| 하지 않는 것 | 사용자 화면·다른 앱 창 이동·활성화·캡처. 앱을 활성화하지 않는 점은 그대로 |

### 이 Mac에서 수행한 검증 (임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| Shared.Tests | **291,907건 통과**(main 기준, 공통 원본 변경 없음) |
| `Mac/build.sh --allow-xcode-mismatch` | 경고 0·오류 0 |
| 전체 화면 Windows App이 디스플레이 2를 덮은 상태 그대로(창 목록 읽기 전용 확인: 2560x1080 창이 디스플레이 2와 일치) | 최종 소스로 smoke 종료 코드 0, **SKIP 0**, `PASS`: `SCREEN: display 1 of 2 (2560x1080pt, menu-bar display): the status item's display 2 is covered, so the popover is anchored to a smoke-only window here; statistics window here too; display 2 is covered by Windows App and is left alone`. 팝오버 열기·닫기·다시 열기와 통계 창 표시·닫기·다시 열기 6건 포함 통과. 실행 전후 맨 앞 앱은 Windows App 그대로 |
| 실행 횟수 | 앱을 띄운 smoke는 **3회**(한도 1~2회 초과). 1회: 첫 시도(상태 항목 디스플레이만 쓰는 안)가 그 순간 덮임이 없어 통과해 원인 가설만 얻었고, 2회: 덮인 상태에서 같은 안이 다시 SKIP되어 상태 항목이 덮인 디스플레이에 있음을 확인, 3회: 앵커 안의 최종 확인. 1·2회는 이전 안의 빌드였다 |
| LaunchServices | `lsregister -u` 후 등록 수 1, 임시 worktree 삭제(이전 빌드 사본 포함) |
| 임시 사본 실행 파일 SHA-256 | `f85d4daba905f817…`(앞 16자, 배포 빌드 아님) |

### 수행하지 않은 검증
- 모든 디스플레이가 덮였을 때의 SKIP 출력(실제로는 만들 수 없었다). 같은 코드의 강제 경로 `AIBURGERCLOCK_SMOKE_SCREEN=skip`도 이번에는 실행하지 않았다.
- 상태 항목의 디스플레이가 비어 있을 때 앵커 없이 열리는 경로(1회차 첫 시도 때는 덮임이 없었으나 그 빌드의 구조와 달라 최종 소스로는 확인하지 않았다).
- 디스플레이 구성이 다른 환경(세 대 이상, 세로 배치, 같은 Space 공유 설정).
- smoke 전용 앵커 창이 사용자의 화면에 잠깐 보이는지(투명하고 마우스를 무시하게 만들었으나 눈으로 확인하지는 않았다).

## 75. 0.9.1 정리

2026-11-09 KST. 범위: **Mac만 변경**(버전·문서). 앱 코드는 바꾸지 않는다. `Mac/AiBurgerClock.Mac.csproj`의 버전(0.9.1 / 0.9.1.0 / 0.9.1.0, build 28)과 문서(`Mac/README.md`, 이 문서)만 바뀐다. 이유는 0.9.0 배포 이후 main에 병합된 변경을 Mac 번들에 싣는 것이다.

### 이 빌드에 실리는 변경 (0.9.0 배포본 `d41ed1f` 이후)
| PR | 내용 | 기록 |
|---|---|---|
| #128 | xAI 상태 카드의 사용량 보기 링크 제거(Mac 전환) | [72절](#72-xai-상태-카드의-사용량-보기-링크-제거pr-128의-mac-전환) |
| #130·#133 | 상태 카드·한도 상세의 공통 틀, 고정 폭(320pt) 팁, 화면보다 긴 상세의 높이 제한과 팁 안 스크롤 | [73절](#73-상태-카드한도-상세의-공통-틀과-고정-폭-팁pr-130의-mac-전환) |
| #134 | `Microsoft.Data.Sqlite` 10.0.12 → 10.0.14(Windows PR, Mac 확인은 [PR 코멘트](https://github.com/hydron75/ai-burger-clock/pull/134)) | 이 PR 본문 |
| #136 | smoke가 전체 화면 앱이 없는 디스플레이에 창을 연다(앱 동작 변화 없음) | [74절](#74-smoke가-전체-화면-앱이-없는-디스플레이에-창을-열기) |
| #125·#127·#132·#135 | Windows 버전·배포 도우미·AGENTS 문서(Mac 번들에 영향 없음) | — |

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `9c687a5f6feb6116861741077221bff79aadbe79`(PR #136 병합) |
| 버전 변경 커밋(앱 소스) | `690b357728d57dba65661c79aca3e8591092a727` |
| 도구 | SDK 10.0.403, macOS 워크로드 27.0.10742(요구 Xcode 27.1), **Xcode 27.2 (27B52)** |

### 이 Mac에서 수행한 검증 (임시 사본, 저장소 경로 아님, 배포 전)
| 항목 | 결과 |
|---|---|
| **빌드 방식** | `bash Mac/build.sh --allow-xcode-mismatch`(임시 사본, 위 버전 변경 커밋). 옵션 사용 이유는 Xcode 27.2와 워크로드 27.0.10742의 불일치이며 종료 코드 0. 저장소 경로 빌드는 이 PR에서 하지 않았다 |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.9.1 / 28**, 번들에 `libe_sqlite3.dylib`(Mach-O) 포함 |
| Shared.Tests | **291,907건 PASS**(`build.sh`가 실행, 공통 원본 변경 없음) |
| smoke 1회(임시 사본) | 종료 코드 0, **SKIP 0·FAIL 0**. Windows App이 디스플레이 2(2560x1080)를 전체 화면으로 덮은 상태 그대로(창 목록 읽기 전용 확인). `SCREEN:` 한 줄 출력: `display 1 of 2 (2560x1080pt, menu-bar display): the status item's display, no full-screen app on it; popover and statistics window open there; display 2 is covered by Windows App and is left alone`. 이번에는 상태 항목이 메뉴 막대 디스플레이(1)에 있어 **앵커 창 없이** 열렸고, 74절에서 최종 소스로 확인하지 못한 "상태 항목 디스플레이가 비어 있는 경로"가 실행됐다. 긴 상세 팁(Gemini 64개 창 합성, 2159pt)은 960pt 영역 안에서 952pt로 제한되고 끝까지 스크롤됨을 확인했다 |
| 실행 횟수 | 앱을 띄운 smoke는 **1회**. 상태 항목이 디스플레이 2에 놓여 앵커 창을 쓰는 경로(74절)는 이번에 다시 실행하지 않았다 |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"` 후 **1**, 임시 worktree 삭제 |
| SHA-256 실행 파일(임시 사본) | `8bbc501a555e82c47d1472704815d5c6a8811cccf14e428a96bb2873ce7bdb95` |
| SHA-256 앱 DLL(임시 사본) | `6c8d118dcdd73b7382a441e34b62c7fc92cf2cd60b4595ab1e115cb2b7c43841` (`Contents/MonoBundle/AI Burger Clock.dll`) |

위 SHA-256은 **임시 사본 빌드**의 값이다. 같은 앱 소스여도 빌드 경로와 빌드 때의 git 커밋이 다르면 값이 달라진다. 저장소 경로 빌드의 값은 배포 뒤 이 절에 이어 쓴다.

### 저장소 경로 빌드와 교체 (Claude Code 수행, 2026-11-09 21시대)
메인 채팅의 "배포 진행" 지시(PR #137 병합 뒤, main `972c20c23c5c0845dc773cb63f7d83f420b1113e`)에 따라 AGENTS.md "Mac 배포" 절 순서로 진행했다. 저장소 경로에서 `bash Mac/build.sh --quit-running --allow-xcode-mismatch`로 빌드하고 `open`으로 실행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 실행 중이던 0.9.0 앱(PID 46321) 1개. `--quit-running`이 종료를 요청했고 정상 종료됐다 |
| 빌드 기록 | `artifacts/mac-build/xcode-mismatch.log`(Git 제외): 21:10:46 옵션 사용(`Xcode 27.2 (27B52), macos workload 27.0.10742/10.0.100 requires Xcode 27.1, .NET SDK 10.0.403, git 972c20c`), 21:11:17 `exit 0`. 받을 수 있는 최신 워크로드 매니페스트는 27.0.10742 그대로(같은 날 `dotnet workload update --print-download-link-only` 확인) |
| 빌드 | 경고 0 / 오류 0, Shared.Tests **291,907건 PASS**(`build.sh`가 실행) |
| 번들 | `CFBundleShortVersionString` **0.9.1**, `CFBundleVersion` **28**, `codesign --verify --deep --strict` 통과, `System.Private.CoreLib` 10.0.1426대(0.9.0과 같음) |
| 프로세스 | **1개**(PID 88209, 21:11:24 시작, 경로는 저장소 경로 번들). 빌드 종료(21:11:17) 뒤에 시작했다. 실행 20초 뒤에도 1개이고 남은 `grok` 프로세스는 0개 |
| SHA-256 실행 파일 | `b91e994a300acfddfcd9ef4a04d04032aa05dec8d8aff408f3fd65d9ec5d1428` |
| SHA-256 앱 DLL | `6a2c4b8e635ca096c37a1f1e82f9c175794c8bfdf6bc17aa8f1168bbf83dd121` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | `lsregister -dump`에서 번들 ID `com.hydron75.aiburgerclock`의 등록 수 = **1**(저장소 경로 번들) |
| 진단 파일(이름·갱신 시각만 확인) | 실행 직후 v2 파일(`quota-polling-diagnostics-v2.json`, `quota-early-reset-decisions-v2.jsonl`)이 21:11:31에 갱신됐고, 옛 v1 파일은 09:30 그대로(수정되지 않음). 내용은 열지 않았다 |

위 SHA-256은 앞의 임시 사본 값(실행 파일 `8bbc501a…`, 앱 DLL `6c8d118d…`)과 다르다. 같은 앱 소스여도 빌드 경로와 빌드 때의 git 커밋(`972c20c`)이 다르기 때문이다. 이 작업은 실행 직후의 읽기 전용 확인만 했다(앱·설정 변경 없음, 실제 값은 열지 않음).

### 사용자 확인
0.9.1 실행 뒤 사용자가 실제 화면을 확인했다(2026-11-09, 저장소 경로 빌드): **모두 정상**. 이 확인은 사용자의 눈으로 본 결과이며 Claude Code가 화면을 확인한 것이 아니다.

- xAI 상태 카드에 "사용량 보기" 링크가 없다.
- 상태 카드와 한도 박스의 팁 폭이 같다.
- 다크 모드에서 팁과 팝오버의 글자(상단 `AI AGENT TRAFFIC`·`US` 줄, 상태 카드 셋째 줄 포함)가 정상으로 표시된다.

다크 모드의 보조 글자(`SecondaryLabel`) 색 우려는 smoke 이미지 캡처의 한계(캡처에서 어둡게 보임)에서 나온 것이었고, 실제 다크 팝오버에서는 문제가 없음이 확인됐다. 따라서 그 수정 PR은 만들지 않는다(사용자 결정).

### 수행하지 않은 검증
- ~~저장소 경로 빌드·실행~~: 배포 단계에서 했다(위 "저장소 경로 빌드와 교체"). 팝오버·상세 팁의 실제 화면은 사용자 확인 대기.
- ~~다크 모드의 팁·팝오버 글자~~: 사용자 확인으로 정상(위 "사용자 확인").
- 실제 마우스 휠·스크롤러 드래그로 긴 팁을 읽는 동작, VoiceOver 낭독, 여러 디스플레이에서의 긴 팁([73절](#73-상태-카드한도-상세의-공통-틀과-고정-폭-팁pr-130의-mac-전환) 미확인 항목 그대로).
- 상태 항목이 덮인 디스플레이에 있을 때의 앵커 창 경로와 모든 디스플레이가 덮였을 때의 SKIP 출력(74절 미확인 항목 그대로).
- 옵션 없는 빌드(Xcode 27.2를 지원하는 워크로드 이후, [BACKLOG](BACKLOG.md)).


## 76. 워크로드 27.2.10000과 대상 프레임워크 net10.0-macos27.2

2026-11-11. "AI CLI 자동 업데이트" 알림 두 개(.NET SDK 10.0.404, Xcode 27.2를 지원하는 macOS 워크로드 27.2.10000)에 따라 개발 도구를 올렸다. **앱 동작·버전은 바뀌지 않는다**(0.9.1 / build 28 그대로). 이 절의 변경은 Mac 대상 프레임워크와 번들 경로, 그리고 관련 문서뿐이다. 실행 중인 앱은 건드리지 않았고 재배포도 하지 않았다.

### 도구 업데이트
| 항목 | 이전 | 이후 |
|---|---|---|
| .NET SDK | 10.0.403(설치된 SDK는 10.0.401~403) | **10.0.404** |
| .NET 런타임 | 10.0.14 | **10.0.15** |
| macOS 워크로드 | 27.0.10742/10.0.100 | **27.2.10000**/10.0.100 (workload set 10.0.404) |
| Xcode | 27.2 (27B52) | 27.2 (27B52), 변경 없음 |

- 업데이트 전 SDK·런타임·워크로드 목록과 `dotnet workload update --print-rollback` 출력을 로컬에 남겼다(저장소 밖). 되돌리려면 `dotnet workload update --from-rollback-file`이 필요하고, 옛 팩은 지워졌으므로 네트워크로 다시 받아야 한다.
- SDK 설치 파일(`dotnet-sdk-10.0.404-osx-arm64.pkg`)은 공식 `releases.json`의 SHA-512와 일치하고 Microsoft Corporation Developer ID 서명·공증이 확인됐다. 설치(`sudo installer`)와 `sudo dotnet workload update`는 Claude Code가 사용자 터미널 탭에서 시작했고 사용자가 `sudo` 비밀번호를 입력해 진행했다. 옛 SDK 10.0.401~403은 지우지 않았다.
- 워크로드 업데이트가 옛 27.0 SDK 팩과 사용하지 않던 다른 매니페스트(ios·maui·mono toolchain 등)를 함께 지웠다. 새 SDK를 처음 실행하며 ASP.NET HTTPS 개발 인증서가 생성됐다(신뢰 등록은 안 함, 이 앱과 무관).

### 공식 릴리스 노트의 27.2.10000 조건
[dotnet/macios 27.2.10000](https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.2.10000) 기준이다.
- Xcode 27.2가 필요하고, Xcode 27.2는 macOS 26.6 이상을 요구한다(이 Mac은 충족).
- workload set 10.0.404에 포함된다. 설치 전에 SDK 10.0.404 사용을 권장한다.
- macOS·Mac Catalyst 최소 OS 버전 상향은 되돌려졌다(`Revert macOS and Mac Catalyst minimum OS version bumps`).

### 발견: 대상 프레임워크 `net10.0-macos27.0`은 더 이상 유효하지 않다
워크로드 27.2.10000에서 main(`net10.0-macos27.0`)을 빌드하면 `NETSDK1140: 27.0은(는) macOS에 대한 유효한 TargetPlatformVersion이 아닙니다. 유효한 버전은 다음과 같습니다. 26.0, 27.2`로 멈춘다(옵션 없이 실행했을 때. 이 오류는 Xcode 버전 검사와 별개로 대상 프레임워크 추론 단계에서 난다). Shared.Tests는 이 실패 전에 통과했다. 그래서 이 PR에서 대상 프레임워크를 `net10.0-macos27.2`로 올린다.

### 변경
| 파일 | 변경 |
|---|---|
| `Mac/AiBurgerClock.Mac.csproj` | `TargetFramework`를 `net10.0-macos27.2`로. `SupportedOSPlatformVersion` 27.0은 유지 |
| `Mac/Info.plist` | 변경 없음(`LSMinimumSystemVersion` 27.0 유지) |
| `Mac/build.sh` | bundle 경로(`bin/Release/net10.0-macos27.2/…`) 두 곳. `--allow-xcode-mismatch` 옵션은 그대로 남김 |
| `Mac/tools/check-build-script.sh` | 합성 검사의 bundle·SDK 팩 이름을 새 경로로. 검사 전체 PASS |
| `Mac/README.md`·`AGENTS.md`·`CODE_GUIDE.md`·`MACOS_UI_PLAN.md` | 현행 설명의 대상 프레임워크·bundle 경로, 기준 도구(SDK·workload·Xcode), 설치 안내. `--allow-xcode-mismatch`는 "평소에는 필요 없음"으로 |
| `BACKLOG.md` | "옵션 없이 재빌드" 항목 완료 처리 |

과거 기록(이 문서의 이전 절, Mac/README의 이전 버전 항목, AGENTS의 날짜가 붙은 규칙)은 그대로 둔다. 옛 경로 `net10.0-macos27.0`이 적힌 이전 절은 그 시점의 실제 경로다. 공통 원본·Windows 파일·앱 버전은 바꾸지 않았다.

### Windows 쪽 영향 확인
- 루트 `AiBurgerClock.csproj`는 `Compile Remove="Mac/**/*.cs…"` 한 줄로 Mac 폴더 파일을 제외할 뿐 Mac 프로젝트를 참조하지 않는다.
- `AiBurgerClock.sln`에 Mac 프로젝트가 없다. `.github/workflows`는 없다.
- 이 PR은 Windows 파일을 건드리지 않는다. 임시 사본에서 `dotnet build AiBurgerClock.csproj -c Release -warnaserror -p:EnableWindowsTargeting=true`는 경고 0·오류 0이었다.

### 이 Mac에서 수행한 검증 (임시 사본, 저장소 경로 아님, 배포 전)
| 항목 | 결과 |
|---|---|
| **빌드 방식** | `bash Mac/build.sh` **옵션 없음**(임시 사본, 커밋 `924a08f`). `xcode-mismatch.log`는 생기지 않았다 |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.9.1 / 28**, `DTXcode` 2720·`DTSDKName` macosx27.2, `LSMinimumSystemVersion` 27.0, `libe_sqlite3.dylib`(arm64) 포함 |
| 번들 런타임 | 복원 결과의 `Microsoft.NETCore.App.Runtime.osx-arm64` **10.0.15**(`System.Private.CoreLib`에 10.0.15 문자열, 10.0.14는 없음) |
| Shared.Tests | **291,907건 PASS**(`build.sh`가 실행, 공통 원본 변경 없음) |
| 합성 검사 | `bash Mac/tools/check-build-script.sh` ALL PASS |
| smoke 1회(임시 사본) | 종료 코드 0, **SKIP 0·FAIL 0**. `SCREEN: display 1 of 2 (2560x1080pt, menu-bar display): the status item's display, no full-screen app on it; popover and statistics window open there; display 2 is covered by Windows App …` |
| 실행 횟수 | 앱을 띄운 smoke는 이 소스에서 **1회**. 그 전에 TFM만 바꾼 임시 사본(커밋 전 확인용)에서 1회 더 실행했고 같은 결과(종료 코드 0, SKIP 0)였다. 합계 2회 |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.2/osx-arm64/AI Burger Clock.app"` 후 **1**, 임시 worktree 삭제 |
| SHA-256 실행 파일(임시 사본) | `beebd00e43f44277900990d98365d7476d6fbe11107c6f0ecaf54472d32c0cad` |
| SHA-256 앱 DLL(임시 사본) | `06100dce3fc4657407a379025d6bf5914b5cf912677b06edc8fd46953e01a8e9` (`Contents/MonoBundle/AI Burger Clock.dll`) |

위 SHA-256은 **임시 사본 빌드**의 값이다. 저장소 경로 빌드의 값은 배포 뒤 따로 기록한다.

### .NET 10.0.15의 보안 수정 (릴리스 노트·공식 권고문 확인)
[10.0.15 릴리스 노트](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.15/10.0.15.md)는 보안 수정을 포함하고 CVE 17건을 나열한다(대부분 상세 "TBD"). [dotnet/announcements](https://github.com/dotnet/announcements/issues)의 권고문으로 확인한 것은 다음이다.
- **.NET 쪽(4건 확인):** CVE-2026-109475(managed `HttpListener` 스택 고갈, DoS, Linux·macOS), CVE-2026-118747(`System.Formats.Cbor` 해시 충돌 DoS), CVE-2026-105544(VSTest 산출물 처리, 권한 상승), CVE-2026-114155(`dotnet-watch` 임시 파일, 권한 상승, Linux·macOS). 앞의 둘은 런타임·패키지, 뒤의 둘은 개발 도구(SDK에 포함)다.
- **ASP.NET Core(권고문 제목으로 확인):** 권한 상승·DoS·정보 노출·보안 기능 우회. 서버 구성 요소다.
- 저장소의 `.cs`·`.csproj`·`.props`에는 `HttpListener`, `System.Formats.Cbor`, ASP.NET Core 사용이 없다. 앱이 직접 영향받는 경로는 확인하지 못했다. 다만 앱은 런타임을 번들(self-contained)하므로 재배포해야 번들이 10.0.15가 된다.
- 권고문을 찾지 못한 CVE는 이 확인에서 제외했다.

### 번들 경로 변경 대비 (읽기 전용 확인, 아무것도 바꾸지 않음)
- **재부팅 뒤 앱을 띄운 것:** 이 Mac은 2026-11-10 16:12에 재부팅됐고, 앱(PID 1769)은 16:13:59에 시작했다. 부모는 `launchd`(PID 1)다. `loginwindow`의 통합 로그에 `performAutolaunch, launching: …/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app`과 `OpenItemAtURL`이 같은 시각으로 남아 있어, **로그인 항목(`SMAppService.MainApp`)이 실행했다**.
- **옛 경로를 가리키는지:** 그렇다. `sfltool dumpbtm`의 항목(식별자 `2.com.hydron75.aiburgerclock`, `enabled, allowed`)의 URL이 옛 경로(`…/net10.0-macos27.0/…`)다.
- **다른 실행 경로:** 앱의 LaunchAgent는 없다(`~/Library/LaunchAgents`에는 CLI 자동 업데이트 작업과 Google 업데이터뿐). "윈도우 다시 열기" 재실행 목록에도 이 앱은 없다(`TALAppsToRelaunchAtLogin` 키 없음).
- **영향:** 옛 번들 폴더를 지우거나 대상 프레임워크 폴더가 바뀌면, 로그인 항목 등록이 갱신되기 전까지 다음 로그인에서 옛 경로의 앱을 찾지 못한다. 옛 번들이 남아 있으면 옛 코드가 실행된다.
- **build.sh의 실행 중 앱 보호는 새 경로(`…macos27.2/…`)만 본다.** 옛 경로에서 실행 중인 앱은 `--quit-running`이 찾지 못하므로 배포 때 옛 앱을 따로 종료해야 한다.

### 0.9.2 배포 절차 초안 (아직 실행하지 않음)
1. 메인 채팅의 "배포 진행" 뒤 main을 최신으로 받는다.
2. **옛 앱 종료:** 메뉴바 아이콘 오른쪽 클릭 → 종료(저장 대기 기록이 있으면 마친 뒤 종료). 프로세스가 사라졌는지 확인한다(`pgrep -f 'macos27.0.*AI Burger Clock'` 결과 없음).
3. 저장소 경로에서 `bash Mac/build.sh --quit-running`(옵션 없음)으로 새 경로(`…/net10.0-macos27.2/…`)에 빌드하고 `open`으로 실행한다.
4. **옛 경로 등록 해제:** `lsregister -u "<저장소>/Mac/bin/Release/net10.0-macos27.0/osx-arm64/AI Burger Clock.app"`. 새 앱을 실행하면 등록 수가 2가 되므로 해제 뒤 1을 확인한다.
5. **로그인 항목 갱신(확인 필요):** 새 앱 실행 뒤 `sfltool dumpbtm`의 항목 URL이 새 경로로 바뀌었는지, 앱 메뉴의 자동 실행 상태 문구가 "로그인 시 자동 실행"인지 본다. 같은 번들 ID라 BTM이 새 경로로 갱신될지는 **이 환경에서 확인된 적이 없다**. 갱신되지 않았다면 앱 메뉴에서 자동 실행을 껐다 켜서 새 번들로 다시 등록하는 방법이 있으며, 이는 사용자가 보는 설정 변경이라 사용자 확인 뒤에 한다.
6. **옛 번들 폴더 처리:** `Mac/bin/Release/net10.0-macos27.0/`은 Git에서 제외된 빌드 산출물이다. 5단계에서 로그인 항목이 새 경로를 가리키는 것을 확인한 뒤에만 삭제한다(그 전에 지우면 다음 로그인에 앱이 안 뜨고, 남겨 두면 옛 코드가 뜰 수 있다). 삭제는 사용자 확인 뒤에 한다.
7. 번들 버전·build, `codesign --verify --deep --strict`, 실행 파일·앱 DLL SHA-256, 프로세스 1개, 등록 수 1, 번들 런타임 10.0.15를 확인해 MACOS_PORT에 기록한다. 팝오버 실제 화면은 사용자 확인으로 따로 적는다.

### 수행하지 않은 검증
- 저장소 경로 빌드·교체·실행과 위 배포 절차 전부(0.9.2 때 진행).
- 새 번들 경로에서 로그인 항목(BTM)이 갱신되는지, 재부팅·재로그인 뒤 새 경로 앱이 뜨는지.
- 실제 마우스 휠·스크롤러 드래그, VoiceOver, 여러 디스플레이의 긴 팁, 앵커 창 경로와 모든 디스플레이가 덮였을 때의 SKIP 출력(73·74·75절 미확인 항목 그대로).
- `--allow-xcode-mismatch`가 실제로 필요한 상황(새 Xcode가 워크로드보다 먼저 올라온 기간)에서의 이 옵션 동작은 이번에 다시 실행하지 않았다.


## 77. 0.9.2 정리

2026-11-11. Mac 0.9.1 / build 28 → **0.9.2 / build 29**. 앱 코드·화면·메뉴·알림·설정은 바뀌지 않는 유지보수 빌드로, 번들에 들어가는 .NET 런타임이 10.0.14에서 **10.0.15**로 올라가고 대상 프레임워크(번들 경로)가 `net10.0-macos27.2`로 바뀐 것을 배포한다. 버전 PR은 버전 필드와 문서(Mac/README, 이 절)만 바꾼다.

### 포함된 변경
| PR | 내용 | 기록 |
|---|---|---|
| #141 | 워크로드 27.2.10000·SDK 10.0.404, 대상 프레임워크 `net10.0-macos27.2`, 옵션 없는 빌드 | [76절](#76-워크로드-27210000과-대상-프레임워크-net100-macos272) |
| #139·#140 | Windows 2.9.1 버전·배포 기록·문서(Mac 번들에 영향 없음) | — |

### 버전 필드
`Version` 0.9.2, `AssemblyVersion` 0.9.2.0, `FileVersion` 0.9.2.0, `ApplicationVersion` 29(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `659ad53ac4abf3dea49c4544c0b2fb788b494ccc`(PR #141 병합) |
| 버전 변경 커밋(앱 소스) | `52878df53df225c89363c30e03acf5516b1a564f` |
| 도구 | SDK 10.0.404, macOS 워크로드 27.2.10000(요구 Xcode 27.2), **Xcode 27.2 (27B52)** |

### 이 Mac에서 수행한 검증 (임시 사본, 저장소 경로 아님, 배포 전)
| 항목 | 결과 |
|---|---|
| **빌드 방식** | `bash Mac/build.sh` **옵션 없음**(임시 사본, 위 버전 변경 커밋). `xcode-mismatch.log` 생기지 않음 |
| 빌드 | 경고 0 / 오류 0, `codesign --verify --deep --strict` 통과, bundle **0.9.2 / 29**, `DTXcode` 2720, `LSMinimumSystemVersion` 27.0 |
| Shared.Tests | **291,907건 PASS**(`build.sh`가 실행, 공통 원본 변경 없음) |
| 번들 런타임 | 복원 결과의 `Microsoft.NETCore.App.Runtime.osx-arm64` **10.0.15**, 번들 `System.Private.CoreLib`에 10.0.15 문자열 있고 10.0.14는 없음 |
| smoke 1회(임시 사본) | 종료 코드 0, **SKIP 0·FAIL 0**. `SCREEN: display 1 of 2 (2560x1080pt, menu-bar display): the status item's display, no full-screen app on it; popover and statistics window open there; display 2 is covered by Windows App and is left alone` |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u "<사본>/Mac/bin/Release/net10.0-macos27.2/osx-arm64/AI Burger Clock.app"` 후 **1**, 임시 worktree 삭제 |
| SHA-256 실행 파일(임시 사본) | `d41b640b8dbc389c74253fc66fa92d2199bf188d0c221974228ea92456c3a246` |
| SHA-256 앱 DLL(임시 사본) | `50c0826b8cbc5994cd0f92b25ee41f58fb50c776697116ca72e0fa3867132e1a` (`Contents/MonoBundle/AI Burger Clock.dll`) |

위 SHA-256은 **임시 사본 빌드**의 값이다. 저장소 경로 빌드의 값은 배포 뒤 따로 기록한다.

### 배포 계획 (병합 뒤 메인 채팅의 "배포 진행"을 받으면, [76절](#76-워크로드-27210000과-대상-프레임워크-net100-macos272) 절차)
옛 앱 종료 → 저장소 경로에서 `bash Mac/build.sh --quit-running`(옵션 없음)으로 새 경로에 빌드·실행 → 옛 경로 `lsregister -u` → 로그인 항목이 새 경로를 가리키는지 `sfltool dumpbtm` 확인(갱신되지 않았으면 자동 실행 껐다 켜기, 사용자 허용 범위) → 확인 뒤에만 옛 번들 폴더(`net10.0-macos27.0`) 삭제 → 번들·서명·SHA-256·프로세스·등록 수·런타임 확인. 결과는 배포 뒤 이 절에 이어 적는다.

### 저장소 경로 빌드와 교체 (Claude Code 수행, 2026-11-11 07시대)
메인 채팅의 "배포 진행" 지시(PR #142 병합 뒤, main `043951abdd2aa2a83db4bc6b8aff9fad29e0302b`)에 따라 [76절](#76-워크로드-27210000과-대상-프레임워크-net100-macos272)의 7단계 절차대로 진행했다. 저장소 경로에서 `bash Mac/build.sh --quit-running`(옵션 없음)으로 빌드했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 실행 중이던 0.9.1 앱 1개(PID 1769, 옛 경로 `net10.0-macos27.0` 번들, 11월 10일 재부팅 뒤 로그인 항목으로 시작). 로그인 항목(BTM)은 `enabled`이고 URL이 옛 경로, LaunchServices 등록 수 1 |
| 옛 앱 종료 | `build.sh --quit-running`은 새 경로만 보므로, `build.sh`의 종료 요청과 같은 방식(`NSRunningApplication terminate`, 해당 PID만)으로 먼저 종료했다. 정상 종료돼 옛 경로 프로세스 0 |
| 빌드 | 07:40:38~07:41:10, **옵션 없음**(`artifacts/mac-build/xcode-mismatch.log`에 새 줄 없음, 마지막 줄은 11-09). 경고 0 / 오류 0, Shared.Tests **291,907건 PASS**(`build.sh`가 실행) |
| 번들 | `CFBundleShortVersionString` **0.9.2**, `CFBundleVersion` **29**, `codesign --verify --deep --strict` 통과 |
| 번들 런타임 | 복원 결과의 `Microsoft.NETCore.App.Runtime.osx-arm64` **10.0.15**, `System.Private.CoreLib`에 10.0.15 문자열 있고 10.0.14는 없음 |
| 프로세스 | **1개**(PID 96888, 07:41:15 시작, 경로는 `net10.0-macos27.2` 번들). 약 1분 뒤에도 1개, `grok` 프로세스 0 |
| SHA-256 실행 파일 | `a5f6a23b58f6971a05e977e68831010901db7255c385d3080332f49bd6e29f5f` |
| SHA-256 앱 DLL | `b8c85562f549938da149176fcab36368147b10bc02b9d5e00f1da72449433ae4` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | 새 앱 실행 직후 **2**(옛·새 경로) → 옛 경로를 `lsregister -u`로 해제한 뒤 **1**(새 경로 번들) |
| **로그인 항목(BTM)** | 새 앱을 실행하자 `sfltool dumpbtm`의 항목(식별자 `2.com.hydron75.aiburgerclock`)이 **자동으로 새 경로로 갱신**됐다(`enabled, allowed`, Generation 3 → 4, 항목은 1개 그대로). 자동 실행을 껐다 켜는 조치는 필요하지 않았고 하지 않았다 |
| 옛 번들 폴더 | 위 BTM 확인 뒤 `Mac/bin/Release/net10.0-macos27.0/`(Git 제외 산출물, 264MB)를 삭제했다. 삭제 시점에 그 경로에서 실행 중인 프로세스 0 |
| 진단 파일(이름·갱신 시각만 확인) | 실행 직후 v2 파일(`quota-polling-diagnostics-v2.json`, `quota-early-reset-decisions-v2.jsonl`)이 07:41:21에 갱신됐고, 옛 v1 파일은 11-09 09:30 그대로(읽지도 쓰지도 않음) |

위 SHA-256은 앞의 임시 사본 값(실행 파일 `d41b640b…`, 앱 DLL `50c0826b…`)과 다르다. 같은 앱 소스여도 빌드 경로와 빌드 때의 git 커밋(`043951a`)이 다르기 때문이다.

남은 `Mac/obj/Release/net10.0-macos27.0/…/codesign/` 아래의 LaunchServices 경로 두 개는 옛 빌드 중간 산출물이다. 번들 ID 등록 수에는 잡히지 않아(위 1) 건드리지 않았다.

### 사용자 확인
팝오버·상세 팁의 실제 화면과 재부팅·재로그인 뒤 새 경로 앱이 뜨는지는 사용자가 확인한다(이 기록 시점에는 확인 대기).

### 수행하지 않은 검증
- ~~저장소 경로 빌드·교체·실행과 로그인 항목 갱신~~: 배포 단계에서 했다(위 "저장소 경로 빌드와 교체"). 팝오버의 실제 화면은 사용자 확인 대기.
- 재로그인·재부팅 뒤 새 경로 앱이 뜨는지(BTM 항목은 새 경로를 가리키지만 실제 로그인 실행은 확인하지 않았다. 사용자가 다음 재부팅 때 확인 예정).
- 실제 마우스 휠·스크롤러 드래그, VoiceOver, 여러 디스플레이의 긴 팁, 앵커 창 경로와 모든 디스플레이가 덮였을 때의 SKIP 출력(73·74·75절 미확인 항목 그대로).

## 78. 0.9.3 정리

2026-11-14. Mac 0.9.2 / build 29 → **0.9.3 / build 30**. 앱 화면·메뉴·알림·설정·번들 경로는 바뀌지 않고, 공통 원본 `XaiStatusFeed.cs`의 xAI 호환 JSON 필수 구성 요소 ID 한 곳(`bugbot` → `2x2chyqwmkzl` Review Agents, PR #145)만 번들에 싣는다. 이 보정 전에는 xAI 호환 JSON에서 `bugbot`이 빠지고 Review Agents가 다시 들어온 탓에 xAI 상태 카드가 `Cursor/Grok Bot 필수 구성 요소 누락` CHECK로 보일 수 있었다. 버전 PR(#146)은 버전 필드와 Mac/README만 바꿨다.

### 포함된 변경
| PR | 내용 | 기록 |
|---|---|---|
| #145 | 공통 원본: xAI 필수 구성 요소 목록 보정(`XaiStatusFeed.cs`), Windows·Mac 확인 | [XAI_STATUS](XAI_STATUS.md), PR #145 코멘트(Mac 확인) |
| #143·#144 | Mac 0.9.2 배포 기록, Windows 2.9.1 런타임 10.0.15 확인 기록(문서, 번들에 영향 없음) | [77절](#77-092-정리) |

### 버전 필드
`Version` 0.9.3, `AssemblyVersion` 0.9.3.0, `FileVersion` 0.9.3.0, `ApplicationVersion` 30(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `ba23cb21acc227988a78f9123a24fda430efb6ec`(PR #145 병합) |
| 버전 변경 커밋(앱 소스) | `36813dd3c728763f5b58d12be2583898c5c29a32` |
| PR #146 병합(배포 기준 main) | `7e1487652a2e07d062437aa88506c48a7df7c6ca` |
| 도구 | SDK 10.0.404, macOS 워크로드 27.2.10000, Xcode 27.2 (0.9.2와 같음) |

### 배포 전 검증 (임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| 빌드 | `bash Mac/build.sh` **옵션 없음**, 경고 0 / 오류 0, bundle **0.9.3 / 30** |
| Shared.Tests | **291,909건 PASS**(SKIP 0) |
| 번들 런타임 | `System.Private.CoreLib`에 10.0.15 문자열 있고 10.0.14는 없음 |
| smoke 1회 | 종료 코드 0, **SKIP 0**, `SCREEN: display 2 of 2 (2560x1080pt): the status item's display, no full-screen app on it` |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u`(임시 사본) 후 **1**, 임시 worktree 삭제 |

임시 사본의 SHA-256은 기록하지 않았다(저장소 경로 빌드 값을 아래에 적는다).

### 저장소 경로 빌드와 교체 (Claude Code 수행, 2026-11-14 11시대)
메인 채팅의 "배포 진행" 지시(PR #146 병합 뒤, main `7e14876`)에 따라 AGENTS.md "Mac 배포" 절 순서로 진행했다. 경로 변경이 없어 로그인 항목·옛 번들 폴더 정리는 필요 없었다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 실행 중이던 0.9.2 / 29 앱 1개(PID 96888, 같은 번들 경로). 실행 파일 SHA-256 `a5f6a23b…`(77절 기록과 일치) |
| 빌드 | 11:17:08~11:17:43, `bash Mac/build.sh --quit-running`(옵션 없음). 실행 중인 앱에 종료를 요청해 정상 종료된 뒤 빌드가 이어졌다. 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.9.3**, `CFBundleVersion` **30**, `CFBundleIdentifier` `com.hydron75.aiburgerclock`, `LSMinimumSystemVersion` 27.0, `codesign --verify --deep --strict` 통과(ad-hoc 서명) |
| 번들 런타임 | `System.Private.CoreLib`에 10.0.15 문자열 5개, 10.0.14는 0개 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 25852), 약 1분 20초 뒤에도 1개, 앱의 자식 프로세스 없음 |
| SHA-256 실행 파일 | `de6bdf1f503ba1b9a116823e1cbc69ad0ffbeb65454fac8fe59ad4aeec859782` |
| SHA-256 앱 DLL | `cdf3c65bc88a2111746be3775b3793d1a16af286ba88bfcd3d88f70faa7d2c8d` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** (등록이 늘지 않았다) |
| 로그인 항목(BTM) | `sfltool dumpbtm`의 항목(식별자 `2.com.hydron75.aiburgerclock`)이 `enabled, allowed`, URL은 같은 번들 경로, Generation 4 그대로. 자동 실행 설정은 건드리지 않았다 |
| 정리 | 로컬 브랜치 `claude/mac-0-9-3`는 main의 조상임을 확인한 뒤 삭제, `git remote prune origin` |

(`grok`이 들어간 다른 프로세스가 보였으나 별개의 Grok Bot 데스크톱 앱이며 이 앱과 무관하다.)

### 사용자 확인
2026-11-14 사용자가 0.9.3 앱 팝오버에서 **xAI 카드가 정상으로 바뀐 것을 확인**했다(사용자 확인이며 이 Mac에서 화면을 읽은 값은 아니다).

### 수행하지 않은 검증
- 앱 DB나 로그에서 앱 자신의 xAI 판정 값을 읽지 않았다. 번들에 실린 코드의 실제 조회 결과는 PR #145의 Mac 확인(main 코드 CHECK, PR 코드 Operational)에서 확인했고, 팝오버의 실제 화면은 위 사용자 확인으로 갈음한다.
- 재로그인·재부팅 뒤 앱이 뜨는지는 0.9.2 때와 같게 사용자가 다음 재부팅 때 확인한다(경로·BTM 변화 없음).
- 77절의 미확인 항목(마우스 휠·스크롤러 드래그, VoiceOver, 여러 디스플레이의 긴 팁, 앵커 창 경로, 모든 디스플레이가 덮였을 때의 SKIP 출력)은 그대로다.

## 79. xAI 네이티브 JSON 전환(PR #150)의 Mac 후속

2026-11-14. 공통 원본 PR #150(브랜치 `codex/xai-native-status-json`, HEAD `2877a677ba5dee8791e47e52d458e3268cc7a137`)이 xAI 호환 JSON 세 주소(2027-01-31 sunset)를 공식 상태 페이지가 쓰는 `data.x.ai` JSON 두 주소로 바꾼다. 이 브랜치를 base로 한 Mac 종속 PR이며 **버전은 올리지 않았다**(0.9.3 / build 30 그대로, 배포하지 않음). 병합 순서는 AGENTS.md "종속 PR 병합 순서"를 따른다: 이 PR을 #150 브랜치에 먼저 병합 → 합친 최종 HEAD를 양쪽에서 확인 → #150을 main에 병합.

### Mac 변경 (Mac/ 두 파일, 공통 원본·Windows 파일 불변)
| 파일 | 변경 |
|---|---|
| `Mac/MacDetailTipSmoke.cs` | 합성 xAI 카드의 출처 문구가 제거된 `XaiStatusFeed.ComponentsUrl`을 참조해 컴파일이 깨졌다. `SummaryUrl`로 바꿨다(합성 예시, 화면용 긴 줄 확인 목적은 그대로) |
| `Mac/MacApplication.cs` | `new ProviderStatusClient(http)` → `new ProviderStatusClient(http, xaiDiagnostic: LogXaiDiagnostic)`. 새 진단 콜백(summary에 처음 보이는 구성 요소 slug 등)을 기존 `DisplayLog`(통합 로그, 카테고리 `display`)에 한 줄로 남긴다. Windows는 `logs/status-ticker.log` 파일에 쓰지만 Mac은 이미 중복 Provider 경고를 `DisplayLog`로 남기므로 같은 곳을 쓴다. 콜백은 조회 작업 스레드에서 불리고 로그 실패는 판정에 영향이 없다(공통 `XaiStatusFeed`가 예외를 삼킨다) |

### 검증 (임시 worktree, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| 기준 | #150 HEAD `2877a67` + Mac 두 파일 수정 |
| Shared.Tests | `dotnet run … -c Release --property:TreatWarningsAsErrors=true` **292,085건 PASS**(#150 본문과 일치), xAI 합성 검사 **594건** |
| 빌드 | `bash Mac/build.sh` **옵션 없음**, 경고 0 / 오류 0 (수정 전에는 `ComponentsUrl` 참조로 이 브랜치에서 컴파일 실패) |
| smoke 1회 | 종료 코드 0, **SKIP 0**, FAIL 0. `SCREEN: display 1 of 2 … the status item's display 2 is covered … popover is anchored to a smoke-only window` (앵커 창 경로) |
| 실제 공개 상태 조회(저장소 밖 임시 프로브) | #150 HEAD 코드로 `FetchAsync(Xai)`: **Operational**, 사유 "정상 · 진행 중 장애 없음(공식 사건 피드 기준)", `AssessmentIssue` 없음, 진행 사건 ID 없음. 출처 세 개 모두 `[응답 수신]`: RSS(`status.x.ai/feed.xml`)·summary·incidents(`data.x.ai/status/…`). 진단 콜백 호출 0건(처음 보는 slug 없음) |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u`(임시 사본) 후 **1**, 임시 worktree 삭제 |

프로브는 이 Mac의 공개 상태 조회 결과만 확인한 것이며 계정 값이 없다. 프로브의 User-Agent는 임시 프로젝트 버전(`AIBurgerClock/0.9.3`)이다.

### 수행하지 않은 검증
- 실행 중인 앱(0.9.3, 구 호환 JSON 코드)은 건드리지 않았다. 새 출처로의 전환은 #150 병합과 Mac 버전·배포 지시 뒤에 팝오버·상세 출처 문구를 따로 확인해야 한다.
- 비정상 상태의 실제 `data.x.ai` 응답(`info`·`disruption`·`outage`, 진행 사건의 `resolved_at: null`)은 관찰하지 못했다. 공통 합성 검사(594건)로만 확인했다.
- 진단 콜백이 실제로 `DisplayLog`에 한 줄을 남기는 것은 이 시점에 호출 0건이라 눈으로 확인하지 못했다(합성 검사는 공통 원본, Mac 쪽은 로그 한 줄 연결뿐).
- 새 진단 콜백은 처음 보는 slug가 있는 동안 조회마다 한 줄을 남긴다(Windows와 같은 동작, Mac 쪽 중복 억제는 두지 않았다).
- 77절의 미확인 항목(마우스 휠·스크롤러 드래그, VoiceOver, 여러 디스플레이의 긴 팁, 모든 디스플레이가 덮였을 때의 SKIP 출력)은 그대로다.

## 80. 0.9.4 정리

2026-11-14. Mac 0.9.3 / build 30 → **0.9.4 / build 31**. 앱 화면·메뉴·알림·설정·번들 경로는 바뀌지 않고, 공통 원본의 xAI 공식 상태 출처 전환(PR #150)을 번들에 싣는다. 2027-01-31 sunset이 공지된 xAI 호환 JSON 세 주소를 공식 상태 페이지의 공개 JSON 두 주소(`data.x.ai/status/summary.json`·`incidents.json`)로 바꾸고 RSS는 그대로 쓴다. 문서화된 지원 API가 아니라 공개 페이지에서 관찰한 주소이므로 장기 제공은 확인되지 않았다([XAI_STATUS](XAI_STATUS.md), [79절](#79-xai-네이티브-json-전환pr-150의-mac-후속)). 버전 PR(#152)은 버전 필드와 Mac/README만 바꿨다.

### 포함된 변경
| PR | 내용 | 기록 |
|---|---|---|
| #150 | 공통 원본: xAI 출처 전환(`XaiStatusFeed.cs`·`ProviderStatusClient.cs`), 필수 slug 19개(Agent SDK 포함), 진단 콜백과 제외 목록 변경 시에만 기록하는 중복 방지(`1053f15`) | [XAI_STATUS](XAI_STATUS.md), PR #150 코멘트(Mac 확인) |
| #151 | Mac 후속: `MacDetailTipSmoke`의 제거된 `ComponentsUrl` 참조 수정, 진단 콜백을 `DisplayLog`에 연결 | [79절](#79-xai-네이티브-json-전환pr-150의-mac-후속) |

### 버전 필드
`Version` 0.9.4, `AssemblyVersion` 0.9.4.0, `FileVersion` 0.9.4.0, `ApplicationVersion` 31(`CFBundleVersion`). `Info.plist`에는 적지 않는다. `AssemblyVersion`이 공식 상태 조회 User-Agent에 쓰여 UA는 `AIBurgerClock/0.9.4`가 된다.

### 기준
| 항목 | 값 |
|---|---|
| main(작업 시작) | `fe84da2c5662b50bde189010e6c8eafc62e8c374`(PR #150 병합) |
| 버전 변경 커밋(앱 소스) | `6d3159e937989d98567f0acac753775c99f3fb3e` |
| PR #152 병합(배포 기준 main) | `340a35986ae19e07293ac7ec8b940dcb31b69f53` |
| 도구 | SDK 10.0.404, macOS 워크로드 27.2.10000, Xcode 27.2 (0.9.3과 같음) |

### 배포 전 검증 (임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| 빌드 | `bash Mac/build.sh` **옵션 없음**, 경고 0 / 오류 0, bundle **0.9.4 / 31** |
| Shared.Tests | **292,094건 PASS**(SKIP 0) |
| 번들 런타임 | `System.Private.CoreLib`에 10.0.15 문자열 있고 10.0.14는 없음 |
| smoke 1회 | 종료 코드 0, **SKIP 0**, FAIL 0 |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u`(임시 사본) 후 **1**, 임시 worktree 삭제 |

### 저장소 경로 빌드와 교체 (Claude Code 수행, 2026-11-14 14시대)
메인 채팅의 "배포 진행" 지시(PR #152 병합 뒤, main `340a359`)에 따라 AGENTS.md "Mac 배포" 절 순서로 진행했다. 경로 변경이 없어 로그인 항목·옛 번들 폴더 정리는 필요 없었다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 실행 중이던 0.9.3 / 30 앱 1개(PID 25852, 같은 번들 경로). 실행 파일 SHA-256 `de6bdf1f…`(78절 기록과 일치) |
| 빌드 | 14:10:01~14:10:35, `bash Mac/build.sh --quit-running`(옵션 없음). 실행 중인 앱에 종료를 요청해 정상 종료된 뒤 빌드가 이어졌다. 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.9.4**, `CFBundleVersion` **31**, `CFBundleIdentifier` `com.hydron75.aiburgerclock`, `LSMinimumSystemVersion` 27.0, `codesign --verify --deep --strict` 통과(ad-hoc 서명) |
| 번들 런타임 | `System.Private.CoreLib`에 10.0.15 문자열 5개, 10.0.14는 0개 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 33844), 약 1분 뒤에도 1개, 앱의 자식 프로세스 없음 |
| SHA-256 실행 파일 | `af761b2bbcd16040beada4f2762525d2556f2eef28cb9278d3178f4880b9c4f2` |
| SHA-256 앱 DLL | `b8bc12c7191243850e583cfaa7b6f4c53e6d569bbe58f2be8eb77b5edf13c816` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** (등록이 늘지 않았다) |
| 로그인 항목(BTM) | `sfltool dumpbtm`의 항목(식별자 `2.com.hydron75.aiburgerclock`)이 `enabled, allowed`, URL은 같은 번들 경로, Generation 4 그대로. 자동 실행 설정은 건드리지 않았다 |

### 배포 뒤 실제 공개 상태 조회 (새 번들)
저장소 밖 임시 콘솔 프로젝트가 **배포된 번들의 `AI Burger Clock.dll`을 직접 불러** `ProviderStatusClient.FetchAsync(Xai)`를 호출했다(리플렉션, 번들·앱 상태 변경 없음).

| 항목 | 결과 |
|---|---|
| 어셈블리 / UA | 0.9.4.0 / `AIBurgerClock/0.9.4` |
| 판정 | **Operational**, 사유 "정상 · 진행 중 장애 없음(공식 사건 피드 기준)", `AssessmentIssue` 없음, 진행 사건 ID 없음 |
| 출처 | RSS(`status.x.ai/feed.xml`)·summary·incidents(`data.x.ai/status/…`) **세 개 모두 `[응답 수신]`** |
| 진단 콜백 | 1회: `xAI 판정 제외 구성 요소: 없음` |

실행 중인 앱의 통합 로그(`com.hydron75.aiburgerclock:display`)에도 14:10:43에 같은 진단 한 줄이 남았다. 새 번들의 앱이 실제로 새 출처를 조회했고 진단 콜백이 `DisplayLog`까지 연결된다는 것은 이 로그 한 줄로 확인했다(앱이 읽은 판정 값 자체는 읽지 않았다). 프로브와 로그에는 계정 값이 없다.

### 사용자 확인
2026-11-14 사용자가 0.9.4 앱 팝오버에서 **xAI 카드가 정상**이고 **상세 출처에 `data.x.ai` summary·incidents가 표시되는 것을 확인**했다(사용자 확인이며 이 Mac에서 화면을 읽은 값은 아니다).

### 수행하지 않은 검증
- 앱 DB나 로그에서 앱 자신의 xAI 판정 값은 읽지 않았다. 번들에 실린 코드의 실제 조회 결과는 위 프로브로, 팝오버의 실제 화면은 사용자 확인으로 갈음한다.
- 비정상 상태의 실제 `data.x.ai` 응답(`info`·`disruption`·`outage`, 진행 사건의 `resolved_at: null`)과 제외 목록이 실제로 바뀌는 상황은 관찰하지 못했다. 공통 합성 검사로만 확인했다.
- 재로그인·재부팅 뒤 앱이 뜨는지는 사용자가 다음 재부팅 때 확인한다(경로·BTM 변화 없음).
- 77절의 미확인 항목(마우스 휠·스크롤러 드래그, VoiceOver, 여러 디스플레이의 긴 팁, 모든 디스플레이가 덮였을 때의 SKIP 출력)은 그대로다.

## 81. Gemini 한도 자동 조회 중단(PR #156)의 Mac 반영

2026-11-16. Antigravity 공식 FAQ가 소비자 요금제에서 제3자 앱이 `agy`를 감싸 실행하는 것을 지원하지 않는다고 안내해, 공통 원본(PR #156, 브랜치 `codex/disable-gemini-quota`)이 Gemini 한도 자동 조회 실행 코드를 제거했다. Gemini 한도 박스는 고정 안내만 보이고, 송신 v2는 Gemini를 `none`으로 보내며, 공식 상태 카드와 장애 알림은 유지한다. 이 절은 그 브랜치를 base로 한 Mac 종속 PR의 기록이다. 버전은 올리지 않았고 배포하지 않았다. 앱 번들·로그인 항목·실행 중인 앱은 건드리지 않았다.

### 배경: API 키 방식은 대안이 되지 못했다 (2026-11-16, 읽기 전용 조사)
Gemini 한도를 Google AI Studio API 키 방식으로 바꿀 수 있는지 임시 `HOME`·환경 변수 키(입력은 사용자가 직접, 어디에도 남기지 않음)로 시험했다. 같은 키로 모델을 1회 호출해 성공하고 인증이 API 키로 잡혔지만, 그 뒤와 5분 뒤의 `agy -p /usage --output-format json`은 `command.data.groups`가 **빈 배열**이었다. 구독 한도와 API 키 한도의 어느 쪽 값도 나오지 않았다. 세션 전용 `--settings`(1.5.9 `--help`에는 있으나 공식 문서에는 없음)로도 같았다. 값·계정 정보는 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 공통 PR #156 HEAD(base) | 처음 `cf7c98d5021e9e1087c4fc746f8519d993a47ec6` → 갱신 `39517278ffd294c9f3e058be331d73ab21d7e2c9`(아래 "#156 갱신(3951727) 반영") |
| Mac 커밋 | 화면·native 검사 `1dd6984a764d5b8471b21602019eba28a31f03d3` → 수정(아래 "1차 smoke 실패") `3a101784d58ded667a8e7dfe038317781bc5afe0` → #156 갱신 병합 `1365fc6eded479e0d31aba26ffb868b301bab4c6` → 새 상세 문구 검사 `04630ddf3e870ed103969a11cb9d034931909146` |
| 도구 | SDK 10.0.404, macOS 워크로드 27.2.10000, Xcode 27.2 |

### 바뀐 것 (Mac 파일만, 공통 원본은 고치지 않음)
- `MacStatusPanel.cs`: 공통 메타 줄 문구가 비어 있으면(Gemini 고정 안내) 그 줄을 숨기고, 숨김이 바뀔 때 한도 영역 높이를 다시 맞춘다. 안내 한 줄이 전체 폭에 잘리지 않고 들어가는지(`TextFits`)·메타 줄 숨김·박스 높이를 읽는 smoke용 접근자를 더했다.
- `MacGeminiQuotaOffSmoke.cs`(`MacGeminiModelRowSmoke.cs`를 대체): Gemini 입력 8가지(옛 값 현재·이전, 64개 창+긴 오류, 조회 중, 캐시 오류, 실패, 대기, 창 없음)가 무엇이든 ① 행 ID는 `""` 하나 ② 막대 수는 Gemini 입력이 없을 때와 같음 ③ 행 문구는 고정 안내와 같고 잘리지 않음 ④ 상세는 같은 고정 문구이며 숫자·입력의 오류 문구가 없음 ⑤ 박스·팝오버·한도 영역 높이가 입력에 따라 바뀌지 않음 ⑥ Gemini 조기 초기화 기록을 넘겨도 무시 ⑦ 안내가 일반 텍스트로 한 번 읽힘 ⑧ 1280x800·1024x640에서 잘리지 않고 스크롤로 닿음을 검사한다.
- `MacApplication.cs`: 표준 박스 검사를 새 동작으로 바꿨다(Gemini 행 문구 → 고정 안내, 막대 8 → 6개, 시간층 검사 대상에서 Gemini 제외). 입력의 옛 값(5시간·주간)은 일부러 남겨 "보이지 않음"을 증명한다.
- `MacDetailTipSmoke.cs`: 64개 창 긴 상세 검사를 Claude 합성 값으로 옮기고, Gemini 상세는 짧은 고정 문구임을 검사한다.
- `MacQuotaRowSmoke.cs`·`MacQuotaRowImages.cs`: 긴 이름·이름/값 분리 검사를 Claude 박스로 옮겼다.
- `MacPollingDiagnosticSmoke.cs`: Regular·LowRemaining(90/90.5/99.9%)을 Claude로 옮기고, Gemini 강제 Refresh가 클라이언트를 호출하지 않고 진단 항목도 쓰지 않음을 추가했다. 반복 256개 검사는 Codex·Claude만 쓴다. Provider 상세는 세 Provider의 1시간 정책 문구와 Gemini의 고정 문구를 나눠 검사한다.
- `MacXaiQuotaSmoke.cs`·`MacQuotaLayoutKeySmoke.cs`·`MacEarlyResetSmoke.cs`: 막대 수(8→6, 7→5)·한도 영역 높이 기준(네 박스가 더는 항상 340pt를 넘지 않음)을 새 동작에 맞췄고, Gemini 박스가 넘긴 창 ID를 따르지 않음·조기 초기화 기록이 Gemini에 닿지 않음을 추가했다.
- 화면 색 자산(`BarGemini`)·`MacControls`의 Gemini 막대 색 검사는 그대로 둔다(쓰이지 않는 색일 뿐 동작 영향 없음).

### 검증 (임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| Shared.Tests | **291,685건 PASS**(PR #156 본문 수치와 같음) |
| 빌드 | `bash Mac/build.sh` **옵션 없음**, 경고 0 / 오류 0, bundle 0.9.4 / 31(버전 그대로) |
| smoke 1차 | **FAIL** — `Quota area 340pt does not fit its 336pt of boxes.` 원인: Gemini 박스의 빈 메타 줄이 구조 변경 시점의 높이 계산에는 남아 있다가 그 뒤에 숨겨져, 네 박스(336pt)보다 한도 영역(340pt)이 4pt 커 실제 팝오버에 빈틈이 생길 수 있었다. 화면 코드의 버그로, 숨김을 높이 계산 전에 하고 숨김이 바뀔 때 다시 맞추도록 고쳤다(`3a10178`) |
| 폴링 진단 smoke 로직 | 앱 없이 저장소 밖 콘솔 프로젝트로 `MacPollingDiagnosticSmoke`를 1회 실행해 PASS 확인(앱을 띄우지 않는 검사) |
| popover 생략 시험 1회 | 임시 사본에서만 화면 가드를 "덮임"으로 강제(커밋 안 함)해 popover·통계 창 없이 앱 smoke 전체를 1회 실행: 종료 코드 0. 최종 확인 전에 남은 단언을 확인하려는 목적이며, 이 시험은 최종 결과로 세지 않는다 |
| **smoke 최종 1회** | 종료 코드 0, **SKIP 0**, FAIL 0(`PASS: …`). 화면 가드: 메뉴바 디스플레이, 전체 화면 앱 없음. 팝오버 380x895pt(이 화면 사용 가능 936pt), 1280x800 751pt·1024x640 591pt 잘리지 않음, 팁 8개가 화면에서 같은 폭으로 표시·제거. Gemini 검사 요약: 입력 8가지, 박스 42pt(xAI 박스 64pt), 막대 6개 그대로, 네 박스 336pt가 한도 영역 상한 340pt 안에 들어 이 화면에서는 스크롤 없음(작은 화면에서는 스크롤) |
| 앱이 agy를 실행하지 않음 | smoke 동안 0.1초 간격으로 프로세스 목록을 104회(약 14.8초) 표본: smoke 프로세스의 자식 프로세스가 한 번도 없었고, `agy` 프로세스는 전체 목록에서도 0줄. 표본 간격보다 짧게 살아 있는 프로세스는 볼 수 없는 한계가 있다 |
| 합성 리뷰 이미지 확인 | smoke가 저장한 합성 이미지에서 Gemini 박스가 제목 "Gemini"와 안내 한 줄만 보이고 막대·시간층·빈 줄이 없음을 눈으로 확인했다(이미지는 커밋하지 않음). 상세 팁은 같은 고정 문구 |
| LaunchServices | smoke 뒤 등록 수 2 → `lsregister -u`(임시 사본) 후 **1** |
| 정리 | 임시 worktree·시험 폴더 삭제, 이전 API 키 시험 폴더 삭제 |

### #156 갱신(3951727) 반영 (2026-11-16)
#156에 커밋이 더해져(HEAD `39517278…`) 최신 `codex/disable-gemini-quota`를 이 브랜치에 merge했다(충돌 없음, 강제 푸시 없음). 공통 변경: Gemini 상세가 **4줄 고정**(`QuotaPanelModel.GeminiUnavailableDetail`: "Gemini 한도 · 조회 안 함" / "Antigravity 약관상 앱에서 자동 조회하지 않습니다." / "근거: https://antigravity.google/docs/faq.md" / "공식 서비스 상태는 상태 카드에서 확인하세요.")이 되고, `GeminiScope`·`GeminiScopeDetail`·`ParseGemini`·`MacCliPaths`의 Gemini(agy) 후보·미도달 표시 분기, 검사 `GeminiQuotaTests`·`GeminiModelQuotaTests`가 제거됐다. 행 문구(`GeminiUnavailableText`)는 그대로다. Mac 소스는 제거된 심볼을 쓰지 않아 컴파일 오류는 없었고, 옛 상세(행 문구를 포함하는 긴 문구)를 기대한 smoke 단언만 바꿨다(공통 원본은 고치지 않음).
- `MacGeminiQuotaOffSmoke.cs`: 입력 8가지 모두 상세가 `GeminiUnavailableDetail`과 같고 정확히 위 4줄인지 검사한다. 팁이 고정 폭 320pt에서 잘리지 않고 배치되는지(`MacDetailTip.Measure`)도 추가했다. 옛 "숫자 없음·입력 오류 문구 없음" 단언은 4줄 일치로 대체돼 불필요해졌다.
- `MacDetailTipSmoke.cs`: Gemini 상세가 긴 상세 옆에서도 같은 4줄이고, 화면의 Gemini 박스(`QuotaDetail`)가 그 문구와 같은지 검사한다.
- `MacPollingDiagnosticSmoke.cs`: Gemini 상세가 고정 문구이고 조회 주기 문구가 없음을 새 상수로 검사한다.

| 항목(2차, 임시 사본) | 결과 |
|---|---|
| Shared.Tests | **291,495건 PASS**(#156 갱신 수치와 같음) |
| 빌드 | `bash Mac/build.sh` **옵션 없음**, 경고 0 / 오류 0 |
| smoke 1회 | 종료 코드 0, **SKIP 0**, FAIL 0. 화면 가드: 메뉴바 디스플레이, 전체 화면 앱 없음. 팝오버 895pt, 팁 8개가 같은 폭으로 표시·제거 |
| 앱이 agy를 실행하지 않음 | 0.1초 간격 표본 107회(smoke 실행 중): smoke 프로세스의 자식 0, `agy` 줄 0(표본 간격보다 짧은 프로세스는 볼 수 없음) |
| 합성 리뷰 이미지 | smoke가 저장한 Gemini 한도 팁이 위 4줄로 나옴을 눈으로 확인(이미지는 커밋하지 않음) |
| LaunchServices | smoke 뒤 2 → `lsregister -u` 후 **1**, 임시 사본·시험 폴더 삭제 |

1차(`cf7c98d` 기준) 검증은 위 표대로 남기며, 이 2차가 현재 HEAD의 기준이다. 폴링 진단 smoke는 앱 전체 smoke에 포함돼 돌았다(별도 앱 없는 시험은 하지 않음).

### 현재 배포된 Mac 앱 (관찰, 변경 없음)
이 PR이 병합·배포되기 전까지 배포된 0.9.4 앱은 이전 소스라 **`agy -p /usage`를 계속 자동 실행한다**(조회 주기 1시간). 새 버전 배포 전에 이를 멈출지는 메인 채팅이 정한다(앱을 정상 종료해 두는 방법이 Windows와 같다). 이 PR은 앱을 종료·교체하지 않았다.

### 수행하지 않은 검증
- 실제 VoiceOver 낭독은 확인하지 못했다. 안내가 막대 없는 일반 텍스트 한 개로 읽히는 구조(막대로 대체되지 않음, 접근성 라벨 중복 없음)만 smoke로 확인했다.
- 실제 계정·실제 `agy` 조회는 하지 않았다(앱이 실행하지 않는지만 프로세스 표본으로 확인).
- 배포된 앱이 새 소스로 바뀐 뒤의 팝오버 화면은 아직 없다(배포는 메인 채팅 지시 뒤).
- 77절의 미확인 항목(마우스 휠·스크롤러 드래그, 여러 디스플레이의 긴 팁, 모든 디스플레이가 덮였을 때의 SKIP 출력)은 그대로다.

## 82. 0.9.5 정리 · 배포

2026-11-16. Mac 0.9.4 / build 31 → **0.9.5 / build 32**. 앱 코드 변경 없이 공통 원본의 Gemini 한도 자동 조회 중단(PR #156)과 Mac 반영(PR #157)을 번들에 싣는다. 이 앱은 Antigravity CLI `agy`를 실행하지 않고 Gemini 한도를 조회하지 않는다. 자세한 동작은 [81절](#81-gemini-한도-자동-조회-중단pr-156의-mac-반영).

### 버전 필드
`Version` 0.9.5, `AssemblyVersion` 0.9.5.0, `FileVersion` 0.9.5.0, `ApplicationVersion` 32(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 버전 변경 커밋(앱 소스) | `b9b4c47d…`(PR #158, 브랜치 `claude/mac-0-9-5`) |
| PR #158 병합(배포 기준 main) | `3ec83eb29808d4c8dac89cdb64e06d78fa509605` |
| 도구 | SDK 10.0.404, macOS 워크로드 27.2.10000, Xcode 27.2 (0.9.4와 같음) |

### 배포 전 검증 (임시 사본, 저장소 경로 아님, PR #158 본문과 같음)
Shared.Tests **291,495건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, smoke 1회 종료 코드 0·**SKIP 0**·FAIL 0, smoke 동안 프로세스 표본 103회에서 자식 0·`agy` 0줄, LaunchServices 2 → `lsregister -u` 후 1.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-16 07시대)
메인 채팅의 "배포 진행" 지시(PR #158 병합 뒤, main `3ec83eb`)에 따라 AGENTS.md "Mac 배포" 절 순서로 진행했다. 경로 변경이 없어 로그인 항목·옛 번들 폴더 정리는 필요 없었다.

| 항목 | 결과 |
|---|---|
| 시작 전 | **실행 중인 앱 없음**(0.9.4 앱이 재부팅·종료 등으로 이미 내려가 있었다). `--quit-running`은 종료할 대상이 없어 그대로 통과 |
| 빌드 | `bash Mac/build.sh --quit-running`(옵션 없음), 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.9.5**, `CFBundleVersion` **32**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 71315), 앱의 자식 프로세스 없음 |
| SHA-256 실행 파일 | `6de35854e24deeb4a4b0579f3ba04683938925fcbba7911e1c01a7b75c742ace` |
| SHA-256 앱 DLL | `28c315bbb341c0f06b4300dd470ff8baf16179e8917a2af3e7b83cad2f0d75b1` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |
| 로그인 항목(BTM) | 식별자 `2.com.hydron75.aiburgerclock`가 `enabled, allowed`, URL은 같은 번들 경로, Generation 4 그대로. 자동 실행 설정은 건드리지 않았다 |
| **agy 미실행 확인** | 실행 후 약 6초 뒤부터 0.25초 간격 40회(약 10초), 이어서 0.1초 간격 100회(약 10초) 프로세스 목록을 표본: `agy` 프로세스 **0줄**, 앱의 자식 프로세스 0. 시작 직후 6초와 표본 간격보다 짧게 살아 있는 프로세스는 볼 수 없는 한계가 있다. 앱 통합 로그(`subsystem`) 조회는 0줄이라 근거로 쓰지 않았다 |

### 사용자 확인 (2026-11-16, 배포된 0.9.5 실제 화면)
사용자가 직접 확인해 알려 왔다(Claude Code가 화면을 본 것이 아님). 실제 계정 값은 적지 않는다.
- Gemini 한도 박스가 **안내 한 줄**로만 보인다.
- Gemini 한도 박스에 마우스를 올리면 팁이 **4줄**로 나온다.
- Gemini **상태 카드**는 그대로 보인다.

### 수행하지 않은 검증
- 실제 VoiceOver 낭독, 실제 계정·`agy` 조회는 하지 않았다.
- 시작 직후 6초 동안의 프로세스 표본은 없다(실행 뒤 대기 시간).
- 77절의 미확인 항목(마우스 휠·스크롤러 드래그, 여러 디스플레이의 긴 팁, 모든 디스플레이가 덮였을 때의 SKIP 출력)은 그대로다.

## 83. 0.9.6 Gemini 앱 사용량(웹 페이지) 읽기

2026-11-21. 메인 채팅 지시 "PR C"로, 공통 원본의 Gemini 앱 웹 사용량 모델·파서·정책(PR #163, main `034655a`)에 Mac 쪽 **리더·로그인 창·메뉴**를 붙였다. Mac 0.9.5 / build 32 → **0.9.6 / build 33**. Mac 파일만 바꿨고 공통·Windows 파일은 바꾸지 않았다. 배포는 하지 않았다("배포 진행" 지시 대기). `agy`는 계속 실행하지 않는다(81절 그대로).

### 사전 조사: 읽기 가능성 probe (2026-11-21, PR 없음)
저장소 밖 최소 앱(`WKWebView`, 같은 .NET macOS)으로 사용자가 직접 로그인해 확인했다. 기본 UA·기본 설정에서 로그인이 막히지 않았고, `/usage?hl=en`의 사용량 영역을 화면 문구로 읽을 수 있었다(ARIA 수치 없음). 창을 최소화하거나 `orderOut`해도 같은 문구가 읽혔고, 앱을 다시 켜도 재로그인이 필요 없었으며, 빈 저장소의 `/usage`는 `gemini.google.com/app`으로 이동했다. 값은 일반 브라우저와 사용자가 확인해 일치했다. 사용량 4행 아래 "업그레이드" 구간은 로드마다 있거나 없었다(숨김과 무관). probe 앱·폴더·웹 데이터는 삭제했다. 계정 값은 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| base(main) | `034655a9adf486eb2c85e2b7cfde20684cf71001`(PR #163 squash 병합) |
| 도구 | SDK 10.0.404, macOS 워크로드 27.2.10000, Xcode 27.2 (0.9.5와 같음), 옵션 없는 빌드 |

### 버전 필드
`Version` 0.9.6, `AssemblyVersion` 0.9.6.0, `FileVersion` 0.9.6.0, `ApplicationVersion` 33(`CFBundleVersion`).

### 구현 (Mac 파일만)
| 파일 | 내용 |
|---|---|
| `MacGeminiUsageReader.cs` | `IGeminiUsagePageReader`. 읽을 때마다 숨김 `NSWindow`(1100x800, `orderOut`, 보인 적 없음)+`WKWebView` 하나를 앱 전용 데이터 저장소로 만들어 `GeminiUsagePage.Url`을 로드, `didFinish` 뒤 공통 `ReadScript`를 바로 한 번, 이어 250ms 간격 20회(최대 5초) 다시 읽고 창을 해제한다. `/usage`를 벗어나도 즉시 끝내지 않고 5초 창 동안 계속 확인해, `/usage`로 돌아와 두 구간이 읽히면 그 결과를, 끝까지 다른 페이지면 마지막 최종 URL(scheme+host+path)을 돌려준다(읽을 수 없는 답은 직전 페이지를 덮지 않는다). 로드+읽기 합쳐 30초 초과·탐색 오류·웹 프로세스 종료는 `LoadFailed`(취소는 취소). 메인 스레드에서 실행하고 `ProcessInfo` activity(유휴 시스템 잠자기는 허용)로 App Nap을 막는다. `MacGeminiPageReading`은 AppKit 없이 재시도·URL 정리를 담당한다 |
| `MacGeminiWebKit.cs` | 앱 전용 데이터 저장소 `WKWebsiteDataStore.Create(고정 식별자)`. 숨은 화면은 자동 재생 금지·재생 일시정지, 새 창(`createWebView`)·카메라/마이크 거부, https가 아닌 주 프레임 이동 취소, https 주 프레임 이동은 모두 따라간다(숨은 화면도: Google이 로그인 상태에서 `accounts.google.com`을 거쳐 세션을 갱신하고 돌아올 수 있다. 2026-11-21 메인 검토로 도메인 이탈 차단 제거). 숨은 화면에서는 입력·자동 채움을 하지 않는다. UA와 그 밖의 설정은 기본값 |
| `MacGeminiLoginWindow.cs` | 보이는 로그인 창(같은 저장소·같은 거부). 사용자가 직접 로그인한다. `/usage`가 열리면 닫고 성공 처리. 로그인 호스트를 거쳐 Gemini로 돌아오면 `/usage`를 한 번 열어 확인하고, 로그아웃 상태면 창을 그대로 둔다. 로그인 없이 닫으면 아무것도 바뀌지 않는다 |
| `MacGeminiWebController.cs` | 오른쪽 클릭 메뉴의 `Gemini 사용량` 하위 메뉴(`로그인…`·`끄기`·`로그아웃`)와 동작. 로그인 성공 → 설정 저장 + `SetGeminiWebEnabled(true)`. 끄기 → `SetGeminiWebEnabled(false)`만(로그인·기록 유지). 로그아웃 → 끄기 → `DeleteGeminiWebQuotaAsync` → 로그인 창 닫기·읽기 대기 → 데이터 저장소 삭제 → 설정 정리. 삭제를 확인하지 못하면 오류로 알리고 다시 쓸 수 있게 둔다. `로그아웃` 항목은 진행 중(busy)일 때만 비활성이고 그 밖에는 항상 활성이다(2026-11-21 메인 검토; 로그인 확인 기록이 없어도 저장소에 세션이 있을 수 있어서) |
| `MacGeminiWebSettings.cs` | 켜짐·로그인 여부 두 값을 DB 옆 `gemini-web.settings`에 저장(계정 정보 없음). 공통 `UsageStore`에 이 설정 키가 없고 공통 파일은 Mac에서 고치지 않으므로 Mac 전용 파일로 두었다. 파일이 없거나 읽을 수 없으면 꺼짐 |
| `MacApplication.cs` | 시작 시 설정을 읽어 리더를 항상 등록하고, 설정이 켜짐이면 활성·아니면 꺼짐으로 `AccountQuotaMonitor`를 만든다. **수동 Refresh(버튼·메뉴)에서만** `RequestGeminiWebRefresh`를 부른다. 잠자기 복귀·네트워크 복구는 연결하지 않았다. 종료 때 로그인 창을 닫는다 |
| `MacGeminiWebSmoke.cs` | 아래 native 검사 |

### 저장소 방식과 로그아웃
`WKWebsiteDataStore`의 식별자 API(`Create(NSUuid)`·`Remove(NSUuid)`·`FetchAllDataStoreIdentifiers`)가 이 SDK 바인딩에 있어 **식별자 저장소**를 쓴다(기본 저장소 대체 경로는 만들지 않았다). 로그아웃은 저장소를 식별자로 제거한다. 시험(저장소 밖 일회용 코드, 별도 UUID, 커밋 안 함, 계정 없음):
- 저장소를 만들고 `localStorage`·쿠키를 심은 뒤 웹 화면이 살아 있으면 제거가 **실패**한다(앱은 실패로 판정해 보고). 웹 화면·창을 해제한 뒤 제거하면 약 0.5초에 성공하고 목록에서 사라지며, 같은 식별자로 다시 만들면 데이터가 비어 있다. 만든 적 없는 저장소의 제거는 성공(할 일 없음)으로 판정한다.
- **발견한 문제와 수정:** 프로세스에서 WebKit을 처음 쓰는 호출이 `FetchAllDataStoreIdentifiers`이면 앱이 `SIGSEGV`로 죽는다(WebKit 내부). 앱을 켜자마자(읽기 전에) 로그아웃하면 걸릴 경로라서, 목록 조회 전에 메모리 전용 저장소로 WebKit을 먼저 초기화한다. 수정 뒤 같은 시험에서 첫 호출이 로그아웃 경로여도 정상이었다.
- 쿠키·토큰을 읽는 API는 쓰지 않았다(`WKHTTPCookieStore` 사용 없음). 시험 중 만들어진 잔여 폴더(`~/Library/WebKit`·`Caches`의 앱 번들 ID 폴더)와 시험 사본은 삭제했다.

### 검증 (임시 사본, 저장소 경로 아님)
- **Shared.Tests:** 291,593 assertions PASS (Windows 기준선과 같은 수). 이 로그에는 SKIP 줄이 없다(기준선 SKIP 1과의 차이는 메인에서 확인).
- **`Mac/build.sh`(임시 사본, 옵션 없음):** 경고 0 / 오류 0.
- **native `--smoke-test`(임시 사본, 메인 검토 반영 뒤 최종 HEAD 기준 1회):** 종료 코드 0, FAIL 0. 새 검사: 읽기 흐름(바로 준비·250 ms 늦게 나타남·요소 없음 5 s 뒤 형식 변경·쿼리/조각 제거된 URL, **다른 호스트에 5 s 머묾 → 로그인 필요, 다른 호스트를 거쳐 `/usage`로 복귀 → 정상, 복귀 뒤 값 지연 표시 → 정상, 이동 중 읽을 수 없는 답은 직전 페이지 유지**, 읽을 수 없는 답 → 조회 실패, 취소), 메뉴(`Gemini 사용량` 하위 메뉴 3개 항목, 6개 상태별 활성/비활성 — `로그아웃`은 진행 중이 아니면 항상 활성, 설정 파일 왕복·깨진 파일, 가짜 백엔드로 로그아웃 순서 `끄기 → 로그인 창 닫기 → 캐시 삭제 → 읽기 대기 → 저장소 제거`, 세션 기록이 없어도 로그아웃 정리 실행, 단계 실패·예외 뒤 재시도, 종료 때 로그인 창 닫힘), 패널 여섯 장면(꺼짐 / 로그인 필요 / 정상 / 형식 변경 / 조회 실패 이전 값 없음·있음)이 박스·팁·메뉴에 맞는 문구로 나오고 320 pt에서 맞음, 1280x800·1024x640 창에 들어감. 모두 합성 입력이며 실제 계정·실제 Google 페이지는 쓰지 않았다.
- **`agy` 샘플링:** smoke 동안 0.1 s 간격 `ps` 표본에서 `agy` 프로세스 0건.
- **독립 코드 리뷰(opus, 작성에 관여하지 않은 새 에이전트):** 일곱 건 중 다섯 건을 고쳤다 — (1) JS 평가가 취소·30 s 제한을 무시함 → 평가를 취소 가능하게(기다림만 중단), (2) 로드 뒤 스크립트 리디렉션이 막힌 경우를 "다른 곳으로 이동"으로 판정, (3) 이미 취소된 읽기가 WebView를 만들던 것, (5) 캐시 삭제 실패가 저장소 제거를 막던 것(각 단계를 모두 실행하고 하나라도 실패하면 세션 표시를 남겨 재시도), (6) 끄기 저장 실패 시 메뉴와 실제 상태가 달라지던 것(메모리 상태를 먼저 갱신). (4)는 고치지 않고 아래에 기록한다. (7)은 추측성이라 두었다.
- **메인 검토 반영(2026-11-21, PR #164 `7b687f7` 이후):** (1) 숨김 리더의 도메인 이탈 차단을 없앴다. https 주 프레임 이동은 모두 허용하고, `/usage`를 벗어나도 즉시 끝내지 않는다. 5 s 재시도 창 동안 계속 확인해 `/usage`로 돌아와 두 구간이 읽히면 그 결과를, 끝까지 다른 페이지면 마지막 최종 URL(scheme+host+path)을 돌려준다(전체 30 s 제한은 그대로). 숨김 창에서는 입력·자동 채움을 하지 않는다. 이 때문에 위 리뷰 지적 (2)(로드 뒤 막힌 이동 판정)의 코드는 사라졌다. (2) `로그아웃` 항목은 진행 중일 때만 비활성이고 그 밖에는 항상 활성이다. 이로써 리뷰 지적 (4)(로그인 확인 없이 세션이 남은 경우 로그아웃 불가)도 해소됐다. 설정은 Mac 전용 파일로 확정됐다.
- **Codex 리뷰 반영(P2):** 읽기 완료 판정을 "`Weekly limit`·`% used` 문구 포함"에서 "5시간 부분(제목 앞)과 주간 부분(제목 뒤)에 각각 `% used`와 `Resets`가 있음"으로 바꿨다. 주간 값이 아직 채워지지 않은 중간 스냅샷은 다시 읽는다(합성 검사: 부분→완성 = 3회째 정상, 계속 부분 = 5 s 뒤 형식 변경). 처음에는 공통 파서(`Parse`)로 판정했으나 현재 시각·시간대에 따라 합성 입력이 거부돼 smoke가 실패했고(`a page that is ready was not read once and accepted`), 시계가 필요 없는 구조 판정으로 바꿨다. 최종 판정은 어디까지나 공통 파서가 한다.
- **남은 확인:** 처음부터 숨긴 창으로 읽히는지는 사용자 수동 확인 1번에서 판정한다. 실패하면 메인에 보고한다(대안: 시험 때와 같은 순서, 곧 보였다가 숨김).
- **공통 문구 상수(Codex P1, 메인 결정 옵션 B):** 메뉴 제목 4개(`Gemini 사용량`·`로그인…`·`끄기`·`로그아웃`)를 루트 `GeminiWebText.cs`로 옮기고 `Shared/SharedSources.props`에 등록했다. 메뉴 구성·순서·피드백 문장은 Mac에 그대로다. 동작 변화 없음(smoke는 제목을 글자 그대로 비교). Windows 컴파일(`dotnet build AiBurgerClock.csproj -c Release -warnaserror -p:EnableWindowsTargeting=true`) 경고 0 / 오류 0, Shared.Tests 291,593 PASS, `Mac/build.sh` 경고 0 / 오류 0, smoke 종료 코드 0. Windows 실제 검사는 ChatGPT가 PR HEAD로 진행한다.
- **잔여 정리:** 임시 사본은 `lsregister -u` 후 삭제하고 LaunchServices 등록 수 1을 확인했다.

### 사용자 수동 확인 (실제 WKWebView, 2026-11-21, 배포된 0.9.6 / build 33 = `30a4932` 빌드)
사용자가 실제 계정으로 확인했고, 결과는 숫자·계정 정보 없이 적는다.

| # | 항목 | 결과 |
|---|---|---|
| 1 | 로그인 뒤 창 자동 닫힘, 조회 켜짐 | 정상 |
| 2 | 박스 값이 같은 시점 브라우저의 `/usage`와 일치 (처음부터 숨긴 창으로 읽는 방식) | 정상 |
| 3 | 15분 자동 갱신 | 정상 |
| 4 | `끄기` / `로그인…`로 다시 켜기 | 정상 |
| 5 | `로그아웃` 뒤 `로그인…`을 누르면 로그인을 요구 | 정상 |
| 6 | 창을 열지 않은 채 수 시간 뒤에도 15분마다 갱신 | **병합 후 관찰 항목** (이번에 확인하지 않음) |
| 7 | 앱 재시작 후 켜짐 유지 | 정상 |

항목 번호는 아래 확인 전 목록과 같다(메인 지시문의 "5번"은 6번 항목을 가리킨다).

1. 메뉴바 오른쪽 클릭 → `Gemini 사용량` → `로그인…`: 창이 뜨고, 직접 로그인(2단계 포함) 뒤 창이 저절로 닫히며 Gemini 박스에 5시간·주간 막대가 나타나는가.
2. 박스 값이 같은 시점 일반 브라우저의 `/usage`와 일치하는가.
3. 켠 채로 15분 뒤 값이 자동으로 갱신되는가(팁의 조회 시각).
4. `끄기` → 박스가 `꺼짐 · 로그인하면 Gemini 앱 사용량 조회`로 바뀌고, `로그인…` → 재로그인 없이 바로 켜지는가.
5. `로그아웃` → 박스가 꺼짐으로 바뀌고, `로그인…`을 다시 누르면 로그인을 요구하는가.
6. 창을 열지 않은 채(숨김) 수 시간 뒤에도 15분마다 갱신되는가.
7. 앱 재시작 후 켜짐 상태가 유지되는가.

### 수행하지 않은 검증
- 숨김 상태로 수 시간 뒤의 자동 갱신(병합 후 관찰). 이 앱 코드로 실제 Google 페이지를 연 확인은 위 사용자 수동 확인이 전부다.
- 로그인 창에서 Google이 새 창·패스키 등 다른 방식을 요구하는 경우(새 창은 거부한다).
- 실제 VoiceOver 낭독, 숨김 상태 수 시간 뒤의 갱신, 잠자기 복귀 뒤 첫 갱신 시각.
- 로그인 필요·형식 변경 상태를 실제 페이지로 만든 확인(합성 입력으로만 확인).

### 배포 (2026-11-21, 메인 "배포 진행" 지시, 사용자 수동 확인용)
- **소스:** PR #164 브랜치 `30a4932`(작업 트리 깨끗한 상태에서 저장소 경로 `bash Mac/build.sh --quit-running`, 실행 중이던 0.9.5는 종료 요청으로 정상 종료). 빌드 경고 0 / 오류 0, Shared.Tests 291,593 PASS.
- **실행 후 확인:** 번들 버전 0.9.6 / build 33, `codesign --verify --deep --strict` 통과, 프로세스 1개, LaunchServices 등록 수 1.
- **SHA-256:** 실행 파일 `ea3b7774e8ff9c7a03896d3943840d62eba0f531f58d952aac6d5c78cf25bc02`, 앱 DLL `df68c351ce05c333590e0d5b2daa08b9dc2c30036def36cd66b02c4e94b53a4d`.
- 이 빌드는 공통 문구 상수 이동(위) 이전 소스이며, 병합 HEAD와의 코드 차이는 상수 이동뿐이다. 팝오버의 실제 화면 문구와 Gemini 로그인·읽기는 사용자 수동 확인으로 따로 적는다.

### 병합과 Windows 확인 (2026-11-21)
- **Windows 확인(ChatGPT, PR #164 `773966d`):** 빌드 경고 0 / 오류 0, Shared.Tests 291,593, self-test 292,736.
- **병합:** PR #164가 main에 병합됐다(병합 HEAD `773966d`, 병합 커밋 `d5fdc2d`). 사용자가 수동 확인한 실행 빌드(`30a4932`)와 병합 HEAD의 코드 차이는 메뉴 문구 상수의 `GeminiWebText.cs` 이동뿐이다(위 "공통 문구 상수"). 재배포는 하지 않았고, 실행 중인 앱은 계속 `30a4932` 빌드다. 다음 배포는 메인 지시 때 병합 HEAD로 한다.

## 84. 0.9.7 정리 (xAI 공지 판정 포함)

2026-11-21. Mac 0.9.6 / build 33 → **0.9.7 / build 34**. 앱 코드 변경 없이 공통 원본의 xAI 정보 공지·RSS ACTIVE 단계 처리(PR #167)를 번들에 싣는다. 배포는 아래 "저장소 경로 빌드와 실행"에 기록했다.

### 버전 필드
`Version` 0.9.7, `AssemblyVersion` 0.9.7.0, `FileVersion` 0.9.7.0, `ApplicationVersion` 34(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #167 병합) | `5f9795468e6a804f378571d11de19aa9ee4ead5c` |
| 버전 변경 커밋(앱 소스) | `8fa5696…`(브랜치 `claude/mac-0-9-7`, 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 공통 변경
xAI의 정보 공지(summary·RSS `info`, incidents `impact=none`)를 정상 공지로 처리하고, RSS `ACTIVE` 단계를 인식한다. 정상일 때 카드 둘째 줄에 `공지: …`가, 상세에 공지 제목·관련·사건 ID가 나온다. 같은 ID의 실제 장애가 확인되면 장애(STOP/HOLD 판정)가 우선하고 공지만으로는 HOLD 알림이 나지 않는다. Mac은 카드 문구를 `StatusPanelModel`에서 그대로 받아 표시하며 코드 변경이 없다([MacStatusPanel.cs](Mac/MacStatusPanel.cs)의 카드 필드 일치 검사 그대로). #167 공통 확인 결과: Shared.Tests 291,593 → 291,619(xAI 629건), Mac 파일 변경 없음.

### 배포 전 검증 (임시 사본, 저장소 경로 아님)
Shared.Tests **291,619건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 버전 0.9.7 / 34, native `--smoke-test` 1회 종료 코드 0·FAIL 0·SKIP 0. 임시 사본은 `lsregister -u` 후 삭제했고 LaunchServices 등록 수는 1이다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-21, 메인 "배포 진행" 지시)
PR #168 병합 뒤 main `416ba7b153c9bb6934db02070d4396aa982b0286`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.9.6 앱 실행 중(PID 39895). `--quit-running`이 종료를 요청했고 앱이 정상 종료됨 |
| 빌드 | `bash Mac/build.sh --quit-running`, Shared.Tests 291,619 PASS, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.9.7**, `CFBundleVersion` **34**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 77213), 자식 프로세스 0 |
| SHA-256 실행 파일 | `6d85fc377bb0d6fa5984d66a3820379c535f4e9923d46eb3207f7590cbdf9cfd` |
| SHA-256 앱 DLL | `bd0286dee9aba0547c6e5bd8cd91bf7e140ecc22a9aa23c3e1be0ba2109ad72a` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### 사용자 확인 (2026-11-21, 배포된 0.9.7 / build 34 실제 화면)
사용자가 직접 확인해 알려 왔다(Claude Code가 화면을 본 것이 아님). 실제 공지 제목·사건 ID·계정 값은 적지 않는다.

| 항목 | 결과 |
|---|---|
| xAI 카드: 공지 진행 중이어도 정상 표시, 둘째 줄 `공지: …` | 정상 |
| 카드 상세: 공지 제목·관련·사건 ID | 정상 |
| Gemini 박스: 0.9.6 → 0.9.7 교체 뒤 재로그인 없이 조회 유지 | 정상 |

### 수행하지 않은 검증
- 공지가 없는 평소의 xAI 카드와 공지 해제 뒤 표시는 이번 확인에 포함되지 않았다(합성 입력과 공용 검사로만 확인).
- 실제 장애로 격상된 xAI 공지의 앱 화면은 보지 못했다(합성 입력으로만 확인).

## 85. Claude CLI 로그인 만료 예고의 Mac 확인과 알림 연결 (PR #171 위)

2026-11-24. 공통 원본 변경 PR #171(`46361ec`, Windows 2.9.8 후보)의 Mac 쪽 확인과 알림 연결이다. 버전은 올리지 않았다(0.9.7 그대로). 이 PR(Mac 파일만)은 #171의 브랜치(`codex/claude-login-expiry`)를 base로 한다. [AGENTS.md "종속 PR 병합 순서"](AGENTS.md)대로 이 PR을 #171 브랜치에 먼저 병합한 뒤 그 HEAD를 Windows·Mac에서 확인하고 #171을 main에 병합한다.

### 공통 확인 (#171 `46361ec`, 임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| Shared.Tests | main(`6cc48d0`) 291,619 → **291,675건 PASS**(+56). 신규 `Claude CLI auth status/polling/expiry/privacy (synthetic)` 56건 포함 |
| `bash Mac/build.sh` 옵션 없음 | 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, FAIL 0, SKIP 0 |

### 실제 `claude auth status` JSON 구조 (키 이름·형식만, 값은 기록하지 않음)
`DISABLE_AUTOUPDATER=1`로 이 Mac의 실제 CLI를 한 번 실행해 키 이름과 값의 형식만 확인했다(종료 코드 0). 공통 파서가 읽는 세 키가 Windows 보고와 같은 구조다.
- `loggedIn`: 불리언
- `authMethod`: 문자열(공통 파서 허용 목록에 속함)
- `loginExpiresAt`: 문자열, 형식 `YYYY-MM-DDThh:mm:ss.fffZ`(`Z`로 끝나는 UTC, 공통 파서가 요구하는 시간대 표기와 일치)
- 그 밖에 파서가 읽지 않는 키가 11개 더 있다. 값은 기록하지 않는다.
- 로그아웃 상태(종료 코드 1)와 구독 외 인증은 계정을 건드리는 시험이라 실행하지 않았고, 공통 검사의 합성 입력으로만 확인한다.
- Mac에서는 `AccountQuotaClient`가 `PrepareMacPath`로 PATH를 채워 Claude CLI를 실행한다(공통 코드). 앱 안의 실제 6시간 조회는 smoke에서 돌리지 않는다.

### Mac 연결 (Mac 파일만, 공통 원본·Windows 파일은 바꾸지 않음)
공통의 판정(`ClaudeAuthCheck.WarningExpiry`)·문구·설정 키(`UsageStore`의 `ReadClaudeAuthWarningAsync` 등)를 그대로 쓰고, Mac은 메뉴·알림 전달·설정 저장 흐름만 맡는다(Windows `TrayApplicationContext.ClaudeAuth.cs`와 같은 계약).
- **메뉴:** 오른쪽 클릭 메뉴의 `Claude CLI 로그인 만료 알림`(공통 `ClaudeAuthCheck.MenuLabel`). 한도 조기 초기화 알림 바로 다음, Gemini 사용량 앞. **기본 꺼짐**, 툴팁은 Windows와 같은 문구. 저장은 공통 DB의 같은 키라 켜기 상태가 DB에 남는다.
- **알림:** 켜져 있고 최신 인증 확인에서 종료 상한이 7일 이내로 **들어오면 그 상한에 대해 1회**(`claude.ai` 구독 로그인만). 같은 상한은 다시 알리지 않고, 다음 로그인으로 상한이 늘어 다시 7일 이내가 되면 새로 알린다. 마지막으로 알린 상한을 DB에 두어 앱 재시작에도 반복하지 않는다. 로그아웃·미확인·비구독 인증·이미 지난 상한·7일 밖은 알리지 않는다.
- **순서:** 다른 알림(시간표·서비스 상태·한도)이 방금 나갔으면 그 뒤로 미룬다(`MacQuotaNotifications.CanShowNow`, 6.5초). 이 알림이 나가면 뒤의 한도 알림도 6.5초 미룬다. Windows가 한도 알림 대기 시간을 따르는 것과 같다.
- **알림 모양:** 새 `MacNotificationKind.ClaudeAuthExpiry` = 한도 알림 그림(파란 원)·한도 스레드에 **Warning 배지**(Windows 풍선이 Warning 아이콘인 것과 맞춤). 제목·본문은 공통 `AlertTitle`·`ExpiringText`.
- **실패 안내:** 설정 읽기·저장, 알림 이력 저장, 알림 전달 실패를 피드백 한 줄로 알린다. 이 네 문구는 공통 상수가 없어 Windows 문구와 같게 `MacClaudeAuthWarning`에 적었다(공통 상수화 여부는 메인 결정).
- **팝오버:** 변경 없음. Claude 박스의 `Claude CLI 로그인 상태` 절·7일 전 경고 줄·로그인 필요 표시는 공통 `QuotaPanelModel`이 만들고 Mac이 그대로 그린다.
- 새 파일: `Mac/MacClaudeAuthWarning.cs`, `Mac/MacClaudeAuthSmoke.cs`. 고친 파일: `MacApplication.cs`(생성·메뉴·읽기·표시 시점), `MacQuotaNotifications.cs`(`CanShowNow` 한 줄), `MacNotificationImages.cs`(알림 종류), `MacNotificationImageSmoke.cs`(기대 표).

### 검증 (임시 사본, 저장소 경로 아님, 위 Mac 파일 포함 HEAD)
- Shared.Tests **291,675건 PASS**, `bash Mac/build.sh` 경고 0 / 오류 0, native `--smoke-test` 1회 종료 코드 0·FAIL 0.
- **박스·팁·팝오버(합성 날짜):** 종료까지 멀다 / 7일 이내 / 정확히 7일 / 7일 1초 초과 / 상한 지남(이전 값 유지) / 로그아웃(이전 값 유지) / 로그아웃(값 없음) / 더 새로운 한도 성공 / 비구독 인증 / 미확인 열 가지 상태에서 Mac 박스의 제목·메모 줄·행·팁이 공통 모델과 같고, 7일 이내는 `로그인 만료 임박 · 터미널에서 claude auth login`(주의 톤), 로그인 필요는 `Claude CLI 로그인 필요 · 터미널에서 claude auth login`(위험 톤, 이전 조회값 표시), 팁은 `Claude CLI 로그인 상태` 절(종료 상한 KST·더 일찍 끝날 수 있음 / 종료 시점 미제공 / 구독 로그인이 아님 / 로그인 상태 확인 불가 / 마지막 확인)을 담는다. 값이 있는 막대 수는 상태에 따라 바뀌지 않는다. 팁은 320pt에 전부 들어간다(가장 큰 팁 468pt). 경고 줄이 있는 팝오버가 1280x800·1024x640 화면에 잘리지 않는다.
- **메뉴·동작(가짜 시계·전달):** 메뉴 항목이 조기 초기화 알림 바로 뒤에 있고 기본 꺼짐·Windows 툴팁, 읽기 전에는 무반응, 꺼짐이면 무알림, 7일 1초 밖은 무알림·정확히 7일부터 1회(공통 문구), 같은 상한 재알림 없음, 다른 알림 뒤로 대기, 더 늦은 상한은 새 알림, 로그아웃·미확인·비구독·지난 상한·상한 없음·10일 남음은 무알림, 종료 중·꺼짐은 무알림, 저장 중에는 항목 잠금·저장 실패는 이전 상태 유지, 전달·이력·읽기 실패는 한 번만 보고, 재시작 뒤 설정과 알린 상한 복원(같은 상한은 조용, 더 늦은 상한은 알림), 공통 `UsageStore` 실제 키로 왕복.
- 알림 그림 100장(기존 98 + Warning 배지 2) 통과. 모든 입력은 합성이며 실제 계정·실제 알림 요청은 없다.

### 수행하지 않은 검증
- 실제 macOS 알림 배너와 알림 센터 보관(smoke는 요청을 만들지 않는다). 실제 7일 이내 로그인에서의 첫 알림은 사용자 확인으로 남는다.
- 앱 안의 실제 `claude auth status` 6시간 조회와 로그아웃·만료 상태의 실제 화면(계정을 건드리는 시험이라 하지 않았다).
- Mac이 켜진 채 수일 지난 뒤의 상한 접근, 잠자기 복귀 직후의 첫 인증 확인.

## 86. 0.9.8 정리 (Claude CLI 로그인 만료 예고 포함)

2026-11-24. Mac 0.9.7 / build 34 → **0.9.8 / build 35**. 공통 원본의 Claude CLI 로그인 종료 상한 표시(PR #171, Windows 2.9.8)와 그 Mac 알림 연결(PR #172, 85절)을 번들에 싣는 버전 올림이다. 이 PR은 버전 필드와 이 기록만 바꾼다. 배포는 아래 "저장소 경로 빌드와 실행"에 기록했다.

### 버전 필드
`Version` 0.9.8, `AssemblyVersion` 0.9.8.0, `FileVersion` 0.9.8.0, `ApplicationVersion` 35(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #171 병합, #172 포함) | `a74408f2a48258f471b6f4344ba3869e1b5b7830` |
| 버전 변경 커밋(앱 소스) | `265b836d832f0e630185601ef1dd9714f87ce4ba`(브랜치 `claude/mac-0-9-8`, 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경
- 공통: Claude CLI 인증 상태(`claude auth status`) 6시간 조회, Claude 박스 상세의 `Claude CLI 로그인 상태` 절·7일 전 경고 줄·로그인 필요 표시(PR #171).
- Mac: 오른쪽 클릭 메뉴 `Claude CLI 로그인 만료 알림`(기본 꺼짐), 종료 상한이 7일 이내로 들어올 때 상한당 1회 알림(PR #172, [85절](#85-claude-cli-로그인-만료-예고의-mac-확인과-알림-연결-pr-171-위)).
- 처음 실행하면 이 알림은 꺼져 있다. 켜는 것은 사용자가 정한다.

### 배포 전 검증 (임시 사본, 저장소 경로 아님, 버전 변경 커밋 `265b836`)
Shared.Tests **291,675건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 `CFBundleShortVersionString` 0.9.8 / `CFBundleVersion` 35, native `--smoke-test` 1회 종료 코드 0·FAIL 0·SKIP 0. 임시 사본은 `lsregister -u` 후 삭제했고 LaunchServices 등록 수는 1이다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-24, 메인 "배포 진행" 지시)
PR #173 병합 뒤 main `a82902e116dfb58355f06343f24e141c215f55a7`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.9.7 앱 실행 중(PID 77213). `--quit-running`이 종료를 요청했고 앱이 정상 종료됨 |
| 빌드 | `bash Mac/build.sh --quit-running`, Shared.Tests 291,675 PASS, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.9.8**, `CFBundleVersion` **35**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 85613), 자식 프로세스 0 |
| SHA-256 실행 파일 | `8c4049f69a9521aaeacb50d9ebbec0b97a13010194d5a4e6352d3127a66ecf51` |
| SHA-256 앱 DLL | `85857cfbe4a309f22adf2934d85e4ff6f19649992bed5ed106d6753c77ccb6a1` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### 사용자 확인 (2026-11-24, 배포된 0.9.8 / build 35 실제 화면)
사용자가 직접 확인해 알려 왔다(Claude Code가 화면을 본 것이 아님). 실제 로그인 만료 시각·계정 값은 적지 않는다.

| 항목 | 결과 |
|---|---|
| Claude 박스 상세의 `Claude CLI 로그인 상태` 절 표시 | 정상 |
| 메뉴 `Claude CLI 로그인 만료 알림` 켜기 | 정상(켬) |
| 박스의 `로그인 만료 임박` 경고 | 확인 결과 미보고 — 관찰 항목 |
| 알림 배너 1회(실제 macOS 배너) | 확인 결과 미보고 — 관찰 항목 |

메뉴 항목이 처음에 꺼져 있었는지(기본 꺼짐)는 이번 보고에 따로 적히지 않았다. 기본 꺼짐은 native smoke(합성 시계·가짜 전달)로만 확인했다.

### 아직 하지 않은 것
- **관찰 항목:** 실제 7일 진입(`로그인 만료 임박` 박스 경고와 알림 배너 1회)은 실제 로그인이 7일 이내로 들어올 때 비로소 나타난다. 그때 사용자가 보고하면 이 절에 이어 쓴다.
- 실제 알림 센터 보관, 앱 안의 실제 6시간 인증 조회와 로그아웃·만료 상태의 실제 화면은 확인하지 못했다(85절 "수행하지 않은 검증" 그대로).

## 87. 한도 조회 실패 분류(P1, PR #179)의 Mac 확인

2026-11-25. 공통 원본 변경 PR #179(`4eec2d6048087f43de37d4e607fe42740c509eb8`)의 Mac 쪽 확인과 smoke 기대값 갱신이다. 버전은 올리지 않았다(0.9.8 그대로). 이 PR(Mac 파일·이 기록)은 #179의 브랜치를 base로 한다.

### 공통 확인 (#179 `4eec2d6`, 임시 사본, 저장소 경로 아님)
| 항목 | 결과 |
|---|---|
| Shared.Tests | main 291,767 → **291,812건 PASS**(+45). 그중 `quota typed failures and shared presentation (synthetic)` 42건. SKIP 없음 |
| `bash Mac/build.sh` 옵션 없음 | 경고 0 / 오류 0 |
| native `--smoke-test` 1회(Mac 파일 변경 없이) | 종료 코드 0, FAIL 0, SKIP 0 |

### Mac smoke 갱신
Mac 앱 코드는 바꾸지 않았다. 문구와 톤은 공통 `QuotaPanelModel`이 만들고 Mac이 그대로 그린다. 바뀐 것은 [MacGeminiWebSmoke.cs](Mac/MacGeminiWebSmoke.cs) 하나다.
- Gemini 웹의 로그인 필요·형식 변경·조회 실패(이전 값 없음) 줄의 기대 문구를 글자 그대로 적지 않고 공통 `QuotaPanelModel.FailureMessage`와 비교한다.
- 한 줄 안내의 톤을 확인한다: 로그인 필요는 `Danger`, 꺼짐·형식 변경·조회 실패는 `Muted`.
- CLI 대기 줄 `한도 조회 대기`는 공통 상수가 없어 기존의 앞부분 비교를 그대로 둔다.

### 검증 (임시 사본, 커밋 `b848630`)
Shared.Tests **291,812건 PASS**, `bash Mac/build.sh` 경고 0 / 오류 0, native `--smoke-test` 1회 종료 코드 0·FAIL 0·SKIP 0. 임시 사본은 `lsregister -u` 후 삭제했고 LaunchServices 등록 수는 1이다. 실행 중인 0.9.8 앱은 건드리지 않았다.

### 수행하지 않은 검증
- 실제 CLI·Gemini 웹의 실패 상태 화면(계정·네트워크를 건드리는 시험이라 하지 않았다). 실패 분류 자체는 공통 검사의 합성 입력으로만 확인한다.
- 상세의 `진단 코드:` 줄은 따로 확인하지 않았다. smoke는 Mac의 상세 팁이 공통 상세와 같은지와 폭에 모두 들어가는지만 본다.

### 남은 호환 코드
공통의 `QuotaState.Error` 초기화와 `GeminiUsageDiagnostic`의 두 인자 생성자는 Mac smoke의 합성 입력을 위해 남아 있다(#179). Mac 쪽 입력을 `QuotaFailure`로 옮기면 지울 수 있다.

## 88. 0.9.9 정리 (한도 조회 실패 분류 포함)

2026-11-25. Mac 0.9.8 / build 35 → **0.9.9 / build 36**. 공통 원본의 한도 조회 실패 분류(PR #179, Windows 2.9.9)를 번들에 싣는 버전 올림이다. 이 PR은 버전 필드와 이 기록만 바꾼다. 배포는 아래 "저장소 경로 빌드와 실행"에 기록했다.

### 버전 필드
`Version` 0.9.9, `AssemblyVersion` 0.9.9.0, `FileVersion` 0.9.9.0, `ApplicationVersion` 36(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #179 병합, #180 포함) | `8ba0623f3aff198d7bc49bf1f9520f093759da41` |
| 버전 변경 커밋(앱 소스) | `911b8d7f04c81a2ede5b4124421152e25544d597`(브랜치 `claude/mac-0-9-9`, 이 절의 기록 커밋은 문서만 바꿈) |

#179 최종 HEAD `37730768138d2aab84977feb905eed5d1ffcdb24`의 Mac 확인: Shared.Tests 291,812 PASS, `bash Mac/build.sh` 경고 0 / 오류 0, native `--smoke-test` 1회 종료 코드 0·FAIL 0·SKIP 0(임시 사본).

### 이번 번들에 실리는 공통 변경
한도 조회 실패를 7종으로 나눠 공통 `QuotaPanelModel`이 문구와 톤을 정한다. Mac 앱 코드는 바꾸지 않았고 그대로 그린다.
- CLI 첫 조회 전 줄이 `한도 조회 대기`로 바뀐다(`공식 CLI 로그인 필요` 제거).
- 실패 줄이 원인별 문구로 나온다(설치 없음, 작업 폴더 권한, 시간 초과, 연결·읽기 실패, 명령 거부, 형식 변경, 로그인 필요).
- Gemini 웹의 로그인 필요가 경고색(Danger)으로 보인다.
- 상세에 `진단 코드: …` 한 줄이 추가된다(고정 코드만, 원문·경로·계정 값 없음).

### 배포 전 검증 (임시 사본, 저장소 경로 아님, 버전 변경 커밋 `911b8d7`)
Shared.Tests **291,812건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 `CFBundleShortVersionString` 0.9.9 / `CFBundleVersion` 36, native `--smoke-test` 1회 종료 코드 0·FAIL 0·SKIP 0. 임시 사본은 `lsregister -u` 후 삭제했고 LaunchServices 등록 수는 1이다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-25, 메인 "배포 진행" 지시)
PR #181 병합 뒤 main `9ed4331bdbc11f722f5eaec704c4a7ce6a84cc27`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.9.8 앱 실행 중(PID 85613). `--quit-running`이 종료를 요청했고 앱이 정상 종료됨 |
| 빌드 | `bash Mac/build.sh --quit-running`, Shared.Tests 291,812 PASS, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.9.9**, `CFBundleVersion` **36**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 24475), 자식 프로세스 0 |
| SHA-256 실행 파일 | `c8ffae33cca4e3f896aae2a55dbaecbec04d455de3212bcbc97563456571b4b1` |
| SHA-256 앱 DLL | `6de82472df4cff4f07673988eae3dc170dcdfc3c46ce08cbe6b66e5fc0954aa9` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### 사용자 확인 (2026-11-25, 배포된 0.9.9 / build 36 실제 화면)
사용자가 직접 확인해 알려 왔다(Claude Code가 화면을 본 것이 아님). 실제 계정 값은 적지 않는다.

| 항목 | 결과 |
|---|---|
| 네 한도 박스 표시(평소대로) | 정상 |
| 각 박스의 상세 표시(평소대로) | 정상 |

### 아직 하지 않은 것
- **관찰 항목:** 실제 조회 실패가 생길 때의 원인별 문구와 상세의 `진단 코드:` 줄. 실패가 실제로 일어나야 보이므로, 사용자가 보고하면 이 절에 이어 쓴다. 지금까지는 합성 입력으로만 확인했다.

## 89. 한도 조회 원천 통합(P2, PR #185)의 Mac 호스트 이전

2026-11-26. 기준은 #185 HEAD `db96fa30c99a9cdd1c74fbed4f622d2ca880d480`, 설계는 [QUOTA_SOURCES_DESIGN](QUOTA_SOURCES_DESIGN.md) 4.3–4.5·6.1이다. 버전은 올리지 않았다(0.9.9 그대로). 이 PR(Mac 파일·이 기록)은 #185의 브랜치를 base로 한다. 공통 원본은 바꾸지 않았다.

### 이전한 호출부
| 이전 | 이후 | Mac 위치 |
|---|---|---|
| `RequestGeminiWebRefresh` | `RequestSourceRefresh(Gemini)` | `MacApplication.RefreshAll` 1곳 |
| `SetGeminiWebEnabled` | `SetMode(Gemini, Active/Off)` | `MacGeminiWebBackend.SetEnabled` 1곳 |
| `DeleteGeminiWebQuotaAsync` | `ClearCacheAsync(Gemini)`, monitor가 없으면 `QuotaCacheAdapter.ForGeminiWeb(store).DeleteAsync` | `MacGeminiWebBackend.DeleteCacheAsync` 1곳 |
| 알림 정책 호출 | 대상 여부 인자 추가 | `MacQuotaNotifications` 4곳(`Observe`, `Evaluate`, `StillCurrent` 2곳) |
| monitor 없는 상태의 `new QuotaState(provider)` | Gemini는 `Mode: Unavailable` | `MacApplication.QuotaStates` |
| `RefreshOnceAsync` | `RefreshSourceIfDueAsync` | smoke 12곳(조기 초기화 6, 회복 알림 4, 조회 진단 2) |
| 합성 상태의 `Error`·`GeminiWeb` | `Failure`(상세 팁 검사 2줄은 `CacheError`)·`Mode`·`Presentation` | smoke fixture |

### 동작
- 판정·문구·주기는 바꾸지 않았다.
- 로그아웃 순서(끄기 → 캐시 삭제 → 진행 중 조회 대기 → 데이터 저장소 삭제)는 그대로다. 끄기와 삭제 사이에 대기가 없어 그 사이에 monitor가 새로 생기지 않는다. 앱 종료 중에는 `SetMode`가 무시되고 `ClearCacheAsync`가 예외를 내는데, 이전에도 취소된 토큰 때문에 삭제가 실패했으므로 결과(삭제 확인 실패 안내)가 같다. 종료 중 경로는 코드 검토로만 확인했다.
- 알림 대상 여부는 monitor의 `EmitsObservations`를 쓴다. monitor 없이 응답을 넘기는 경로(Mac smoke harness)는 `HasCliRoute`를 쓴다. 실제 앱의 알림은 monitor가 있을 때만 들어온다.

### 검증 (임시 사본, 커밋 `1395fbc`)
| 항목 | 결과 |
|---|---|
| Shared.Tests | **291,817건 PASS**(0.9.9 main 291,812, +5). SKIP 없음 |
| `bash Mac/build.sh` 옵션 없음 | 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, FAIL 0, SKIP 0 |
| smoke 결과 항목 | 0.9.9 실행의 45개 문구가 모두 그대로이고 `Gemini backend` 1개가 늘어 46개. Mac smoke에는 assertion 총계가 없다 |
| 임시 사본 정리 | `lsregister -u` 후 삭제. LaunchServices 등록 수 2 → **1** |
| 독립 검수 | 작성에 관여하지 않은 에이전트가 `db96fa3..9647416` diff를 읽기 전용으로 검수, 차단 사유 없음. 지적한 검사 주석 1건은 `1395fbc`에서 고쳤다 |

새 `Gemini backend` 검사는 시작하지 않은 실제 monitor와 임시 DB를 쓴다. 끄기는 저장 값을 남기고, 로그인은 다시 켜며, 로그아웃의 삭제는 켜진 채 시작한 monitor·꺼진 채 시작한 monitor·monitor 없음 세 경우에 저장 값을 지운다.

### 수행하지 않은 검증
- 실제 Gemini 웹의 로그인·끄기·로그아웃, 실제 CLI 조회, 실제 알림 배너(계정·네트워크를 건드리지 않았다).
- 앱 종료 중 로그아웃 경로의 실행 검사.
- 실행 중인 0.9.9 앱은 다시 빌드하거나 재시작하지 않았다.

### 남은 호환 코드
공통 `GeminiUsageDiagnostic`의 두 인자 생성자는 Mac에 호출부가 없다. 제거 여부는 공통 원본 담당이 정한다.

## 90. 0.10.0 정리 (한도 조회 원천 통합 포함)

2026-11-26. Mac 0.9.9 / build 36 → **0.10.0 / build 37**. 공통 원본의 한도 조회 원천 통합(P2, PR #185)과 Mac 호스트 이전(PR #186)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 아래 "저장소 경로 빌드와 실행"에 기록했다.

### 버전 필드
`Version` 0.10.0, `AssemblyVersion` 0.10.0.0, `FileVersion` 0.10.0.0, `ApplicationVersion` 37(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #185 병합, #186 포함) | `e4831bcac404885746239a9b43b41624e4509be1` |
| 버전 변경 커밋(앱 소스) | `218487ec2201221621c647d29fc65a7411da6d0e`(브랜치 `claude/mac-0-10-0`, 이 절의 기록 커밋은 문서만 바꿈) |

기준 main의 파일 트리는 #186 HEAD `92dca8f6afd69b738677db8a91d4b1d562e2e254`와 같다(`2f5d29c65c7783d4fadd9a5d3f10bc46cf68749c`). #186 HEAD와 89절에서 smoke를 실행한 커밋 `1395fbc`의 차이는 문서뿐이다.

### 이번 번들에 실리는 변경
한도 조회를 조회원(quota source) 구조와 공통 루프 하나로 합쳤다. 설계는 표시 변화가 없는 재구성이다([QUOTA_SOURCES_DESIGN](QUOTA_SOURCES_DESIGN.md) 6.2 P2). PR #185 본문 기준으로 캐시 키와 저장 양식(v1)은 그대로다. Mac 호스트의 이전 내용은 89절에 있다.

### 배포 전 검증 (임시 사본, 저장소 경로 아님, 버전 변경 커밋 `218487e`)
Shared.Tests **291,817건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 `CFBundleShortVersionString` 0.10.0 / `CFBundleVersion` 37, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000.

native `--smoke-test`는 메인 지시에 따라 생략했다(같은 코드로 89절에서 1회 통과, [39절](#39-메뉴바-강제-표시-증상-원인-미확정-재부팅-후-해소)의 실행 횟수 고려). 빌드만 해서 임시 사본은 등록되지 않았고(`lsregister -u`는 대상 없음 `-10814`), 삭제 전후 LaunchServices 등록 수는 1이다. 실행 중인 0.9.9 앱은 건드리지 않았다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-26, 메인 "배포 진행" 지시)
PR #187 병합 뒤 main `1585c7a916919af6356d54eea7883b200c98fd03`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다. 이 main에는 Windows 2.10.0 버전 PR #188도 병합돼 있다. #185 병합(`e4831bc`) 뒤의 코드 쪽 변경은 두 OS의 버전 파일뿐이다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.9.9 앱 실행 중(PID 24475). `--quit-running`이 종료를 요청했고 앱이 정상 종료됨 |
| 빌드 | `bash Mac/build.sh --quit-running`(17:25 KST), Shared.Tests 291,817 PASS, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **0.10.0**, `CFBundleVersion` **37**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 57373), 실행 약 10초 뒤 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `1e2503d2f776919cffe191ff3cd9142874e4ac0fab8ecceeb9f18e316310fc4b` |
| SHA-256 앱 DLL | `4e4e2ed2c76bdd0569b0aa806b0466f789b30cbbccb57ffdfe9f7cec29d26ee0` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포에서 실행하지 않았다. 팝오버의 실제 화면은 아래 관찰 항목에서 사용자 확인으로 적는다.

### 운영 관찰 (3일, 2026-11-26 17:25 KST부터)
설계 6.2에서 다음 단계(P2.5·P3)는 P2가 운영에서 3일 이상 회귀 없이 돈 뒤 시작한다. 사용자가 알려 주는 대로 이어 쓴다. 사용자 확인은 사용자가 실제 화면을 보고 알려 온 것이다(Claude Code가 화면을 본 것이 아님). 실제 계정 값은 적지 않는다.

| 항목 | 확인할 것 | 상태 |
|---|---|---|
| CLI 3종 조회 갱신 | ChatGPT·Claude·xAI 박스의 조회 시각이 계속 갱신되는지 | 미확인 |
| Gemini 앱 조회 갱신 | Gemini 조회를 켠 상태에서 박스의 조회 시각이 갱신되는지 | 미확인 |
| 실패 문구·진단 코드 | 실제 실패가 생기면 원인별 문구와 상세의 `진단 코드:` 줄 | 미확인(사례가 생기면 기록) |
| Gemini 켜기·끄기 | 오른쪽 클릭 `Gemini 사용량` → `끄기`에서 조회가 멈추고, `로그인…`으로 다시 켜지는지 | 미확인 |
| 수동 Refresh | 배포 뒤 1회 눌러 ChatGPT·Claude·xAI·Gemini(조회를 켠 상태) 박스의 확인 시각이 갱신되는지. 계정 상태는 바뀌지 않는다 | **확인**(2026-11-26 사용자: 1회 눌러 확인 시각 갱신) |
| 팝오버 네 박스 | 배포 뒤 네 한도 박스가 평소처럼 보이는지 | **정상**(2026-11-26 사용자) |

로그아웃은 실제로 실행하지 않는다(앱의 Gemini 로그인 세션이 지워진다). 로그아웃 경로는 89절의 합성 검사와 코드 검토까지만 확인했다.

이 관찰은 2026-11-28 13:33 KST의 0.11.0 교체로 끝났고, 미확인 항목은 미확인으로 남긴다([92절](#92-0110-정리-antigravity-웹-한도-조회-포함)).

## 91. Antigravity 웹 한도 조회원(P2.5, PR #191)의 Mac 호스트

2026-11-27. 기준은 #191 HEAD `899652fa115c197ec4e034a4aaaefd363ada6522`, 설계는 [QUOTA_SOURCES_DESIGN](QUOTA_SOURCES_DESIGN.md) 4.7·5·7절이다. 버전은 올리지 않았다(0.10.0 그대로). 이 PR(Mac 파일·이 기록)은 #191의 브랜치를 base로 하는 Draft이며, 병합과 배포는 P2 관찰(90절) 종료 뒤 메인 지시로 한다. 공통 원본은 바꾸지 않았다.

> **갱신(2026-11-28):** 위 기준·일정과 아래 공통 코드 관찰 1, "수행하지 않은 검증"은 작성 시점의 내용이다. 병합 기준, 관찰 1 해결, 관찰 단축, 배포 뒤 확인 결과는 [92절](#92-0110-정리-antigravity-웹-한도-조회-포함)에 있다.

### 동작
- **리더(`MacAntigravityUsageReader`):** 공통 `AntigravityUsagePage.Url`·`ReadScript`를 Gemini 앱 리더와 같은 웹 데이터 저장소에서 쓴다. 읽는 동안만 창을 만들고(`alphaValue` 0, status 레벨, 클릭 통과, 그림자 없음, `canJoinAllSpaces`·`transient`·`ignoresCycle`, `fullScreenAuxiliary` 없음, 앱 활성화·키 포커스 없음) 끝나면 창과 `WKWebView`를 바로 해제한다. 탐색이 끝난 뒤 0.25초 간격으로 최대 20초, 전체 30초. URL은 scheme·host·path만 남기고 페이지에서는 읽을 영역의 문구만 받는다.
- **화면 판정(`MacScreenCoverage`):** smoke 전용이던 `MacScreenGuard`의 전체 화면 판정을 제품 공용으로 옮겼다(판정 조건은 그대로, smoke의 화면 선택 동작도 그대로). 창은 잠들지 않았고 전체 화면 앱이 덮지 않은 디스플레이(메뉴 막대 디스플레이 우선)에만 만든다. 그런 디스플레이가 없으면 창을 만들지 않는다.
- **Readiness:** 화면 잠금, 또는 모든 디스플레이가 잠들었거나 덮였으면 `Deferred`. 판정할 수 없으면 `Ready`. monitor의 잠금 안에서 불리므로 CoreGraphics만 쓰고 메인 스레드를 기다리지 않는다.
- **메뉴:** `Gemini 사용량` 하위 메뉴 네 번째 항목 `Antigravity 사용량 조회`(체크, 기본 꺼짐). 설정은 `gemini-web.settings`의 `antigravity=` 줄에 따로 저장한다(0.10.0이 쓴 파일은 꺼짐). Gemini 조회가 꺼졌거나 로그아웃 중이면 비활성이고 `Gemini 웹 조회를 먼저 켜세요.` 설명이 붙는다. 실제 켜짐은 Gemini 켜짐 ∧ Antigravity 설정이다. `끄기`는 두 조회를 멈추고 설정은 남긴다. 로그인 성공 뒤 켜져 있으면 바로 다시 읽는다. Mac의 `로그인…`은 로그인 창이 없고 작업 중이 아니면 항상 활성이라 Antigravity만 로그인이 필요한 경우를 따로 바꾸지 않았다. Mac에는 저장되는 `로그아웃 대기` 상태가 없어 작업 중·Gemini 꺼짐으로 대응한다.
- **Refresh:** 직접 누른 경우에만 Gemini와 함께 Antigravity를 요청한다(10분 최소 간격은 공통 monitor). 잠자기 복귀·네트워크 복구 경로에는 넣지 않았다.
- **로그아웃:** Antigravity 설정 끔 → 두 조회 Off → 두 캐시 삭제(monitor 없음·조회원 없음 포함) → Gemini·Antigravity 진행 중 읽기 대기 → 데이터 저장소 삭제.
- **base 갱신 대응:** `899652f`부터 `SetMode`는 켜고 끌 수 없는 조회원(CLI·Unavailable)에 예외를 낸다. Mac의 호출부(backend 2곳)는 상태의 `Mode`가 `Unavailable`이 아닐 때만 부른다. 삭제된 `GeminiUsageDiagnostic` 두 인자 생성자는 Mac에 호출부가 없다.
- **팝오버:** 공통 `Parts`가 있으면 Gemini 박스 안에 부분마다 제목·행·막대·상태 줄을 그린다. Antigravity가 꺼졌거나 없으면 0.10.0과 같은 한 부분 박스다.
- **#191이 고친 Mac 파일 3개**(`MacApplication`, `MacQuotaLayoutKeySmoke`, `MacQuotaNotifications`): 박스·알림 순회를 `QuotaProviders.Boxes`로 바꾼 것뿐이며 맞다.

### 변경 파일
- 신규: `Mac/MacAntigravityUsageReader.cs`, `Mac/MacScreenCoverage.cs`, `Mac/MacAntigravitySmoke.cs`
- 수정: `Mac/MacApplication.cs`, `Mac/MacGeminiWebController.cs`, `Mac/MacGeminiWebSettings.cs`, `Mac/MacGeminiWebSmoke.cs`, `Mac/MacScreenGuard.cs`, `Mac/MacStatusPanel.cs`, `Mac/README.md`

### 검증 (임시 사본)
| 항목 | 결과 |
|---|---|
| Shared.Tests | **291,867건 PASS** |
| `bash Mac/build.sh` 옵션 없음 | 경고 0 / 오류 0 (Xcode 27.2, .NET SDK 10.0.404, macos 워크로드 27.2.10000) |
| 독립 검수 | 작성에 관여하지 않은 에이전트가 읽기 전용으로 검수. 제품 코드의 차단 사유 없음. 실행하면 실패했을 smoke 검사 1건(행 문구로 추정 표기를 구분)을 상세 문구 기준으로 고침 |
| native `--smoke-test` 1회 (커밋 `6c1c5db`) | 종료 코드 0, FAIL 0, SKIP 0. 결과 항목 51개(0.10.0 실행의 46개 + Antigravity 5개, 바뀐 문구는 `Gemini menu` 1개). 창은 전체 화면 앱이 없는 메뉴 막대 디스플레이에서 열림 |
| 렌더 확인 | smoke가 저장한 합성 데이터 이미지로 두 부분 박스의 값·대기·Gemini 로그인 필요 상태를 확인 |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`. LaunchServices 등록 수 2 → **1** |
| 실제 페이지 확인 | **미확인**. 로그인 시도 제한으로 중단, 배포 뒤 운영 앱 첫 켜기로 대체 |

추가한 native 검사는 합성 값만 쓰고 web view와 네트워크를 쓰지 않으며 읽기 창을 화면에 올리지 않는다: 읽기 반복(재시도·숨김·로그인 호스트·취소), 화면 판정 표와 창 속성, 메뉴·설정·로그아웃 순서, 임시 DB의 두 캐시, 두 부분 박스.

### 공통 코드 관찰 (바꾸지 않음, Windows도 같은 동작)
- 읽는 동안 script 답을 한 번도 받지 못하고 사용량 페이지에서 시간이 끝나면 언어 값이 비어 `antigravity.language`(형식 변경)가 된다.
- 로그인 호스트에 머문 채 30초를 넘기거나 탐색이 실패하면 파서 순서상 `로그인 필요`가 된다.
- Readiness 직후 모든 디스플레이가 덮이면 Mac 리더는 창을 만들지 않고 `antigravity.load` 실패를 돌려주며, 다음 조회는 1시간 뒤다.

### 수행하지 않은 검증
실제 계정의 로그인·조회·로그아웃, 투명 창의 화면·Dock·Mission Control 비노출, 비활성 앱에서의 표시, 전체 화면 앱이 있는 디스플레이 구성, 화면 잠금·디스플레이 잠자기에서의 미루기. 실행 중인 0.10.0 앱과 운영 데이터 저장소는 건드리지 않았다.

## 92. 0.11.0 정리 (Antigravity 웹 한도 조회 포함)

2026-11-28. Mac 0.10.0 / build 37 → **0.11.0 / build 38**. Antigravity 웹 한도 조회원(P2.5, 공통 PR #191)과 Mac 호스트(PR #192)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포와 첫 켜기 확인은 메인의 "배포 진행" 지시 뒤에 이 절에 이어 쓴다.

### 버전 필드
`Version` 0.11.0, `AssemblyVersion` 0.11.0.0, `FileVersion` 0.11.0.0, `ApplicationVersion` 38(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| #192 병합(#191 브랜치로) | `d4d5dc87f31b9aedbc546ca93689c905d7c91e5e` |
| 기준 main(PR #191 병합) | `1c38a966754bad85059a03216ae9112818374c43` |
| 버전 변경 커밋(앱 소스) | `5f989286c216b94775f722c0f7647733c2b59fa5`(브랜치 `claude/mac-0-11-0`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### smoke를 통과한 코드와의 대조 (git 해시)
| 대상 | smoke 실행 커밋 `6c1c5dbc06a7ed7ebb9728d5daaff048a9114922` | #192 HEAD `845f2047086be9e3038ef3b45440177ed39d1903` | 기준 main `1c38a96` |
|---|---|---|---|
| 전체 파일 트리 | `d47bd79ad4b723c21738b6cb3290772033940579` | `f622cd486b3f0552192d2051e501da81012c2fa5` | `f622cd486b3f0552192d2051e501da81012c2fa5` |
| `Mac/` 트리 | `511fcb94f273a36d20aaa7371969d6ccb8086683` | 같음 | 같음 |
| `Shared/` 트리 | `df336b5da6933b54fe43d5fbef5a30f8e5fa06cb` | 같음 | 같음 |
| `AntigravityUsagePage.cs` | `3fe04e7a43cc03e9ac9171c765866f700318da8e` | `1215f9d91ebf7ee3a6e4ddb89f585d0028f31500` | `1215f9d91ebf7ee3a6e4ddb89f585d0028f31500` |

- 기준 main의 파일 트리는 #192 HEAD와 같다.
- **smoke를 실행한 커밋과는 앱 원본 1개가 다르다.** `6c1c5db`와 기준 main의 차이는 `AntigravityUsagePage.cs`, `AntigravityUsageTests.cs`, `MACOS_PORT.md`, `QUOTA_SOURCES_DESIGN.md` 4개이고, 앱이 컴파일하는 것은 `AntigravityUsagePage.cs`뿐이다. smoke 뒤에 #191 `54a929e`로 base를 갱신하며 들어온 공통 파서 변경이다: 읽을 영역의 문구가 없고 **언어 값이 영어가 아닌 값으로 채워진 경우에만** `antigravity.language`로 보며, 언어 값이 비어 있으면 이 조건에 걸리지 않는다.
- Mac smoke가 파서에 주는 "문구 없음" 입력은 언어 값이 `en`이어서 바뀐 조건에 걸리지 않는다(`Mac/MacAntigravitySmoke.cs`의 읽기 검사, 코드 확인). 바뀐 파서는 아래 Shared.Tests로 확인했다. native smoke는 다시 실행하지 않았다.

### 이번 번들에 실리는 변경
Antigravity 웹 한도 조회(기본 꺼짐)와 Gemini 박스의 두 부분 표시다. 동작은 [91절](#91-antigravity-웹-한도-조회원p25-pr-191의-mac-호스트)에 있다. DB 스키마는 바꾸지 않는다. Antigravity를 켜면 `AppMetadata`에 캐시 키 `AccountQuota.v1.AntigravityWeb`가, `gemini-web.settings`에 `antigravity=` 줄이 생긴다. 0.10.0의 설정 읽기는 모르는 줄을 무시한다(코드 확인, 되돌리기 실행은 하지 않음).

### 배포 전 검증 (임시 사본, 저장소 경로 아님, 버전 변경 커밋 `5f98928`)
Shared.Tests **291,869건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 `CFBundleShortVersionString` 0.11.0 / `CFBundleVersion` 38, `codesign --verify --deep --strict` 통과. Xcode 27.2, .NET SDK 10.0.404, macos 워크로드 27.2.10000.

native `--smoke-test`는 메인 지시에 따라 실행하지 않았다. 빌드만 해서 임시 사본은 등록되지 않았고(`lsregister -u`는 대상 없음 `-10814`), LaunchServices 등록 수는 1이다. 실행 중인 0.10.0 앱은 건드리지 않았다.

### 병합과 smoke 차이에 대한 메인 결정
PR #194(HEAD `55e092c1e6027acef1d2692735086ea520c8739b`)는 2026-11-28 13:15 KST에 병합됐다(main `40687b23e2efd7442f8348067117ce5b8675a44d`). 이 main에는 Windows 2.11.0 버전 PR #193도 병합돼 있으며, #194 HEAD와의 차이는 `AiBurgerClock.csproj`뿐이다.

위 파서 차이에 대해 메인은 **smoke를 다시 실행하지 않고 그대로 배포**하기로 했다(2026-11-28). 메인이 든 근거는 파서의 언어 판정 조건 변경을 Shared.Tests와 Windows 합성 smoke(`d4d5dc8`, 1,219건 통과, PR #191 기록)로 확인했고 `Mac/`·`Shared/`가 같다는 것이다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-28, 메인 "배포 진행" 지시)
main `40687b2`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.10.0 / 37 앱 실행 중(PID 849). 실행 파일·앱 DLL의 SHA-256이 90절 기록과 같음. LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(13:33 KST). `--quit-running`이 종료를 요청해 앱이 정상 종료됨. Shared.Tests 291,869 PASS, 경고 0 / 오류 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.11.0**, `CFBundleVersion` **38**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행(13:33:51). 프로세스 **1개**(PID 62821), 약 36초 뒤 자식 프로세스 0. 약 4분 뒤에도 같은 PID, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `90474618001d9976a09043aa53b34d96758911b13ed3be3556d70fa775db7f54` |
| SHA-256 앱 DLL | `5eda441adafa1987f3ccddf2e1835604813beaba426a3ec893de2293e528db0c` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1**(등록된 번들 버전 38) |

native `--smoke-test`는 배포에서 실행하지 않았다.

### 첫 켜기 확인 (2026-11-28, 사용자, 1회)
배포 직후 사용자가 `Antigravity 사용량 조회`를 켜고 확인했다. 근거는 사용자가 보낸 팝오버 캡처와 답이며, Claude Code가 화면을 직접 조작해 확인한 것이 아니다. 실제 계정 값은 적지 않는다.

| 항목 | 결과 | 근거 |
|---|---|---|
| Gemini 박스가 `Gemini 앱`·`Antigravity` 두 부분 | 정상 | 캡처 |
| Antigravity 5시간·주간 두 줄, 조회 성공, 다음 조회 1시간 뒤 예약 | 정상 | 캡처 |
| 행의 `약 … 후 리셋` | 확인(다른 조회원의 행에도 있는 표기) | 캡처와 사용자 지적 |
| 상세의 리셋 시각 앞 `약` | 정상 | 사용자 답 "모두 정상" |
| Dock·Mission Control에 새 창 없음 | 정상 | 같음 |
| 전체 화면 앱 위 메뉴바 | 정상 | 같음 |

실패가 없어 기록할 진단 코드는 없다. Dock·Mission Control 확인이 읽기 창이 있는 순간에 이뤄졌는지는 따로 묻지 않았다.

### 91절 갱신
- **#192의 최종 기준:** 91절은 #191 `899652f` 기준으로 썼다. #192는 base를 #191 `54a929e4f393ec604b51924b39ba4fc83ac9bd22`로 갱신한 HEAD `845f2047086be9e3038ef3b45440177ed39d1903`로 2026-11-28 12:36 KST에 병합됐다. 그 HEAD에서 임시 사본 빌드 0 / 0, Shared.Tests 291,869건을 확인했고 smoke는 다시 실행하지 않았다(91절의 smoke는 `6c1c5db`).
- **공통 코드 관찰 1 해결:** #191의 `f891a3a`·`54a929e`부터 문구가 없고 언어 값이 비어 있는 응답은 `antigravity.language`가 아니라 `antigravity.not-rendered`가 된다. 언어 값이 영어가 아닌 값으로 채워진 경우만 `antigravity.language`다. 관찰 2·3은 그대로다.

### P2 관찰 단축
0.10.0의 운영 관찰은 설계 6.2의 3일 기준(2026-11-26 17:25 → 11-29 17:25 KST)보다 일찍 끝냈다(메인 결정). #191이 main에 병합된 11-28 13:06까지 약 43시간 41분, 0.10.0을 교체한 11-28 13:33까지 약 44시간 8분이다. 그 사이 11-28 01:36에 Mac이 재부팅됐고 앱 프로세스는 01:37에 시작된 것이었다. 90절 표에서 확인된 것은 수동 Refresh와 팝오버 네 박스(11-26)뿐이고, 나머지 네 항목은 항목별 답을 받지 못해 **미확인**이다. 사용자의 "모두 정상" 답은 첫 켜기 확인에 대한 것으로 기록했고 0.10.0 항목에는 옮기지 않았다.

### 수행하지 않은 검증 (0.11.0)
읽기 창이 있는 순간을 특정한 비노출 확인, 앱 비활성 상태를 구분한 확인, 전체 화면 앱이 덮은 디스플레이에서의 읽기·미루기, 화면 잠금·디스플레이 잠자기에서의 미루기, 1시간 뒤 자동 조회와 수동 Refresh의 Antigravity 갱신, Antigravity만 로그인이 필요한 경우, 로그아웃(실행하지 않음), 0.10.0으로 되돌리기, 배포 번들의 native smoke.

## 93. 조회 간격 30분 고정(PR #197)의 Mac 확인

2026-11-28. 메인 지시로 #197(xAI·Gemini 앱·Antigravity 30분 고정, 공통 원본)을 Mac에서 확인했다. 운영 앱(0.11.0 / 38)은 바꾸지 않았다. 공통 원본과 Windows 파일도 고치지 않았다.

### 기준
- #197 HEAD `4a0c1d0debaea69c19c897a886e22d44583e903d`. 지시에 적힌 `12896c1` 뒤에 `QUOTA_SOURCES_DESIGN.md`만 바꾼 문서 커밋 하나가 붙었다.
- .NET SDK 10.0.404, Xcode 27.2(27B52), macOS 워크로드 27.2.10000. 임시 worktree에서 옵션 없는 `bash Mac/build.sh`.

### 수정 전 HEAD
- `build.sh`: Shared.Tests 291,705건(0.11.0 때보다 164건 적음, #197 본문의 설명과 같은 차이), 경고 0·오류 0, 종료 코드 0. Mac 코드는 제거된 심볼을 참조하지 않아 컴파일은 고칠 것이 없다.
- native smoke는 이 HEAD로 실행하지 않았다. `MacPollingDiagnosticSmoke`의 기대값(xAI 성공 +1시간·앵커 1개, 리셋 구간 +10분, 상세의 `기본 1시간`·`리셋 전후 15분은 10분`·`최소 10분`)이 바뀐 코드에서 반드시 실패하므로, 실패할 창 검사를 화면에 띄우지 않았다.

### 변경 (`f45794e7168f5a11b39a516cb40ddae51d9b0586`)

| 파일 | 내용 |
|---|---|
| `Mac/MacPollingDiagnosticSmoke.cs` | xAI 사용 20%·40%·100%(뒤 둘은 리셋 10분 전) 성공과 연속 실패 2회가 모두 +30분, 선택 리셋 없음, 앵커 0개. 상세는 xAI에 고정 주기 문구만, Codex·Claude에 기존 사용량 기준 문구 |
| `Mac/MacGeminiWebSmoke.cs` | Gemini 앱 상세에서 고정 주기 문구 전체를 확인(이전: `자동 …분`만) |
| `Mac/MacAntigravitySmoke.cs` | 두 부분 Gemini 박스의 각 부분 상세에 같은 문구 |
| `Mac/MacApplication.cs` | Antigravity 요청을 10분 안에는 버린다는 주석 삭제(동작 코드 변경 없음) |
| `Mac/README.md` | 0.11.0 이후 소스의 30분 고정 안내 |

확인한 문구는 `자동 30분 · 수동 Refresh · 실패 시 30분 뒤 다시 조회`다.

### 수정 후 검증
- `build.sh`: Shared.Tests 291,705건, 경고 0·오류 0, 종료 코드 0.
- native smoke 1회: 종료 코드 0, PASS, SKIP 0. 상태 항목이 있는 디스플레이는 전체 화면 앱에 덮여 있어 팝오버와 통계 창은 다른 디스플레이의 smoke 전용 창에서 검사했다(74절 동작).
- 임시 사본 앱을 `lsregister -u`로 해제해 등록 수 1. 이 앱의 충돌 보고 없음.

### 수행하지 않은 검증
수정 전 HEAD의 native smoke, 상태 항목에 붙은 팝오버, 실제 계정에서의 30분 자동 조회·Antigravity 연속 수동 Refresh·로그인 필요 시 자동 조회 중단(합성 리더와 가짜 시계의 검사만), 30분 주기에서 Antigravity 읽기 창의 화면 영향, 운영 앱 교체(0.11.1 / 39는 #197이 main에 병합된 뒤 별도 PR).

## 94. 0.11.1 정리 (조회 간격 30분 고정)

2026-11-28. Mac 0.11.0 / build 38 → **0.11.1 / build 39**. xAI·Gemini 앱·Antigravity의 30분 고정(공통 PR #197, Mac smoke PR #198)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 P2.5 관찰이 끝난 뒤(11-29(일) 저녁, 메인 결정) "배포 진행" 지시를 받고 하며 이 절에 이어 쓴다.

### 버전 필드
`Version` 0.11.1, `AssemblyVersion` 0.11.1.0, `FileVersion` 0.11.1.0, `ApplicationVersion` 39(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| #198 병합(#197 브랜치로, 11-28 22:32 KST) | `5dd1af4c2ae3303a1fd0400a098d47713ac8c783` |
| 기준 main(PR #197 병합, 11-28 22:39 KST) | `36f17118626922fa729f8db3e0424f7ec8e54fe6` |
| 버전 변경 커밋(앱 소스) | `3d14aca2a6fc257f783a37bf6cb70e7aba415922`(브랜치 `claude/mac-0-11-1`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### smoke를 통과한 코드와의 대조 (git 해시)
| 대상 | smoke 실행 커밋 `f45794e7168f5a11b39a516cb40ddae51d9b0586` | 기준 main `36f1711` |
|---|---|---|
| 전체 파일 트리 | `37a834e8429c6c8e961ee622ef40f74de8750b99` | `7d38a6b8757566bd5157763de9acdb156f636036` |
| `Mac/` 트리 | `f887dc011e020230fe8a9a2768900c050d3b3580` | 같음 |
| `Shared/` 트리 | `df336b5da6933b54fe43d5fbef5a30f8e5fa06cb` | 같음 |

두 커밋의 차이는 `MACOS_PORT.md`(93절)뿐이어서 앱 원본이 같다. 기준 main의 파일 트리는 #197 최종 HEAD `5dd1af4`, #198 HEAD `234a97c`와 같다. 버전 필드만 바꾼 이 커밋에서는 native smoke를 다시 실행하지 않았다.

### 이번 번들에 실리는 변경
xAI·Gemini 앱·Antigravity의 조회 간격이 성공·실패 모두 30분이 되고, Antigravity의 Refresh 최소 10분 간격과 xAI의 리셋 구간 예약이 없어진다. 상세의 조회 주기 문구가 함께 바뀐다. Codex·Claude는 그대로다. DB 스키마는 바꾸지 않는다. xAI 캐시의 예약 기준점은 다음 성공부터 0개로 저장된다(#197 본문).

### 배포 전 검증 (임시 사본, 저장소 경로 아님, 버전 변경 커밋 `3d14aca`)
Shared.Tests **291,705건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 `CFBundleShortVersionString` 0.11.1 / `CFBundleVersion` 39, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 해서 임시 사본은 등록되지 않았고(`lsregister -u`는 대상 없음 `-10814`), LaunchServices 등록 수는 1이다. 실행 중인 0.11.0 앱은 건드리지 않았다.

### 0.11.0 배포 뒤의 운영 앱과 관찰
- **0.11.0 재실행:** 92절에 적은 13:33 실행(PID 62821) 뒤, 지금 실행 중인 것은 2026-11-28 15:33:56에 시작한 PID 70480이다. 사용자 요청으로 메인 채팅이 원격에서 `open`으로 실행한 것이다(메인 회신). 22:10 KST에 번들 0.11.0 / 38과 실행 파일·앱 DLL의 SHA-256이 92절 값과 같은 것을 확인했다.
- **0.10.0 관찰:** 92절은 0.10.0의 네 항목을 미확인으로 적었다. 그 뒤 메인 회신(2026-11-28, #196)은 0.10.0 관찰을 "정상동작"으로 전했다. 항목별 내용은 없어 항목별 확인(Gemini 켜기·끄기 실행 포함)으로 옮겨 적지 않는다.
- **P2.5 관찰:** 11-29(일) 저녁까지 진행 중이다. 결과는 배포 기록에 적는다.

### 수행하지 않은 검증 (0.11.1)
버전 변경 커밋의 native smoke, 배포와 운영 앱 교체, 배포 번들 smoke, 실제 계정의 30분 자동 조회·Antigravity 연속 수동 Refresh, 30분 주기에서 Antigravity 읽기 창의 화면 영향, 0.11.0으로 되돌리기.

## 95. 0.11.1 배포 (main `c827795`)

2026-11-29. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.11.0 / build 38을 **0.11.1 / build 39**로 교체했다. 이 PR은 문서만 바꾼다. 94절은 배포를 그 절에 이어 쓴다고 적었으나, 메인이 새 절로 기록하라고 지시해 여기에 쓴다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #202 병합) | `c827795326f844b9503a7c3c29696b447eb4a409` |
| PR #201 병합(한도 주기 기록, 공통 원본) | `068c0862f71eb6f58caa574c2d38b58f1afa5093` |
| PR #200 병합(Mac 0.11.1 버전) | `62a873fc24c0cd81bcc0f2d4575fee40fdafa64a` |

- `Mac/` 트리는 `62a873f`와 `c827795`가 같다(`e8892628bd1c991f0f2f0654c885ae755d27ba91`).
- `62a873f` 뒤에 들어온 공통 원본 변경은 #201이다. #202는 Windows `AiBurgerClock.csproj`의 버전(2.12.0)만 바꿨다.
- #201의 Mac 빌드·공통 검사는 병합 전 HEAD `581c9a20e2716758bc1cd87c4aefb5245864ee4d`에서 했다(#201 코멘트). 그 HEAD와 `c827795`의 파일 차이는 `AiBurgerClock.csproj`뿐이다.
- **native smoke를 통과한 코드와 다르다.** Mac에서 마지막으로 smoke를 통과한 커밋은 `f45794e7168f5a11b39a516cb40ddae51d9b0586`(93절)이다. 그 뒤 Mac 앱이 컴파일하는 입력에서 바뀐 것은 `AccountQuotaMonitor.cs`, `AntigravityUsagePage.cs`, `QuotaSources.cs`, `UsageStore.cs`, `Shared/SharedSources.props`, 새 파일 `QuotaHistory.cs`·`UsageStore.QuotaHistory.cs`(#201), `Mac/AiBurgerClock.Mac.csproj`의 버전 필드다. #201이 들어간 코드의 Mac native smoke는 어느 커밋에서도 실행하지 않았다.

### 이번 번들에 실리는 변경
- xAI·Gemini 앱·Antigravity의 조회 간격 30분 고정(93·94절).
- #201의 공통 원본이 함께 컴파일된다. **한도 주기 기록과 CSV 내보내기는 Windows에만 있으므로 Mac의 확인 대상이 아니다.** Mac은 기록기를 주입하지 않는다. 기록기가 없으면 `QuotaCycles` 테이블이 생기지 않는 것은 #201의 코드와 공통 검사(합성 Codex 조회)로 확인했고, 운영 DB는 조회하지 않았다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-29)
main `c827795`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.11.0 / 38 앱 실행 중(PID 70480). 실행 파일·앱 DLL의 SHA-256이 92절 기록과 같음. `codesign` 통과, LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(19:32:05~19:32:49 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,756 PASS(94절의 291,705건에 한도 주기 기록 51건 추가), 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.11.1**, `CFBundleVersion` **39**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행(19:32:54). 프로세스 **1개**(PID 45448). 19:34:10에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `3f2ba1f47bd36a4056f2b00c727b46aadb2d87e51305fcfbca15cc580dba6947` |
| SHA-256 앱 DLL | `f2345c4d5f178433c8451ab1a059abb0d4a8b40e3065b4f38210dcc501bc1eda` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 메인 판단으로 생략했다. 이유: Mac은 기록기를 주입하지 않고, 변경된 공통 조회 경로는 배포 앱의 실제 실행과 팝오버 확인으로 대신했다.

### 사용자 확인 항목 (팝오버의 실제 화면 문구)
근거는 메인 지시로 전달받은 사용자 확인이다. Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 상세는 한도 박스에 마우스를 올리면 나온다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| xAI(Grok) 박스의 상세 | `자동 30분 · 수동 Refresh · 실패 시 30분 뒤 다시 조회` | 기대와 같음(사용자 확인, 2026-11-29) |
| Gemini 박스 `Gemini 앱` 부분의 상세(켠 경우) | 같은 문구 | 기대와 같음(사용자 확인, 2026-11-29) |
| Gemini 박스 `Antigravity` 부분의 상세(켠 경우) | 같은 문구 | 기대와 같음(사용자 확인, 2026-11-29) |
| Codex·Claude 박스의 상세 | 이전과 같은 사용량 기준 문구(`기본 1시간` 등) | 기대와 같음(사용자 확인, 2026-11-29) |
| 팝오버의 한도 박스 표시 | 이전처럼 표시 | 기대와 같음(사용자 확인, 2026-11-29) |

### P2.5 관찰 (2026-11-29 저녁, 사용자 확인)
94절에서 배포 기록에 적기로 한 결과다. 근거는 메인 지시로 전달받은 사용자 확인이며, Claude Code는 운영 DB·로그를 조회하지 않았다.

| 항목 | 결과 |
|---|---|
| Antigravity 조회(Windows·Mac) | 계속 갱신됨 |
| 나머지 한도 박스의 조회 실패·로그인 필요 표시 | 없음 |
| 진단 코드 표시 | 없음 |
| Google 보안 알림·로그인 확인 요청 | 없음 |
| Mac 화면 이상(메뉴바 표시 남음, 투명 창 노출) | 없음 |

92절의 미확인 항목 가운데 화면 잠금·디스플레이 잠자기·덮인 디스플레이에서의 미루기는 따로 확인하지 않았으므로 계속 미확인이다.

### 수행하지 않은 검증 (0.11.1 배포)
배포 번들의 native smoke와 #201이 들어간 코드의 Mac native smoke(메인 판단으로 생략), 화면 잠금·디스플레이 잠자기·덮인 디스플레이에서의 미루기, 실제 계정의 30분 자동 조회·Antigravity 연속 수동 Refresh, 30분 주기에서 Antigravity 읽기 창의 화면 영향, 운영 DB·로그 확인, 재부팅 뒤 로그인 자동 실행, 0.11.0으로 되돌리기.

## 96. 로그인 상태 일반화(P3, PR #205)의 Mac 호스트

2026-11-29. 기준은 #205의 브랜치 `codex/quota-sources-p3` HEAD `9d465c4c36608ac19e18915138265f7a891e5f78`이다. 처음 지시에 적힌 `9789d4c803dba6d2d9d8f10f5f6616ccc355ebb7` 뒤에 `AGENTS.md`만 바꾼 커밋 하나가 붙었다. 이 PR(Mac 파일·이 기록)의 base는 #205의 브랜치다. 버전은 올리지 않았다(0.11.1 / 39 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

### 동작
- **만료 알림(`MacClaudeAuthWarning`):** `LatestAuth(QuotaProvider.Claude)`의 값을 공통 `ClaudeAuth.WarningExpiry`로 판정한다. 7일 조건, 종료 시점당 1회, 설정 키, 메뉴 항목·문구, 다른 알림 뒤 대기는 그대로다.
- **monitor 생성:** `claudeAuthClient` 인자를 지웠다. 로그인 확인은 공통 조회원이 `AccountQuotaClient.AuthProbe`로 가진다. 따라서 이 코드를 배포하면 Mac 앱도 `codex login status`를 실행한다(공통 일정: 시작, 6시간, 수동 Refresh, 한도 조회 실패·회복). 실행 경로 구성은 한도 조회와 같은 공통 코드(`PrepareMacPath`)다.
- **팝오버:** 박스 상세는 공통 모델의 문자열을 그대로 쓰므로 표시 코드는 바꾸지 않았다. Claude는 `Claude CLI 로그인 상태`, Codex·Gemini 앱·Antigravity는 `로그인 상태` 절이 붙는다. 확인 결과가 없으면 절이 없고, xAI는 `Unknown`이어도 숨긴다.

### 변경 파일
- 신규: `Mac/MacQuotaAuthSmoke.cs`
- 수정: `Mac/MacApplication.cs`, `Mac/MacClaudeAuthWarning.cs`, `Mac/MacClaudeAuthSmoke.cs`, `MACOS_PORT.md`

### native 검사
합성 상태만 쓰며 CLI·web view·계정을 쓰지 않는다.
- 추가(`MacQuotaAuthSmoke`): Codex의 로그인 확인(인증 방식)·로그인 필요·확인 불가 절과 박스 행·막대 불변. Gemini 앱만 있을 때 절 1개, 두 부분 상세에서 부분마다 절 1개와 각자의 상태(둘 다 확인, Antigravity만 필요, Gemini 앱만 확인 불가). xAI는 결과 없음·`Unknown`에서 절 없음. 설명창은 320pt 폭에서 잘림이 없고, 가장 긴 두 부분 설명창은 합성 값 기준 853pt이며 600pt 제한에서 끝까지 스크롤된다.
- 이전(`MacClaudeAuthSmoke`): Claude 절·7일 경고 줄·알림 전달의 장면과 기대값은 그대로 두고 새 타입으로 옮겼다.

### 검증 (임시 worktree, 커밋 `c6ced508a1644f1f20fa0e5ffbd649fd0ba71c6d`과 같은 소스: 빌드·smoke 뒤 커밋)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,793건 PASS**(`shared quota auth and Codex status` 37건, `Claude CLI auth status` 56건 포함), 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 메뉴 막대 디스플레이에서 팝오버·통계 창을 검사 |
| 번들 | 0.11.1 / 39, `codesign --verify --deep --strict` 통과 |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1**. 이 실행의 충돌 보고 없음 |
| 운영 앱 | 0.11.1 프로세스 유지, 실행 파일·앱 DLL SHA-256이 95절 값과 같음 |

### 수행하지 않은 검증
- 실제 계정에서의 `claude auth status`·`codex login status` 실행과 Mac 앱의 Codex 로그인 상태 표시. smoke는 CLI를 실행하지 않는다. 설치된 Codex CLI의 버전(0.172.0)이 설계 8절의 확인 버전과 같다는 것만 확인했다.
- 운영 호스트의 연결(`quotaMonitor.LatestAuth` → 만료 알림)은 컴파일과 코드 확인만 했다. smoke는 실제 monitor를 만들지 않는다.
- 로그인 상태 절이 든 설명창을 화면에 띄워 눈으로 확인하는 것(상자의 문자열과 배치 계측으로 확인).
- 실제 로그아웃·만료 상태, Gemini 앱·Antigravity의 실제 조회에 따른 판정, 운영 앱 교체.

### 병합 순서
이 PR을 #205의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #205를 main에 병합한다(AGENTS 종속 PR 순서).

## 97. 0.12.0 정리 (로그인 상태 일반화)

2026-11-29. Mac 0.11.1 / build 39 → **0.12.0 / build 40**. 로그인 상태 일반화(P3, 공통 PR #205, Mac 호스트 PR #206)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.12.0, `AssemblyVersion` 0.12.0.0, `FileVersion` 0.12.0.0, `ApplicationVersion` 40(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| #206 병합(#205 브랜치로) | `8132ebf010f8740109cd4762ba5af41641dd9ef3` |
| 기준 main(PR #205 병합) | `0ae41542b13268e9acc1c27c4f7345ae227cdce1` |
| 버전 변경 커밋(앱 소스) | `115bc7cc0bcf244ff9bf2e030cc93a42e733c00d`(브랜치 `claude/mac-0-12-0`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

기준 main의 파일 트리는 `8132ebf`, #206 HEAD `97292a9fdeb02a74a3e12c41570e5e2a37b43381`와 같다(`763524ce417f5a840091f93456f62f260ab01b0b`). `8132ebf`에서는 메인 결정으로 `Mac/build.sh`만 다시 실행했다(291,793건, 경고 0·오류 0, #205 코멘트). native smoke는 #206에서 `c6ced50`의 소스로 1회 통과했다(96절).

### 이번 번들에 실리는 변경
Codex·Gemini 앱·Antigravity 박스 상세에 `로그인 상태` 절이 생긴다. Mac 앱이 `codex login status`를 시작, 6시간, 수동 Refresh, 한도 조회 실패·회복 때 실행한다. Gemini 앱·Antigravity는 마지막 실시간 조회 결과로 판단한다. Claude 로그인 만료 알림의 동작은 그대로다. DB 저장 코드는 바꾸지 않는다.

### 배포 전 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `115bc7c`)
Shared.Tests **291,793건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.12.0 / 40, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.11.1 앱은 건드리지 않았다. native smoke는 지시에 따라 생략했다(코드 변경 없음).

### 수행하지 않은 검증 (0.12.0)
버전 변경 커밋의 native smoke, 배포와 운영 앱 교체, 96절의 미확인 항목(실제 계정의 CLI 로그인 상태 조회와 Codex 표시, 만료 알림의 실제 연결, 설명창 육안 확인 등), 0.11.1로 되돌리기.

## 98. 0.12.0 배포 (main `a372a65`)

2026-11-29. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.11.1 / build 39를 **0.12.0 / build 40**으로 교체했다. 이 PR은 문서만 바꾼다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #208 병합) | `a372a654e598383a4a2d9838525b14eb6fa6aaed` |
| PR #207 병합(Windows 2.13.0 버전) | `4e918a65f8a961a8c3778b493998f39841d3c099` |
| PR #205 병합(로그인 상태 일반화, #206 포함) | `0ae41542b13268e9acc1c27c4f7345ae227cdce1` |

- `Mac/` 트리는 #208 HEAD `6a824b0eb03a481dbedbd7aed253738838ddd8b4`와 `a372a65`가 같다(`bec43d24a123b8c4c48f49728c2db5c373bebb42`). 두 커밋의 차이는 #207이 바꾼 Windows `AiBurgerClock.csproj`뿐이다.
- Mac에서 마지막으로 native smoke를 통과한 소스는 `c6ced508a1644f1f20fa0e5ffbd649fd0ba71c6d`(96절)이다. `c6ced50`과 `a372a65`의 차이 가운데 문서가 아닌 파일은 `AiBurgerClock.csproj`(Windows)와 `Mac/AiBurgerClock.Mac.csproj`(버전 필드)다.

### 이번 번들에 실리는 변경
97절의 "이번 번들에 실리는 변경"과 같다(로그인 상태 일반화, `codex login status` 실행). DB 저장 코드는 바뀌지 않았다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-29)
main `a372a65`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.11.1 / 39 앱 실행 중(PID 45448). 실행 파일·앱 DLL의 SHA-256이 95절 기록과 같음. `codesign` 통과, LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(21:09:20~21:09:59 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,793 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.12.0**, `CFBundleVersion` **40**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행(21:10:06). 프로세스 **1개**(PID 56875). 21:10:53에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `26aced0e8ca216a0dc220b8159c75e893ab60666e398a5f4b7b47a8418b66163` |
| SHA-256 앱 DLL | `168fd7ccaa420154b4e2d5fddaa56720219aa469e8755b80125923c4d14aff3a` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면 문구)
근거는 메인 지시로 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 상세는 한도 박스에 마우스를 올리면 나온다. 결과만 적고 실제 계정 값은 적지 않는다. 기대 문구는 `QuotaPanelModel`의 코드를 따른다.

| 항목 | 기대 | 결과 |
|---|---|---|
| Claude 박스의 상세 | `Claude CLI 로그인 상태` 절(이전부터 있던 제목)과 `로그인 상태 마지막 확인` 줄 | 기대와 같음(사용자 확인, 2026-11-29) |
| Codex 박스의 상세 | `로그인 상태` 절, `로그인 확인` 줄(인증 방식이 함께 나올 수 있음) | 기대와 같음(사용자 확인, 2026-11-29) |
| Gemini 박스 `Gemini 앱` 부분의 상세(켠 경우) | 앱 시작 뒤 첫 조회가 끝나면 `로그인 상태` 절과 `로그인 확인` | 기대와 같음(사용자 확인, 2026-11-29) |
| Gemini 박스 `Antigravity` 부분의 상세(켠 경우) | 위와 같음 | 기대와 같음(사용자 확인, 2026-11-29) |
| xAI(Grok) 박스의 상세 | `로그인 상태` 절 없음 | 기대와 같음(사용자 확인, 2026-11-29) |

- Gemini 앱·Antigravity의 절은 이번 실행에서 조회한 결과로만 만든다. 캐시 값만 복원한 상태에서는 절이 없고, Antigravity는 Gemini 로그인 필요나 세션 잠금 때 조회를 미룬다.
- 정상 로그인 상태에서 `로그인 상태 확인 불가`나 `로그인 필요`가 나오면 기대와 다른 결과다.

### 수행하지 않은 검증 (0.12.0 배포)
배포 번들의 native smoke, 실제 계정의 `claude auth status`·`codex login status`를 직접 실행해 화면과 대조하는 것, 만료 알림의 실제 연결, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, 화면 잠금·디스플레이 잠자기·덮인 디스플레이에서의 미루기, 재부팅 뒤 로그인 자동 실행, 0.11.1로 되돌리기.

## 99. 한도 박스 분리(P4, PR #211)의 Mac 호스트

2026-11-30. 기준은 #211의 브랜치 `codex/quota-sources-p4` HEAD `b10228980406a5d939ff3a983cf2d8dd6a86a368`(main `a9c393b311f040a078975073391a48956835061c` 위)이다. 이 PR(Mac 파일·이 기록)의 base는 #211의 브랜치다. 버전은 올리지 않았다(0.12.0 / 40 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

### 동작
- **팝오버 한도 영역:** 공통 `QuotaProviders.Boxes` 순서의 다섯 박스(Codex → Claude → Gemini → xAI → Antigravity). Gemini는 Gemini 앱 단일 박스로 돌아갔고, P2.5의 두 부분 표시 코드는 지웠다. 한도 영역의 최대 높이(340pt)와 스크롤 방식은 그대로다.
- **Antigravity 박스:** 값이 있으면 다른 박스와 같은 5시간·주간 행과 막대(색은 Gemini와 같은 파랑)이고, 추정 리셋의 `약`은 공통 문구 그대로다. 꺼져 있으면 `꺼짐 · Gemini 사용량 메뉴에서 Antigravity 조회 켜기` 한 줄, 사용할 수 없으면 `Gemini 웹 조회를 먼저 켜세요.` 한 줄이며 막대와 성공·다음 조회 줄이 없다. 켠 적이 없어도 이 박스는 보인다. Gemini 로그인이 필요하면 값 대신 `Gemini 로그인 필요 · Antigravity 사용량`을 보인다(공통 판정).
- **바꾸지 않은 것:** 메뉴 위치, Antigravity 켜기·끄기, 로그아웃 순서(두 조회원 끄기, 두 캐시 삭제), 두 리더가 같은 Google 로그인 저장소를 쓰는 것, 조회 일정. 이 코드는 수정하지 않았다.
- **xAI 로그인 상태 절:** 박스 상세는 공통 문자열이라 표시 코드는 바꾸지 않았다. 조회 성공 뒤 `로그인 확인`, 로그인이 필요하다는 응답 뒤 `로그인 필요`, 상태를 알 수 없으면(`Unknown`) 절이 없다.

### 변경 파일
수정: `Mac/MacStatusPanel.cs`, `Mac/MacApplication.cs`, `Mac/MacAntigravitySmoke.cs`, `Mac/MacClaudeAuthSmoke.cs`, `Mac/MacDetailTipSmoke.cs`, `Mac/MacGeminiQuotaOffSmoke.cs`, `Mac/MacGeminiWebSmoke.cs`, `Mac/MacPollingDiagnosticSmoke.cs`, `Mac/MacQuotaAuthSmoke.cs`, `Mac/MacQuotaLayoutKeySmoke.cs`, `Mac/MacQuotaRowImages.cs`, `Mac/MacXaiQuotaSmoke.cs`, `Mac/README.md`, `MACOS_PORT.md`. 신규 파일은 없다.

### native 검사
합성 값만 쓰며 CLI·web view·계정을 쓰지 않는다.
- **순서:** 패널 검사가 박스의 쌓인 순서를 공통 섹션 순서와 대조한다.
- **화면 크기(다섯 박스):** 메뉴 막대·여백을 뺀 높이 751pt(1280×800)와 591pt(1024×640)에서 팝오버가 잘리지 않고, 다섯 박스의 **모든 줄**이 스크롤로 보이는 영역에 들어오는지 검사한다. 표준 구성(Antigravity 꺼짐, 전체 899pt)은 751pt에서 한도 영역 192pt가 스크롤되고, 591pt에서 한도 영역 340pt를 둔 채 팝오버 전체가 스크롤된다. 행이 가장 많은 구성(Gemini 앱·Antigravity 모두 값)은 박스 합계 474pt이며 한도 영역은 각각 192pt, 340pt다.
- **Antigravity 박스:** 꺼짐, 사용 불가, 값 있음(Gemini 박스는 불변), 대기, Gemini 로그인 필요, 자체 로그인 필요. 두 웹 박스의 모든 실패 종류에서 한 줄 안내가 잘리지 않는다. 값만 바뀌면 박스를 다시 만들지 않는다.
- **xAI 로그인 상태:** 합성 CLI 응답을 실제 공통 monitor에 넣어 조회 전(절 없음) → 성공(`로그인 확인`) → 로그인 필요(`로그인 필요`) → 거부(절 없음) → 성공 → 시간 초과(절 없음)를 팝오버 상세에서 확인한다.
- 네 박스를 전제하던 기존 검사(Claude 로그인, Gemini 웹, Gemini 조회 중지, xAI, 상세 팁, 박스 구조 키, 조회 진단)를 다섯 박스 기준으로 바꿨다.

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,834건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0(디스플레이 2대). 팝오버는 이 화면의 936pt 사용 높이에서 380×899pt |
| smoke 뒤 변경 | smoke에서 `section.Parts` 확인 조건 하나를 지웠다(Mac 코드가 이 속성을 참조하지 않게 함). 그 소스(커밋 `a8375fa8f6576c73ec249e53b81d7bbc5f876507`)로 `Mac/build.sh`를 다시 실행해 291,834건 PASS, 경고 0 / 오류 0. **smoke는 다시 실행하지 않았다** |
| 번들 | 0.12.0 / 40, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | smoke가 저장한 그림 일부를 확인: 다섯 박스 순서, Gemini 로그인 필요 상태, 591pt 화면의 아래쪽(다섯 번째 박스는 한도 영역 스크롤 아래). 시스템이 다크일 때 라이트 그림은 보조 글자색 줄이 비어 보인다(그림 렌더의 문제로 추정, 이번에 바꾸지 않음) |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1**(재빌드 뒤에도 1) |
| 운영 앱 | 0.12.0 프로세스 유지, 실행 파일·앱 DLL SHA-256이 98절 값과 같음. 이 앱의 충돌 보고 없음 |

### 수행하지 않은 검증
- 실제 계정의 팝오버 화면, Antigravity·Gemini 앱 실제 조회, 실제 로그아웃(금지), 같은 Google 로그인의 실제 동작(코드 불변).
- 실제 1280×800·1024×640 해상도 디스플레이(높이를 주입해 계측), VoiceOver 실사용.
- 실제 Grok CLI에 따른 xAI 로그인 상태 표시.
- Windows 빌드(이 PR은 Mac 파일만), 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #211의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #211을 main에 병합한다(AGENTS 종속 PR 순서).

## 100. 0.13.0 정리 (한도 박스 분리)

2026-11-30. Mac 0.12.0 / build 40 → **0.13.0 / build 41**. 한도 박스 분리(P4, 공통 PR #211, Mac 호스트 PR #212)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.13.0, `AssemblyVersion` 0.13.0.0, `FileVersion` 0.13.0.0, `ApplicationVersion` 41(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #211 병합) | `7ed585acf71640f0a88efcb09b7e3eb566bcea69`(파일 트리 `ba2c95da88d666ac692217c478fc8f4f2490ca49`, #211 HEAD `e32d17d3f9c5a1a820c106dc46a15ffa8e5d7245`와 같음) |
| 버전 변경 커밋(앱 소스) | `c41b1f24b6384b52b12791ed2b75bd4fbd526aec`(브랜치 `claude/mac-0-13-0`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.12.0 배포 소스 `a372a65` 대비)
- 팝오버 한도 박스가 Codex → Claude → Gemini → xAI → Antigravity 다섯 개가 된다. Gemini 박스는 Gemini 앱 한도만 보인다(99절).
- xAI 박스 상세에 조회 성공이나 로그인 필요 근거가 있을 때 `로그인 상태` 절이 생긴다.
- 공통 한도 기록은 리셋 시각과 허용 오차가 지난 열린 주기를 닫는다. 웹 한도 캐시의 추정 리셋 정밀도는 이전 캐시와 호환되는 선택 필드다. DB 이관은 없다(PR #211).

### 배포 전 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `c41b1f2`)
Shared.Tests **291,834건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.13.0 / 41, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.12.0 앱은 건드리지 않았다(프로세스 유지, 실행 파일·앱 DLL SHA-256이 98절 값과 같음). native smoke는 지시에 따라 생략했다(이 PR에 코드 변경 없음).

### 수행하지 않은 검증 (0.13.0)
버전 변경 커밋의 native smoke. 마지막 native smoke는 #212 작업의 1회(99절)이며, 그 뒤 검사 조건 한 줄과 공통의 미사용 선언을 지운 소스로는 실행하지 않았다. 배포와 운영 앱 교체, 99절의 미확인 항목(실제 계정의 팝오버 화면·조회, 실제 저해상도 디스플레이, 실제 Grok CLI의 로그인 상태 표시 등), 0.12.0으로 되돌리기.

## 101. 0.13.0 배포 (main `1e9f97c`)

2026-11-30. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.12.0 / build 40을 **0.13.0 / build 41**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절, `Mac/README.md` 제목).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #213 병합) | `1e9f97cf041b64e05c0a28f452893c7188cb749a`(파일 트리 `b6e9fe2ba29149003d02c0931e7489e7bb433e44`, #213 HEAD `6c436904ea78010092fbedd9ac6b6d2634ea34b7`와 같음) |
| PR #211 병합(한도 박스 분리, #212 포함) | `7ed585acf71640f0a88efcb09b7e3eb566bcea69` |
| PR #212 병합(#211 브랜치로) | `39287c58ca01dfbbcc33a78a7db1f86c71d5c6be` |

- main을 받은 뒤, 빌드 시작 전인 20:40:21(KST)에 PR #214(Windows 2.14.0 버전, 병합 `e7328189cb0b0de317f9be6bd6812efe862e0ce8`)가 병합됐다. 빌드 소스는 지시대로 #213 병합 커밋 `1e9f97c`다. 두 커밋의 차이는 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다.
- Mac에서 마지막으로 native smoke를 통과한 것은 #212 작업의 1회다(99절). 그 뒤 `1e9f97c`까지 문서가 아닌 변경은 smoke의 검사 조건 한 줄(커밋 `a8375fa8f6576c73ec249e53b81d7bbc5f876507`), `QuotaPanelModel.cs`의 미사용 선언 제거, `UIRegressionChecks.cs`(Windows 검사), `Mac/AiBurgerClock.Mac.csproj`의 버전 필드다.

### 이번 번들에 실리는 변경
100절의 "이번 번들에 실리는 변경"과 같다(한도 박스 다섯 개, xAI `로그인 상태` 절). DB 이관은 없다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-30)
main `1e9f97c`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.12.0 / 40 앱 실행 중(PID 56875). 실행 파일·앱 DLL의 SHA-256이 98절 기록과 같음. `codesign` 통과, LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(20:40:45~20:41:25 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,834 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.13.0**, `CFBundleVersion` **41**, `codesign --verify --deep --strict` 통과(실행 전과 후) |
| 실행 | `open`으로 실행(20:41:31). 프로세스 **1개**(PID 29433). 20:42:01에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `efe4e3ea4f716abeda4db3b80744d710c983c46b3f7e5207746417a284feb9ad` |
| SHA-256 앱 DLL | `dd8f59aabb4dbd5e48cafae84e0a6c1725323c2b3204dfefd55fbe035eef47f6` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.12.0 번들의 사본은 따로 만들지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면 문구)
근거는 메인 지시로 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 상세는 한도 박스에 마우스를 올리면 나온다. 결과만 적고 실제 계정 값은 적지 않는다. 기대 문구는 `QuotaPanelModel`의 코드를 따른다.

| 항목 | 기대 | 결과 |
|---|---|---|
| 한도 영역의 박스 | 위에서부터 `ChatGPT`(Codex) → `Claude` → `Gemini` → `xAI` → `Antigravity` 다섯 개(영역이 낮으면 아래 박스는 스크롤) | 기대와 같음(사용자 확인, 2026-11-30) |
| Gemini 박스 | 단일 박스. 그 안에 `Antigravity` 부분이 없음 | 기대와 같음(사용자 확인, 2026-11-30) |
| Antigravity 박스(켠 경우, 조회 뒤) | 값 행에 사용률과 `약 … 후 리셋`, 상세의 리셋 시각이 `약 yyyy-MM-dd HH:mm KST`. 행의 `약`은 다른 박스에도 나올 수 있고, 추정 표시는 상세의 리셋 시각이다 | 기대와 같음(사용자 확인, 2026-11-30) |
| xAI 박스의 상세(첫 조회 뒤) | 이번 실행의 조회가 성공하면 `로그인 상태` 절의 `로그인 확인`과 `로그인 상태 마지막 확인` 줄. 로그인 필요 응답이면 `로그인 필요`. 조회 전이나 상태를 알 수 없으면 절 없음 | 기대와 같음(사용자 확인, 2026-11-30) |

### 수행하지 않은 검증 (0.13.0 배포)
배포 번들의 native smoke, CLI·사용량 페이지의 값을 직접 조회해 화면과 대조하는 것, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, 실제 1280×800·1024×640 디스플레이, 화면 잠금·디스플레이 잠자기에서의 미루기, 재부팅 뒤 로그인 자동 실행, 0.12.0으로 되돌리기.

## 102. 한도 박스 화면 순서 변경(PR #216)의 Mac 호스트

2026-11-30. 기준은 #216의 브랜치 `codex/quota-box-display-order` HEAD `4b6faa1e53c4ed56c3e7ea32af486d3869967aad`이다. 이 PR(Mac 파일·Mac 문서)의 base는 #216의 브랜치다. 버전은 올리지 않았다(0.13.0 / 41 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

#216의 브랜치는 #215 병합 전의 main(`e732818`)에서 갈라졌다. 이 절을 101절 뒤에 쓰고 병합 충돌을 피하려고 main `175d0451be16636ae280c1a978637c33c32c617e`(#215, Mac 문서 2개)를 이 브랜치에 병합했다(커밋 `30e8b1c85775478b9843a16a103cca1bc013dc83`). 그래서 이 PR의 차이에는 101절과 `Mac/README.md`의 #215 변경도 보인다.

### 동작
- **팝오버 한도 영역:** 위에서부터 `ChatGPT`(Codex) → `Claude` → `Gemini` → `Antigravity` → `xAI`. 공통 `QuotaProviders.Boxes`가 바뀐 결과다(2026-11-30 사용자 결정).
- **Mac 앱 코드:** 박스 순서를 따로 고정한 곳이 없다. 박스는 공통 `QuotaPanelModel.Sections` 순서로 쌓이고 상세도 같은 섹션에서 오므로 제품 동작을 위한 Mac 코드 변경은 없다. `Boxes`를 쓰는 다른 두 곳(모니터가 없을 때의 대기 상태, 조기 초기화 기록 사전)은 순서에 따라 결과가 달라지지 않는다.
- **바꾸지 않은 것:** 박스 내용과 문구, 한도 영역의 최대 높이(340pt)와 스크롤 방식, 조회 일정, 모니터 스냅샷 순서(`QuotaProviders.All`).

### 변경 파일
수정: `Mac/MacAntigravitySmoke.cs`, `Mac/MacApplication.cs`(smoke의 주석·메시지), `Mac/MacQuotaLayoutKeySmoke.cs`(주석), `Mac/MacQuotaRowImages.cs`(주석), `Mac/MacStatusPanel.cs`(주석), `Mac/README.md`, `MACOS_PORT.md`. 신규 파일은 없다.

### native 검사
- **시작 스냅샷:** 실제 공통 monitor의 스냅샷 순서를 `QuotaProviders.Boxes` 대신 `QuotaProviders.All`과 대조한다.
- **Antigravity 패널:** Gemini·Antigravity 섹션을 위치(세 번째·다섯 번째) 대신 Provider로 고른다.
- **화면 순서(추가):** Codex, Claude, Gemini, Antigravity, xAI를 검사에 직접 적어, 공통 섹션 순서와 화면에 쌓인 박스 순서(`NSStackView` 배치)를 대조한다. 검사에 넣는 상태는 다른 순서(xAI가 Antigravity 앞)다.
- 로그인 상태·상세 팁·박스 구조 키 등 나머지 검사는 화면 위치에 의존하지 않아 기대값을 바꾸지 않았다.

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 검사한 커밋은 `85c8aa55ad1be870999babe5276ea0de6a5dbf97`이며, 그 뒤의 커밋(위 main 병합과 이 기록)은 Markdown만 바꾼다.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,834건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 디스플레이에서 창 검사(다른 한 대는 전체 화면 앱이 덮고 있어 건드리지 않음). 팝오버는 이 화면의 936pt 사용 높이에서 380×899pt |
| 1280×800에 해당하는 751pt | 팝오버 751pt로 잘리지 않음, 한도 영역 192pt 스크롤. 표준 구성(Antigravity 꺼짐)과 행이 가장 많은 구성(박스 합계 474pt) 모두 다섯 박스의 모든 줄(맨 아래 xAI 포함)이 스크롤로 닿음 |
| 1024×640에 해당하는 591pt | 팝오버 591pt로 잘리지 않음, 한도 영역 340pt, 팝오버 전체 899pt 스크롤. 두 구성 모두 다섯 박스의 모든 줄이 스크롤로 닿음 |
| 번들 | 0.13.0 / 41, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | smoke가 저장한 다크 그림 3장: 값이 있는 구성의 위·아래에서 새 순서를 확인. 591pt 화면에서 한도 영역을 위에 둔 그림은 xAI가 영역 아래에 걸쳐 있다(닿는 것은 위의 위치 검사로 확인) |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1** |
| 운영 앱 | 0.13.0 프로세스 유지(같은 PID), 실행 파일·앱 DLL SHA-256이 101절 값과 같음. 이 앱의 충돌 보고 없음 |

### 수행하지 않은 검증
- 실제 계정의 팝오버 화면, 실제 1280×800·1024×640 해상도 디스플레이(높이를 주입해 계측), VoiceOver 실사용.
- 검사를 고치기 전 상태(#216 HEAD 그대로)의 smoke. 이전 기대값 두 곳이 새 순서와 맞지 않는 것은 코드로 확인했다.
- Windows 빌드(이 PR은 Mac 파일만), 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #216의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #216을 main에 병합한다(AGENTS 종속 PR 순서).

## 103. 0.13.1 정리 (한도 박스 화면 순서)

2026-11-30. Mac 0.13.0 / build 41 → **0.13.1 / build 42**. 한도 박스 화면 순서 변경(공통 PR #216, Mac 호스트 PR #218)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.13.1, `AssemblyVersion` 0.13.1.0, `FileVersion` 0.13.1.0, `ApplicationVersion` 42(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #216 병합) | `59a18be55d116c6a655b0006af38055876517493`(#216 HEAD `944a4b51cad5e4e2c51b0de1464f668b5d3dd39b`와의 차이는 #217의 Markdown뿐) |
| 버전 변경 커밋(앱 소스) | `75c5c45c9ad03169afdf6f0b1a0d80eca8110eb0`(브랜치 `claude/mac-0-13-1`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.13.0 배포 소스 `1e9f97c` 대비)
팝오버 한도 박스의 화면 순서가 Codex → Claude → Gemini → Antigravity → xAI가 된다(102절). 박스 내용·문구·조회 일정은 바꾸지 않았다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `75c5c45`)
Shared.Tests **291,834건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.13.1 / 42, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.13.0 앱은 건드리지 않았다(프로세스 유지, 실행 파일·앱 DLL SHA-256이 101절 값과 같음). native smoke는 지시에 따라 생략했다. 마지막 native smoke는 102절의 1회(커밋 `85c8aa5`)이며, 그 커밋과 `75c5c45`의 Markdown 밖 차이는 Mac 버전 필드뿐이다.

### 수행하지 않은 검증 (0.13.1)
버전 변경 커밋의 native smoke. 배포와 운영 앱 교체, 102절의 미확인 항목(실제 계정의 팝오버 화면, 실제 저해상도 디스플레이, VoiceOver 실사용), 0.13.0으로 되돌리기.

## 104. 0.13.1 배포 (main `332d1dc`)

2026-11-30. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.13.0 / build 41을 **0.13.1 / build 42**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #219 병합) | `332d1dc52d781aff30c9bf8e807f2349d69c7abe`(파일 트리 `55dbdf957bf5bbff85811d0ed0272032b8086e28`, #219 HEAD `18a2132a0e99661a0e5fa9a3ddb2798729350d1f`와 같음) |
| PR #216 병합(한도 박스 화면 순서, #218 포함) | `59a18be55d116c6a655b0006af38055876517493` |
| PR #218 병합(#216 브랜치로) | `944a4b51cad5e4e2c51b0de1464f668b5d3dd39b` |

- Mac에서 마지막으로 native smoke를 통과한 것은 #218 작업의 1회다(102절, 커밋 `85c8aa55ad1be870999babe5276ea0de6a5dbf97`). 그 커밋과 `332d1dc`의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐이다.

### 이번 번들에 실리는 변경
103절의 "이번 번들에 실리는 변경"과 같다(팝오버 한도 박스의 화면 순서).

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-30)
main `332d1dc`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.13.0 / 41 앱 실행 중(PID 29433). 실행 파일·앱 DLL의 SHA-256이 101절 기록과 같음. LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(21:31:18~21:31:58 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,834 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.13.1**, `CFBundleVersion` **42**, `codesign --verify --deep --strict` 통과(실행 전과 후) |
| 실행 | `open`으로 실행(21:32:05). 프로세스 **1개**(PID 35207). 21:32:45에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `89d6309f950b876cf6d60fbbf6b4c5ddacc97dd785f2d726a1312c46bebe24a8` |
| SHA-256 앱 DLL | `2b570ff43e11f5d1e6b65c492882a8bcdec26922b4a3734b168ea6a9bb5a28c4` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.13.0 번들의 사본은 따로 만들지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면)
근거는 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| 한도 영역의 박스 순서 | 위에서부터 `ChatGPT`(Codex) → `Claude` → `Gemini` → `Antigravity` → `xAI`(영역이 낮으면 아래 박스는 스크롤) | 기대와 같음(사용자 확인, 2026-11-30) |

### 수행하지 않은 검증 (0.13.1 배포)
배포 번들의 native smoke, 값의 직접 대조, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, 실제 1280×800·1024×640 디스플레이, VoiceOver 실사용, 재부팅 뒤 로그인 자동 실행, 0.13.0으로 되돌리기.

## 105. 공식 상태 Google AI 표시(PR #223)의 Mac 호스트

2026-11-30. 기준은 #223의 브랜치 `codex/google-ai-status-label` HEAD `5f4154558fc8fc3323a4f0909e38216b2561f68f`이다. 이 PR(Mac 파일·Mac 문서)의 base는 #223의 브랜치다. 버전은 올리지 않았다(0.13.1 / 42 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

### 동작
- **공통 변경:** `ProviderNames.Provider`가 `ProviderKind.Gemini`(저장 문자열 `Gemini` 포함)를 **Google AI**로 표시한다. 상태 상세의 대상 줄은 `Google 공식 대시보드의 Gemini 제품 기준 · Gemini 앱·Antigravity 공통 · Gemini Notebook·기타 제품 제외`다.
- **Mac 앱 코드:** 상태 쪽 표시에 `Gemini`를 직접 쓴 곳이 없다. 카드 제목, 메뉴바 툴팁, 상태 알림, 기록 메모 창 제목, 저장 안내, 통계 행이 모두 공통 함수를 거치므로 제품 동작을 위한 Mac 코드 변경은 없다. Mac 코드에 직접 쓴 `Gemini`는 한도 쪽(`Gemini 사용량` 메뉴와 로그인 창, 안내 문구, 막대 색 이름)과 smoke 검사의 문자열이다.
- **바꾸지 않은 것:** 한도 박스 이름 `Gemini`·`Antigravity`, 공식 상태 판정, 저장 값.
- **툴팁 길이:** 공통 `TrayPresentation.Tooltip`의 127자 처리가 Mac에도 적용된다. Mac은 분 단위 카운트다운이라 가장 긴 조합(네 Provider 모두 BURGER TIME의 STALE)에서도 `전환까지 HH:MM` 줄이 유지된다. 앞머리 `AI Burger Clock · `는 길면 빠지는 기존 규칙 그대로이며, 이름이 3자 길어졌다.

### 표시 위치와 확인 방법

| 위치 | 확인 |
|---|---|
| 상태 카드 제목(VoiceOver 라벨 포함) | native smoke: `Google AI   …` 제목, 가장 긴 `Google AI   BURGER + CHECK`가 잘리지 않음. 합성 그림 |
| 상태 상세 대상 줄 | native smoke: 새 문구. 합성 상세 그림 |
| 메뉴바 툴팁 | native smoke: `Google AI HOLD`, 가장 긴 조합의 줄 유지 |
| 상태 알림 | native smoke: 알림 요청의 제목 `Google AI 작업 권고 변경`·`Google AI 정상화`와 정상화 본문. 실제 배너는 띄우지 않음 |
| 통계 행 | native smoke: `Google AI · 전체`가 있고 Provider 비교 행에 `Gemini`가 없음 |
| 기록 메모 창 제목·저장 안내 | 코드 확인(`ProviderNames.Provider`, `FeedbackText.RecordSaved`). 모달 창은 smoke에서 띄우지 않음 |
| 카드의 오른쪽 클릭 기록 메뉴 | 항목에 Provider 이름이 없다. 공통 항목과 같은지는 기존 검사 |
| 한도 박스 이름 | native smoke: `Gemini`·`Antigravity`를 직접 적어 대조. 합성 그림 |

### 공통 상태 사유 문구 (고치지 않음)
`ProviderStatusClient`가 만드는 사유·관련 구성요소 문구는 `Gemini 진행 중 장애 없음`, `Gemini · <상태>`, `Gemini incident …`처럼 `Gemini`를 그대로 쓴다. 그래서 실제 조회 결과에서는 `Google AI` 카드의 사유 줄·상세·장애 알림 본문에 `Gemini`가 함께 보일 수 있다. 공통 원본이라 고치지 않았다.

### 변경 파일
수정: `Mac/MacApplication.cs`(smoke), `Mac/MacStatusPanel.cs`(smoke 검사), `Mac/MacAntigravitySmoke.cs`(smoke), `Mac/README.md`, `MACOS_PORT.md`. 신규 파일은 없다.

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 검사한 커밋은 `c4ee7a2d39d5382457f76bc220238cd29399f4d7`이며, 그 뒤의 커밋(이 기록)은 Markdown만 바꾼다.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,836건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 디스플레이에서 창 검사. 팝오버는 이 화면의 1026pt 사용 높이에서 380×899pt, 751pt·591pt에서 잘리지 않음 |
| 번들 | 0.13.1 / 42, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | smoke가 저장한 그림 중 팝오버 3장(라이트 2장·다크 1장)과 Gemini 상태 상세 1장: 카드 `Google AI`, 상세의 새 대상 줄, 라이트 팝오버의 한도 박스 `Gemini`·`Antigravity` |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1** |
| 운영 앱 | 0.13.1 프로세스 유지(같은 PID), 실행 파일·앱 DLL SHA-256 앞 16자리가 104절 값과 같음. 최근 30분의 이 앱 충돌 보고 없음 |

### 수행하지 않은 검증
- 실제 공식 상태 조회·장애 데이터, 실제 알림 배너, 기록 메모 창과 저장 안내의 화면, 실제 툴팁 화면, VoiceOver 실사용.
- 라이트 모드 합성 팝오버 그림에서는 카드 사유 줄 같은 보조 색 글자가 보이지 않는다. #218 작업(102절)의 그림에서도 같으며, 그림 저장 방식의 문제인지 실제 화면도 그런지는 확인하지 않았다.
- Windows 확인, 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #223의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #223을 main에 병합한다(AGENTS 종속 PR 순서).

## 106. 0.13.2 정리 (공식 상태 Google AI 표시)

2026-11-30. Mac 0.13.1 / build 42 → **0.13.2 / build 43**. 공식 상태 `Google AI` 표시(공통 PR #223, Mac 호스트 PR #224)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.13.2, `AssemblyVersion` 0.13.2.0, `FileVersion` 0.13.2.0, `ApplicationVersion` 43(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #223 병합) | `37173c43b892718b1ee8de43dc6a8f2ae4972567`(파일 트리 `5d42928e095f65de6fda1e4a88d6f47a23997e59`, 합친 HEAD `aec6cf477541059ca494663a874ee71624a2ad77`·#224 HEAD `55c1e88caaa3b8d623ba558dc779760ca8b86254`와 같음) |
| 버전 변경 커밋(앱 소스) | `22327701b2523e79d4fc534abbfdff1c261e5c4a`(브랜치 `claude/mac-0-13-2`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.13.1 배포 소스 `332d1dc` 대비)
공식 서비스 상태의 `Gemini` 표시가 `Google AI`가 되고 상태 상세의 대상 문구가 바뀐다. 한도 박스 이름, 공식 상태 판정, 저장 값은 그대로다(105절). 105절의 공통 상태 사유 문구(`Gemini 진행 중 장애 없음` 등)는 메인 결정(2026-11-30)으로 그대로 둔다. 공통 `TrayPresentation.Tooltip`의 127자 처리 변경도 함께 실린다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `2232770`)
Shared.Tests **291,836건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.13.2 / 43, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.13.1 앱은 건드리지 않았다(프로세스 유지, 실행 파일·앱 DLL SHA-256 앞 16자리가 104절 값과 같음). native smoke는 지시에 따라 생략했다. 마지막 native smoke는 105절의 1회(커밋 `c4ee7a2`)이며, 그 커밋과 `2232770`의 Markdown 밖 차이는 Mac 버전 필드뿐이다.

### 수행하지 않은 검증 (0.13.2)
버전 변경 커밋의 native smoke. 배포와 운영 앱 교체, 105절의 미확인 항목(실제 상태 조회·장애 데이터, 실제 알림·툴팁·기록 창 화면, VoiceOver 실사용, 라이트 모드 실제 화면의 카드 사유 줄), 0.13.1로 되돌리기.

## 107. 0.13.2 배포 (main `9a78678`)

2026-11-30. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.13.1 / build 42를 **0.13.2 / build 43**으로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #225 병합) | `9a78678258a056d903925adeab8bc6907aff548f`(파일 트리 `668a1dca0917b0b560154acd8aaeaea3849d7587`, #225 HEAD `e53b74c6c20b26d8c596141614572f8680ef7cbc`와 같음) |
| PR #223 병합(공식 상태 Google AI 표시, #224 포함) | `37173c43b892718b1ee8de43dc6a8f2ae4972567` |
| PR #224 병합(#223 브랜치로) | `aec6cf477541059ca494663a874ee71624a2ad77` |

- Mac에서 마지막으로 native smoke를 통과한 것은 #224 작업의 1회다(105절, 커밋 `c4ee7a2d39d5382457f76bc220238cd29399f4d7`). 그 커밋과 `9a78678`의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐이다.

### 이번 번들에 실리는 변경
106절의 "이번 번들에 실리는 변경"과 같다(공식 상태의 `Google AI` 표시와 상태 상세 대상 문구, 공통 툴팁 길이 처리).

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-30)
main `9a78678`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.13.1 / 42 앱 실행 중(PID 35207). 실행 파일·앱 DLL의 SHA-256이 104절 기록과 같음. LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(22:44:08~22:44:45 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,836 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.13.2**, `CFBundleVersion` **43**, `codesign --verify --deep --strict` 통과(실행 전과 후) |
| 실행 | `open`으로 실행(22:44:51). 프로세스 **1개**(PID 40898). 22:45:31에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `89508e1484da4f5f70e946b7177c1d356a4506087b0eaba68629baffc7371bc8` |
| SHA-256 앱 DLL | `9b71418578b855a00d0c53af518e3a06b3ff7ae8a938b3b9ade4938103bc0984` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.13.1 번들의 사본은 따로 만들지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면)
근거는 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| 상태 패널의 세 번째 카드 제목 | `Google AI`로 시작(뒤에 권고) | 기대와 같음(사용자 확인, 2026-11-30) |
| 한도 박스 이름 | `Gemini`와 `Antigravity` 그대로 | 기대와 같음(사용자 확인, 2026-11-30) |

### 수행하지 않은 검증 (0.13.2 배포)
배포 번들의 native smoke, 값의 직접 대조, 실제 상태 장애 데이터·알림·툴팁·기록 창 화면, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, VoiceOver 실사용, 라이트 모드 실제 화면의 카드 사유 줄, 재부팅 뒤 로그인 자동 실행, 0.13.1로 되돌리기.

## 108. Antigravity 공식 CLI 조회(PR #229)의 Mac 호스트

2026-12-01. 기준은 #229의 브랜치 `codex/quota-sources-p5-antigravity-cli` HEAD `966e45c7903ea90849cf0422cca5d49c71e735f0`이다. 이 PR(Mac 파일·Mac 문서)의 base는 #229의 브랜치다. 버전은 올리지 않았다(0.13.2 / 43 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

공통 원본에서 Antigravity 웹 파서·웹 조회원과 `CreateSources`의 Antigravity 인자 3개가 없어져, 이 PR 전의 `966e45c`에서는 Mac 호스트가 빌드되지 않는 상태였다.

### 동작
- **조회:** 공통 `CliQuotaSource`가 `agy -p /usage --output-format json --print-timeout 20s`를 실행한다. 설정 없이 항상 켜져 있고 30분 고정이며, 로그인 필요가 확인되면 예약을 멈춘다. Mac 호스트는 `CreateSources(client, store, gemini, 켜짐)`만 넘긴다.
- **수동 Refresh:** 버튼과 오른쪽 클릭 메뉴의 Refresh가 Gemini 앱과 Antigravity에 각각 조회를 요청한다(`MacApplication.RequestManualSourceRefresh`).
- **메뉴:** `Gemini 사용량`은 `로그인…`·`끄기`·`로그아웃` 세 항목이다. `Antigravity 사용량 조회` 항목과, Gemini 끄기·로그아웃이 Antigravity 선택·저장 값을 함께 바꾸던 연결을 없앴다.
- **저장값:** `gemini-web.settings`의 `antigravity=` 줄은 읽어 두었다가 그대로 다시 쓴다. 동작에는 쓰지 않는다. 이전 웹 캐시도 지우지 않는다.
- **제거:** `MacAntigravityUsageReader`(웹 리더와 투명 창), `MacScreenCoverage`의 제품용 화면 준비 판정(잠금·디스플레이 잠자기·전체 화면 덮임). 후자의 창 목록 조회는 smoke가 창을 열 디스플레이를 고를 때(39절·74절) 계속 필요해 `MacScreenGuard`로 옮겼다. Gemini 앱 웹 조회·로그인 창은 그대로다.
- **표시:** 첫 조회 전 `한도 조회 대기` 한 줄, 로그인 필요는 공통 안내 한 줄이다. 상세의 리셋 시각은 초 단위의 정확한 값이고 `약`이 붙지 않는다. 행의 남은 시간은 Codex·Claude와 같은 공통 `약 N 후 리셋` 형식이다.

### agy 경로 (이 Mac, 2026-12-01)

| 후보(공통 `MacCliPaths`) | 결과 |
|---|---|
| 터미널 PATH의 `agy` | `~/.local/bin/agy` |
| `~/.local/bin/agy` | 있음(실행 권한 있음) |
| `/opt/homebrew/bin/agy` | 없음 |
| `/usr/local/bin/agy` | 없음 |

실제 위치가 후보에 들어가므로 공통 후보를 더하지 않았다. Finder 실행의 기본 PATH에서도 `~/.local/bin`을 함께 찾는 것은 smoke가 합성 홈 경로로 확인한다.

### 실제 CLI 응답의 구조 확인 (한 번 실행)
`agy -p /usage --output-format json --print-timeout 20s`를 앱 밖에서 한 번 실행했다. 앱과 같은 인자, 닫힌 입력, 빈 임시 작업 폴더, Finder 실행에 가까운 환경 변수를 썼다. 응답은 메모리에서만 검사했고 원문·값은 저장하거나 출력하지 않았다.

| 항목 | 결과 |
|---|---|
| 종료 | 코드 0, 약 6초, 표준 오류 0바이트 |
| 봉투 | `status` SUCCESS, `num_turns` 0, 토큰 항목 모두 0, 명령 `usage` |
| 묶음 | 그룹 2개, 버킷 4개(아래 표의 4개뿐) |
| 공통 파서(`966e45c` 소스의 빌드) | 수락. `antigravity-web:five-hour`(300분)·`antigravity-web:weekly`(10080분) 두 행, 두 행 모두 리셋 시각 있음 |
| 남은 프로세스 | 같은 프로세스 그룹 0, 새로 남은 `agy` 관련 프로세스 0, 작업 폴더에 생긴 파일 0 |

| 버킷 | `Gemini Models` 그룹 | `remaining_fraction` | `reset_time` | `window` |
|---|---|---|---|---|
| `gemini-5h` | 예 | 있음 | 있음 | `5h` |
| `gemini-weekly` | 예 | 있음 | 있음 | `weekly` |
| `3p-5h` | 아니요 | 있음 | 있음 | `5h` |
| `3p-weekly` | 아니요 | 있음 | 있음 | `weekly` |

앱은 `Gemini Models` 그룹의 두 버킷만 쓴다. `agy` 로그인·로그아웃은 하지 않았다.

### 한도 기록의 행 ID
Mac은 한도 주기 기록기와 CSV 내보내기가 없다(`QuotaCycles` 기록은 Windows만). 그래서 "기존 CSV에서 같은 ID로 이어지는지"는 Mac에서 확인할 수 없다. 행 ID `antigravity-web:five-hour`·`antigravity-web:weekly`는 공통 원본에서 그대로이며, Mac에서는 smoke의 합성 응답과 위 실제 응답의 파서 결과로만 확인했다. 이력 연속성은 #229의 Windows 쪽 확인 대상이다.

### native 검사의 변경
- `MacAntigravitySmoke`를 CLI 기준으로 다시 썼다. 합성 대역 스크립트(`agy`라는 이름의 셸 스크립트)와 실제 공통 클라이언트·조회원·모니터, 임시 DB를 쓰며 설치된 `agy`는 실행하지 않는다.
  - 설정 없이 시작 조회, 인자와 빈 입력, 두 행의 공통 ID·정확한 리셋·30분 예약, 상세에 `약` 없는 시각, 호스트 수동 Refresh, 로그인 필요에서 예약 중단과 회복.
  - 조회 동안 새 앱 창 없음, 실행한 명령 4개 모두 종료, 응답하지 않는 명령과 그 자식 프로세스 종료(시간 초과), 명령 없음은 설치 없음.
  - 박스: 네 번째 자리, 대기·값 있음·로그인 필요, Gemini 앱 박스와 서로 영향 없음, 실패 문구가 잘리지 않음, 값만 바뀌면 박스를 다시 만들지 않음.
- `MacGeminiWebSmoke`: 메뉴 세 항목, 저장된 `antigravity=1` 줄 보존, Gemini 로그아웃 뒤 Antigravity CLI 캐시 보존.
- 다른 smoke의 합성 입력은 "꺼진 Antigravity"에서 "첫 조회 전 Antigravity"로 바꿨다.

### 변경 파일
- 수정(앱): `Mac/MacApplication.cs`, `Mac/MacGeminiWebController.cs`, `Mac/MacGeminiWebSettings.cs`, `Mac/MacScreenGuard.cs`
- 수정(smoke): `Mac/MacAntigravitySmoke.cs`, `Mac/MacClaudeAuthSmoke.cs`, `Mac/MacDetailTipSmoke.cs`, `Mac/MacGeminiQuotaOffSmoke.cs`, `Mac/MacGeminiWebSmoke.cs`, `Mac/MacQuotaLayoutKeySmoke.cs`, `Mac/MacQuotaRowImages.cs`, `Mac/MacXaiQuotaSmoke.cs`
- 삭제: `Mac/MacAntigravityUsageReader.cs`, `Mac/MacScreenCoverage.cs`
- 문서: `Mac/README.md`, `MACOS_PORT.md`

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드·smoke는 커밋 `53a5289`의 코드 내용(커밋 직전 작업 트리)에서 했고, 그 뒤의 커밋(이 기록)은 Markdown만 바꾼다.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,814건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 디스플레이에서 창 검사. 팝오버 380×899pt(사용 높이 936pt), 800pt 화면 751pt(한도 영역 192pt / 박스 474pt), 640pt 화면 591pt(340pt / 474pt) |
| 번들 | 0.13.2 / 43, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | Antigravity 값 있음·로그인 필요의 다크 그림 2장: 네 번째 박스의 두 행과 안내 한 줄 |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1** |
| 운영 앱 | 0.13.2 프로세스 유지(같은 PID), 실행 파일·앱 DLL SHA-256 앞 16자리가 107절 값과 같음 |

Mac 앱에는 `--self-test`가 없고 공통 검사는 Shared.Tests가 맡는다.

### 수행하지 않은 검증
- 이 코드의 앱이 실제 `agy`를 실행해 실제 계정 값을 팝오버에 보이는 것(Finder 실행 포함). smoke는 대역 스크립트를 썼고, 실제 응답은 앱 밖에서 구조만 확인했다.
- 실제 CLI의 로그인 필요 출력(합성 문구만 검사), 시간 초과·형식 변경의 실제 발생, 장시간 30분 반복, VoiceOver 실사용.
- Windows 확인, 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #229의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #229를 main에 병합한다(AGENTS 종속 PR 순서).

## 109. 0.14.0 정리 (Antigravity 공식 CLI 조회)

2026-12-01. Mac 0.13.2 / build 43 → **0.14.0 / build 44**. Antigravity 사용량을 공식 `agy` CLI로 읽는 변경(공통 PR #229, Mac 호스트 PR #230)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.14.0, `AssemblyVersion` 0.14.0.0, `FileVersion` 0.14.0.0, `ApplicationVersion` 44(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #229 병합) | `82cbddfee9726245ac2ef21ed6194ae794103f52`(파일 트리 `2bb275bfe1a7711fe7082f0146153b0ce6b5a1c3`, #229 최종 HEAD `1273e48785a2db7aa135b3659d3bdfa3e7e0eb68`와 같음) |
| PR #230 병합(#229 브랜치로) | `1ec87fcec84969af68c8f85b5a7945d879fb0535`(파일 트리는 #230 HEAD `9a416ea09544ece7cd5777d6a619743e86373874`와 같음) |
| 버전 변경 커밋(앱 소스) | `547f6a956455719601266e9660332df533b5c5c6`(브랜치 `claude/mac-0-14-0`, `1273e48`과의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드 4개뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.13.2 배포 소스 `9a78678` 대비)
- Antigravity 박스는 설정 없이 항상 켜지고 `agy /usage`로 30분마다 읽는다. 웹 리더·투명 창·`Antigravity 사용량 조회` 메뉴는 없다. Gemini 앱 웹 조회는 그대로다(108절).
- 리셋 시각은 정확한 값이고 `약`이 붙지 않는다. 행 ID `antigravity-web:five-hour`·`antigravity-web:weekly`는 그대로다.
- 저장된 `antigravity=` 선택값과 이전 웹 조회 저장 값은 지우지 않고 쓰지 않는다. 새 값은 별도 항목에 저장한다.
- 같은 구간의 Windows 2.14.2 버전·문서 변경은 Mac 번들의 동작을 바꾸지 않는다.

### 합친 HEAD 확인 (2026-12-01, `1273e48`, 임시 worktree)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음(클린 빌드) | Shared.Tests **291,814건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` | 종료 코드 0, PASS, SKIP 0 |

### 격리 시험 빌드의 실제 `agy` 실행 (2026-12-01)
임시 사본을 그대로 띄우면 운영 앱과 데이터 폴더·`instance.lock`·번들 ID를 함께 써서 동시에 실행할 수 없다. 사용자의 선택에 따라 `1273e48`의 임시 worktree에서만 번들 ID(`com.hydron75.aiburgerclock.p5test`)와 데이터 폴더(`AIBurgerClock-P5Test`)를 바꾼 시험 빌드를 만들었다(커밋하지 않음, Shared.Tests 291,814건 PASS, 경고 0 / 오류 0). 터미널 환경을 넘기지 않는 `open`으로 실행해 앱의 PATH가 `/usr/bin:/bin:/usr/sbin:/sbin`뿐인 상태였다. 데이터 폴더가 비어 있어 Gemini 앱 조회는 꺼진 상태였고, Codex·Claude·xAI CLI 조회도 함께 실행됐다. 계정 값은 기록하지 않았다.

| 확인 항목 | 결과 | 근거 |
|---|---|---|
| `agy` 찾기 | `~/.local/bin/agy`를 정해진 인자로 실행 | 프로세스 감시 |
| Refresh 뒤 Antigravity 두 행의 실제 값 | 정상 | 사용자 확인. 시험 DB에 두 행(공통 ID, 사용률·리셋 있음)이 있고 Refresh 직후 갱신 |
| 리셋의 `약` | 없음 | 사용자 확인. 저장된 값에 리셋 추정 정밀도 없음 |
| 투명 창 | 없음 | 시작 조회 동안 앱 소유 창 0개. 이후에는 팝오버와 폭 320pt 상세 팁만 보였고, 불투명하지 않은 순간은 여닫는 전환뿐. 사용자 확인 |
| `agy` 잔류 | 없음 | 시작 조회 약 5.5초, Refresh 약 5.7초 뒤 종료, 이후 `agy` 프로세스 0 |

- **미확인:** 시작 때 위 조회와 별도로 `agy` 프로세스 1개가 약 0.5초 실행됐다. 첫 감시는 부모 프로세스와 인자를 기록하지 않아 무엇인지 확인하지 못했고, 부모를 기록한 Refresh 때에는 나타나지 않았다.
- 끝난 뒤 시험 앱을 정상 종료하고 LaunchServices 등록을 해제(등록 수 1)했으며, 시험 데이터 폴더·설정 파일·임시 worktree를 지웠다. 운영 앱(0.13.2)은 같은 PID로 유지됐고 실행 파일·앱 DLL SHA-256 앞 16자리가 107절 값과 같았다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `547f6a9`)
Shared.Tests **291,814건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.14.0 / 44, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.13.2 앱은 건드리지 않았다(같은 PID, 실행 파일·앱 DLL SHA-256 앞 16자리가 107절 값과 같음). native smoke는 지시에 따라 생략했다. 마지막 native smoke는 위 `1273e48`의 실행이며, 그 커밋과 `547f6a9`의 Markdown 밖 차이는 Mac 버전 필드뿐이다.

### 수행하지 않은 검증 (0.14.0)
- 버전 변경 커밋의 native smoke와 실제 `agy` 실행.
- 배포본 그대로(원래 번들 ID·데이터 폴더)의 실행. 기존 `antigravity=` 선택값(smoke)과 이전 웹 조회 저장 값(Shared.Tests)이 보존되는 것은 합성 값으로만 확인했다.
- 30분 자동 재조회(시험 앱 실행 약 3분), 실제 CLI의 로그인 필요 출력, VoiceOver 실사용.
- 배포와 운영 앱 교체, 0.13.2로 되돌리기.

## 110. 0.14.0 배포 (main `ca53a26`)

2026-12-01. 메인 배포 지시에 따라 Claude Code가 Mac 0.13.2 / build 43을 **0.14.0 / build 44**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #232 병합) | `ca53a268a1a2c94bc2b0e3f0f0fdee891d3bdcc3`(파일 트리 `066f52a5fe928ccf912250d02e60a0e4ad0dfb7a`) |
| PR #232 HEAD | `6f663879a66665ba310cb0a877d4906058b5b06c` |
| PR #231 병합(Windows 2.15.0 버전) | `c65991501f4312ee3450a87fe054a4b5b7dfacdb` |

- Mac에서 마지막으로 native smoke를 통과한 것은 `1273e48785a2db7aa135b3659d3bdfa3e7e0eb68`의 실행이다(109절). 그 커밋과 `ca53a26`의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`와 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다.

### 이번 번들에 실리는 변경
109절의 "이번 번들에 실리는 변경"과 같다(Antigravity를 공식 `agy` CLI로 조회).

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-12-01)
main `ca53a26`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다. 시각은 KST다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.13.2 / 43 앱 실행 중(PID 40898). 실행 파일·앱 DLL의 SHA-256이 107절 기록과 같음. LaunchServices 등록 수 1. `agy` CLI 프로세스 0개(Antigravity 데스크톱 앱은 따로 실행 중이었고 건드리지 않음) |
| 빌드 | `bash Mac/build.sh --quit-running`(14:38:35~14:39:13). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,814 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.14.0**, `CFBundleVersion` **44**, `codesign --verify --deep --strict` 통과(실행 전, 실행 후, 15:19) |
| 실행 | `open`으로 실행(14:39:27). 프로세스 **1개**(PID 70975). 15:19에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `95dbfa7c9908e5a167724b36c492760fd1bf9636bfe950c22360090ecd5f976e` |
| SHA-256 앱 DLL | `c95181d8c6f6da0e1b2cb7fbf767a4dabd1394adffae2966a034eb9b88ee1233` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.13.2 번들의 사본은 따로 만들지 않았다.

### 이전 저장값이 남은 상태의 시작
운영 데이터는 읽기 전용으로 항목 이름과 SHA-256만 대조했다(값은 출력·기록하지 않음).

| 항목 | 배포 전 | 배포 뒤(14:40, 15:19) |
|---|---|---|
| `gemini-web.settings`의 `antigravity=` 줄 | 있음 | 파일과 그 줄의 SHA-256 같음(14:40), 파일 SHA-256 같음(15:19) |
| 이전 웹 조회 저장 값 `AccountQuota.v1.AntigravityWeb` | 있음 | 저장 값 SHA-256 같음 |
| 새 저장 값 `AccountQuota.v1.Antigravity` | 없음 | 생성. 행 ID `antigravity-web:five-hour`·`antigravity-web:weekly` |

시작은 정상이었다. 첫 Antigravity 조회가 14:39:34에 성공했고, 같은 시작의 Codex·Claude·xAI 조회도 진단 로그에 성공으로 남았다.

### `agy` 프로세스 관찰
`open` 전에 시작한 관찰 스크립트가 `ps`를 짧은 간격(대기 0.05~0.15초)으로 읽어 PID·부모·인자·작업 폴더를 기록했다(14:39:23~15:19:24). 인자의 토큰류는 가리도록 했고, `agy` 인자에는 가릴 값이 없었다. 아래는 앱에서 이어진 프로세스만 적었다(그 밖의 일치는 Claude Code의 확인 명령 셸이었다). 시간은 감시에 보인 길이다.

| 조회 | 시작 | 앱의 자식 `agy -p /usage --output-format json --print-timeout 20s` | 그 자식 `agy --bg-updater …` |
|---|---|---|---|
| 1 (앱 시작) | 14:39:28 | PID 70995, 약 5.6초 | PID 71015, 약 0.4초 |
| 2 (수동 Refresh) | 14:46:45 | PID 74616, 약 5.7초 | 관찰 안 됨 |
| 3 (자동 재조회) | 15:16:50 | PID 85457, 약 5.9초 | PID 85461, 약 0.2초 |

- **정체:** 짧게 나타나는 프로세스는 `~/.local/bin/agy --bg-updater --app_data_dir=antigravity-cli --gemini_dir=.gemini`다. 부모는 앱이 띄운 `agy -p /usage …`이고 그 부모는 앱(PID 70975)이다. 작업 폴더는 앱의 `~/Library/Application Support/AIBurgerClock/quota-cli`다. 인자에 계정 값·토큰은 없다. 부모가 `agy -p` 프로세스이고 앱 코드에는 이 인자가 없으므로, 앱이 아니라 `agy` CLI가 띄운 것이다.
- 109절에서 확인하지 못한 약 0.5초 프로세스도 이것으로 판단한다. 당시에는 부모와 인자를 기록하지 않았으므로 직접 대조한 것은 아니다.
- 이름으로는 CLI의 백그라운드 업데이터다. 실제로 무엇을 하는지는 확인하지 않았다. 관찰 동안 `~/.local/bin/agy`의 크기와 수정 시각은 바뀌지 않았다.
- 세 번 중 두 번 나타났다. 나타나는 조건은 확인하지 않았다.
- 앱은 Claude CLI에는 `DISABLE_AUTOUPDATER`, `grok`에는 `--no-auto-update`를 주지만 `agy`에는 업데이트 관련 옵션을 주지 않는다(`AccountQuotaClient.CreateStartInfo`). `agy`에서 끄는 방법이 있는지는 확인하지 않았다.

### 잔류와 30분 자동 재조회
- 세 번의 조회 모두 `agy` 프로세스가 끝났고, 15:19의 확인에서 `agy` CLI 프로세스는 **0개**였다.
- 14:46:45의 조회에서는 Codex·Claude·`grok`이 같은 순간에 시작했고 `claude auth status`가 함께 실행됐다. 예약 시각 밖에서 Antigravity를 읽는 앱 코드 경로는 수동 Refresh(버튼·메뉴)뿐이고 절전 복귀·네트워크 복구는 읽지 않으므로 수동 Refresh로 판단한다. Claude Code가 누른 것은 아니며 누른 동작을 직접 확인하지는 않았다.
- 15:16:50.920의 조회는 앞 조회의 `agy`가 끝난 14:46:50.912에서 **30분 0.008초** 뒤에 시작했고, 15:16:56에 성공해 저장 값이 갱신됐다. 이때 Codex·Claude 조회는 함께 시작하지 않았다. **30분 자동 재조회를 확인했다.** 수동 Refresh로 예약이 다시 잡혔으므로 첫 조회의 30분 뒤(15:09)에는 조회가 없었다.

### 사용자 확인 항목 (팝오버의 실제 화면)
근거는 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| Antigravity 박스의 행 | 5시간·주간 두 행 | 기대와 같음(사용자 확인, 2026-12-01) |
| 리셋 문구 | `약` 없음 | 기대와 같음(사용자 확인, 2026-12-01) |

### 수행하지 않은 검증 (0.14.0 배포)
배포 번들의 native smoke, 창 목록 확인(투명 창), 값의 직접 대조, `agy` 업데이터가 실행 파일을 바꾸는 경우·나타나는 조건·끄는 방법, 두 번째 이후의 자동 재조회, 실제 CLI의 로그인 필요 출력·로그아웃·만료 상태, 절전 복귀·네트워크 복구 뒤 동작, VoiceOver 실사용, 재부팅 뒤 로그인 자동 실행, 0.13.2로 되돌리기.

## 111. Google AI 카드의 AI Studio 공식 상태(PR #236)의 Mac 호스트

2026-12-01. 공통 원본의 `AiStudioStatusPage`(읽기 스크립트·판정·합치기)와 `StatusMonitor`(15분 주기·60초 한도)는 PR #236으로 main에 있다. Mac은 `IAiStudioStatusReader`를 구현해 넘기고 상세 팁에 AI Studio 링크를 붙인다. 버전은 바꾸지 않고 배포하지 않는다. 공통 원본과 Windows 파일은 바꾸지 않는다.

| 항목 | 값 |
|---|---|
| 기준 main(PR #236 병합) | `1291e983c1e0a00a31110c5bf275330b6dcad5d0` |
| 앱 소스 커밋 | `512495ad9917e58e13567b7cc88a471e44985cfb`(브랜치 `claude/mac-ai-studio-status-p6`. 뒤의 커밋은 문서만 바꿈) |

### 바뀐 파일
| 파일 | 내용 |
|---|---|
| `Mac/MacAiStudioStatusReader.cs`(신규) | 조회마다 비영속 데이터 저장소의 WKWebView(1000×800) 하나. 화면에 올리지 않는 창, 새 창·미디어 권한 거부, 자동 재생 차단. 고정 URL만 허용(프레임 포함), `Accept-Language: en-US`, 300ms 간격 읽기, 취소 즉시 중단, 결과를 돌려주기 전에 해제 |
| `Mac/MacApplication.cs` | `StatusMonitor`에 `aiStudioReader` 전달, 종료 때 진행 중 조회의 해제를 최대 5초 대기, 링크가 부르는 `OpenAiStudioPage`, smoke 연결 |
| `Mac/MacDetailTip.cs` | 상세 팁의 링크 한 개(본문의 같은 주소 줄은 생략). 링크가 있거나 스크롤하는 팁만 마우스를 받음. 링크 팁은 카드 가장자리에 붙여 엶 |
| `Mac/MacStatusPanel.cs` | AI Studio를 보여 주는 동안 Google AI 카드의 팁에만 링크. 카드 클릭은 그대로 Workspace 페이지 |
| `Mac/Program.cs` | `--check-ai-studio`: 상태 항목·창·DB·`instance.lock` 없이 실제 페이지 1회 읽기 |
| `Mac/MacAiStudioSmoke.cs`(신규), `Mac/MacQuotaLayoutKeySmoke.cs` | native smoke(합성 페이지·합성 판정)와 `--check-ai-studio` 본문, 패널 생성 인수 |

- 읽지 않는 것: 쿠키·토큰·키·저장소 값, 내부 RPC. Referer는 지정하지 않고 Google 로그인과 Gemini 웹 프로필(`MacGeminiWebKit.DataStoreId`)을 쓰지 않는다.
- Windows와 다른 점: Windows는 InPrivate WebView2의 언어 설정, Mac은 비영속 저장소와 `Accept-Language` 헤더다. 스크롤이 없는 Windows 팝업은 링크 밖에서 마우스를 통과시키지만 Mac의 링크 팁은 팁 전체가 마우스를 받는다. 그래서 팁이 열린 동안 그 아래의 카드·박스는 호버되지 않으며, 커서를 팁과 카드 밖으로 옮기면 닫힌다.

### 실제 페이지 확인 (`--check-ai-studio`, 임시 worktree 빌드)
운영 0.14.0이 실행 중인 상태에서 실행했다. 확인 모드는 데이터 폴더를 열지 않으므로 `instance.lock` 충돌이 없다. 프로세스는 확인 중인 PID의 launchd 도메인과 `ps`를 밖에서 읽어 보았다.

| 조회 | 읽기 | `lang` | 사건 로그 / 날짜 읽기 | 판정 |
|---|---|---|---|---|
| 1 (`Accept-Language` 지정 전, 커밋 전 소스) | 성공, 1.55초 | `ko` | 94 / 94 | Unknown(페이지 문구 또는 구조 미확인) |
| 2 (`Accept-Language: en-US`) | 성공, 2.23초 | `en-US` | 94 / 94 | **정상**, 진행 중 사건 없음 |
| 3 (확인 모드의 대기만 200초로 늘린 임시 수정, 커밋 안 함) | 성공, 3.87초 | `en-US` | 94 / 94 | **정상** |

- 세 번 모두 선택 등급 `All Tiers`, 배너 `All Systems Operational`, 세 서비스의 Today 칸은 상태 문구 없음, 거부한 탐색 0건, 조회 중 보인 창 0개, 앱 활성화 없음, 해제 뒤 남은 읽기 0.
- 조회마다 WebContent 2개, Networking 1개, GPU 1개의 WebKit 프로세스가 생겼다. **WebContent와 Networking은 해제 1초 뒤 확인에서 이미 없었다.** GPU는 해제 18초(조회 1·2)와 30초(조회 3) 뒤에는 남아 있었고, 조회 3의 60·120·195초 뒤에는 없었다(그때 확인 프로세스는 계속 실행 중). 세 번 모두 프로세스 종료 뒤 남은 WebKit 프로세스는 없었다.

### 검증 (임시 worktree, 저장소 경로 아님, 앱 소스 커밋 `512495a`)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,865건 PASS**, 경고 0 / 오류 0 |
| 번들 | 0.14.0 / 44(버전 변경 없음), `codesign --verify --deep --strict` 통과 |
| native `--smoke-test` | 종료 코드 0, PASS, SKIP 0 |
| 도구 | Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |

smoke가 새로 확인하는 것(합성 데이터):
- 고정 주소로 넣은 합성 페이지를 실제 WKWebView로 읽기, 렌더링 전 다른 주소로의 이동과 프레임 거부, 준비되지 않는 페이지의 취소, 이미 취소된 요청과 다른 주소의 거절, 매번 해제, 보이는 창 없음.
- 공용 `StatusMonitor`가 리더 결과를 Google AI 상태에 합치는 것, 두 상태 줄, Google AI 카드에만 링크, 팁 폭 320pt와 스크롤 시 링크 유지, 카드에 붙어 열리는 위치, 링크에 보낸 클릭 → 페이지 요청 1회·팁 닫힘·팝오버 유지(브라우저는 열지 않음).

smoke는 이 작업에서 두 번 실행했다(커밋 전 1회, 커밋 `512495a` 1회. 사이의 변경은 `MacApplication.cs`의 필드 위치·주석). 두 번 모두 종료 코드 0, SKIP 0이었다. 합성 판정의 링크 팁 렌더(라이트·다크)는 눈으로 확인했다.

### 수행하지 않은 검증 (111)
실제 마우스로 카드에서 링크 팁으로 옮겨 누르기와 기본 브라우저 열기, 실제 앱의 15분 주기 재조회와 상태 변화 알림, 조회 중 앱 종료, 실제 장애·완화 화면, 영어가 아닌 다른 시스템 언어, 절전·네트워크 끊김 중의 조회, VoiceOver 실사용, 배포.

## 112. 0.15.0 정리 (AI Studio 공식 상태, `agy` 자동 업데이트 끄기)

2026-12-01. Mac 0.14.0 / build 44 → **0.15.0 / build 45**. Google AI 카드의 AI Studio 공식 상태(공통 PR #236, Mac 호스트 PR #237)와 앱의 `agy` 조회에서 자동 업데이트를 끄는 변경(공통 PR #235)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 이 PR 병합 뒤에 진행한다.

### 버전 필드
`Version` 0.15.0, `AssemblyVersion` 0.15.0.0, `FileVersion` 0.15.0.0, `ApplicationVersion` 45(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #237 병합) | `54c9e9bfef989364571b374e5b327bb101758ab2`(파일 트리 `fcc3986b28fcd50670a65664cd42c048f64b84c5`, #237 HEAD `208f6a8f9e6731deb99e030315737f3b8eb7cd80`과 같음) |
| 버전 변경 커밋(앱 소스) | `04a7c91196a77671a07fc505f55a01d5f841ed71`(브랜치 `claude/mac-0-15-0`, `512495a`와의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드 4개뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.14.0 배포 소스 `ca53a26` 대비)
- Google AI 카드가 Workspace 상태와 AI Studio 공식 상태를 합쳐 판정한다. 앱 시작 때와 15분마다 공개 상태 페이지를 보이지 않는 WKWebView로 읽는다. 상세에 두 줄과 AI Studio 링크가 생긴다(111절).
- 앱이 실행하는 `agy` 조회에 `AGY_CLI_DISABLE_AUTO_UPDATE=true`를 지정한다(PR #235). 110절에서 본 `agy --bg-updater` 자식이 없어지는지는 배포 뒤에 확인한다.
- 같은 구간에서 Mac 번들에 컴파일되는 원본을 바꾼 것은 위 변경뿐이다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `04a7c91`)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,865건 PASS**, 경고 0 / 오류 0 |
| 번들 | 0.15.0 / 45, `codesign --verify --deep --strict` 통과 |
| native `--smoke-test`(1회) | 종료 코드 0, PASS, SKIP 0, 약 22초 |
| 도구 | Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |

- smoke 때 상태 항목이 있는 화면은 전체 화면의 다른 앱이 덮고 있어, 검사 코드의 화면 보호에 따라 팝오버와 통계 창은 다른 화면의 검사 전용 창 위치에 열렸다.
- 끝난 뒤 임시 사본의 LaunchServices 등록을 해제(등록 수 1)하고 worktree를 지웠다. 실행 중인 0.14.0 앱은 건드리지 않았다(같은 PID, 실행 파일·앱 DLL SHA-256 앞 16자리가 110절 값과 같음).

### 수행하지 않은 검증 (0.15.0)
버전 변경 커밋의 실제 실행과 실제 페이지 읽기, 111절의 미확인 항목, 배포와 운영 앱 교체, 0.14.0으로 되돌리기.

## 113. 0.15.0 배포 (main `813b1dd`)

2026-12-01. 메인 배포 지시에 따라 Claude Code가 Mac 0.14.0 / build 44를 **0.15.0 / build 45**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 읽어 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #239 병합) | `813b1dd61cb6612619be0ae43d5252b3e0611bd7`(파일 트리 `94cc09e234dd752ecaa611a1711cb0bdd985aed5`) |
| PR #239 HEAD | `f444d0f04e4a16891a3be3cb0aa2d0e49e4268b4` |
| PR #238 병합(Windows 2.16.0 버전) | `b0241b5a9b9fc8e25a246dab207c2b9d998c008a` |

- 112절의 검사 커밋 `04a7c91`과 `813b1dd`의 Markdown 밖 차이는 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다. native smoke는 112절의 실행(`04a7c91`)이 마지막이다.
- 이번 번들에 실리는 변경은 112절과 같다.

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.14.0 / 44 앱 실행 중(PID 70975). 실행 파일·앱 DLL의 SHA-256이 110절 기록과 같음. LaunchServices 등록 수 1. `agy` CLI 프로세스 0개(Antigravity 데스크톱 앱은 따로 실행 중이었고 건드리지 않음) |
| 되돌리기 준비 | 0.14.0 번들을 압축해 세션 임시 폴더에 둠(SHA-256 `ada630ee6b461d6fe90788a83d37a81275940e57645105d85d54aee262d70722`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(19:28:52~19:29:30). 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,865 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.15.0**, `CFBundleVersion` **45**, `codesign --verify --deep --strict` 통과(실행 전, 20:36, 20:54) |
| 실행 | 터미널 환경을 넘기지 않는 `env -i /usr/bin/open`(19:29:42). 프로세스 **1개**(PID 96833). 20:36과 20:54에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `7d680bdf5b764cef32cfa36d0d67a0ea02892cdaf3c3ac6dd2d2dab39ad49398` |
| SHA-256 앱 DLL | `4d78173214c0f989983bec0dff71d6e0d4645896e11cfe12cb8726d98590b01e`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### 확인 방법
`open` 전에 시작한 감시 스크립트(커밋하지 않음)가 약 20ms 간격으로 앱의 자손 프로세스, 앱이 책임 프로세스인 WebKit 서비스, 모든 `agy`를 기록했다. `agy`는 인자를 기록하고, 환경 변수 가운데서는 `AGY_CLI_DISABLE_AUTO_UPDATE`의 값만 꺼내 기록했다. 별도 감시가 0.2초 간격으로 앱 소유 창(크기·표시 여부), 앱의 활성화 정책, 앱과 기본 브라우저가 앞에 있는지를 기록했다(제목·내용은 읽지 않음). 배포 전에 모의 프로세스로 약 0.1초 사는 자식과 그 인자가 잡히는 것을 확인했다. 감시 구간은 19:29:38~20:35:38이며, 그 뒤 20:37:03~20:54:00를 더 보았다.

### 1) Google AI 카드의 두 줄과 15분 예약 조회
| 확인 | 결과 | 근거 |
|---|---|---|
| 상세의 `Gemini 앱`·`Gemini API·AI Studio` 두 줄과 확인 시각 | 정상 | 사용자 확인 |
| Refresh 없이 다음 예약 조회 뒤 확인 시각 갱신 | 정상 | 사용자 확인(19:45경). 시작 조회 뒤 그때까지 `agy` 실행이 없어 Refresh는 없었던 것으로 판단 |
| 15분 주기 | AI Studio 읽기 창(1000×832)이 19:29:43, 19:44:43, 19:59:43, 20:14:43, 20:29:43, 20:44:43에 열림. 여섯 번 모두 1.5~3.0초 뒤 닫힘 | 창 감시 |
| 수동 Refresh(20:21:34) | AI Studio 읽기 없음, 주기 그대로 | 창 감시 |

### 2) 상세 팁의 AI Studio 링크
실제 마우스로 카드에서 상세 팁으로 옮겨 `AI Studio 공식 상태 페이지 열기`를 누르면 기본 브라우저(Safari)에 공식 페이지가 열렸다(**사용자 확인**, 19:45경).

### 3) `agy`의 자동 업데이터
| 조회 | 시작 | 앱의 자식 `agy -p /usage --output-format json --print-timeout 20s` | `--bg-updater` | `agy` 아래의 다른 자손 |
|---|---|---|---|---|
| 1 (앱 시작) | 19:29:43 | 약 4.4초, 변수 `true` | 없음 | `security` 2회, 부모와 같은 인자의 `agy` 사본 1개(0.1초 미만) |
| 2 (30분 자동) | 19:59:47 | 약 5.1초, 변수 `true` | 없음 | `security` 2회 |
| 3 (수동 Refresh) | 20:21:34 | 약 4.7초, 변수 `true` | 없음 | `security` 4회, 0.1초 미만의 `agy` 자식 1개(인자를 읽기 전에 끝남) |
| 4 (30분 자동) | 20:51:38 | 약 4.7초, 변수 `true` | 없음 | `security` 2회 |

- **네 번의 조회에서 `--bg-updater`는 관찰되지 않았다.** 0.14.0에서는 세 번 중 두 번 약 0.2~0.4초 나타났다(110절).
- 조회 3의 0.1초 미만 자식은 무엇인지 확인하지 못했다. 조회 1의 사본은 부모와 같은 인자였으므로 다른 프로그램을 실행하기 전의 복제로 보이지만, 확인한 것은 아니다.
- 조회가 끝난 뒤 `agy` CLI 프로세스는 0개였다.
- 수동 Refresh는 감시의 기록(Codex·Claude·`grok`·Gemini 웹이 같은 순간에 시작, 직전에 팝오버 열림)으로 판단했다.
- 배포 전 확인에서 `~/.local/bin/agy`의 수정 시각은 2026-12-01 17:24:57(0.14.0 운영 중)이었다. 무엇이 바꿨는지는 확인하지 않았다. 감시가 끝난 뒤에도 크기와 수정 시각은 그대로였다.

### 4) 숨은 조회의 창·Dock·포커스·잔류
| 확인 | 결과 |
|---|---|
| 숨은 읽기 창(AI Studio 1000×832, Gemini 웹 1100×832) | 화면에 표시된 기록 없음 |
| Dock | 활성화 정책이 Dock에 나타나는 값으로 바뀐 기록 없음(보조 앱 값. 조회 실패 표본 2개 제외) |
| 포커스 | 앱이 앞에 온 8회는 모두 팝오버를 여는 시점. AI Studio 읽기 여섯 구간에서는 앱이 앞으로 오지 않았고 기본 브라우저의 앞 여부도 바뀌지 않음 |
| WebContent·Networking | 28개 모두 종료. 각 읽기 시작 뒤 약 5초 안에 끝남. 두 감시의 끝에 남은 WebKit 프로세스 없음 |
| GPU 보조 프로세스 | 8개 모두 마지막 WebContent·Networking이 끝난 약 58~60초 뒤 종료(잔류 아님) |

### 5) Antigravity 두 행, 30분 조회, 다른 카드
| 확인 | 결과 | 근거 |
|---|---|---|
| Antigravity 두 행과 다른 카드·박스 | 평소와 같음 | 사용자 확인(19:45경) |
| 저장 행 | `antigravity-web:five-hour`·`antigravity-web:weekly`, 리셋 추정 정밀도 없음 | DB 읽기 전용(항목 이름만) |
| 30분 자동 조회 | 시작 조회가 끝난 30분 0.02초 뒤(19:59:47) 실행. 같은 때 xAI·Gemini 웹도 조회. Refresh 조회가 끝난 30분 0.05초 뒤(20:51:38)의 자동 조회는 성공해 저장 값의 성공 시각이 20:51:43으로 갱신. 19:59 조회의 성공 여부는 저장 값이 뒤에 덮여 직접 확인하지 않음 | 프로세스·창 감시, 진단 로그 |
| Codex·Claude·xAI | 시작과 Refresh의 조회 성공 | 진단 로그 |
| 공식 상태 | 네 Provider의 확인 시각이 시작 뒤에도 갱신(19:30과 20:36에 읽어 비교) | DB 읽기 전용 |
| 이전 저장 값 | `gemini-web.settings`의 SHA-256과 이전 웹 조회 저장 값의 성공 시각이 배포 전과 같음 | 읽기 전용 대조 |

감시 구간에 절전 기록은 없었다.

### 수행하지 않은 검증 (0.15.0 배포)
배포 번들의 native smoke, 팝오버 화면과 값의 직접 대조(Claude Code는 팝오버를 열지 않음), 카드 판정과 공식 페이지 내용의 대조, 실제 장애·완화 화면과 상태 변화 알림, 조회 중 앱 종료, 절전·네트워크 끊김 중의 조회, `agy` 업데이트 대상이 있을 때의 동작, VoiceOver 실사용, 재부팅 뒤 로그인 자동 실행, 0.14.0으로 되돌리기.

## 114. 0.15.1 정리 (xAI 해결 사건의 추적 해제)

2026-12-04. Mac 0.15.0 / build 45 → **0.15.1 / build 46**. 공통 원본의 xAI 판정 수정(PR #250)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 사용자 승인 뒤 별도 지시로 한다.

### 버전 필드
`Version` 0.15.1, `AssemblyVersion` 0.15.1.0, `FileVersion` 0.15.1.0, `ApplicationVersion` 46(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #250 병합) | `1ad5337816ae494ef866fe9b4c31f0a2dbc2533e` |
| PR #250 HEAD | `b873ac8abf2c1ac22395badfb0944e290ab5a7ca` |
| 버전 변경 커밋(앱 소스) | `eb16e2ba5fe19f54e7b86643393194e470b5c14f`(브랜치 `claude/mac-0-15-1`. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.15.0 배포 소스 `813b1dd` 대비)
- `XaiStatusFeed.cs`(PR #250): 같은 공개 ID의 사건이 명시적으로 해결되면, 새 제품 경로·구성 요소로 와도 미해결 추적을 해제한다. RSS는 공식 HTTPS 링크의 경로 ID가 guid와 일치할 때, JSON은 필드 검증을 통과할 때만 적용한다. ID 불일치·신뢰할 수 없는 링크는 해제하지 않고, 알려진 제외 제품(Imagine 등)만 있는 JSON 사건은 기존대로 건너뛴다. 진행 중 사건의 서비스 매핑과 필수 구성 요소 규칙은 그대로다.
- 같은 구간에서 Mac 번들에 컴파일되는 원본을 바꾼 것은 위 파일뿐이다. 나머지는 Windows 전용 파일(`Program.cs`, `WindowsRunningInstance*.cs`, `tools/`, `test-windows.ps1` 등)과 문서, 공통 검사(`XaiStatusTests.cs`)다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `eb16e2b`)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,883건 PASS**(xAI RSS·네이티브 JSON 647건 포함), 경고 0 / 오류 0 |
| 번들 | 0.15.1 / 46, `codesign --verify --deep --strict` 통과 |
| native `--smoke-test`(1회) | 종료 코드 0, PASS, SKIP 0, 약 21초 |
| 도구 | Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |

- 끝난 뒤 임시 사본의 LaunchServices 등록을 해제(2 → 1)하고 worktree를 지웠다. 실행 중인 0.15.0 앱은 건드리지 않았다(실행 파일·앱 DLL SHA-256 앞 16자리가 113절 값과 같음).

### 수행하지 않은 검증 (0.15.1)
실제 xAI 사건에서의 추적 해제, 버전 변경 커밋의 실제 실행, 배포와 운영 앱 교체, 0.15.0으로 되돌리기.

## 115. 0.15.1 배포 (main `df3d68b`)

2026-12-04. 메인 배포 지시(다른 Claude Code 세션이 전달, 사용자가 이 세션에서 진행을 확인)에 따라 Claude Code가 Mac 0.15.0 / build 45를 **0.15.1 / build 46**으로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `df3d68bc35dde25f5fa4e5b36aeaee7e8c74b135`(파일 트리 `99f66ae945077ae8c920af7eee6c253664384619`, PR #252 Windows 2.16.2 버전 병합) |
| PR #251 병합 | `c63967ec492d8368e80ba549742a1af5153c9ec1`(HEAD `18e51a25c3b34847f413437470dbca1d99eb198f`) |

- `c63967e`와 `df3d68b`의 차이는 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다. 114절의 검사 커밋 `eb16e2b`와의 Markdown 밖 차이도 같은 Windows 버전 필드뿐이며, native smoke는 114절의 실행이 마지막이다.
- 이번 번들에 실리는 변경은 114절과 같다(`XaiStatusFeed.cs`, PR #250).

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.0 / 45 앱 실행 중(PID 1256). 실행 파일·앱 DLL의 SHA-256이 113절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.0 번들을 압축해 세션 임시 폴더에 둠(SHA-256 `f73dffd1506374b532eb256548d7318a7608d353b901ad092169de9773fbd719`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(19:29:25~19:30:05). 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,883 PASS(xAI 647건 포함), 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.15.1**, `CFBundleVersion` **46**, `codesign --verify --deep --strict` 통과 |
| 실행 | `env -i /usr/bin/open`(19:30:10). 프로세스 **1개**(PID 58511), 25초 뒤 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `1327a111ccfa79b8f2231340be5ab12d1806a242938d346d0f8e98462c0c4e66` |
| SHA-256 앱 DLL | `ef8a6254ab95be43ea7c969eadb8eb4661f503484f2fb203824a7fe3849fc924`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### xAI 확인 (DB 읽기 전용)
| 항목 | 배포 전(0.15.0, 19:29) | 배포 뒤 첫 조회(19:30:11) |
|---|---|---|
| xAI 공식 상태 캐시 | 정상, 권고 GO | 정상, 권고 GO |
| `XaiPendingIncidents.v2`의 `PendingIds` | 0개 | 0개(`Missing` 0개, 확인 시각이 첫 조회 시각으로 갱신) |

- 배포 전에 이미 미해결 추적이 비어 있었으므로, 이번 배포에서 PR #250의 해제 동작이 실제 사건에 적용되는 것은 확인하지 못했다.
- 같은 첫 조회에서 OpenAI·Claude·Google AI도 정상(GO)으로 갱신됐다.

### 수행하지 않은 검증 (0.15.1 배포)
배포 번들의 native smoke, 팝오버 화면의 사용자 확인, 실제 xAI 사건에서의 추적 해제, 15분·30분 주기 재조회의 장시간 관찰, 0.15.0으로 되돌리기.

## 116. 0.15.2 배포 (main `741257c`)

2026-12-06. 메인 배포 지시(다른 Claude Code 세션이 전달, 사용자가 이 세션에서 "smoke 후 배포"를 선택)에 따라 Claude Code가 Mac 0.15.1 / build 46을 **0.15.2 / build 47**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `741257cbb7183db805ffa6a870ed4bb8edb0744f`(파일 트리 `89aedd0865a8db1ceed657cfc688f334320162f0`, PR #262 Windows 2.16.3·Mac 0.15.2 버전 병합, HEAD `41e4994b75282f02357d0e8de7728db0ba51dea5`) |
| PR #259 병합 | `24fda77ae57132fec2abdd41a40f12667c69cb1d`(HEAD `54ed529a3a7b300a21789a4c24109e2d2674b951`) |

- `24fda77`와 `741257c`의 차이는 Windows·Mac csproj의 버전 필드와 `Mac/README.md`뿐이다.
- 이번 번들에 실리는 기능 변경은 PR #259(Antigravity 한도의 조기 초기화·회복 알림 판정 포함, 상세의 최근 조기 초기화 표시)다.

### 임시 사본 확인 (배포 전)
| 항목 | 결과 |
|---|---|
| 위치 | 세션 임시 폴더의 `git worktree`(커밋 `741257c`), 옵션 없는 `bash Mac/build.sh` |
| 빌드 | 종료 코드 0. Shared.Tests 292,159 PASS(Antigravity CLI 36건 포함), 경고 0 / 오류 0 |
| 번들 | 0.15.2 / 47, `codesign --verify --deep --strict` 통과 |
| native smoke | 1회(08:25:53~08:26:15, 전체 화면 앱 없는 보조 디스플레이). 종료 코드 0, PASS 1줄, SKIP·FAIL 없음 |
| 정리 | 사본 앱 `lsregister -u` 뒤 등록 수 1, worktree 삭제 |

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.1 / 46 앱 실행 중(PID 58511). 실행 파일·앱 DLL의 SHA-256이 115절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.1 번들을 압축해 세션 임시 폴더에 둠(`unzip -t` 통과, SHA-256 `63097f205d7565425c5b136515fe0eb7a861f0081c340b5b7d0905485597e74a`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(08:27:20 시작). 종료 요청 뒤 앱 종료 확인. Shared.Tests 292,159 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.15.2**, `CFBundleVersion` **47**, `codesign --verify --deep --strict` 통과 |
| 실행 | `env -i /usr/bin/open`(08:28:04). 프로세스 **1개**(PID 70290). 5초 시점에 짧게 사는 자식 프로세스 1개가 보였고 곧 종료됨(종류는 확인 전에 끝남), 30초 이상 뒤 자식 0. 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `d319000c0ea0f938f90326003422ef942980b0e311231b2231d217e64375588e` |
| SHA-256 앱 DLL | `a6238f0faed10ee7ba28f84e3c3ac53d5f8629ef2c1131c34e22e4a53a7f8d9f`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### Antigravity 판정 기록 확인
| 항목 | 배포 전(0.15.1) | 배포 뒤 |
|---|---|---|
| `quota-early-reset-decisions-v2.jsonl`의 Antigravity 줄 | 0개 | 1개(실행 약 35초 뒤 첫 조회, `Succeeded` 참) |

- 줄이 생겼는지만 확인했고 값은 기록하지 않았다. 알림 설정 값은 바꾸지 않았다.

### 수행하지 않은 검증 (0.15.2 배포)
배포 번들의 native smoke(임시 사본에서 1회만 실행), 팝오버 Antigravity 상세 화면의 사용자 확인, 실제 Antigravity 조기 초기화·회복 알림 발생, 장시간 주기 조회 관찰, 0.15.1로 되돌리기.
