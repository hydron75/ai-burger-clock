# Windows 2.23.5 배포 기록

2026-12-24 KST에 Windows 운영 앱을 2.23.4에서 2.23.5로 교체했습니다.

## 사용자에게 보이는 변화

- **xAI 상태** — 시작할 때 캐시를 읽지 못해 다시 읽더라도, 이미 확인한 장애를 과거의 정상 상태로 덮어쓰지 않습니다. 미해결 사건 추적은 복원하되 잘못된 정상화 알림이 나가는 일을 막았습니다.
- **구독 한도** — 다음 조회 예정 시각을 5분 넘겨 조회를 시작하면 응답을 기다리는 동안에도 화면과 모바일 송신에 이전 값 표시를 유지합니다. 최신 값을 수동으로 갱신할 때는 이 표시를 붙이지 않습니다. Gemini 웹과 Antigravity가 로그인을 요구하면 저장된 한도도 지웁니다. 삭제에 실패하면 캐시 오류를 표시합니다.
- **모바일 연동** — 설정을 저장하는 도중 창을 다시 열면 저장이 끝난 설정을 표시합니다. 정상 종료할 때는 전송을 취소하고 로컬 설정 저장을 기다려 끄기 선택이 유실되지 않도록 했습니다. 크레딧 송신 안내에는 자동 조회도 포함했습니다.
- **로그인과 잔액** — Gemini 웹 설정을 읽을 수 없으면 프로필을 보존하고, 로그아웃을 마칠 때까지 로그인을 차단합니다. 설정 파일이 없는 첫 실행은 그대로 로그인할 수 있습니다. 꺼 둔 Claude·OpenAI 크레딧에 로그인하면 이전 잔액을 지운 뒤 조회를 켭니다. 60초 대기와 일일 조회 횟수는 유지합니다.
- **한도 기록** — 같은 폴더의 임시 파일에 CSV를 완성한 뒤 교체합니다. 쓰기나 교체에 실패하면 원본을 유지합니다.

## 변경 파일

- 기존 공통 원본과 검사(#371) — `AccountQuotaMonitor.cs`, `StatusMonitor.cs`, `QuotaP0CharacterizationTests.cs`, `XaiStatusTests.cs`.
- 기존 Windows 앱과 검사(#371·#372) — `WindowsQuotaExportChecks.cs`, `WindowsQuotaExportService.cs`, `WindowsQuotaExportUiChecks.cs`, `WindowsQuotaExportWindow.cs`, `TrayApplicationContext.cs`, `TrayApplicationContext.GeminiWeb.cs`, `WindowsGeminiWebAccess.cs`, `WindowsGeminiWebChecks.cs`, `WindowsClaudeCredits.cs`, `WindowsClaudeCreditChecks.cs`, `SelfTest.cs`. 새 검사 파일은 `WindowsQuotaHistoryChecks.cs`입니다.
- 버전(#373) — Windows는 `AiBurgerClock.csproj`의 버전 세 필드를 바꿨습니다. #370의 Mac 전용 변경은 Windows EXE에 포함되지 않습니다.
- 기록 — `MAINTENANCE_2_23_5.md`를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `AGENTS.md`를 갱신했습니다. [2.17.0 기록](docs/archive/MAINTENANCE_2_17_0.md)을 보관 폴더로 옮겼습니다.

## 검증과 배포

- 교체 전 운영 경로에서 2.23.4.0 프로세스 한 개(PID 55496, 세션 2)가 응답했습니다. 이전 영수증과 파일의 SHA-256이 일치했습니다. 기존 대화형 예약 작업 네 개의 실행 대상과 권한을 확인하고 그대로 사용했습니다.
- .NET SDK 10.0.405에서 `build.ps1`을 게시 옵션 없이 실행했습니다. Portable 프로필로 단일 EXE 후보를 별도 폴더에 게시했습니다. 두 빌드 모두 경고 0건·오류 0건, 일반 빌드와 후보의 `--self-test`는 각각 294,544건 통과·종료 코드 0입니다. 심볼릭 링크 생성 제한으로 각각 4건을 건너뛰었습니다.
- `artifacts/release-2.23.5-20261224/` 아래 `build/20261224-194407-429/`, `candidate/`, `publish.txt`, `self-test.txt`, `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`에 결과를 남겼습니다.
- Quit 종료 코드 0. 19:46:11 KST에 운영 프로세스가 없고 DB의 WAL·SHM이 없음을 확인했습니다.
- Smoke 요청 `5d61510b2ef147f3aab8e14fe6c856d7`과 결과 ID가 일치했습니다. EXE 해시는 아래 최종 파일과 같고 `PayloadSha256`은 `71254BEAE2AEF45E122245C0F8DD5158608427C398A93325F1F0426F4C0A1B24`입니다. 작업 종료 코드 0, 첫 회차 이후 트레이 기록 증가 없음. `artifacts/is-5d61510b/windows-tests/after/20261224-194614-629-840d2a/`의 회차별 결과를 대조했습니다. 192 DPI(200%)에서 크레딧 송신 안내 문구가 잘리지 않았습니다.

| 회차 | 종료 코드 | 통과 | PNG | SMOKE_COMPLETE |
|---|---:|---:|---:|---:|
| 1 | 0 | 1,289 | 76 | 1 |
| 2 | 0 | 1,289 | 76 | 1 |
| 3 | 0 | 1,289 | 76 | 1 |

- Deploy 요청 `ac8720db1ab64bb287b6c78db907d7c5`과 결과 ID가 일치했습니다. 종료 코드 0, Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed입니다. 실행 전 DB·로그와 백업을 대조했습니다. 알림 등록과 자동 시작 설정은 그대로 유지했습니다.
- Deploy가 Run을 호출해 19:49:48 KST에 새 앱을 시작했습니다. 19:49:55 KST에 운영 경로의 단일 프로세스(PID 59928, 세션 2)가 응답했습니다. 버전과 SHA-256이 후보 영수증과 일치해 복원은 필요하지 않았습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 교체 전 운영 EXE · 2.23.4 | `eb930a201f5b670c1051d0a4404a8f3c202fb3b2` |
| 작업 전 main · #371 병합 직전 | `e299383f5edcb8ca2fcf831549e09b7d3e6986b7` |

| PR | PR HEAD | main 병합 |
|---|---|---|
| #371 공통 상태·한도 | `016af636b06b0a2ab3bae79b0d3d403cd84310b9` | `3df02d4e1d5ed60e225af45daa5a6402fff591e0` |
| #372 Windows 수정·합본 검증 | `06c470b8362b510277ad70f8fbbdfbec88a11624` | `f3513e716dde8ba4c5c22b65274a88e553162876` |
| #370 Mac 전용 | `8fafba5935c8232600be0a0d1f7dc353a27fec2e` | `caf1cfe9419ec721cb3d204141cb42059ee856b0` |
| #373 버전 변경·최종 EXE 소스 | `74075c9b2aa5e1d277264e197b8d90df69adf2d0` | `6caa4a2130229a10206a4df805e01832129c00b5` |

로컬 백업은 저장소 기준 `../backups/release-2.23.5.0-20261224-194943-53f52afd/`에 있습니다. DB·로그는 로컬 백업 명세에 보관하고 아래에는 EXE와 ZIP의 SHA-256만 적습니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `AAB119C8953691C144B7006E8A5DA4C9798CAE118B17406D5B6EEA70F5B05782` |
| previous-dist.zip | `4C128A7670422BC306AEFDF51EC8F43CEFE982D90B1A6610717B924C72DC5F0B` |
| source-before.zip | `CA2015FA8D1A2ED30D88730B351F05BF320A530447A1C9AFC465D22E7136E8E5` |
| source-candidate.zip | `FEC9092830134F71A6E7E600A77836B460323DF7F1D50B2F4E1070D3144CAE19` |
| deployed.exe | `1BD12C46860AF3A8EF0DDD551721DB3DCD0772E45005CBA11F402016D72DC8A0` |

2.23.4로 되돌릴 때는 Quit으로 정상 종료한 뒤 운영 프로세스가 없는지 확인합니다. `previous.exe` 해시를 대조하고 [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB·로그를 유지하며 EXE를 복원합니다. Run으로 실행한 뒤 단일 프로세스와 세션·버전·해시를 확인합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.5.0`
- ProductVersion `2.23.5+6caa4a2130229a10206a4df805e01832129c00b5`
- 크기 32,421,263바이트
- SHA-256 `1BD12C46860AF3A8EF0DDD551721DB3DCD0772E45005CBA11F402016D72DC8A0`

## 수행하지 않은 검증

교체 후 운영 앱 화면은 2026-12-24 20:03 KST에 사용자가 정상으로 확인했습니다. 실제 알림 노출, 계정 로그인과 한도 조회, 모바일 송수신은 확인하지 않았습니다. 재부팅 후 자동 시작, 절전 복귀와 백업 복원도 시험하지 않았습니다.
