# Windows 2.21.2 배포 기록

2026-12-14 KST에 Windows 2.21.1을 2.21.2로 교체했습니다.

## 변경 범위

- #326에서 API 크레딧 모니터가 종료할 때 진행 중인 작업을 동기적으로 기다리던 부분을 제거했습니다. 마지막 작업이 끝날 때까지 취소·대기 자원을 유지하며, 동시성 검사로 종료 순서를 확인합니다. Claude 로그인 만료 경고 처리 중 예외가 트레이 메시지 루프로 전파되지 않도록 했습니다.
- #326·#327에서 저장소 자체 클래스의 비공개 멤버를 리플렉션으로 호출하던 검사를 직접 호출로 바꿨습니다. Mac에서는 원격 크레딧 중지 상태 접근을 동기화하고 Smoke 코드를 별도 파일로 나눴습니다.
- #328에서 Windows와 Mac 버전을 2.21.2로 맞췄습니다. 이 기록은 Windows 배포만 다룹니다. 모바일 송수신 계약과 표시 방식은 그대로입니다.

## 변경 파일

- 기존 공통 코드와 검사 — `ApiCreditMonitor.cs`, `ApiCreditMonitorTests.cs`, `UsageStore.cs`, `AccountQuotaMonitor.cs`, `AccountQuotaMonitorTests.cs`, `GeminiPollingPolicyTests.cs`, `QuotaP0HarnessTests.cs`
- 기존 Windows 코드와 검사 — `AiBurgerClock.csproj`, `TrayApplicationContext.cs`, `TrayApplicationContext.ClaudeAuth.cs`, `StatusWindow.cs`, `AccountQuotaView.cs`, `ProviderBalloonChecks.cs`, `WindowsNotificationChecks.cs`, `WindowsQuotaExportUiChecks.cs`, `QuotaToolTipUiChecks.cs`, `StatusToolTipUiChecks.cs`
- 기존 Mac 파일 — `Mac/AiBurgerClock.Mac.csproj`, `Mac/MacOpenAiRemoteCredits.cs`, `Mac/MacApplication.cs`, `Mac/MacStatusPanel.cs`
- 신규 — `Mac/MacApplication.Smoke.cs`, `Mac/MacStatusPanel.Smoke.cs`

## Windows 검증과 배포

- .NET SDK 10.0.405에서 저장소 불변성 검사와 Shared.Tests Release 292,747건을 통과했습니다. 임시 폴더에서 심볼릭 링크를 만들 수 없어 관련 검사 4건은 건너뛰었습니다.
- Release 빌드와 게시 후보 빌드에서 경고 0건, 오류 0건입니다. 일반 빌드와 단일 EXE의 자체 검사는 각각 294,162건 통과, 종료 코드 0입니다.
- `artifacts/release-2.21.2-preparation-20261214/`에 빌드·게시·자체 검사 로그, `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`을 보관했습니다. 이전 EXE는 2.21.1 원본 영수증과 대조했습니다.
- 고정 Quit 작업이 코드 0으로 끝났습니다. 19:27:44 KST에 운영 프로세스 0개와 DB WAL·SHM 부재를 확인했습니다.
- Smoke 요청 `8aaf4790942a4a0ab7b944d8b897398b`과 결과 ID가 일치했습니다. 종료 코드 0, 3회 모두 1,277건 통과, 회당 PNG 76개, 첫 실행 이후 트레이 기록 증가 0건입니다. 보고서 경로는 `artifacts/is-8aaf4790/windows-tests/after/`입니다.
- Deploy 요청 `a2b00e6e11b945eeb434c43a71317bdc`과 결과 ID가 일치했습니다. 종료 코드 0, Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed입니다. 알림 대상과 자동 시작 경로를 유지했습니다. 등록 해제 dry-run은 종료 코드 0이며 변경이 없었습니다.
- Deploy가 Run을 호출해 19:31:32 KST에 세션 2에서 시작한 운영 프로세스 1개(PID 18856)의 응답과 영수증 일치를 확인했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 Windows 2.21.1 EXE | `0d0d7c09305d5ddd8162843086ece2021d4a8c69` |
| #326 전 main | `d84357601813f5e5664a95c75554f67f1289d80e` |
| #326 HEAD | `c40a85f80b08cb7687b68c7a3e6987436c0fe5fd` |
| #326 병합 | `def59ddb236b672ce16c49a7aceb56ca0c6b039c` |
| #327 HEAD | `08168d1337600f219534ad702aa7c878568294bc` |
| #327 병합 | `8f79f8939ea21a3d29e0fd1fd1ce3b11dd9d3daa` |
| #328 버전 변경 HEAD | `f50109bebd18c393a0ceb4f1e6bbf810dfba72c2` |
| #328 병합 · Windows 검증 및 최종 EXE 소스 | `ffda00c62e39a89de29b438c09dd4f91547d788e` |

DB를 포함한 백업은 로컬 `../backups/release-2.21.2.0-20261214-193126-0aa4fb02/`에 보관했습니다. 배포 도구의 백업 해시 대조를 통과했습니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `B004CBA8B40EADA14C0512691310D2C384523A6EDAD151B0E7600123575849DE` |
| previous-dist.zip | `D376D6F7635CD749A92E2E828ED361865A8D7F0F7A753B69554CB82616E5300F` |
| source-before.zip | `2ACBECBA18066DD1D0E1F5E382897EB9D27772EBC806D50F753270F63112D3C8` |
| source-candidate.zip | `782E1EEC5A929B8514253EF68F862CEC0AA2C09C857B7C6283A2AA2A514CD3D3` |
| deployed.exe | `57BAD6E0E1EF1E9F1DEE78A4A12916A79C1D5DE3F32F9541DE4953A637C5E466` |

2.21.1로 되돌릴 때는 Quit으로 정상 종료한 뒤 `previous.exe`의 SHA-256을 대조하고 [Windows 배포 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.21.2.0`
- ProductVersion `2.21.2+ffda00c62e39a89de29b438c09dd4f91547d788e`
- 크기 32,195,983바이트
- SHA-256 `57BAD6E0E1EF1E9F1DEE78A4A12916A79C1D5DE3F32F9541DE4953A637C5E466`

## 수행하지 않은 검증

운영 트레이·상태 창의 사용자 화면 확인, 실제 알림 노출, 재부팅 후 자동 시작, 절전 복귀, 실제 복원은 확인하지 않았습니다.
