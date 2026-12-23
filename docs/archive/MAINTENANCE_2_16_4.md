# Windows 2.16.4 배포 기록

## 변경 범위

- #268은 Antigravity의 주간 사용률이 서서히 줄 때 조기 초기화 알림이 반복된 문제를 수정합니다. 같은 주간 판정 규칙을 모든 대상 Provider에 적용합니다.
- 기존 주간·연속성 기준을 충족한 뒤, 원본 사용률이 직전 성공보다 낮고 새 리셋이 이전보다 5분 넘게 늦으며 조회 시각부터 새 리셋까지 최소 6일 22시간이 남아 있어야 조기 초기화 후보가 됩니다. 감소 조건을 통과했어도 새 주간 창 조건이 실패하면 `ResetNotAdvanced`를 기록합니다. 대기 알림을 표시하기 직전의 공통 재검증에도 같은 조건을 적용합니다. [조기 초기화 판정](../../QUOTA_EARLY_RESET_NOTIFICATIONS.md)
- #269는 Windows 버전을 2.16.4로 올렸습니다.

## 변경 파일

- 공통 판정·진단·대기 알림: `QuotaEarlyResetNotifications.cs`, `QuotaEarlyResetDiagnostics.cs`, `QuotaPendingAlertPolicy.cs`.
- 합성 검사: `AntigravityUsageTests.cs`, `GrokQuotaTests.cs`, `QuotaEarlyResetNotificationTests.cs`, `QuotaPendingAlertPolicyTests.cs`, `QuotaPresentationTests.cs`, `WeeklyEarlyResetMonitorTests.cs`, `QuotaEarlyResetUiChecks.cs`.
- 관련 문서와 Mac 검사: `GEMINI_ANTIGRAVITY_QUOTAS.md`, `QUOTA_EARLY_RESET_NOTIFICATIONS.md`, `Mac/MacEarlyResetSmoke.cs`, `Mac/MacQuotaRecoverySmoke.cs`. #269의 버전 변경은 `AiBurgerClock.csproj`, `Mac/AiBurgerClock.Mac.csproj`, `Mac/README.md`입니다.
- 이 기록 PR은 `MAINTENANCE_2_16_4.md`를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신합니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK·빌드·Portable 게시 | SDK `10.0.404`. 복원·빌드·게시 종료 코드 0, 경고·오류 0건. 빌드와 게시에 `-warnaserror` 적용 |
| 게시 EXE `--self-test` | 293,628건 통과, 종료 코드 0, 28.74초. 임시 파일시스템의 심볼릭 링크 제한으로 4건 건너뜀 |
| 고정 after 슬롯 합성 Smoke | 3회 모두 1,235건 통과, 종료 코드 0, 회차당 PNG 76개. 첫 회차 이후 트레이 기록 키 증가 없음(비교 2회). 최장 PNG 경로 227자, 전체 보고 경로 239자 |
| 후보 내장 PDB | `EmbeddedPdb=true`, 263,796바이트. `candidate-pdb.json`의 후보 SHA-256과 영수증 일치 |

후보와 빌드·자체 검사 로그는 `artifacts/release-2.16.4-preparation-20261207/`에 있습니다. Smoke 요약은 `artifacts/is-2ea32e3b/windows-tests/after/`에 보관합니다.

## 배포와 운영 확인

- 2026-12-07 KST에 `origin/main`으로 fast-forward하고 `main`과 배포·검사 스크립트 경로의 청결 상태를 확인했습니다. 기존 2.16.3은 PID 37556, 세션 2의 단일 프로세스였습니다. EXE 해시는 2.16.3 원본 영수증과 일치했습니다.
- 00:20:41 KST에 Quit 작업 뒤 운영 프로세스 0개를 확인했습니다. Quit 종료 코드는 0이며 SQLite WAL·SHM도 없었습니다.
- Smoke 요청 `2ea32e3b3fd948e78834e4760863efef`의 ID가 결과와 일치했습니다. 00:24:35 KST에 `is-2ea32e3b`의 세 회차 요약과 종료 코드 0을 확인했습니다.
- Deploy 요청 `94e5d5375f73435cbc7af668f9aba894`의 ID가 결과와 일치했습니다. 00:25:04 KST에 `Succeeded=true`, `ExitCode=0`, `Failure=null`을 확인했습니다. Receipt·Preflight·Backup·Replace·Inspect·Launch가 모두 `Passed`였습니다. 알림·자동 시작 등록 대조와 등록 해제 dry-run이 통과했고 복원은 필요하지 않았습니다.
- Deploy 내부 Run이 시작한 운영 앱은 PID 27328, 세션 2의 단일 프로세스입니다. 운영 EXE의 버전·크기·SHA-256이 후보와 일치했습니다.
- 00:25:38 KST에 `logs/quota-early-reset-decisions-v2.jsonl`을 읽기 전용으로 확인했습니다. Codex·Claude·xAI·Antigravity의 첫 성공 조회에서 새 판정 행 4개가 생겼고 `ResetNotAdvanced`는 0건이었습니다. 판정 행에는 사용률이나 리셋 시각이 없어, 같은 리셋의 실제 감소 사례는 확인되지 않았습니다. 알림 설정은 변경하지 않았습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| #268 작업 전 main (#267 병합) | `db3c84e3cd579995cab3a02bd6f43aa2c0e12754` |
| #268 Windows 검증 HEAD | `f0069e3c46ddf94bf51ea206e81b58678f8be434` |
| #268 병합 | `ec9d628b26a2ebf418764b579c50a118444ee815` |
| #269 버전 변경 | `b10bcc8eee8a9461b05a2bab47860a99e24f76d6` |
| #269 병합 및 최종 EXE 소스 | `8ce214b1985be09bd8d202cb00e2825a4c378990` |

영수증은 `artifacts/release-2.16.4-preparation-20261207/deployment-receipt.json`입니다. 이전 EXE 신원은 2.16.3 원본 영수증에서 가져왔습니다. EXE·운영 DB·로그·소스 백업은 저장소 기준 `../backups/release-2.16.4.0-20261207-002456-278722b2/`에 있습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `B7A601D28BF08ABE845EF1436AF8B2549F5CD093465D8C3288389853462DF25C` |
| `replaced.exe` | `B7A601D28BF08ABE845EF1436AF8B2549F5CD093465D8C3288389853462DF25C` |
| `previous-dist.zip` | `81A63D4CACF32AC9E9BC43F36B44EC9A9624449904766B014E6A4AE981E26449` |
| `source-before.zip` | `14AB6AB1DFB8A6B949220B27AF4361087109394B9DFB53B0312DF7997C957FA4` |
| `source-candidate.zip` | `D57AFBA2B6A8E924D6ABAFF9928E9B4C1415AB45130ABC1812B7CC5B06605853` |
| `deployed.exe` | `913D814FBA9753367E53FF06BDDE26A6F4A0D56CB9664CFD2F4DCBF521081971` |

2.16.3으로 복원하려면 Quit으로 운영 앱을 정상 종료하고 `previous.exe`의 해시를 대조한 뒤 EXE 복원 절차를 따릅니다. [Windows 배포 절차의 실패·복원 절](../../WINDOWS_DEPLOYMENT.md#실패복원결과)

## 최종 EXE

| 항목 | 값 |
|---|---|
| 운영 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.16.4.0` |
| ProductVersion | `2.16.4+8ce214b1985be09bd8d202cb00e2825a4c378990` |
| 크기 | 31,622,543바이트 |
| SHA-256 | `913D814FBA9753367E53FF06BDDE26A6F4A0D56CB9664CFD2F4DCBF521081971` |

## 수행하지 않은 검증

- 운영 환경에서 리셋 시각이 그대로인 사용률 감소, 실제 조기 초기화 알림 노출, 배포 후 트레이·상태 창 화면, 재부팅 뒤 자동 시작은 미확인입니다. 합성 검사는 같은 리셋 시각과 새 주간 창 미충족을 포함합니다.
- 자체 검사에서 조회 주기·조기 초기화 진단의 파일 및 디렉터리 심볼릭 링크 검사 4건을 환경 제한으로 건너뛰었습니다.
