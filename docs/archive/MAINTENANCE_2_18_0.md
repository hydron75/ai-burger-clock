# Windows 2.18.0 배포 기록

2026-12-12 KST에 Windows 2.17.0에서 2.18.0으로 교체했습니다.

## 변경 범위와 파일

#290·#291에서 API 크레딧에 OpenAI 행과 트레이 메뉴를 추가했습니다. 기존 Claude 프로필과 설정 경로는 유지하고 OpenAI의 로그인·캐시·로그아웃을 분리했습니다. OpenAI는 기본 꺼짐입니다. 각 제공사는 로그인 직후 1회와 이후 수동 조회에 60초 간격과 하루 20회(KST) 제한을 적용합니다. 재시작이나 구독 한도 새로고침은 크레딧 조회를 요청하지 않습니다.

- 기존 수정(#291) — `ProviderNames.cs`, `ApiCreditPageTests.cs`, `ApiCreditPanelModelTests.cs`.
- 기존 수정(#290) — `AccountQuotaView.cs`, `TrayApplicationContext.cs`, `WindowsClaudeCredits.cs`, `WindowsClaudeCreditWeb.cs`, `WindowsClaudeCreditChecks.cs`, `QuotaToolTipUiChecks.cs`, `SelfTest.cs`, `SmokeTest.cs`.
- 기존 수정(#292 및 기록) — `AiBurgerClock.csproj`, `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`.
- 신규 — `MAINTENANCE_2_18_0.md`.

## 빌드와 검사

- .NET SDK 10.0.405, Release 빌드 및 Portable 게시 각각 경고 0건·오류 0건, 종료 코드 0.
- 게시 후보 첫 자체 검사 293,895건 통과(Claude·OpenAI 크레딧 34건 포함), 종료 코드 0. 권한이 필요한 심볼릭 링크 검사 4건 SKIP.
- `Test-WindowsCandidatePdb.ps1` 결과 `EmbeddedPdb=true`, 내장 PDB 318,965바이트.
- 로컬 `artifacts/release-2.18.0-preparation-20261212/`에 후보와 빌드·게시·자체 검사 로그, `candidate-pdb.json`, `deployment-receipt.json`을 보관했습니다. 이전 EXE 신원은 2.17.0 원본 영수증과 대조했습니다.

## 배포와 운영 확인

- main을 #292 병합 커밋으로 fast-forward했습니다. 기존 2.17.0은 세션 2의 단일 프로세스(PID 44624)였습니다.
- 21:58:07 Quit 종료 코드 0, 운영 프로세스 0개, DB WAL·SHM 없음 확인.
- 22:01:20 Smoke 요청 `ab840dd25f80474e9b4248fdec87b0b9`과 결과 ID 일치, 종료 코드 0. 3회 각각 1,260건 통과, PNG 각 76개. 첫 회차 이후 트레이 기록 증가 검사 통과. 보고서 경로는 `artifacts/is-ab840dd2/windows-tests/after/`입니다.
- 22:01:44 Deploy 요청 `65c822804f4d48e6be685f7352d3f7d1`과 결과 ID 일치, `Succeeded=true`, `ExitCode=0`, `Failure=null`. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed. 알림 대상과 자동 시작 경로가 유지됐고 등록 변경과 복원은 없었습니다.
- Deploy 내부의 Run으로 운영 앱이 세션 2에서 한 개(PID 16460) 실행됐습니다. 운영 EXE와 후보 해시가 일치했습니다. 트레이에 **API 크레딧 · OpenAI**가 표시됐고 Claude는 배포 전후 모두 **지금 조회**·**끄기** 활성, **로그인…** 비활성이었습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 작업 전 main | `042209ed5e727d2bb37d033c59fb74b4580832c2` |
| #291 검증 HEAD | `0000abe5b70aec120f634cbf428d4599648ea2e9` |
| #291 병합 | `051df8be13bf260dcd3ccd1f86ddbbc1d8273558` |
| #290 최종 HEAD | `796e6e634e9ee8992b2e4f012c33725eb3cd3033` |
| #290 병합 | `a6d85312bf27193cba624e79b31d33eabe3f4edd` |
| #292 버전 변경 | `62862ea766d7972be374dc3d90cccf7488bef1a1` |
| #292 병합 및 최종 EXE 소스 | `84d1c33551b051d7744780073ff4fbb76d87cdaa` |

로컬 백업은 `../backups/release-2.18.0.0-20261212-220137-b37d322a/`에 있습니다. 배포 도구가 DB를 포함한 백업의 해시 일치를 확인했습니다. 백업은 GitHub에 올리지 않습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe`, `replaced.exe` | `AE7677E22F66F3450AA8BAA6D138951087D78CDC1214BEC351BF533107886AF4` |
| `previous-dist.zip` | `C2EA50E5F078ED1B33804D52E3223E0410853365880DE9582CDD4EF99459F19E` |
| `source-before.zip` | `33E8BDED0BDAA5C52261DB51318DC86134F84EC629064BE4B2BB51275F16B6E2` |
| `source-candidate.zip` | `4E2238679817EBAB5620F98E6211799BC4514233A2428D5631C8CF031A1E59F4` |
| `deployed.exe` | `60BA99728CE98B11CA573AE6B6B8D73E0DE723C9CE11BA61D50E0AAC590B608B` |

2.17.0으로 되돌릴 때는 Quit으로 정상 종료한 뒤 `previous.exe` 해시를 대조하고 [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- `dist/win-x64/AI Burger Clock.exe` · 31,974,799바이트
- FileVersion `2.18.0.0`
- ProductVersion `2.18.0+84d1c33551b051d7744780073ff4fbb76d87cdaa`
- SHA-256 `60BA99728CE98B11CA573AE6B6B8D73E0DE723C9CE11BA61D50E0AAC590B608B`

## 배포 후 사용자 확인

2026-12-13 08:24 KST에 사용자가 OpenAI 로그인과 크레딧 행 표시, Claude **지금 조회**가 재로그인 없이 정상 동작함을 확인했습니다.

## 수행하지 않은 검증

실제 일일 한도 소진, 알림 노출, 재부팅 뒤 자동 시작과 절전 복귀는 확인하지 않았습니다.
