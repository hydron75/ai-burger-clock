# Windows 2.23.6 배포 기록

2026-12-26 KST에 Windows 운영 앱을 2.23.5에서 2.23.6으로 교체했습니다. 모든 시각은 KST입니다.

## 사용자에게 보이는 변화

- **xAI 상태(#376·#379)** — 시작할 때 읽지 못한 사건 기록을 뒤늦게 복원해도 실시간으로 확인한 장애나 해결 결과를 유지합니다. 복원한 미해결 사건이 있으면 정상화 알림을 보류합니다. 다음 조회가 모두 실패해도 추적 기록을 보존하며, 다시 나타난 사건에는 과거의 부재 시각을 적용하지 않습니다.
- **크레딧 로그인(#376·#377)** — 로그인 필요 상태에서 다시 로그인하면 취소된 이전 조회가 60초 대기를 다시 걸어 첫 조회를 막지 않습니다. 로그인 필요 상태가 아닌 경우에는 기존 대기 시간을 유지합니다. 일일 한도는 두 경우 모두 그대로 적용합니다. 설정을 읽지 못한 제공사는 로그아웃을 마쳐야 다시 로그인할 수 있습니다. 설정 파일이 없는 첫 실행에는 로그인할 수 있습니다.
- **Gemini 웹 로그아웃(#377)** — 한도 캐시를 지우지 못해도 프로필 삭제를 시도합니다. 두 작업이 모두 성공해야 로그아웃 대기를 해제하며, 실패하면 다음 시작 때 다시 시도합니다.
- **이전 한도와 잔액(#383)** — 로그인 만료 뒤 캐시 삭제와 삭제 대기 표시 파일 저장이 모두 실패하면 다음 실행에서 옛 값이 복원될 수 있었습니다. 정상 종료할 때 표시 파일 저장을 다시 시도합니다. 다음 시작 때 표시가 있으면 이전 값을 불러오지 않고 삭제를 재시도합니다.
- **조회 횟수와 만료일(#383·#387)** — 잔액 저장이 성공해도 횟수 저장 실패 안내를 유지합니다. 저장된 횟수의 손상을 감지하면 해당 제공사의 조회를 그날 남은 시간 동안 제한합니다. 다른 캐시 오류가 함께 있어도 손상 안내를 표시합니다. OpenAI가 날짜만 제공한 만료일은 PC 시간대와 관계없이 KST 자정으로 해석해 당일에도 잔액과 ‘오늘 만료’를 표시합니다.

## 변경 파일

- 기존 공통 원본 — `StatusMonitor.cs`, `ProviderStatusClient.cs`, `XaiStatusFeed.cs`, `AccountQuotaMonitor.cs`, `QuotaCacheAdapter.cs`, `ApiCreditMonitor.cs`, `ApiCreditPages.cs`, `ApiCreditExport.cs`, `Shared/SharedSources.props`. 신규 공통 원본은 [DeletePendingMarker.cs](DeletePendingMarker.cs)입니다.
- 기존 Windows 원본 — `WindowsClaudeCredits.cs`, `WindowsGeminiWebAccess.cs`. #389에서 `AiBurgerClock.csproj`의 버전 세 필드를 올렸습니다.
- 기존 공통 검사(#378 포함) — `ApiCreditExportTests.cs`, `ApiCreditMonitorTests.cs`, `ApiCreditPageTests.cs`, `ApiCreditStorageTests.cs`, `HolidayStorageTests.cs`, `ProviderStatusTests.cs`, `QuotaCacheFixtureTests.cs`, `QuotaHistoryTests.cs`, `QuotaP0CharacterizationTests.cs`, `QuotaSourceContractTests.cs`, `XaiStatusTests.cs`.
- 기존 Windows 검사(#382 포함) — `WindowsClaudeCreditChecks.cs`, `WindowsGeminiWebChecks.cs`, `WindowsGeminiWebUiChecks.cs`, `WindowsQuotaExportChecks.cs`, `WindowsQuotaExportUiChecks.cs`와 `tools/`의 `Test-WindowsBuildScripts.ps1`, `Test-WindowsDeployment.ps1`, `Test-WindowsGeminiLoginWindow.ps1`, `Test-WindowsInteractiveTask.ps1`.
- 기존 도구(#385·#388) — `tools/Invoke-WindowsDeployTask.ps1`과 `tools/WindowsDeployment.ps1`은 영수증을 한 번 읽고 검증한 신원으로 실행을 확인합니다. `test-windows.ps1`과 `tools/WindowsSmokePayload.ps1`은 고정 슬롯을 교체하기 전에 준비 폴더를 검증합니다. 정리할 때는 같은 파일 핸들로 해시를 확인하고 삭제하며 하드 링크는 거부합니다.
- #380은 Mac 검사, #381은 Mac 종료 중 Gemini 로그아웃, #384는 Mac OpenAI 원격 크레딧에 관한 변경입니다. #387 중 시작할 때 진행하는 Gemini 로그아웃 수정도 Mac 전용입니다.
- 기록 — `MAINTENANCE_2_23_6.md`를 신설하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `AGENTS.md`를 갱신했습니다. [2.18.0 기록](docs/archive/MAINTENANCE_2_18_0.md)을 보관 폴더로 옮기고 [2.19.0 기록](docs/archive/MAINTENANCE_2_19_0.md)의 링크도 조정했습니다.

## 검증과 배포

- .NET SDK 10.0.405에서 `build.ps1`을 게시 옵션 없이 실행했습니다. Portable 프로필을 사용해 별도 폴더에 단일 EXE 후보를 만들었습니다. 두 Release 빌드 모두 경고 0건·오류 0건입니다. 후보의 내장 PDB를 확인하고 이전 배포 영수증으로 교체 전 신원을 대조했습니다.

| 자체 검사 | 종료 코드 | 결과 | SKIP |
|---|---:|---|---:|
| 일반 빌드 | 0 | 294,717건 통과 | 4 |
| 단일 EXE 후보 첫 실행 | 1 | `WindowsClaudeCreditChecks.cs:521`에서 중단 | 4 |
| 같은 SHA-256의 후보 재검사 | 0 | 294,717건 통과 | 4 |

**후보 첫 실패 원인(코드로 확인, 재현 실행은 미실행)**

`WindowsClaudeCreditChecks.cs:518–522`는 ‘로그인 필요’ 표시가 나오면 곧바로 로그인 메뉴가 활성화됐는지와 `CooldownRemainingSeconds > 0`인지 확인합니다. `ApiCreditMonitor`는 ‘로그인 필요’ 상태를 먼저 공개하고, 저장된 잔액 삭제가 끝난 뒤 `finally`에서 `CooldownUntilUtc`를 설정합니다. 그사이에 검사하면 앱은 정상적으로 조회를 마무리하는 중이지만 남은 쿨다운이 0초라 검사가 실패합니다. 검사에서 쿨다운 시작까지 기다리지 않은 것이 원인입니다.

첫 실패 결과를 보존하고 같은 SHA-256의 EXE로 전체 자체 검사를 다시 실행해 통과했습니다. 각 실행에서 건너뛴 4건은 임시 파일 시스템의 심볼릭 링크 생성 제한 때문입니다.

- 빌드와 후보 기록은 `artifacts/release-2.23.6-20261226/`의 `build/20261226-183449-951/`, `candidate/`, `candidate-build.txt`, `candidate-self-test*.txt`, `candidate-pdb.json`, `deployment-receipt.json`에 있습니다.
- 교체 전 운영 앱은 2.23.5.0 한 개(PID 34072, 세션 2)였습니다. 고정 작업 네 개의 신원을 확인했습니다. Quit 종료 코드 0, 18:39:02에 운영 프로세스와 DB의 WAL·SHM이 없음을 확인했습니다.
- Smoke 요청 `a150a97ca6d74e9c87f9b230cfbd6bf3`과 결과 ID가 일치했습니다. 작업 종료 코드 0, `PayloadSha256`은 `383DBDED78557E26DAD7D9863A813CDE782655D78061D99B9D804B35253E9EF2`입니다. 세 회차의 EXE는 아래 최종 파일과 동일합니다. 첫 회차 이후 트레이 기록 증가는 없었습니다. 보고서는 `artifacts/is-a150a97c/windows-tests/after/20261226-183906-047-a117bd/`에 있습니다.

| 회차 | 종료 코드 | PASS | PNG | SMOKE_COMPLETE |
|---|---:|---:|---:|---:|
| 1 | 0 | 1,293 | 76 | 1 |
| 2 | 0 | 1,293 | 76 | 1 |
| 3 | 0 | 1,293 | 76 | 1 |

- Deploy 요청 `9024049486a3469bb4d1fafd86ca2cc7`과 결과 ID가 일치했습니다. 종료 코드 0, Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed입니다. DB·로그 백업 해시가 일치했고 알림 해제 dry-run은 종료 코드 0이었습니다. 알림 등록과 자동 시작 설정은 바뀌지 않았습니다.
- Deploy가 Run을 호출해 18:42:57에 새 앱을 시작했습니다. 18:43:04에 운영 경로의 단일 프로세스(PID 42660, 세션 2)가 응답했고 버전과 SHA-256이 후보 영수증과 일치했습니다. 복원은 필요하지 않았습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 교체 전 운영 EXE(2.23.5) 소스 | `6caa4a2130229a10206a4df805e01832129c00b5` |
| 작업 전 main(#376 병합 직전) | `d0447ccb5a1a9a9aba585e372740bea2f6c546c4` |
| 버전 변경 전 main(#389 병합 직전) | `22e0e867231652494e3a679d0a3775daf61168aa` |

| PR | PR HEAD | 병합 커밋 |
|---|---|---|
| #376 xAI 추적·로그인 회복 | `bab2a35274fbcb0b900f984565a72257ccc2559a` | `d6f568cf7d4f2c3a8bc078f94b8d6b9296dbe0af` |
| #377 Windows 로그인·로그아웃 | `5d3a81f3bb7250b9cbab0cef0a65b1cf28510022` | `7a2ad77d28a7d9108ed02b19d5c12b0c679aeb7f` |
| #378 공통 검사 | `2821bf2e66d869b14feef1963bbdf1479c3978fd` | `d3de2e17857980f70c27340d14a86dfde2b2e7cd` |
| #379 xAI 복원 보완·검사 도구 | `29d95b160fa8f7bff693e58ada57c6a06c309433` | `29975adf0a9307eedb3f7aca35a4c6e25c4382e4` |
| #380 Mac 검사 | `40634f74c6e7d052fc8d850b86434b3e2a99e0e1` | `8f5a46f9253d8c9b6f0cdd59f2bf86ce48c9a69c` |
| #381 Mac 종료 처리 | `52f52dcf7101593d207d2479b7ef81f1c3bde9c5` | `1adb5e5342ad61ad6385b30d5e8f1991d2874e12` |
| #382 Windows 검사 | `b5cc85345f05bdc809bcb27aa1a79fb02e1f8f72` | `6c2c7d348511bd3c9b8fecbc7d37f7cadd5af6ef` |
| #384 Mac 원격 크레딧 | `d3c8825f5fa3683b8e3d7e3b7d3dc52d179469f7` | `148ac0928bfff4d57ff019f6d1bb9c508f79e95b` |
| #383 삭제·횟수·만료일 | `148ac0928bfff4d57ff019f6d1bb9c508f79e95b` | `b9e2018938d6c3eddc3190f1e9ed95271771df9f` |
| #385 Windows 배포·슬롯 | `57029bc1a2c7cd9d6b551c684a65c6ffad6c0054` | `a707b5f5814acaf2cff0ee596b6587e39dd60512` |
| #386 후속 항목 기록 | `37c1516f082a353dcf41978989bf5a45c15ccd64` | `801bfb901a6e768d3557d52d40f115ee3c75d35b` |
| #388 Windows 슬롯 정리 | `e7cb57becba0901a7a300863da33216719c0b4b6` | `e89557eeb001c287b949cada977f88cfa497e227` |
| #387 조회 횟수·Mac 시작 처리 | `58449df47bb93d5c0b7795cd0abe53faa5c7527d` | `22e0e867231652494e3a679d0a3775daf61168aa` |
| #389 버전·최종 EXE 소스 | `f44978d7028467349d15e95d5596cc0470b439eb` | `d634918b2b70464bdd40d679f4295074030ab22a` |

#384는 #383 브랜치에 먼저 합쳐졌습니다. 당시 #383의 공통 수정 HEAD는 `5f9f38fd6d380322adbab67837d46402b997bc28`였습니다. #387은 Windows 합본 검사 당시 HEAD `42188919815d863f16a440ee456a6f5698088877`에 #388을 합친 뒤 표의 최종 HEAD로 main에 반영됐습니다. #389 병합 커밋이 최종 EXE의 소스입니다.

로컬 백업은 `../backups/release-2.23.6.0-20261226-184251-f6102e82/`에 있습니다. DB·로그의 해시는 로컬 백업 명세에만 남겼습니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `1BD12C46860AF3A8EF0DDD551721DB3DCD0772E45005CBA11F402016D72DC8A0` |
| previous-dist.zip | `FC6779647A1BE3C8EF1C5A341858A6D97A980DE8879CF22AC7E5BA7BA1E1F830` |
| source-before.zip | `FEC9092830134F71A6E7E600A77836B460323DF7F1D50B2F4E1070D3144CAE19` |
| source-candidate.zip | `584C6281E198F36514CDAE81DB6C31427181798588A6C0F82C3BF593EC8EE7A7` |
| deployed.exe | `C58A22281BCDD1CBC2026320A67465F7350D94A984A507BEEAB3505A51D4D594` |

2.23.5로 되돌릴 때는 Quit으로 정상 종료하고 운영 프로세스 부재와 `previous.exe`의 해시를 확인합니다. [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB와 로그를 유지한 채 EXE만 복원합니다. Run으로 실행한 뒤 단일 프로세스와 세션·버전·해시를 대조합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.6.0`
- ProductVersion `2.23.6+d634918b2b70464bdd40d679f4295074030ab22a`
- 크기 32,527,759바이트
- SHA-256 `C58A22281BCDD1CBC2026320A67465F7350D94A984A507BEEAB3505A51D4D594`

## 배포 후 사용자 확인(2026-12-26)

- Windows 사용자 확인: 정상(18:50 KST, 화면·한도 조회, Claude 크레딧 로그인 메뉴)
- 같은 시각에 사용자가 Mac의 화면과 한도 조회도 정상으로 확인했습니다.

## 수행하지 않은 검증

실제 알림 표시, 계정 로그인·로그아웃 실행, 모바일 송수신, 재부팅 후 자동 시작, 절전 복귀와 백업 복원은 확인하지 않았습니다.
