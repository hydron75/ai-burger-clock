# Windows 2.20.0 배포 기록

2026-12-13 KST에 Windows 2.19.0에서 2.20.0으로 교체했습니다.

## 변경 범위와 파일

#301에서 [API 크레딧 v1 계약](../../API_CREDITS_EXPORT.md)을 추가하고 #303에서 비공개 사이트의 단일 서비스 토큰 사용 방식을 문서에 반영했습니다. 사이트 v26을 먼저 배포했습니다. 소유자 화면은 저장된 값을 읽고 서비스 토큰은 크레딧을 읽고 쓸 수 있습니다.

#302에서 기존 모바일 연동에 API 크레딧 송신 선택을 추가했습니다. 기본은 꺼짐입니다. 사용자가 별도로 허용하면 수동 조회 완료·제공사 끄기·로그아웃 때 세 제공사의 상태를 함께 보냅니다. 시작·로그인 직후 조회·테스트 전송·하트비트로는 크레딧을 보내지 않습니다. 구독 한도 v3의 15분 하트비트와 전송 순번은 독립적으로 유지합니다.

- 신규 공통 파일 — `ApiCreditExport.cs`, `ApiCreditExportTests.cs`, `testdata/api-credits-export-v1/cases.json`, `API_CREDITS_EXPORT.md`.
- 기존 공통 파일 수정 — `ApiCreditJsonContext.cs`, `SharedTestSuite.cs`, `Shared/SharedSources.props`, `Shared.Tests/AiBurgerClock.Shared.Tests.csproj`.
- 신규 Windows 파일 — `WindowsCreditExportBridge.cs`.
- 기존 Windows 파일 수정 — `AiBurgerClock.csproj`, `TrayApplicationContext.cs`, `WindowsClaudeCredits.cs`, `WindowsClaudeCreditChecks.cs`, `WindowsQuotaExportSettings.cs`, `WindowsQuotaExportService.cs`, `WindowsQuotaExportWindow.cs`, `WindowsQuotaExportChecks.cs`, `WindowsQuotaExportUiChecks.cs`.
- 배포 기록 — 이 문서를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신했습니다.

## 빌드와 검사

- .NET SDK 10.0.405. `build.ps1` Release 빌드 후 Portable 프로필로 후보 폴더에 직접 게시했습니다. 각각 `-warnaserror` 적용, 경고·오류 0건, 종료 코드 0. 운영 dist는 Deploy에서만 교체했습니다.
- Release와 단일 EXE 자체 검사는 각각 294,010건 통과, 종료 코드 0. 공통 v1 96건과 Windows API 크레딧 53건 포함. 임시 파일 시스템의 링크 생성 제한으로 각 실행에서 심볼릭 링크 검사 4건을 건너뛰었습니다.
- `Test-WindowsCandidatePdb.ps1` 종료 코드 0, `EmbeddedPdb=true`, 내장 PDB 334,918바이트.
- 후보, 검사 로그, `candidate-pdb.json`, `deployment-receipt.json`은 `artifacts/release-2.20.0-preparation-20261213/`에 있습니다. 이전 신원은 2.19.0 원본 영수증과 대조했습니다.

## 배포와 운영 확인

- 11:31:36 KST에 Quit 종료 코드 0과 운영 프로세스 부재, DB WAL·SHM 부재를 확인했습니다.
- Smoke 요청 `3c2db0e9a7e44f4a8e3a27162c0b4e17`과 결과 ID 일치, 종료 코드 0. 첫 요청에서 세 회차 모두 각각 1,276건 통과, PNG 76개씩 생성. 트레이 기록 증가 검사 통과. 보고서는 `artifacts/is-3c2db0e9/windows-tests/after/`에 있습니다.
- Deploy 요청 `f03168cc40b44dcaa7c37a46e1d9a366`과 결과 ID 일치, 종료 코드 0, `Succeeded=true`, `Failure=null`. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed. 알림 대상과 자동 시작 경로가 유지됐고 등록 해제 dry-run은 종료 코드 0, 변경 없음. 복원은 필요하지 않았습니다.
- 11:35:19 KST에 Deploy 내부 Run으로 띄운 운영 프로세스 1개(PID 45240, 세션 2)를 확인했습니다. Run은 상주 중이며 종료 코드는 아직 없습니다. 운영 EXE 버전과 SHA-256은 영수증과 일치했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 작업 전 main | `12b70138422290cd93980daa54ed20656679def7` |
| #301 검증 HEAD | `5ce0c1315c62df375e0e96bb451c517c9a5f71a7` |
| #301 병합 | `42e9dc8277b085d307a0c6aca350693c35b576a3` |
| #303 계약 문서 병합 | `a19ffe6e05e9bf26772fe5800bf41860767f59cc` |
| #302 검증 HEAD | `2ff5cfade995538a8603c17e7180f54bc90a0068` |
| #302 병합 | `4d8a0c3fce36b6786af91d205b245ea85c1df2f6` |
| #305 버전 변경 | `6ced0d0464756d9d3396b952a15e553421b718c3` |
| #305 병합 및 최종 EXE 소스 | `af0d1c6a47054d3c6a09816e56e7513bc66686dd` |

로컬 백업은 `../backups/release-2.20.0.0-20261213-113510-d45d4b6a/`에 있습니다. 배포 도구가 DB를 포함한 백업의 해시 일치를 확인했습니다. 백업은 GitHub에 올리지 않습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe`, `replaced.exe` | `8E8C8DC6766A397EFAC73BBC086B25ACCBBB4E627AFA06B02BEADD4E29A2FE89` |
| `previous-dist.zip` | `A5CACCE3E6B112F67EFD740ED80CCEBBB0A57FCC2FC0820AED6DE52377B8C96E` |
| `source-before.zip` | `32ECC8A00E16898CA6E001432DCC60BCB473981AC71722448C42622BCCD31727` |
| `source-candidate.zip` | `FFAC23C07574A9FEF8F47A3D47F12D650A10DADFF1B33FAC54B97921B168976C` |
| `deployed.exe` | `7261A0B622C4B2439F4ECDA510CEBFA3182003970D55E66D164F93138AC675EF` |

2.19.0으로 되돌릴 때는 Quit으로 정상 종료하고 `previous.exe` 해시를 대조한 뒤 [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- `dist/win-x64/AI Burger Clock.exe` · 32,097,679바이트
- FileVersion `2.20.0.0`
- ProductVersion `2.20.0+af0d1c6a47054d3c6a09816e56e7513bc66686dd`
- SHA-256 `7261A0B622C4B2439F4ECDA510CEBFA3182003970D55E66D164F93138AC675EF`

## 수행하지 않은 검증

운영 크레딧 송신 옵션은 사용자가 직접 켜기로 했습니다. 실제 송수신과 모바일 화면 표시, 재부팅 후 자동 시작, 절전 복귀, 실제 알림 노출은 이번 배포에서 확인하지 않았습니다.
