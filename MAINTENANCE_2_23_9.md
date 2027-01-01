# Windows 2.23.9 배포 기록

2027-01-01에 Windows 운영 앱을 2.23.8에서 2.23.9로 교체했습니다. 시각은 모두 KST입니다.

## 사용자에게 보이는 변화

- **트레이와 상태 창(#420·#422)** — 트레이 툴팁에는 다음 전환까지 남은 시·분을 표시합니다. 1분 미만은 `00:00`이며 메뉴와 상태 창에는 초까지 표시합니다. 닫힌 메뉴와 숨은 창은 매초 다시 그리지 않고 열 때 최신 상태를 반영합니다. 앱을 종료할 때 진행 중인 Gemini 작업을 기다리고 크레딧 전송 연결을 정리합니다.
- **한도와 상세 팝업(#417)** — 상세 팝업을 다시 그릴 때 내용·화면 배율·표시 영역이 같으면 줄 배치를 재사용합니다. 표시할 값이 그대로인 한도 막대는 불필요한 다시 그리기를 줄였습니다.
- **숨은 웹 조회(#419)** — 크레딧 세 곳과 Gemini 웹은 순서대로 조회하며 프로필별로 WebView2 환경을 재사용합니다. 대기열은 최대 3분, 각 조회는 30초로 제한합니다. 조회가 취소돼도 끝나지 않는 작업은 정리 유예 2초 뒤 다음 조회에 자리를 넘깁니다. 잠깐 나타나는 로그인·확인 문구로 조회를 일찍 끝내지 않습니다. AI Studio는 이 대기열을 거치지 않고 별도 프로필로 조회해 60초 제한을 그대로 씁니다.
- **알림 기록과 이미지(#421)** — 알림 진단 기록을 백그라운드에서 순서대로 저장하고, 고정 알림 이미지의 크기와 수정 시각이 같으면 검사 결과를 재사용합니다. 알림 요청과 대체 풍선 알림은 UI 스레드에서 처리합니다.
- **버전(#423)** — Windows 버전을 2.23.9로 올렸습니다. Mac 버전 변경도 같은 PR에 포함됐습니다.

## 변경 파일

- 기존 수정 — #417의 `AccountQuotaView.cs`, `QuotaBalanceBar.cs`, `QuotaDetailPopup.cs`, `QuotaLayoutChecks.cs`, `StatusDetailController.cs`, `StatusToolTipUiChecks.cs`, `StatusWindow.cs`, `WindowsQuotaExportWindow.cs`.
- 기존 수정 — #419의 `TrayApplicationContext.cs`, `WindowsAiStudioStatusReader.cs`, `WindowsClaudeCreditChecks.cs`, `WindowsClaudeCreditWeb.cs`, `WindowsGeminiWebSession.cs`, `WindowsWebProfile.cs`.
- 기존 수정 — #420의 `QuotaEarlyResetUiChecks.cs`, `TrayApplicationContext.ClaudeAuth.cs`, `TrayApplicationContext.GeminiWeb.cs`, `TrayApplicationContext.cs`, `WindowsClaudeCreditChecks.cs`, `WindowsClaudeCredits.cs`, `WindowsCreditExportBridge.cs`, `WindowsGeminiWebUiChecks.cs`, `WindowsQuotaExportService.cs`.
- 기존 수정 — #421의 `AccountQuotaView.cs`, `StatisticsWindow.cs`, `StatusWindow.cs`, `TrayApplicationContext.cs`, `WindowsClaudeCredits.cs`, `WindowsGeminiWebAccess.cs`, `WindowsNotificationChecks.cs`, `WindowsNotificationImages.cs`, `WindowsQuotaExportSettings.cs`, `WindowsQuotaNotificationChecks.cs`, `WindowsQuotaNotificationDelivery.cs`, `WindowsQuotaToast.cs`, `WindowsQuotaToastRegistration.cs`, `WindowsWarningLog.cs`.
- 기존 수정 — #422의 `AccountQuotaUiChecks.cs`, `HolidayUiChecks.cs`, `SmokeTest.cs`, `TrayApplicationContext.cs`, `BACKLOG.md`, `MACOS_UI_PLAN.md`, `README.md`와 #423의 `AiBurgerClock.csproj`, `Mac/AiBurgerClock.Mac.csproj`.
- 기록 갱신 — `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `AGENTS.md`와 [2.21.0 기록](docs/archive/MAINTENANCE_2_21_0.md)의 보관 위치 및 상대 링크.
- 신규 — `MAINTENANCE_2_23_9.md`.

## 합본 화면 검사에서 발견한 문제

첫 합본의 Smoke 1회차는 1,159건 통과 뒤 `QuotaEarlyResetUiChecks`에서 한 건 실패해 종료 코드 1로 중단했습니다. 숨은 창의 자동 갱신을 줄인 뒤에도 검사는 이전 방식대로 바로 상세 문구를 읽었습니다. 그 결과 마우스 도움말과 접근성 설명에서 세션 이력을 찾지 못했습니다.

#420에서 검사가 상세 문구를 읽기 전에 `context.RefreshStatus(false)`를 호출하도록 했습니다. 이때 기존 검사 조건과 앱 코드는 유지했습니다. 수정 후 합본은 3회 모두 1,297건 통과, 종료 코드 0이었습니다. 첫 기록은 `artifacts/is-a258b32e/windows-tests/after/`, 수정 후 기록은 `artifacts/is-31a6d684/windows-tests/after/`에 있습니다. 이후 #419에서 AI Studio를 대기열에서 분리해 최종 후보로 세 번 다시 검사했습니다.

## 최종 후보 검증과 운영 교체

- .NET SDK 10.0.405로 Release 빌드와 별도 후보 폴더 대상 Portable 게시를 마쳤습니다. 경고 0건, 오류 0건이며 내장 PDB와 소스 커밋을 확인했습니다. 단일 EXE의 self-test는 공통 293,301건과 Windows 전용 1,609건, 총 294,910건 통과, 종료 코드 0입니다. 임시 파일 시스템의 링크 생성 제한으로 조회 주기·조기 초기화 진단의 파일·폴더 링크 검사 4건을 건너뛰었습니다.
- 세션 2에서 2.23.8.0 한 개가 실행 중이었습니다. Quit 종료 코드 0과 프로세스 부재를 확인했습니다. 앱이 꺼진 시각은 17:44:25.116, 다시 켜진 시각은 17:47:33.408로 중단 시간은 188.292초였습니다.
- 후보와 Smoke 슬롯의 EXE·전체 파일 해시가 일치했습니다. 세 회차의 트레이 기록 증가 검사도 통과했습니다.

| Smoke 회차 | 종료 코드 | PASS | SKIP | 소요 시간 | SMOKE_COMPLETE |
|---|---:|---:|---:|---:|---:|
| 1 | 0 | 1,297 | 0 | 55.50초 | 1회 |
| 2 | 0 | 1,297 | 0 | 55.32초 | 1회 |
| 3 | 0 | 1,297 | 0 | 55.02초 | 1회 |

- Smoke와 Deploy의 요청 ID가 각각 결과와 일치했고 두 작업 모두 종료 코드 0이었습니다. 중간에 앱을 켜지 않고 Deploy에서 영수증·사전 검사·백업·교체·대조·실행 6단계를 통과했습니다. 백업 시 WAL·SHM 부재와 백업 해시를 확인했습니다. 자동 시작 경로와 알림 등록 대상은 유지됐고 알림 해제 dry-run은 변경 없이 종료 코드 0이었습니다.
- Deploy가 Run을 호출한 뒤 세션 2에서 2.23.9.0 한 개가 실행됐습니다. 운영 EXE의 SHA-256이 후보 영수증과 일치했습니다. 빌드와 영수증 기록은 `artifacts/windows-2.23.9-3ef0879/`, 최종 Smoke 기록은 `artifacts/is-9e46c78b/windows-tests/after/`에 있습니다.

## 재실행 뒤 확인

- DB 무결성 검사에 통과했고 공식 상태 4곳과 한도 5곳이 갱신됐습니다. Google AI 상세 팝업에서 AI Studio의 개별 응답과 재실행 뒤 확인 시각도 대조했습니다.
- 17:51에 사용자가 Windows 트레이 툴팁의 시·분 표시와 깜빡임 여부를 확인하고 정상이라고 답했습니다.
- 18:11 자동 조회 뒤 저장된 크레딧 성공 시각을 읽기 전용으로 확인했습니다. Claude 18:11:04, OpenAI 18:11:08, Google AI 18:11:12에 모두 성공했습니다.
- 재실행부터 18:11 자동 조회 이후 점검까지 경고는 xAI 판정에서 제외한 구성 요소를 기록한 진단 1건이었습니다. 추가 경고나 앱 관련 Windows 오류 이벤트는 없었습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE 소스 | `0dbe34195a0fa7b2a03380aeaaa829670abb6aba` |
| 작업 전 main | `4983840fdae78da4189e5f462ec6b95a95eeda5f` |
| 첫 합본 검사 | `bb239674f096f66f0208ca199ec505c0caaf5695` |
| #420 검사 수정 후 합본 | `5add783aee9aa8f6f319b2d37d698c2373c40675` |
| #417 HEAD | `4d98d54f8420fd6fdf24f173ae05dde9bed57d24` |
| #417 병합 | `cfdb2bd665c928a12fe2787d37a622eeb21457cb` |
| #421 HEAD | `7e73bcd7737975e7cd645799f6347124fe4adf27` |
| #421 병합 | `79c91c89d94158ee80f791cb5caa9dea9ebaabe0` |
| #422 HEAD | `8041da0b7b6b028ad0d6946cd79c93eae00e73cf` |
| #422 병합 | `2587cd5287fce9c755e7e4b3d2b0ad3eac7f143d` |
| #420 HEAD | `8aa953052fbec94e4158da3b843d67a2909ae9a7` |
| #420 병합 | `54fb41afd52e68e37a94c575bcf20b5130ec9ee2` |
| #423 버전 변경 HEAD | `473a5d0d12b4a97d81c80f8017c733c34a501c00` |
| #423 병합 | `84f9bfdb30fe8d8735a2c7d526d74a1a1c75579b` |
| #419 최종 HEAD | `a25f6f4dd70ccd274fef15362275692d55a530ca` |
| #419 병합 및 최종 EXE 소스 | `3ef0879d3d90aec3b97f98e931c08afb06798187` |

로컬 백업은 `../backups/release-2.23.9.0-20270101-174728-3ae2d923/`에 있습니다. `data/burgerclock.db`와 `data/logs/`의 해시는 로컬 명세에만 보관합니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `9C68CE4F21B0715DADA37B87C463B86949A125C8DF1676F16CE051CB20F8FA13` |
| previous-dist.zip | `03483F795D83869EF26666E0A5D4689D958A582E595C876C620386B70DD146B0` |
| source-before.zip | `2FFFFF5DA0CA23A9C7520DF0CA7A67AEC0F0E1B8880E98D743BB92D9F6B8AF65` |
| source-candidate.zip | `7CC9F7626021B47D153DB4B74DBD215A237E9153341E563720FA50E336CAAF6F` |
| deployed.exe | `462D879258F42634D0C21BA487FE5FF1241BD65C0928567BFCD6D834252B2598` |

2.23.8로 되돌릴 때는 Quit으로 정상 종료한 뒤 프로세스 부재와 `previous.exe`의 해시를 확인합니다. [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB와 로그는 유지하고 EXE만 복원합니다. Run으로 다시 켜서 프로세스 수·세션·버전·해시를 대조합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.9.0`
- ProductVersion `2.23.9+3ef0879d3d90aec3b97f98e931c08afb06798187`
- 크기 32,605,583바이트
- SHA-256 `462D879258F42634D0C21BA487FE5FF1241BD65C0928567BFCD6D834252B2598`
- PayloadSha256 `6E72359477DAA32C121E8CDDBB05F560284CA20D7519493D2A37D497629C7F38`

## 수행하지 않은 검증

실제 알림 노출, 계정 로그인·로그아웃, 모바일 송수신, 재부팅 후 자동 시작, 절전 복귀와 백업 복원은 확인하지 않았습니다.
