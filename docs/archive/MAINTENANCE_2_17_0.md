# Windows 2.17.0 배포 기록

## 변경 범위와 파일

트레이에서 **API 크레딧 · Claude**를 열어 구독 한도와 별도로 API 크레딧을 확인합니다. 기본값은 꺼짐입니다. 로그인 성공 직후 한 번 조회하고 이후에는 **지금 조회**로만 갱신합니다. 로그인 직후에도 60초 간격과 KST 기준 하루 20회 제한을 적용합니다. 제한에 걸려도 로그인은 유지됩니다. 앱 시작·재시작이나 구독 한도 새로고침으로는 요청하지 않습니다.

- #278~#280은 공통 파서와 표시 모델, 캐시 및 조회 제한을 추가했습니다. 주요 파일은 `ApiCreditPages.cs`, `ApiCreditModels.cs`, `ApiCreditJsonContext.cs`, `ApiCreditMonitor.cs`, `ApiCreditPanelModel.cs`, `UsageStore.ApiCredits.cs`와 관련 검사입니다.
- #281은 `WindowsClaudeCredits.cs`, `WindowsClaudeCreditWeb.cs`, `WindowsWebProfile.cs`와 `WindowsClaudeCreditChecks.cs`를 추가했습니다. `TrayApplicationContext.cs`, `StatusWindow.cs`, `AccountQuotaView.cs`, `WindowsGeminiWebSession.cs`와 검사 코드를 갱신했습니다. 별도 WebView2 프로필을 사용하며 크레딧을 모바일 사이트로 보내지 않습니다. 크레딧 행으로 마우스를 옮기면 기존 제공사 상세가 닫힙니다.
- #284에서 `AiBurgerClock.csproj`의 Windows 버전 세 필드를 올렸습니다. #282와 #283은 Mac 변경입니다.
- 이 기록 PR은 `MAINTENANCE_2_17_0.md`를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신합니다.

## 빌드와 검사

- .NET SDK 10.0.405로 Release 빌드와 Portable 단일 EXE 게시에 `-warnaserror`를 적용했습니다. 경고·오류 0건, 종료 코드 0입니다.
- 게시 후보의 첫 `--self-test`는 합성 송신 검사 종료 중 `WindowsQuotaExportChecks.Fixture.Dispose`에서 임시 파일 잠금으로 실패했습니다(종료 1). 잠금 주체는 미확인입니다. 재빌드 없이 동일 SHA-256의 EXE로 다시 실행해 293,885건 통과(종료 0)를 확인했습니다. Windows Claude 크레딧 합성 검사 24건을 포함합니다. 조회 주기·조기 초기화 진단의 심볼릭 링크 검사 4건은 임시 파일 시스템 제한으로 건너뛰었습니다.
- `Test-WindowsCandidatePdb.ps1`의 결과는 `EmbeddedPdb=true`, 318,031바이트입니다. 내장 PDB 확인 결과와 영수증의 EXE 해시가 일치합니다.
- 로컬 후보, 빌드·게시 로그, 두 자체 검사 결과, `candidate-pdb.json`, `deployment-receipt.json`은 `artifacts/release-2.17.0-preparation-20261212/`에 있습니다. 이전 신원은 2.16.4 원본 영수증과 대조했습니다.

## 배포와 운영 확인

- 2026-12-12 KST에 운영 저장소를 최신 main으로 fast-forward했습니다. 기존 2.16.4는 세션 2의 단일 프로세스(PID 43024)였습니다. 20:00:55에 Quit 종료 코드 0, 운영 프로세스 0개와 DB WAL·SHM 부재를 확인했습니다.
- Smoke 요청 `4a66814433214e8bad2d7a879e7bcf71`과 결과 ID가 일치했습니다. 20:04:12에 종료 코드 0, 세 회차 각각 1,247건 통과 및 PNG 76개, 첫 회차 이후 트레이 기록 증가 없음까지 확인했습니다. 보고서는 `artifacts/is-4a668144/windows-tests/after/`에 있습니다.
- 20:04:36에 Deploy 요청 `12ae58bbca20425694f56fc41688947c`과 결과 ID가 일치했고 `Succeeded=true`, `ExitCode=0`, `Failure=null`이었습니다. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed입니다. 기존 알림 대상과 자동 시작 경로가 일치했고 등록 해제 dry-run은 변경 없이 종료했습니다. 등록 변경이나 복원은 없었습니다.
- Deploy 내부 Run으로 세션 2에서 PID 5340 한 개가 실행됐습니다. 운영 EXE의 버전·크기·해시가 후보와 일치했습니다. 실제 트레이 아이콘을 우클릭해 이 프로세스의 **API 크레딧 · Claude** 메뉴가 표시되고 활성화된 것을 Windows 접근성 인터페이스로 확인했습니다. 로그인 항목은 선택하지 않았습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| #278 작업 전 main | `99af2d5dbddcd68a7eced033fddce8242066507b` |
| #280 공통 병합 | `6446c8e29c01e26e0ee8fed78be5eafbc15b89cb` |
| #281 Windows 검증 HEAD | `d1e2cfebc68e7cd13fba7f845c8234a4bd5b07f3` |
| #281 병합 | `0d79504931295c71469a6e0284626f818ac88c05` |
| #284 버전 변경 | `0a382baec35fece28c80771703ed542c7391db28` |
| #284 병합 | `f760fc90ff160ed7a1defa98427446bf4e9323b7` |
| #283 병합 및 최종 EXE 소스 | `b741e357d586ef98837b17ad5a8a15e4ae60116e` |

로컬 백업은 `../backups/release-2.17.0.0-20261212-200429-ef92b497/`에 있습니다. 배포 도구가 DB를 포함한 백업의 해시 일치를 확인했습니다. 백업 파일은 저장소에 올리지 않습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `913D814FBA9753367E53FF06BDDE26A6F4A0D56CB9664CFD2F4DCBF521081971` |
| `replaced.exe` | `913D814FBA9753367E53FF06BDDE26A6F4A0D56CB9664CFD2F4DCBF521081971` |
| `previous-dist.zip` | `5B0A721612417B05D28BB6583A8F6A689091AE2849FEA5A0AD607E831086F9DA` |
| `source-before.zip` | `D57AFBA2B6A8E924D6ABAFF9928E9B4C1415AB45130ABC1812B7CC5B06605853` |
| `source-candidate.zip` | `33E8BDED0BDAA5C52261DB51318DC86134F84EC629064BE4B2BB51275F16B6E2` |
| `deployed.exe` | `AE7677E22F66F3450AA8BAA6D138951087D78CDC1214BEC351BF533107886AF4` |

2.16.4로 되돌릴 때는 Quit으로 정상 종료한 뒤 `previous.exe`의 해시를 대조하고 [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

| 항목 | 값 |
|---|---|
| 운영 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.17.0.0` |
| ProductVersion | `2.17.0+b741e357d586ef98837b17ad5a8a15e4ae60116e` |
| 크기 | 31,966,607바이트 |
| SHA-256 | `AE7677E22F66F3450AA8BAA6D138951087D78CDC1214BEC351BF533107886AF4` |

## 수행하지 않은 검증

운영 계정 로그인과 크레딧 조회는 사용자가 따로 진행합니다. 실제 일일 한도 소진, 알림 노출, 재부팅 뒤 자동 시작과 절전 복귀는 확인하지 않았습니다.
