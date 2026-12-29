# Windows 2.23.8 배포 기록

2026-12-29에 Windows 운영 앱을 2.23.7에서 2.23.8로 교체했습니다. 시각은 모두 KST입니다.

## 사용자에게 보이는 변화

- **API 크레딧(#396·#398)** — #404부터 저장된 조회 기록에 `count`가 빠지면 손상으로 처리해 당일 조회를 차단합니다. 기록이 없거나 명시적으로 0회인 경우에는 조회할 수 있습니다. 기록 날짜가 오늘이거나 하루 앞이면 저장된 날짜와 횟수를 유지합니다. 시계를 하루 되돌렸을 때 차단 해제 안내가 실제보다 하루 이른 문제는 [후속 확인](BACKLOG.md#후속-확인--시계-되돌림-2026-12-29)에 남겼습니다.
- **Claude 주간 한도(#399)** — #404에서 이름 정리나 길이 제한 등으로 서로 다른 한도의 ID가 같아질 수 있는 경우에만 `weekly_scoped#`과 SHA-256을 조합합니다. 표시 이름은 유지합니다.
- **한도 캐시(#400)** — #404에서 저장 순서를 기다리던 삭제가 취소되면 다음 읽기나 종료 때 삭제를 마칩니다. 재로그인 후 새로 요청한 저장이 성공하면 삭제 대기를 해제합니다. #403은 Gemini 로그아웃 정리 중 이전 한도가 화면이나 모바일 송신에 들어가지 않는지 검사합니다.
- **xAI 사건 추적(#401)** — #404에서 미해결 사건 목록이 2,048자를 넘어 `?`로 줄어들 때, 모든 사건이 응답에서 사라졌다면 가장 늦은 부재 시각을 보존합니다. 하나라도 응답에 남아 있으면 시각을 저장하지 않습니다.
- **로그인 필요 검사(#402)** — #403의 Windows self-test와 #404의 Mac 검사는 로그인 필요 표시가 나온 뒤 조회 종료와 쿨다운 시작까지 기다립니다. 60초 대기 정책은 그대로입니다.

모바일 사이트에는 #397·#401을 v33으로 게시했습니다. 전체 검사 233건과 게시 묶음 검사 8건이 각각 통과했습니다.

## 변경 파일

- 기존 수정 — #404의 `ApiCreditModels.cs`, `ApiCreditMonitor.cs`, `ApiCreditExport.cs`, `AccountQuotaParsers.cs`, `QuotaCacheAdapter.cs`, `XaiStatusFeed.cs`, `ApiCreditMonitorTests.cs`, `ApiCreditExportTests.cs`, `QuotaSourceContractTests.cs`, `XaiStatusTests.cs`, `Mac/MacOpenAiRemoteCredits.cs`, `Mac/MacApiCreditSmoke.cs`, `Mac/MacOpenAiRemoteSmoke.cs`와 `BACKLOG.md`.
- 기존 수정 — #403의 `WindowsClaudeCreditChecks.cs`와 `WindowsGeminiWebChecks.cs`, #405의 버전 파일 `AiBurgerClock.csproj`와 `Mac/AiBurgerClock.Mac.csproj`, #407의 `WindowsGeminiWebChecks.cs`와 `WindowsGeminiWebUiChecks.cs`.
- 기록 갱신 — `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `AGENTS.md`와 [2.20.0 기록](docs/archive/MAINTENANCE_2_20_0.md)의 보관 위치·링크. Mac 배포 기록은 #406에서 따로 반영했습니다.
- 신규 — `MAINTENANCE_2_23_8.md`.

## 교체 전 두 차례 중단과 검사 수정

`c725de4` 후보의 첫 Smoke는 1회차에, 재시도는 1·2회차 통과 후 3회차에 실패했습니다. 두 번 모두 Gemini 웹 검사에서 PASS 1,277건까지 진행한 뒤 종료 코드 1로 끝났고 `SMOKE_COMPLETE`가 없었습니다. 두 번 모두 EXE를 교체하기 전에 멈추고 Run으로 기존 2.23.7을 다시 켰습니다.

공식 상태를 조회하는 동안 Refresh 버튼이 꺼지는데, 검사는 Gemini 한도 조회만 기다리고 버튼을 눌렀습니다. #407에서 트레이 새로고침·절전 복귀·네트워크 복구로 예약된 공식 상태 조회가 각각 시작하고 끝났는지 확인하도록 고쳤습니다. 기존 8초 안에 모든 한도 조회가 끝나고 버튼의 `Enabled`와 `CanSelect`가 모두 참일 때 한 번 누릅니다. 실패가 잦아진 이유는 PC 부하와 코드 변경 중 어느 쪽인지 확인하지 못했습니다.

실패 기록은 각각 `artifacts/is-c9dd2868/windows-tests/after/`와 `artifacts/is-a8b3ae1b/windows-tests/after/`에 보존했습니다.

## 최종 후보 검증과 배포

- `0dbe341`에서 .NET SDK 10.0.405로 별도 작업트리의 `build.ps1 -Publish`를 실행했습니다. Release 빌드 경고 0건, 오류 0건, 내장 PDB 확인. 단일 EXE self-test는 공통 293,301건과 Windows 전용 1,567건, 총 294,868건 통과, SKIP 4건, 종료 코드 0이었습니다. 임시 파일 시스템에서 심볼릭 링크를 만들 수 없어 조회 주기·조기 초기화 진단의 파일·폴더 링크 검사 4건을 건너뛰었습니다.
- 교체 전 2.23.7.0은 세션 2에서 한 개 실행 중이었습니다. 18:27:00에 Quit 종료 코드 0과 프로세스 부재를 확인했습니다.
- 새 후보로 Smoke 3회를 실행했습니다. 요청과 결과의 ID가 일치했고 매회 종료 코드 0, PASS 1,293건, SKIP 0건, PNG 76개, `SMOKE_COMPLETE` 1회였습니다. 세 번 모두 Gemini 단계에서 Refresh가 켜진 뒤 한 번 클릭됐습니다. 트레이 기록 증가 검사도 통과했습니다.
- Deploy는 영수증·사전 검사·백업·교체·검사·실행 6단계 모두 통과하고 종료 코드 0으로 끝났습니다. DB의 WAL·SHM 부재, 백업 해시와 자동 시작 경로 일치, 알림 등록 대상 유지를 확인했습니다. 알림 해제 dry-run은 변경 없이 종료 코드 0이었습니다.
- Deploy가 Run을 호출해 18:30:46에 앱을 시작했습니다. 세션 2에서 운영 프로세스 한 개가 실행됐고 버전과 SHA-256이 후보 영수증과 일치했습니다. 18:31:06에 공식 상태 4곳과 한도 5곳의 갱신 성공을 확인했습니다. 세 제공사의 API 크레딧 당일 조회 횟수는 교체 전후 일치했습니다.
- 빌드 기록은 후보 작업트리의 `artifacts/Release2238Final/build/20261229-182501-178/`, 영수증과 실행 전 검증 결과는 운영 저장소의 `artifacts/windows-2.23.8-0dbe341/`, 최종 Smoke 기록은 `artifacts/is-d072a184/windows-tests/after/`에 있습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE 소스 | `f57e8960df4ff184ab4bdca8e0ed95e04f02faa2` |
| 작업 전 main | `b9f2ea0444edcf02e3a73262d722c23233a9b852` |
| #404 HEAD | `5a59190ecfdd4f0776691a0d5c2d53c33bf567b7` |
| #404 병합 | `dce916d3c89ce9b908d8a0cd84486177cc27c220` |
| #403 HEAD | `dbce2ba234011a0aff37f171dfd89054beff2294` |
| #403 병합 | `d97a1da0f14358b2b8f4a7b2cea6ab4a2481e77c` |
| #405 버전 변경 HEAD | `600ec69e4912eae8c59d2d536f3993138a3844c1` |
| #405 병합 및 최초 후보 소스 | `c725de488d150b4171a36fac04b0a480093b5697` |
| #407 HEAD | `e5a2028a62b5ff56a016b583d297f82fee5a72e8` |
| #407 병합 | `7bf4f4c22f94b4e7177aaab087e74bb2a5568b1a` |
| #406 Mac 기록 병합 및 최종 EXE 소스 | `0dbe34195a0fa7b2a03380aeaaa829670abb6aba` |

로컬 백업 폴더는 `../backups/release-2.23.8.0-20261229-183041-7287a2e7/`입니다. `data/burgerclock.db`와 `data/logs/`의 해시는 로컬 명세에만 보관합니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `7323825B3E1FAEE0618BC5086708CB45F0C4C6F03177482F2C87871E33C23DCF` |
| previous-dist.zip | `856DA31520EA855551CAA2ECA6969F4E367C96FD45D0668A8425E06C4DC60D72` |
| source-before.zip | `8401E032EB9DF65C05ECEA7B045BB2972A3393F113D6626228184BA8F131EA98` |
| source-candidate.zip | `2FFFFF5DA0CA23A9C7520DF0CA7A67AEC0F0E1B8880E98D743BB92D9F6B8AF65` |
| deployed.exe | `9C68CE4F21B0715DADA37B87C463B86949A125C8DF1676F16CE051CB20F8FA13` |

2.23.7로 되돌릴 때는 Quit으로 정상 종료하고 프로세스 부재와 `previous.exe`의 해시를 확인합니다. [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB와 로그를 유지하고 EXE만 복원합니다. Run으로 다시 켠 뒤 프로세스 수·세션·버전·해시를 대조합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.8.0`
- ProductVersion `2.23.8+0dbe34195a0fa7b2a03380aeaaa829670abb6aba`
- 크기 32,572,815바이트
- SHA-256 `9C68CE4F21B0715DADA37B87C463B86949A125C8DF1676F16CE051CB20F8FA13`

## 수행하지 않은 검증

- Windows 운영 화면은 사용자 확인 대기 중입니다. 실제 알림 표시와 계정 로그인·로그아웃은 검증하지 않았습니다.
- 교체 뒤 모바일 한도·크레딧 송수신, 재부팅 후 자동 시작, 절전 복귀와 백업 복원은 검증하지 않았습니다.
