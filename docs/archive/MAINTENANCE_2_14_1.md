# Windows 2.14.1 배포 기록

## 변경 범위

- #216·#218에서 Windows와 Mac 한도 박스와 상세의 화면 순서를 ChatGPT(Codex) → Claude → Gemini → Antigravity → xAI로 바꿨습니다. v3의 `providers` 순서는 Codex → Claude → Gemini → Xai → Antigravity로 유지합니다. [송신 계약](../../WINDOWS_QUOTA_EXPORT.md#p4-계약--schemaversion-3)
- Windows의 유휴 상세 팝업 Esc 검사는 해당 한도 뷰의 메시지 필터에 직접 전달하도록 범위를 좁혔습니다. 열린 팝업을 닫고 표시 대기를 취소하는 검사는 기존 전체 메시지 경로로 진행합니다.
- 사이트 v21은 #216 병합 커밋 `59a18be`를 하단에 표시하고 같은 화면 순서를 적용했습니다. v2·v3 수신 검증과 송신 순서는 유지합니다.
- 기존 `AccountQuotaModels.cs`와 `QuotaPanelModel.cs`는 화면 순서를, `WindowsQuotaExportSnapshot.cs`는 송신 순서를 정합니다. `QuotaToolTipUiChecks.cs`에 Esc 검사 보정을 반영했고 Windows·Mac smoke의 화면 순서 기대값을 맞췄습니다. #220은 `AiBurgerClock.csproj`의 버전 필드 세 개를 올렸습니다. 이 문서 PR의 신규 파일은 이 배포 기록입니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK와 Windows 빌드·Portable publish | `10.0.404`, 둘 다 `-warnaserror` 통과, 빌드 경고 0·오류 0 |
| 단일 EXE `--self-test` | 293,149건 통과, 종료 코드 0 |
| 고정 after 슬롯 합성 `--smoke-test` | 첫 실행 1,229건 전체 통과, 종료 코드 0, PNG 76장. Esc 닫기·표시 대기 취소·유휴 키 전달과 마지막 xAI 박스까지 스크롤을 확인 |
| 사이트 v21 | 합성 검사 103건 통과. 360·430px에서 v2·v3 모두 다섯 박스가 잘리지 않음 |

2.14.0 후보의 Esc 검사 1회 실패는 원인 미확정입니다. 기존 유휴 판정은 UI 스레드 전체의 필터를 호출했고, 당시 키를 처리한 필터는 로그로 특정할 수 없었습니다. 유휴 검사 범위를 좁힌 뒤 #216 병합 HEAD 검증과 2.14.1 후보의 첫 smoke에서 재발하지 않았습니다. [2.14.0의 두 실행 기록](MAINTENANCE_2_14_0.md#빌드와-검사) · [#216 조사 및 검증](https://github.com/hydron75/ai-burger-clock/pull/216)

빌드·게시·self-test 로그는 `artifacts/release-2.14.1-preparation-20261130/`에 있습니다. 고정 after smoke 요약은 후보 작업트리의 `artifacts/r2141/windows-tests/after/20261130-214142-815-0452b0/summary.json`에 있습니다.

## 외부 배포와 사용자 확인

- **2026-11-30 KST 사용자 확인.** Codex 밖 PowerShell의 배포 결과는 `Succeeded=true`였고, 운영 한도 화면에서 ChatGPT → Claude → Gemini → Antigravity → xAI 순서를 확인했습니다.
- **실행 전 검증.** 영수증의 `.run/verified-before-launch.json`에서 `Receipt`, `Preflight`, `Backup`, `Replace`, `Inspect` 모두 `Passed`였습니다. DB 경로와 WAL/SHM 부재, 백업 해시, 알림 등록·자동 시작 대상 불변과 알림 해제 dry-run이 이 단계에 포함됩니다.
- **사이트 v21.** 배포 후 Windows 2.14.0에서 새 v3 송신이 저장됐습니다. 운영 사이트의 기준 커밋, 네 번째 Antigravity·다섯 번째 xAI와 기존 Antigravity 행 표시는 사용자 확인입니다.

## Git 기준점과 백업

| 항목 | 전체 커밋 |
|---|---|
| 화면 순서 PR 작업 시작점 | `e7328189cb0b0de317f9be6bd6812efe862e0ce8` |
| #216 최종 검증 HEAD 및 #218 병합 | `944a4b51cad5e4e2c51b0de1464f668b5d3dd39b` |
| #216 main 병합 및 사이트 v21 기준 | `59a18be55d116c6a655b0006af38055876517493` |
| #220 Windows 버전 변경 | `8ff3ee50c3c902a2611f4d6314b99e57b52e2bfd` |
| #220 main 병합 및 최종 EXE 소스 | `daef9397d7860c3c5c3fe3e04507b4a69771d06e` |

배포 영수증은 `artifacts/release-2.14.1-preparation-20261130/deployment-receipt.json`입니다. 이전 신원은 2.14.0 원본 영수증에서 읽었습니다. 로컬 백업 `../backups/release-2.14.1.0-20261130-214358-5eb307f5/`에 아래 파일과 `data/`의 DB·로그 복사본, `data-manifest.json`을 보관합니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `BC8BDD036A6ABDE3185F45BBE2CFD46D25410DF00E4A11D02FAC2679CCB5B15B` |
| `previous-dist.zip` | `99C2188E1809CF72EA549F7C27E7C12686AF127B49B8BEDB3AC0CC860C11CBB6` |
| `source-before.zip` | `E5B67074F28A74D199ABF85AF91B221E5024BDFA9C9627EAEB8E28AF6DC50C48` |
| `source-candidate.zip` | `970AAA681F1476A1B4FDBAD9D2A5FC7D5C6E173394CB48077DEF1083CD065F36` |
| `deployed.exe` | `D037EB423223A4ADEF42D67B5FC7C6372B45494A727AE53793BF7603831A7A29` |

복원이 필요하면 Codex 밖에서 앱을 종료하고 `previous.exe`의 신원을 확인한 뒤 운영 경로의 EXE를 교체합니다. 교체 후 `2.14.0.0`과 이전 SHA-256을 대조합니다. DB·로그·등록은 보존합니다. [외부 배포와 복원 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

운영 EXE의 버전·크기·SHA-256이 후보와 일치했고 백업의 `deployed.exe`도 같은 해시였습니다.

| 항목 | 값 |
|---|---|
| 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.14.1.0` |
| ProductVersion | `2.14.1+daef9397d7860c3c5c3fe3e04507b4a69771d06e` |
| 크기 | 31,274,383바이트 |
| SHA-256 | `D037EB423223A4ADEF42D67B5FC7C6372B45494A727AE53793BF7603831A7A29` |

### 2.14.0 대비 EXE 크기

두 후보 EXE의 .NET 번들 매니페스트(6.0)와 내부 앱 DLL의 PE 디버그 디렉터리를 실행 없이 읽었습니다. 번들 파일은 아래 12개이며, 양쪽 모두 모든 항목의 `CompressedSize`가 0입니다. [번들 엔트리 구조](https://github.com/dotnet/runtime/blob/v10.0.15/src/installer/managed/Microsoft.NET.HostModel/Bundle/FileEntry.cs)

| 번들 파일 | 2.14.0 바이트 | 2.14.1 바이트 |
|---|---:|---:|
| `AI Burger Clock.dll` | 2,783,232 | 2,530,816 |
| `AI Burger Clock.runtimeconfig.json` | 519 | 519 |
| `AI Burger Clock.deps.json` | 6,030 | 6,030 |
| `Microsoft.Windows.SDK.NET.dll` | 24,877,600 | 24,877,600 |
| `WinRT.Runtime.dll` | 528,944 | 528,944 |
| `Microsoft.Data.Sqlite.dll` | 177,464 | 177,464 |
| `SQLitePCLRaw.batteries_v2.dll` | 5,120 | 5,120 |
| `SQLitePCLRaw.core.dll` | 51,200 | 51,200 |
| `SQLitePCLRaw.provider.e_sqlite3.dll` | 36,864 | 36,864 |
| `WebView2Loader.dll` | 194,912 | 194,912 |
| `e_sqlite3.dll` | 1,978,880 | 1,978,880 |
| `Microsoft.Web.WebView2.Core.dll` | 703,328 | 703,328 |
| **번들 파일 합계** | **31,344,093** | **31,091,677** |
| AppHost·정렬 패딩·매니페스트 합계 | 180,146 | 182,706 |
| **최종 EXE** | **31,524,239** | **31,274,383** |

- **감소 원인.** 2.14.0의 앱 DLL에는 254,359바이트의 내장 PDB 디버그 데이터가 있었고 2.14.1에는 해당 엔트리가 없습니다. 2.14.1의 게시본에는 일반 Release 빌드에서 만든 `DebugType=portable` DLL이 재사용됐습니다. 번들 속 DLL의 해시가 빌드 산출물과 일치하고, 그 DLL의 마지막 쓰기 시각은 일반 빌드 로그 종료 전으로 게시 시각보다 앞섭니다. Portable 게시 프로필의 `DebugType=embedded` 설정 자체는 두 버전에서 같습니다. [Microsoft의 내장 PDB 설명](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview#include-pdb-files-inside-the-bundle)
- **바이트 대조.** 앱 DLL은 252,416바이트 줄었고 파일 정렬 패딩은 2,560바이트 늘었습니다. AppHost 크기와 매니페스트 길이는 같아 전체 EXE 감소분은 정확히 **249,856바이트**입니다. `deps.json`은 앱 버전이 바뀌어 해시만 달라졌고, 나머지 10개 파일은 바이트까지 일치합니다. [번들 정렬 구현](https://github.com/dotnet/runtime/blob/v10.0.15/src/installer/managed/Microsoft.NET.HostModel/Bundle/Bundler.cs)
- **팩과 런타임.** 두 AppHost의 코드 섹션은 설치된 `Microsoft.NETCore.App.Host.win-x64 10.0.15`와 일치합니다. 번들에 들어간 Windows SDK 팩은 두 버전 모두 `Microsoft.Windows.SDK.NET.Ref 10.0.19041.57`입니다. 전체 .NET 런타임 팩은 두 후보 모두 번들에 포함하지 않습니다. `runtimeconfig.json`은 동일하고 설치된 `Microsoft.NETCore.App`·`Microsoft.WindowsDesktop.App`의 `10.0.0` 이상 호환 10.0 런타임을 사용합니다.

## 수행하지 않은 검증

- 임시 파일 시스템 제약으로 self-test의 심볼릭 링크 검사 1건을 건너뛰었습니다.
- Windows smoke는 1회만 실행했습니다. 반복 실행에서의 트레이 이력 건수는 확인하지 않았습니다.
