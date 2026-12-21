# Windows 2.16.3 배포 기록

## 변경 범위

- #259는 Antigravity CLI 조회 결과를 조기 초기화·회복 판정에 전달합니다. 이후 이번 실행에서 감지한 조기 초기화 기록은 Antigravity 상세에서 확인할 수 있습니다.
- 조기 초기화에는 주간 행만 사용하며, 기존 5분 경계를 적용합니다. 회복은 기존 규칙대로 5시간·주간의 소진 후 잔여량 확인에 적용합니다. 두 알림은 각자의 기존 설정을 따릅니다.
- 조기 초기화 판정 기록과 조회 주기 진단에 Antigravity를 추가했습니다. [판정 기준과 합성 검사](../../QUOTA_EARLY_RESET_NOTIFICATIONS.md#antigravity를-알림-판정-대상에-포함-2026-12-06)
- #262는 Windows 버전을 2.16.3으로 올렸습니다.

## 변경 파일

- 동작 수정은 `QuotaSources.cs`, `QuotaEarlyResetDiagnostics.cs`, `QuotaPollingDiagnostics.cs`입니다.
- 합성 검사는 `AccountQuotaMonitorTests.cs`, `AntigravityUsageTests.cs`, `QuotaPresentationTests.cs`, `QuotaEarlyResetDiagnosticTests.cs`, `QuotaEarlyResetNotificationTests.cs`, `QuotaPollingDiagnosticTests.cs`, `QuotaRecoveryNotificationTests.cs`, `WeeklyEarlyResetMonitorTests.cs`를 수정했습니다.
- Windows 버전은 `AiBurgerClock.csproj`에서 수정했습니다. 이 기록 PR은 `MAINTENANCE_2_16_3.md`를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신합니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK·빌드·Portable 게시 | SDK `10.0.404`. `-warnaserror` 빌드·게시 종료 코드 0, 경고·오류 0건. 후보는 별도 작업트리에서 `artifacts/`로 생성 |
| 게시 EXE `--self-test` | 293,478건 통과, 종료 코드 0. 심볼릭 링크 검사 1건 건너뜀 |
| 고정 after 슬롯 합성 Smoke | 3회 모두 1,235건 통과, 종료 코드 0, 회차당 PNG 76개. 첫 회차 이후 트레이 기록 키 증가 없음(비교 2회). 최장 PNG 경로 227자, 전체 보고 경로 239자 |
| 후보 내장 PDB | `EmbeddedPdb=true`, 263,635바이트. `candidate-pdb.json`의 후보 해시와 영수증 일치 |

첫 자체 검사는 합성 SQLite 마이그레이션 백업 단계에서 파일을 열지 못해 종료 코드 1(SQLite 오류 14)이었습니다. 같은 해시의 후보를 짧은 시스템 임시 경로에서 재검사해 통과한 뒤 영수증을 생성했습니다.

후보와 검사 결과는 `artifacts/release-2.16.3-preparation-20261206/`에 보관합니다. 첫 자체 검사 로그는 `first-self-test.txt`와 `first-self-test-errors.txt`입니다. 합성 Smoke 요약은 `artifacts/is-689c7551/windows-tests/after/`에 있습니다.

## 배포와 운영 확인

- 2026-12-06 KST에 최신 `origin/main`으로 fast-forward했고, `main`과 배포·검사 스크립트 경로에 로컬 변경이 없는지 확인했습니다. 기존 2.16.2의 단일 운영 프로세스와 세션 2, EXE 해시를 원본 영수증과 대조했습니다.
- Quit 작업의 종료 코드는 0이었습니다. 08:29:08 KST에 운영 프로세스 0개와 SQLite WAL·SHM 부재를 확인했습니다.
- Smoke의 요청 ID가 일치했고 작업 종료 코드는 0이었습니다. `is-689c7551` 그룹에서 세 회차 요약을 확인했습니다.
- 08:33:13 KST에 확인한 Deploy 결과는 `Succeeded=true`, `ExitCode=0`, `Failure=null`입니다. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 `Passed`였습니다. 알림·자동 시작 등록 대조와 등록 해제 dry-run이 통과했습니다. 복원은 필요하지 않았습니다.
- Deploy 내부의 Run이 시작한 운영 앱은 PID `9900`, 세션 `2`의 단일 프로세스입니다. 운영 EXE의 버전·크기·SHA-256을 후보와 대조했습니다.
- 08:33:36 KST에 `logs/quota-early-reset-decisions-v2.jsonl`을 읽기 전용으로 확인했습니다. 재실행 뒤의 **새 Antigravity 판정 행**이 있었습니다. 알림 설정은 변경하지 않았습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| #259 작업 전 main (#257 병합) | `f1c505f53cdc4884e202596dcc7f815cb20acc36` |
| #259 Windows 검증 HEAD | `54ed529a3a7b300a21789a4c24109e2d2674b951` |
| #259 병합 | `24fda77ae57132fec2abdd41a40f12667c69cb1d` |
| #262 버전 변경 | `41e4994b75282f02357d0e8de7728db0ba51dea5` |
| #262 병합 및 최종 EXE 소스 | `741257cbb7183db805ffa6a870ed4bb8edb0744f` |

영수증은 `artifacts/release-2.16.3-preparation-20261206/deployment-receipt.json`입니다. 이전 EXE 신원은 2.16.2 원본 영수증에서 가져왔습니다. EXE·운영 DB·로그·소스 백업은 저장소 기준 `../backups/release-2.16.3.0-20261206-083307-65ef8cc8/`에 있습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `BA38B4A5E4059EEBB42A849CC593FAB925DD870821BA096A6E32068A4F408F2B` |
| `replaced.exe` | `BA38B4A5E4059EEBB42A849CC593FAB925DD870821BA096A6E32068A4F408F2B` |
| `previous-dist.zip` | `837129DD647749F738BEDA384C311E3AE2FF63650586F17C092B5DFE4038831B` |
| `source-before.zip` | `CA3F3C3F263E9C180298AFC79309A2DCCD118A42C0525ACCA06B0C2476ADAC51` |
| `source-candidate.zip` | `14AB6AB1DFB8A6B949220B27AF4361087109394B9DFB53B0312DF7997C957FA4` |
| `deployed.exe` | `B7A601D28BF08ABE845EF1436AF8B2549F5CD093465D8C3288389853462DF25C` |

이전 버전으로 복원하려면 운영 앱을 Quit으로 정상 종료한 뒤 `previous.exe` 해시를 대조하고 EXE 복원 절차를 따릅니다. 2.16.2는 Antigravity 행이 추가된 진단 파일의 기록을 건너뛸 수 있습니다. [Windows 배포 절차의 실패·복원 절](../../WINDOWS_DEPLOYMENT.md#실패복원결과) · [Antigravity 진단 호환성](../../QUOTA_EARLY_RESET_NOTIFICATIONS.md#antigravity를-알림-판정-대상에-포함-2026-12-06)

## 최종 EXE

| 항목 | 값 |
|---|---|
| 운영 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.16.3.0` |
| ProductVersion | `2.16.3+741257cbb7183db805ffa6a870ed4bb8edb0744f` |
| 크기 | 31,618,447바이트 |
| SHA-256 | `B7A601D28BF08ABE845EF1436AF8B2549F5CD093465D8C3288389853462DF25C` |

## 수행하지 않은 검증

- 운영 화면의 최근 조기 초기화 기록과 실제 조기 초기화·회복 알림 노출, 재부팅 뒤 자동 시작은 미확인입니다. Self-test에서 심볼릭 링크 검사 1건을 환경 제한으로 건너뛰었습니다.
