# Windows 2.21.1 배포 기록

## 변경 이유와 범위

같은 이름의 월간 API 크레딧이 여러 번 지급되면, 만료일이 다른 잔액까지 한 막대에 합쳐져 먼저 만료되는 금액과 경과선을 구별하기 어려웠습니다. #322에서 같은 종류·이름(원격은 그룹 번호)·통화라도 **KST 만료일이 다르면** 바를 분리했습니다. 날짜가 있는 항목과 없는 항목도 분리합니다. 같은 KST 날짜에 만료되는 항목은 합산하고, 부여액에 따라 경과율을 가중 평균합니다. 이름과 그룹 번호가 모두 없으면 개별로 표시합니다.

2026-12-14 18:02 KST에 모바일 사이트 v28을 먼저 배포했습니다. v2 송신 형식·그룹 번호·합성 사례 파일은 그대로입니다. 사이트에서 KST 자정 경계, 같은 KST 날짜의 다른 시각, 만료일 유무가 섞인 경우를 검사했습니다. 타입 검사·빌드·Worker 검증과 합성 테스트 143건을 통과했습니다. 서비스 토큰 GET은 크레딧 200, 구독 한도·공식 상태·홈은 각각 403이었습니다.

### 변경 파일

- 기존 공통 원본·검사 — `ApiCreditPanelModel.cs`, `ApiCreditPanelModelTests.cs`, `ApiCreditExportTests.cs`. Mac도 `Mac/MacApiCreditSmoke.cs`의 같은 날짜 합산 사례를 조정했습니다.
- 이전 운영 버전 이후 #318~#320의 타이머·저장소·정규식 개선, WebView2 설정과 파서 정리, 일일 조회 횟수 처리 공통화도 포함합니다. Windows와 공통 쪽 변경 파일은 `AccountQuotaView.cs`, `AiStudioStatusPage.cs`, `ApiCreditMonitor.cs`, `ApiCreditPages.cs`, `AutoStartManager.cs`, `TrayApplicationContext.cs`, `UsageStore.cs`, `WindowsClaudeCreditWeb.cs`, `WindowsGeminiWebSession.cs`, `WindowsWebProfile.cs`입니다.
- 기존 Windows 검사·버전 — #323에서 `ProviderBalloonChecks.cs`, `WindowsNotificationChecks.cs`, `QuotaToolTipUiChecks.cs`를 수정하고 #324에서 `AiBurgerClock.csproj` 버전을 올렸습니다.
- 신규 문서는 이 기록입니다. `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 함께 갱신했습니다.

## 검사와 배포

- #322 검증 때 Smoke 412건 뒤 리플렉션 인자 수 오류가 발생했습니다. #318에서 추가한 `updateWindow`에 두 검사 모두 `true`를 전달했습니다. 이후 두 번 모두 767건 뒤 다른 제공사로 옮길 때 툴팁 대기가 시간 초과됐습니다. 단일 원인은 미확정입니다. 검사 창에서 스크롤 뒤 보이는 영역을 확인하고 합성 포인터 전환 중 네이티브 이동 입력을 분리했습니다. 기존 제한 시간과 대상 팝업 확인을 유지했습니다.
- #323 최종 HEAD에서 저장소 불변성 검사와 Shared.Tests 292,746건 통과. 수정본과 병합본은 각각 고정 after Smoke 3회 모두 회당 1,277건 통과했습니다. 보고서 그룹은 `is-1efd10c4`, `is-f21d75c0`입니다.
- .NET SDK 10.0.405. 버전 PR에서 게시 없이 Release 빌드, 병합 후 Portable 프로필로 별도 경로에 단일 EXE 게시. 경고·오류 0건. 자체 검사는 버전 PR과 게시 후보 각각 294,161건 통과, 종료 코드 0. 임시 파일 시스템의 링크 생성 제한으로 진단 검사 4건은 생략했습니다.
- `artifacts/release-2.21.1-preparation-20261214/`에 빌드·게시·자체 검사 결과, `candidate-pdb.json`(내장 PDB 확인), `deployment-receipt.json`을 보관했습니다. 이전 신원은 2.21.0 원본 영수증에서 가져왔습니다.
- Quit 종료 코드 0. 18:10:59 KST에 운영 프로세스 0개와 DB WAL·SHM 부재를 확인했습니다.
- 게시 후보 Smoke 요청 `f4a89a39ba7249cc98b6f3658d5b220e`과 결과 ID 일치, 종료 코드 0. 세 번 모두 각 1,277건 통과, PNG 76개, 첫 실행 이후 트레이 기록 증가 0건. [로컬 보고서 위치는 Windows 배포 절차 참고](WINDOWS_DEPLOYMENT.md). 보고서 그룹은 `artifacts/is-f4a89a39/windows-tests/after/`입니다.
- Deploy 요청 `7755c605fc534927afb0db69342b8e0e`과 결과 ID 일치, 종료 코드 0. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed. 알림 대상과 자동 시작 경로 유지, 등록 해제 dry-run 종료 코드 0, 변경 없음. 실제 등록·해제와 복원은 하지 않았습니다.
- Run으로 18:14:45 KST에 실행된 운영 프로세스 1개(PID 55824, 세션 2)가 응답 중이고 버전과 해시가 영수증과 일치했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 2.21.0 | `98d771e4003a5c288b87c5f7c948743e03965fa5` |
| #322 이전 main | `f7098fd694ae205c0591d03132424e5d19db3428` |
| #322 검증 HEAD | `ca06bf04610e4f31f30942705b67b073799c3d11` |
| #322 병합 및 Smoke 수정 전 main | `a7bd1d1128aa61b6cb461c3a09fde3070e9f92bd` |
| #323 검증 HEAD | `b9b62428de9682a6de53e189209f45a31346a674` |
| #323 병합 | `f51b03b2c7f9ed19ebfc0c29d022dccb0998719d` |
| #324 버전 변경 및 검증 HEAD | `7a194840c836a10f35e1f9c16f67703c9a13e5fb` |
| #324 병합 및 최종 EXE 소스 | `0d0d7c09305d5ddd8162843086ece2021d4a8c69` |

DB를 포함한 로컬 백업은 `../backups/release-2.21.1.0-20261214-181439-f969441d/`에 보관했습니다. 배포 도구의 백업 해시 대조를 통과했습니다.

| 파일 | SHA-256 |
|---|---|
| `previous.exe`, `replaced.exe` | `E8D22D8E3BF5EDD854E41CC077CF4FCC38B957B41D0FC08BA9F31A5361FDCC32` |
| `previous-dist.zip` | `646EA02B960C2C40A373EE1F274AC90A01613AEC871FD20DCCA948F30EBB5777` |
| `source-before.zip` | `57AD1E9126D50231FA8B59FFC0D2B83642B94A995D75EAC44989B1F37C6A628A` |
| `source-candidate.zip` | `2ACBECBA18066DD1D0E1F5E382897EB9D27772EBC806D50F753270F63112D3C8` |
| `deployed.exe` | `B004CBA8B40EADA14C0512691310D2C384523A6EDAD151B0E7600123575849DE` |

2.21.0으로 되돌릴 때는 Quit으로 정상 종료하고 `previous.exe`의 해시를 대조한 뒤 [Windows 배포 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- `dist/win-x64/AI Burger Clock.exe` · 32,195,983바이트
- FileVersion `2.21.1.0`
- ProductVersion `2.21.1+0d0d7c09305d5ddd8162843086ece2021d4a8c69`
- SHA-256 `B004CBA8B40EADA14C0512691310D2C384523A6EDAD151B0E7600123575849DE`

## 수행하지 않은 검증

운영 계정의 만료일별 바 표시와 아이폰 실화면 대조, 재부팅 후 자동 시작, 절전 복귀, 실제 알림 노출은 확인하지 않았습니다.
