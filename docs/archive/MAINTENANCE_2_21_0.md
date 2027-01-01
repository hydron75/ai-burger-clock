# Windows 2.21.0 배포 기록

2026-12-13 KST에 Windows 2.20.0에서 2.21.0으로 교체했습니다.

## 변경 범위와 파일

#311에서 API 크레딧의 사용률과 마지막 조회 시점의 기간 경과율을 공통 모델로 계산하도록 했습니다. #312에서 Windows 한도 화면에 제공사별로 만료가 가까운 순서대로 최대 3개 바를 표시합니다. 같은 종류·이름·통화의 반복 지급분은 합산하고, 이름이 없으면 개별로 표시합니다. 합산한 바의 경과율은 부여액을 기준으로 가중 평균합니다. 이전 값이거나 날짜가 부족하면 경과선을 숨깁니다. 잔액이 남은 항목이 만료되면 바 대신 다시 조회하라는 안내를 표시합니다.

[API 크레딧 계약](../../API_CREDITS_EXPORT.md) v2에는 부여 시각과 이름을 대신하는 그룹 번호가 추가됐습니다. 비공개 모바일 사이트 v27을 먼저 배포해 v1과 v2를 함께 수신합니다. 기존 구독 한도 v3와 크레딧 송신 선택 방식은 유지했습니다.

- 기존 공통 파일 수정 — `ApiCreditModels.cs`, `ApiCreditPages.cs`, `ApiCreditPanelModel.cs`, `ApiCreditExport.cs`, `UsageStore.ApiCredits.cs`, `API_CREDITS_EXPORT.md`.
- 기존 검사·프로젝트 파일 수정 — `ApiCreditPageTests.cs`, `ApiCreditPanelModelTests.cs`, `ApiCreditExportTests.cs`, `ApiCreditStorageTests.cs`, `SharedTestSuite.cs`, `Shared.Tests/AiBurgerClock.Shared.Tests.csproj`, `AiBurgerClock.csproj`.
- 신규 합성 사례 — `testdata/api-credits-export-v2/cases.json`.
- 기존 Windows 파일 수정 — `AccountQuotaView.cs`, `WindowsClaudeCreditChecks.cs`. #315에서 `AiBurgerClock.csproj`의 버전 세 필드를 올렸습니다.
- 배포 기록 — 이 문서를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신했습니다.

## 빌드와 검사

- .NET SDK 10.0.405로 Release 빌드 후 Portable 프로필로 후보 폴더에 직접 게시했습니다. 두 명령 모두 `-warnaserror` 적용, 경고·오류 0건, 종료 코드 0.
- 단일 EXE `--self-test` 종료 코드 0, 294,159건 통과. API 크레딧 계약·원격 클라이언트 173건과 Windows 크레딧 96건을 포함합니다. 임시 파일 시스템의 심볼릭 링크 생성 제한으로 진단 검사 4건은 생략했습니다.
- `artifacts/release-2.21.0-preparation-20261213/`에 빌드·게시 및 자체 검사 결과, `candidate-pdb.json`(`EmbeddedPdb=true`), `deployment-receipt.json`을 보관합니다. 이전 신원은 2.20.0 원본 영수증에서 가져왔습니다.
- 사이트 v27 합성 검사 140건 통과. 서비스 토큰 GET은 크레딧 200, 구독 한도·공식 상태·홈은 각각 403이었습니다.

## 대화형 예약 작업

- Quit 종료 코드 0. 16:55:37 KST에 이전 운영 프로세스(PID 13592, 세션 2)의 종료, 남은 프로세스 0개와 DB WAL·SHM 부재를 확인했습니다.
- Smoke 요청 `25a1706bb74d4b70a27eb8bbe9d64ca5`과 결과 ID 일치, 종료 코드 0. 고정 after 슬롯에서 세 번 모두 종료 코드 0, 각 1,276건 통과, PNG 76개. 첫 실행 이후 트레이 기록 증가 0건. 보고서는 `artifacts/is-25a1706b/windows-tests/after/`에 있습니다.
- Deploy 요청 `591fc91e5cab44a1bdd1d634d317f4e0`과 결과 ID 일치, 종료 코드 0, `Succeeded=true`, `Failure=null`. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed. 실제 데이터 경로와 WAL·SHM 부재를 확인하고 백업 해시를 대조했습니다. 알림 등록 대상과 자동 시작 경로는 유지됐습니다. 등록 해제 dry-run은 종료 코드 0, 변경 없음. 실제 등록·해제와 복원은 하지 않았습니다.
- 16:59:17 KST에 Deploy 내부 Run이 시작한 운영 프로세스 1개(PID 44860, 세션 2)가 응답 중이고 EXE 신원이 영수증과 일치했습니다. Run은 상주 중이라 종료 코드는 없습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| #311 작업 전 main | `f4c62fe1ce5353b0b164812727dcfb4e02c3b381` |
| #311 검증 HEAD | `14b50950283b40b292288eb024cbdd3b6e3810cb` |
| #311 병합 | `58b67f2ee3224cdb66c1274ff13458051f36dcd7` |
| #312 검증 HEAD | `45b6e12d0124a6f918042a888142185fc601d3c2` |
| #312 병합 | `86cb22aafc10251ed86398cb438ecd030def4c0c` |
| 버전 변경 전 main | `066e26b20b525950fa77493191b75d9cdc1cc68f` |
| #315 버전 변경 및 검증 HEAD | `ec2c2bde9000c0d332c4e8bc51055c8f713ec72c` |
| #315 병합 | `a5a28bc9114cd82636e9d96f32033055665dc1b8` |
| 배포 시 main 및 최종 EXE 소스 | `98d771e4003a5c288b87c5f7c948743e03965fa5` |

#315 병합 이후 차이는 Mac 프로젝트와 Mac README뿐입니다. 이전 운영 EXE의 소스는 `af0d1c6a47054d3c6a09816e56e7513bc66686dd`입니다.

DB를 포함한 백업은 로컬 `../backups/release-2.21.0.0-20261213-165912-498ed416/`에 보관합니다.

| 파일 | SHA-256 |
|---|---|
| `previous.exe`, `replaced.exe` | `7261A0B622C4B2439F4ECDA510CEBFA3182003970D55E66D164F93138AC675EF` |
| `previous-dist.zip` | `CBE5F87B63F08D4639CD1A712B8C20556A85355AA60C072E3F73512D4A337427` |
| `source-before.zip` | `FFAC23C07574A9FEF8F47A3D47F12D650A10DADFF1B33FAC54B97921B168976C` |
| `source-candidate.zip` | `57AD1E9126D50231FA8B59FFC0D2B83642B94A995D75EAC44989B1F37C6A628A` |
| `deployed.exe` | `E8D22D8E3BF5EDD854E41CC077CF4FCC38B957B41D0FC08BA9F31A5361FDCC32` |

2.20.0으로 되돌릴 때는 Quit으로 정상 종료한 뒤 `previous.exe`의 해시를 대조하고 [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- `dist/win-x64/AI Burger Clock.exe` · 32,183,695바이트
- FileVersion `2.21.0.0`
- ProductVersion `2.21.0+98d771e4003a5c288b87c5f7c948743e03965fa5`
- SHA-256 `E8D22D8E3BF5EDD854E41CC077CF4FCC38B957B41D0FC08BA9F31A5361FDCC32`

## 수행하지 않은 검증

운영 앱에서 실제 크레딧 바 표시, 수동 조회 이후 v2 송수신과 모바일 화면, 재부팅 후 자동 시작, 절전 복귀, 실제 알림 노출은 이번 배포에서 확인하지 않았습니다.
