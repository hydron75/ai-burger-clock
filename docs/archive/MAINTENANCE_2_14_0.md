# Windows 2.14.0 배포 기록

## 변경 범위

- #211의 공통 P4와 #212의 Mac 호스트 변경을 병합했습니다. 한도 영역은 Codex → Claude → Gemini → xAI → Antigravity 다섯 박스로 표시합니다. Gemini 박스는 Gemini 앱 한도만 표시하고, Antigravity 박스는 별도로 5시간·주간 한도와 추정 리셋을 표시합니다. 두 웹 조회원은 기존 Google 세션을 공유합니다.
- Windows 송신기는 `Traits.Export`를 따릅니다. CLI 세 곳은 조회 완료마다, Gemini 앱·Antigravity는 값과 상태가 바뀔 때 보냅니다. 스키마 v3는 다섯 Provider를 보내고, Antigravity의 추정 리셋 정밀도를 알 때 해당 행에만 `resetPrecisionMinutes`를 넣습니다. 사이트 v20을 먼저 배포해 v2·v3를 모두 수신하고 추정 리셋에는 ‘약’을 표시하도록 했습니다. [송신 계약](../../WINDOWS_QUOTA_EXPORT.md#p4-계약--schemaversion-3)
- xAI 상세의 로그인 상태는 마지막 실시간 Grok 한도 조회에서 판정합니다. 조회 성공은 로그인 확인, 인증 필요는 로그인 필요로 표시하며 그 밖의 상태는 상세 절을 숨깁니다.
- 리셋 시각이 빠진 뒤에도 종료된 주기에 표본이 붙던 문제를 고쳤습니다. 리셋 예정 시각과 허용 오차를 넘으면 관측 시각으로 주기를 닫고 마지막 사용률·마지막 관측 시각·표본 수를 보존합니다. 새 주기는 리셋 시각이 있고 사용률이 0%보다 클 때 엽니다. 기존 기록에 대한 일괄 이관은 없습니다.
- 기존 파일 가운데 `QuotaPanelModel.cs`, `AccountQuotaView.cs`, `Mac/MacStatusPanel.cs`는 박스 표시를, `QuotaSources.cs`와 `WindowsQuotaExportSnapshot.cs`는 조회 결과와 송신을, `QuotaHistory.cs`는 기록 경계를 바꿨습니다. #214는 `AiBurgerClock.csproj`의 버전 필드 세 개를 올렸습니다. 이 문서 PR에서 신규 파일은 이 배포 기록입니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK와 Windows Portable publish | `10.0.404`, `-warnaserror` 통과, 경고 0·오류 0 |
| 단일 EXE `--self-test` | 293,147건 통과, 종료 코드 0. v3 송신과 한도 기록 경계 합성 검사 포함 |
| 고정 after 슬롯 합성 `--smoke-test` 첫 실행 | 721건 통과 뒤 상세 팝업 Esc 검사 실패, 종료 코드 1 |
| 고정 after 슬롯 합성 `--smoke-test` 재실행 | 같은 SHA-256의 후보로 1,227건 통과, 종료 코드 0. 다섯 번째 박스까지 스크롤 확인 |

첫 실행의 실패 원인은 미확정이며 [#216](https://github.com/hydron75/ai-burger-clock/pull/216)에서 조사 중입니다. 후보 검사 로그는 로컬 `artifacts/release-2.14.0-preparation-20261130/`의 `publish.txt`, `self-test.txt`, `smoke.txt`, `smoke-retry.txt`와 `smoke-record-note.md`에 있습니다.

## 외부 배포와 사용자 확인

- **2026-11-30 KST 사용자 확인.** Codex 밖 PowerShell에서 실행한 배포 스크립트 결과는 `Succeeded=true`였습니다. 트레이 상주와 프로세스 1개를 확인했습니다.
- **실행 전 검증.** 영수증의 `.run/verified-before-launch.json`에서 `Receipt`, `Preflight`, `Backup`, `Replace`, `Inspect` 모두 `Passed`였습니다. 운영 DB 경로와 WAL/SHM 부재, 백업 해시, 알림 등록·자동 시작 대상 불변, 알림 해제 dry-run을 이 단계에서 확인했습니다.
- **한도 화면 사용자 확인.** 다섯 박스가 표시됐고, Gemini는 단일 박스였으며, xAI 상세에 로그인 상태 절이 표시됐습니다.
- **사이트 v20 사용자 확인.** #211 병합 커밋 `7ed585a`를 기준으로 앱보다 먼저 배포했습니다. 아이폰에서 기존 v2의 네 한도 박스와 Antigravity의 ‘앱 업데이트 대기’를 확인했습니다. Windows 2.14.0 배포 뒤 해당 박스에 실제 사용량 표시가 나타나 v3 수신을 확인했습니다.

## Git 기준점과 백업

| 항목 | 전체 커밋 |
|---|---|
| P4 작업 전 main | `a9c393b311f040a078975073391a48956835061c` |
| #212 Mac 호스트를 #211 브랜치에 병합 | `39287c58ca01dfbbcc33a78a7db1f86c71d5c6be` |
| #211 최종 검증 HEAD | `e32d17d3f9c5a1a820c106dc46a15ffa8e5d7245` |
| #211 main 병합 및 사이트 v20 기준 | `7ed585acf71640f0a88efcb09b7e3eb566bcea69` |
| #214 Windows 버전 변경 | `43e178900cac09b8ffded373810f85ef3dd75de5` |
| #214 main 병합 및 최종 EXE 소스 | `e7328189cb0b0de317f9be6bd6812efe862e0ce8` |
| 이전 2.13.0 EXE 소스 | `a372a654e598383a4a2d9838525b14eb6fa6aaed` |

배포 영수증은 `artifacts/release-2.14.0-preparation-20261130/deployment-receipt.json`입니다. 이전 신원은 2.13.0의 원본 영수증에서 읽었습니다. 로컬 백업 `../backups/release-2.14.0.0-20261130-204744-c4a1604b/`에 아래 파일과 `data/`의 DB·로그 복사본 및 `data-manifest.json`을 보관합니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `4918BA24880ED008697139171E7FDF80979BF5AFFDAA134F4ACDEA883567339F` |
| `previous-dist.zip` | `FCB40B4D98173DB38146ECC7DDE3F881312671075560BB6F248ED3F25A953465` |
| `source-before.zip` | `2AAD27FE2765535C13435F7371D3FCFBD83725C40FEC2D6304DE5EB655E8E60E` |
| `source-candidate.zip` | `E5B67074F28A74D199ABF85AF91B221E5024BDFA9C9627EAEB8E28AF6DC50C48` |
| `deployed.exe` | `BC8BDD036A6ABDE3185F45BBE2CFD46D25410DF00E4A11D02FAC2679CCB5B15B` |

복원이 필요하면 Codex 밖에서 앱을 정상 종료하고 `previous.exe`의 신원을 확인한 뒤 운영 경로의 EXE를 교체합니다. 교체 후 `2.13.0.0`과 이전 SHA-256을 대조합니다. DB·로그·등록은 보존합니다. [외부 배포와 복원 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

운영 경로의 EXE를 읽기 전용으로 확인했습니다. 후보와 버전·크기·SHA-256이 같았고, 백업의 `deployed.exe`도 같은 해시였습니다.

| 항목 | 값 |
|---|---|
| 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.14.0.0` |
| ProductVersion | `2.14.0+e7328189cb0b0de317f9be6bd6812efe862e0ce8` |
| 크기 | 31,524,239바이트 |
| SHA-256 | `BC8BDD036A6ABDE3185F45BBE2CFD46D25410DF00E4A11D02FAC2679CCB5B15B` |

## 수행하지 않은 검증

- 임시 파일 시스템 제약으로 self-test의 심볼릭 링크 검사 1건을 건너뛰었습니다.
- 실제 계정의 로그아웃·로그인 만료 상태는 확인하지 않았습니다.
- Antigravity가 로그인 필요 상태일 때의 사이트 표시를 운영 사이트에서 확인하지 않았습니다.
