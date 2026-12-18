# Windows 2.23.1 배포 기록

2026-12-18 KST에 Windows 2.23.0을 2.23.1로 교체했습니다.

## 사용자에게 보이는 변화

- **Antigravity 한도 알림** — 회복·조기 초기화 알림을 Windows 표시 요청으로 바꿀 때 제공사 매핑이 빠져 예외가 발생하던 문제를 고쳤습니다. 두 알림을 합친 경우도 진단 기록에 남습니다. 제목과 본문은 공통 판정 결과를 그대로 씁니다. (#341)
- **Google AI 상태** — AI Studio 장애 뒤 조회에 실패하면 CHECK를 표시합니다. AI Studio가 정상임을 실제로 확인한 뒤에만 정상화 알림을 보냅니다. (#344)
- **Google AI 크레딧** — 행 합계에서 Vertex 체험만 제외합니다. 월 지급분 외의 크레딧도 합계에 포함하며, Vertex 체험은 별도 막대와 상세에 표시합니다. (#344)
- **결제 계정 변경** — Google 결제 계정을 바꾸면 이전 계정의 60초 대기 때문에 새 계정의 첫 조회가 빠지지 않습니다. 같은 계정 재로그인과 Claude·OpenAI의 대기 규칙, 하루 조회 제한은 유지합니다. (#343)
- **OpenAI 크레딧** — 표 머리글만 보이는 동안에는 잔액을 0으로 확정하지 않습니다. Windows에서 표를 다시 읽고 제한 시간까지 행이 없으면 조회 실패로 처리합니다. (#343)
- **xAI 상태** — 사건 추적값이 손상돼 CHECK가 계속되던 경우 정상 응답이 24시간 이어지면 손상된 추적을 해제합니다. 앱을 다시 시작해도 경과 시간을 유지합니다. (#344)
- **OpenAI 상태** — 구성 요소 연결이 없고 제목이 고객지원 문의 접수 장애만 가리키는 사건은 제외합니다. 다른 장애가 함께 적힌 경우에는 기존 판정 규칙을 적용합니다. (#340)

로그인 창에서 결제 화면을 다시 열어야 하는 복귀 페이지 판정을 Windows와 Mac이 함께 쓰는 `ApiCreditPages.IsReturnPage`로 옮겼습니다. (#339)

## 변경 파일

| PR | 기존 파일 수정 |
|---|---|
| #339 | `ApiCreditPages.cs`, `ApiCreditPageTests.cs`, `WindowsClaudeCreditWeb.cs`, `Mac/MacApiCreditWeb.cs`, `AGENTS.md`, `tools/check_repo_invariants.py`, `tools/test_check_repo_invariants.py` |
| #340 | `ProviderStatusClient.cs`, `ProviderStatusTests.cs`, `PROVIDER_SOURCES.md` |
| #341 | `WindowsNotificationRequest.cs`, `WindowsQuotaNotificationDelivery.cs`, `WindowsGeminiWebChecks.cs`, `WindowsQuotaNotificationChecks.cs`, `QuotaRecoveryUiChecks.cs` |
| #343 | `ApiCreditMonitor.cs`, `ApiCreditMonitorTests.cs`, `ApiCreditPages.cs`, `ApiCreditPageTests.cs` |
| #344 | `AiStudioStatusPage.cs`, `AiStudioStatusTests.cs`, `StatusMonitor.cs`, `ApiCreditPanelModel.cs`, `ApiCreditPanelModelTests.cs`, `XaiStatusFeed.cs`, `XaiStatusTests.cs`, `STATUS_PROVIDER_DETAILS.md` |
| #346 | `AiBurgerClock.csproj`의 Windows 버전 세 필드 |

신규 제품·검사 파일은 없습니다. 배포 기록으로 `MAINTENANCE_2_23_1.md`를 추가했습니다.

## 검증과 배포

- #346에서 .NET SDK 10.0.405로 저장소 불변성 검사와 Release 빌드·자체 검사를 통과했습니다. 병합 후 별도 작업트리에서 `build.ps1 -Publish`로 단일 EXE를 만들었습니다. 일반 빌드와 게시 후보 모두 경고 0건·오류 0건, 자체 검사 294,331건 통과, 종료 코드 0입니다. 임시 파일 시스템의 링크 생성 제한으로 조회 주기·조기 초기화 진단의 파일 및 디렉터리 심볼릭 링크 검사 4건을 건너뛰었습니다.
- `artifacts/release-2.23.1-preparation-20261218/`에 빌드·게시·자체 검사 로그와 `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`을 보관했습니다. 이전 EXE는 2.23.0 원본 영수증과 대조했습니다.
- 교체 전 세션 2에서 2.23.0.0 프로세스 1개(PID 53704)가 실행 중이었습니다. 고정 Quit 작업이 종료 코드 0으로 끝났고 운영 프로세스와 DB WAL·SHM이 없음을 확인했습니다.
- Smoke 요청 `29dbc6f177184beaa5676c7535006e16`과 결과 ID가 일치했습니다. 1·2·3회 모두 종료 코드 0, 각 1,278건 통과, PNG 76개, 첫 실행 이후 트레이 기록 증가 0건입니다. 보고서는 `artifacts/is-29dbc6f1/windows-tests/after/`에 있습니다.
- Deploy 요청 `d085d669799f42a3a32bbf0e9ec1dfd3`과 결과 ID가 일치했습니다. 종료 코드 0이며 Receipt·Preflight·Backup·Replace·Inspect·Launch가 모두 Passed였습니다. 알림 등록·해제와 자동 시작 설정 변경은 없었고 복원은 필요하지 않았습니다.
- Deploy 내부의 Run으로 22:28:29 KST에 세션 2에서 프로세스 1개(PID 26320)가 시작돼 정상 응답했습니다. 운영 EXE의 버전과 SHA-256은 후보 영수증과 일치했습니다.
- 2026-12-18 22:31 KST 조회 뒤 사용자가 Windows 상태 창에서 Claude·OpenAI·Google AI의 API 크레딧 합계와 막대가 모두 정상으로 표시되고 Mac 화면과 일치함을 확인했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE · 2.23.0 | `4f1d173877a5fb555057ce5902c0cbeb8afd2345` |
| 작업 전 main · #339 직전 | `90f04d8881c4c8bf2b29a2b9dcc5609dc3ba67e2` |
| #339 Windows 검증 HEAD | `d90b15936d6d4f1a8dacbbc9f374e0f94c5c510d` |
| #339 PR HEAD | `84b7cc39c19d09959e0f5783c6a7f5daa5b22192` |
| #339 병합 | `fb3c3a97e1f23d0216697c06cf59b638b354f48f` |
| #340 PR HEAD | `c21c6be6e6e65e94f4a968341c28128acda81ac8` |
| #340 병합 | `c2e57fbfb787de03ac77966c8a873598e08ea630` |
| #341 PR HEAD | `97e029a10f0cc4a5c99cc58e79cd41b97b2ef3d9` |
| #341 병합 | `fe833260d33834c6fb09938757694c4ce41c023b` |
| #343 PR HEAD | `17cf4da01a03c5a3f6936f5617e28a2ec286e875` |
| #343 병합 | `797b45c5d77c398e339285e4a560ff167499250b` |
| #344 PR HEAD | `28ed1dbe48a0df6d0ceb25c3bdc7e58cdc6e5ca1` |
| #344 병합 | `05b76931cb2ea8a1dbb681f2248934fa68ef5b65` |
| #346 버전 변경 · 검증 HEAD | `54aa36e40fbb222b2ef7b12fdbbf5474aecf72d4` |
| #346 병합 · 최종 EXE 소스 | `79b675ecc204e77ea416a287e1f07e109725302e` |

저장소 기준 `../backups/release-2.23.1.0-20261218-222824-7e82464f/`에 이전 EXE·dist ZIP·DB·로그·소스 ZIP과 교체 파일을 보관했습니다. 백업은 로컬에만 둡니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `32E977C917956054948EA779B7A6D6599D6BC8C3C874F49A9EBAD172AB85A423` |
| previous-dist.zip | `B6816825FDDA6907433AD6F0F7F623A9B6E38188D494419F70AB7DD2F2D0212D` |
| source-before.zip | `77432601FDCEA2CBDFD50448FB5C51D3971BBFCF3E7C4F9E2899333A7FD89DAA` |
| source-candidate.zip | `25654B563CF9EB00A13A08E4BE32625436CA304A0740E5129114EEA64A89FD60` |
| deployed.exe | `9C88D695C52487172B7AE87CD609B5E7D633202BD0C66EBC8CF24A1B9475B9D3` |

2.23.0으로 되돌릴 때는 Quit으로 정상 종료한 뒤 `previous.exe`의 SHA-256을 대조하고 [Windows 배포 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 EXE만 복원합니다. DB와 로그는 그대로 둡니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.1.0`
- ProductVersion `2.23.1+79b675ecc204e77ea416a287e1f07e109725302e`
- 크기 32,232,847바이트
- SHA-256 `9C88D695C52487172B7AE87CD609B5E7D633202BD0C66EBC8CF24A1B9475B9D3`

## 수행하지 않은 검증

교체 뒤 운영 앱의 트레이 표시와 실제 알림 노출은 확인하지 않았습니다. 재부팅 후 자동 시작, 절전 복귀와 실제 백업 복원도 시험하지 않았습니다.
