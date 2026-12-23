# Windows 2.23.4 배포 기록

2026-12-24 KST에 Windows 운영 앱을 2.23.3에서 2.23.4로 교체했습니다.

## 사용자에게 보이는 변화

- **공식 상태** — OpenAI의 광고 제외 규칙을 독립된 낱말에만 적용합니다. 같은 구성 요소를 여러 출처에서 다르게 보고하면 관련 관측을 모두 확인합니다. Claude Console과 API가 함께 언급된 장애도 API 영향을 살핍니다. AI Studio 장애가 해결되기 전에 앱을 다시 열면, Workspace가 정상이어도 Studio 정상 응답을 받을 때까지 CHECK를 유지합니다. xAI는 추적 복원에 실패하면 복원을 재시도하고, 같은 ID의 해결과 범위 불명인 진행 사건이 겹치면 추적을 유지합니다.
- **API 크레딧** — OpenAI가 날짜만 제공한 만료일에는 KST 당일 잔액과 ‘오늘 만료’를 함께 표시합니다. 다음 날부터 만료 경고를 적용합니다. 로그인이 필요해지면 캐시 삭제가 지연되거나 실패해도 재시작 뒤 이전 잔액을 표시하거나 다시 보내지 않습니다.
- **모바일 송신** — 이전 버전에서 켜 둔 연동은 유지합니다. 이전 버전에서 꺼 둔 주소는 토큰 교체 도중 중단된 설정과 구분할 수 없어 토큰을 다시 입력해야 합니다. 주소를 바꾸면 해당 주소의 토큰을 저장한 뒤 테스트 전송할 수 있습니다. 여러 제공사의 조회와 끄기·로그아웃이 겹칠 때 이전 잔액이 뒤늦게 전송되지 않도록 대기 자료를 정리하고 순서대로 보냅니다.
- **시작과 종료** — 공휴일 보정 설정을 확인할 때까지 전환 알림을 보류합니다. 시작 중 선택한 사용 기록은 선택 당시의 시각과 공식 상태에 처음 읽은 공휴일 정책을 적용하며, 정상 종료 전에 저장을 마칩니다.

## 변경 파일

- 기존 공통 원본과 검사(#356·#358·#360) — `ApiCreditPanelModel.cs`, `ApiCreditPanelModelTests.cs`, `ProviderStatusClient.cs`, `StatusMonitor.cs`, `UsageStore.cs`, `XaiStatusFeed.cs`, `ProviderStatusTests.cs`, `AiStudioStatusTests.cs`, `XaiStatusTests.cs`, `ApiCreditMonitor.cs`, `ApiCreditMonitorTests.cs`.
- 기존 Windows 앱과 검사(#361~#363) — `WindowsCreditExportBridge.cs`, `WindowsQuotaExportService.cs`, `WindowsQuotaExportSettings.cs`, `WindowsQuotaExportTransport.cs`, `WindowsQuotaExportWindow.cs`, `WindowsQuotaExportChecks.cs`, `WindowsQuotaExportUiChecks.cs`, `TrayApplicationContext.cs`, `HolidayUiChecks.cs`, `WindowsNotificationChecks.cs`, `SmokeTest.cs`, `WindowsClaudeCredits.cs`, `WindowsClaudeCreditChecks.cs`.
- 기존 검사·배포 도구(#363) — `test-windows.ps1`, `tools/`의 `Manage-WindowsRuntimeTasks.ps1`, `WindowsInteractiveTask.ps1`, `Invoke-WindowsSmokeTask.ps1`, `Invoke-WindowsDeployTask.ps1`, `Test-WindowsBuildScripts.ps1`, `Test-WindowsDeployment.ps1`. 새 도구는 `tools/WindowsSmokePayload.ps1`, `tools/Test-WindowsInteractiveTask.ps1`입니다.
- 버전(#364) — Windows는 `AiBurgerClock.csproj`의 세 필드를 변경했습니다. #357·#359의 Mac 전용 변경과 Mac 버전은 Windows EXE에 포함되지 않습니다.
- 기록 — `MAINTENANCE_2_23_4.md`를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `AGENTS.md`를 갱신했습니다. 2.16.4 기록을 [보관 폴더](docs/archive/MAINTENANCE_2_16_4.md)로 옮겼습니다.

## 검증과 배포

- 기존 운영 앱은 세션 2의 2.23.3.0 한 개(PID 47112)였습니다. 기존 Run 작업이 실행 중이어서 작업 전환을 보류했습니다. 06:34 KST 사용자 트레이 종료 통보 뒤 운영 프로세스 0개와 Run 종료 코드 0, 작업 네 개의 대기 상태를 확인했습니다. Quit은 실행하지 않았습니다.
- 기존 정의 4개를 `artifacts/release-2.23.4-20261224/tasks-before/`에 백업했습니다. MSI PowerShell 7에서 `Unregister`와 `Register`를 각각 `-WhatIf`로 확인하고 등록 해제와 재등록을 마쳤습니다. 모두 현재 사용자·Interactive·Limited, 트리거 0개·동작 1개입니다. 실행 파일·인자·작업 폴더가 새 정의와 일치했습니다. Smoke·Deploy는 저장소 상태를 검사한 뒤 작업 스크립트를 엽니다.
- `python -B tools/check_repo_invariants.py` 통과. 기본 환경에서 NuGet 취약성 목록 연결 실패(NU1900)로 두 차례 중단됐습니다. 네트워크 접근 승인 뒤 취약성 검사를 유지하고 같은 소스로 다시 빌드했습니다.
- .NET SDK 10.0.405, `build.ps1`(게시 옵션 없음) Release 경고 0건·오류 0건. Portable 프로필의 출력 위치를 `artifacts/release-2.23.4-20261224/candidate/`로 지정해 별도로 게시했습니다. 두 빌드 모두 `-warnaserror`를 적용했습니다. 일반 빌드와 단일 EXE의 자체 검사는 각각 294,475건 통과·종료 코드 0입니다. 각 실행에서 심볼릭 링크 생성 제한으로 4건을 건너뛰었습니다.
- 같은 배포 폴더의 `build/20261224-063738-414/`, `publish.txt`, `self-test.txt`, `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`에 근거를 남겼습니다. 2.23.3 원본 영수증과 운영 파일의 신원이 일치했고 Smoke 직전에 DB의 WAL·SHM이 없었습니다.
- 새 고정 Smoke 작업은 두 해시와 요청 ID `f4e0278e9d984ab4adf1114a3d9bebe9`를 대조했습니다. EXE의 SHA-256은 아래 최종 파일과 같고, `PayloadSha256`은 `84E0494626E816AEA653FE8F657FB19AAF73648B347AF1D84B656EAF26569C11`입니다. 작업 종료 코드 0, 첫 회차 이후 트레이 기록 증가 없음. [검사 절차](WINDOWS_TEST_RUNNER.md)에 따라 `artifacts/is-f4e0278e/windows-tests/after/`의 요약과 회차별 로그를 대조했습니다.

| 회차 | 종료 코드 | 통과 | PNG | SMOKE_COMPLETE |
|---|---:|---:|---:|---:|
| 1 | 0 | 1,288 | 76 | 1 |
| 2 | 0 | 1,288 | 76 | 1 |
| 3 | 0 | 1,288 | 76 | 1 |

- Deploy 요청 `f2ba3626fa8c4dd6932b2e778c37b4be`과 결과 ID가 일치했습니다. 작업 종료 코드 0, Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed입니다. 기존 데이터 경로와 백업 해시를 확인했습니다. 알림 등록 대상이 그대로이고 해제 모의 검사도 변경 없이 종료했습니다. 자동 시작 설정은 변경하지 않았습니다.
- Deploy 내부에서 06:43:31 KST에 Run을 요청했습니다. 06:43:43 KST에 운영 경로에서 세션 2의 단일 프로세스(PID 58028)가 응답했습니다. 파일 버전과 SHA-256은 영수증과 일치했고 복원은 필요하지 않았습니다. 모바일 송신 설정은 교체 전후 모두 켜져 있었습니다. 설정 파일에서 활성 여부까지만 확인했습니다.
- 2026-12-24 06:45 KST에 사용자가 Windows 2.23.4 운영 앱의 실제 화면이 정상임을 확인했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE · 2.23.3 | `55f340a579db1caded4bd74f3925973421c6876c` |
| 작업 전 main · #356 병합 직전 | `50997e8d785bb73e76302617d6ced691a08dfcdf` |
| #357~#363 합본 Windows 검증 HEAD | `1bd6675778e48783d0b42b98bd9aacec6658c087` |

| PR | PR HEAD | main 병합 |
|---|---|---|
| #356 OpenAI 만료 당일 | `a923d2102c44909fb0fa8e9e41643e327bf2b719` | `c58843e1bb32f0534e28e50155d4c406eff84c6f` |
| #357 Mac 앱 | `b7837e1403b0cb8e60c1a8183a2fee98ed554529` | `07d859151e1ce30273b0060fe83473eaa6266f79` |
| #358 공식 상태 | `4be3982ed65189188123e8d2d152e647c255e24f` | `7f2d835ebb2be766b2bb42dffcafb22e4a9fc9b0` |
| #359 Mac 검사 도구 | `bbcf09f58385b72921eb1d9c89c64c21dc7ae38d` | `5a908af15a5e1068f0aa458451ab3501e16c946f` |
| #360 크레딧 로그인 상태 | `5ae73de6ce1735700da1f870c67ee14cd2158743` | `214b329afe706f5c467856342a4558dd5702828f` |
| #361 모바일 송신 | `a27ea0ec011dece119b049efa84a1ad5e2e1fba6` | `1683ac6368e0d2511925a5ec1150a1fd37f99677` |
| #362 시작 중 기록 | `415c75a7964fa20e5e70d97fca41740bed84be2a` | `f61613f6093e1968aa15159e7a29fd55daaeed14` |
| #363 Smoke·배포 도구 | `28e7081e054e44c26cc5b73e514eb6be76958f28` | `0130373ba9b4fe0e0ff9d7ca5c8a86e2e017da28` |
| #364 버전 변경·최종 EXE 소스 | `a98876a6d8ef7e8dc23e70972367391c2a3bd506` | `eb930a201f5b670c1051d0a4404a8f3c202fb3b2` |

로컬 백업은 저장소 기준 `../backups/release-2.23.4.0-20261224-064326-bed6ff02/`에 있습니다. 기존 DB와 로그는 배포 도구가 백업 명세와 대조했습니다. 아래는 EXE와 ZIP의 SHA-256입니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `4C2734954978485E700354EE78612C758ADBC5FAAF14071DE3C55C6FDA944200` |
| previous-dist.zip | `B2156FCE8654BC185EC12E05B3C362FD904BDF715ACD371B9E130E7DC9E2579B` |
| source-before.zip | `A738A064B2D606EBEB8E17CDDABED5E3478526FC4B0BAA1346E8D532320663D4` |
| source-candidate.zip | `CA2015FA8D1A2ED30D88730B351F05BF320A530447A1C9AFC465D22E7136E8E5` |
| deployed.exe | `AAB119C8953691C144B7006E8A5DA4C9798CAE118B17406D5B6EEA70F5B05782` |

2.23.3으로 되돌릴 때는 Quit으로 정상 종료하고 운영 프로세스가 없는지 확인합니다. 백업의 `previous.exe` 해시를 대조하고 [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB·로그를 유지하면서 EXE를 복원합니다. Run으로 재실행한 뒤 프로세스 수·세션·버전·해시를 확인합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.4.0`
- ProductVersion `2.23.4+eb930a201f5b670c1051d0a4404a8f3c202fb3b2`
- 크기 32,372,111바이트
- SHA-256 `AAB119C8953691C144B7006E8A5DA4C9798CAE118B17406D5B6EEA70F5B05782`

## 수행하지 않은 검증

교체 뒤 알림이 실제로 표시되는지와 모바일 송수신이 정상인지 확인하지 않았습니다. 재부팅 후 자동 시작, 절전 복귀와 백업 복원은 확인하지 않았습니다. 재등록한 Quit 작업도 실행하지 않았습니다. 모바일 사이트 게시는 이번 배포 범위에서 제외했습니다.
