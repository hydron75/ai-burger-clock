# Windows 2.16.1 배포 기록

## 변경 범위

- #242는 같은 Windows 로그온 세션에서 `--quit-running`으로 운영 앱을 트레이 종료와 같은 경로로 닫습니다. 최대 15초 동안 종료를 확인하며 강제 종료하지 않습니다.
- #243은 현재 사용자의 대화형 세션에서 제한 권한으로 Quit·Run·Smoke·Deploy 예약 작업을 실행하는 절차를 마련했습니다. #244는 Smoke·Deploy 실행 전에 저장소가 `main`이고 스크립트에 로컬 변경이 없는지 확인합니다. #245는 작업 소유자를 SID로 대조합니다.
- #246은 Windows 버전을 2.16.1로 올렸습니다. #247은 Smoke 보고서 그룹을 `is-<RequestId 앞 8자리>`로 줄이고, 같은 그룹이 있거나 예상 캡처 경로가 248자를 넘으면 시작 전에 중단합니다. 사용자 화면 변경은 없습니다.

## 변경 파일

- 신규는 `WindowsRunningInstance.cs`, `WindowsRunningInstanceChecks.cs`와 `tools/`의 `Invoke-WindowsSmokeTask.ps1`, `Invoke-WindowsDeployTask.ps1`, `Manage-WindowsRuntimeTasks.ps1`, `WindowsInteractiveTask.ps1`입니다.
- 수정한 파일은 `Program.cs`, `SelfTest.cs`, `AiBurgerClock.csproj`, `test-windows.ps1`, `tools/WindowsDeployment.ps1`, `AGENTS.md`, `WINDOWS_DEPLOYMENT.md`입니다.
- 배포 기록 PR은 이 문서를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신합니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK·빌드·Portable 게시 | SDK `10.0.404`. `-warnaserror` 빌드 종료 코드 0, 경고·오류 0건. 게시 후보는 별도 폴더에 생성 |
| 게시 EXE `--self-test` | 첫 실행은 합성 모바일 송신 검사의 임시 파일 잠금으로 실패. 같은 SHA-256의 EXE로 재검사해 293,170건 통과, 종료 코드 0. 심볼릭 링크 검사 1건 건너뜀 |
| 고정 after 슬롯 합성 Smoke | #247 반영 뒤 같은 후보로 3회 실행. 매회 1,235건 통과, 종료 코드 0, PNG 76개. 첫 실행 이후 트레이 기록 키 증가 없음. 최장 PNG 경로 227자, 레이아웃 JSON 포함 최장 경로 239자 |
| 후보 내장 PDB | `EmbeddedPdb=true`, 262,231바이트. 검사 JSON의 후보 해시와 영수증 일치 |

1차 Smoke는 첫 실행에서 122건 통과 뒤 260자 절대 경로에 PNG를 저장하다 GDI+ 오류로 중단됐습니다. Deploy는 실행하지 않았고 Run으로 기존 2.16.0을 다시 띄워 세션 2의 단일 프로세스와 이전 EXE 해시를 확인했습니다. #247을 반영한 뒤 같은 후보 EXE와 영수증으로 2단계를 재시도했습니다.

빌드·게시·자체 검사·내장 PDB·영수증은 로컬 `artifacts/release-2.16.1-preparation-20261202/`에 보관합니다. 첫 Smoke 기록은 `artifacts/interactive-edff95652ac44a4f8e68cc09232abec6/windows-tests/after/`, 재시도 기록은 `artifacts/is-a676c3ac/windows-tests/after/`에 있습니다. 예약 작업 결과와 실행 로그는 `artifacts/windows-interactive/` 아래에 보관합니다.

## 배포와 운영 확인

- 2026-12-02 KST에 기존 2.16.0을 사용자가 트레이에서 종료했습니다. 2.16.0에는 `--quit-running`이 없습니다. 재시도 때 17:22:27에 운영 프로세스 0개와 DB의 WAL·SHM 파일 부재를 확인했습니다.
- Smoke 작업은 요청 ID가 일치했고 종료 코드가 0이었습니다. `is-a676c3ac` 그룹에서 세 차례 결과와 트레이 기록 증가 검사를 확인한 뒤 Deploy 작업을 실행했습니다.
- Deploy 작업은 요청 ID가 일치했고 `Succeeded=true`, `ExitCode=0`, `Failure=null`이었습니다. Receipt·Preflight·Backup·Replace·Inspect·Launch 여섯 단계가 모두 `Passed`였습니다. 기존 알림·자동 시작 등록을 대조했고 변경은 없었습니다.
- Deploy 내부에서 Run 작업을 요청했습니다. 운영 경로에서 PID `44868`, 세션 `2`의 단일 프로세스를 확인했고 배포 EXE의 FileVersion과 SHA-256을 후보와 대조했습니다.
- 2026-12-02 17:29 KST에 사용자가 Windows 2.16.1의 트레이 아이콘과 상태 창이 모두 정상임을 확인했습니다.
- 다음 배포부터는 2.16.1의 `--quit-running`을 사용하는 Quit 작업으로 운영 앱의 정상 종료를 요청할 수 있습니다. 시작 요청과 실제 종료를 구분하고, 운영 프로세스가 0개인지 확인한 뒤 Smoke를 시작합니다. [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md)

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 작업 전 main (#241 병합) | `3bfb102ddbdb870fc53ae1e77e89551150a2c92b` |
| #242 검증 HEAD | `b34bf10c8d4365e324913f063a31b0d3fa215462` |
| #242 병합 | `200489a554ebadb3b938c2770b9f24475a17cb62` |
| #243 병합 | `ae422e674af701b71d0cd353d58b812e0bb8c08c` |
| #244 병합 | `4c167494128048d0842fcaefc7112718cbde3733` |
| #245 병합 | `8a626f6a3c18b2a1c2aa7774ed9e93f89c70c23d` |
| #246 버전 변경 | `bc095b10a692b9bc23aa1297f7a58b45b63bbc08` |
| #246 병합 및 최종 EXE 소스 | `71abb230eb0b2edb87066709359e5edeba7a387a` |
| #247 검증 HEAD | `ee9d9814c4d875a960d1aa5d88dc98960c339abb` |
| #247 병합 및 배포 시 main | `a55952ca4207d577eb04a8d93b4a3d4108e5b9b0` |

배포 영수증은 `artifacts/release-2.16.1-preparation-20261202/deployment-receipt.json`입니다. 이전 EXE의 신원은 2.16.0 원본 영수증에서 가져왔습니다. 로컬 백업은 저장소 기준 `../backups/release-2.16.1.0-20261202-172618-08e4c050/`에 있습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe`·`replaced.exe` | `5C9711FF5FFA26A199256AAD2AF52263109126B84E9D5CDB4003C3F0F4429BA1` |
| `previous-dist.zip` | `5252DE8E22773681624C5B6AAB23BB0A0EAC366DB31EC7B9DCD5986FD01BF48B` |
| `source-before.zip` | `B31D7D0C6EC787B9F6843C378826BC2139C2031E940AFA5B2B73E41C2289F285` |
| `source-candidate.zip` | `9604BC4901FF9AC65A7B25C3B4230A5128E9DCEB8E0A752B8ED5DA7449DEC0CD` |
| `deployed.exe` | `BBE7FB8C38722225BFE5AC0F022DE78151274DD78B97F6DFF7E7E8F23A97B997` |

이전 버전으로 돌아가야 하면 운영 앱을 정상 종료한 뒤 백업의 `previous.exe` 해시를 확인하고 EXE 복원 절차를 따릅니다. [Windows 배포 절차의 실패·복원 절](../../WINDOWS_DEPLOYMENT.md#실패복원결과)

## 최종 EXE

| 항목 | 값 |
|---|---|
| 운영 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.16.1.0` |
| ProductVersion | `2.16.1+71abb230eb0b2edb87066709359e5edeba7a387a` |
| 크기 | 31,565,199바이트 |
| SHA-256 | `BBE7FB8C38722225BFE5AC0F022DE78151274DD78B97F6DFF7E7E8F23A97B997` |

## 수행하지 않은 검증

- 운영 2.16.1을 대상으로 한 Quit 작업, 재부팅 뒤 자동 시작, 실제 알림 노출과 self-test의 심볼릭 링크 검사 1건은 미확인입니다.
