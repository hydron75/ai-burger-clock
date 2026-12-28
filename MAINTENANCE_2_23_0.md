# Windows 2.23.0 배포 기록

2026-12-16 KST에 Windows 2.22.0을 2.23.0으로 교체했습니다.

## API 크레딧 표시

- #333에서 각 막대의 잔액과 만료 시점으로 색상을 정하도록 변경했습니다. 지급액의 10% 미만이 남거나 만료까지 3일 이내이면 주의로 표시합니다. 이전 값은 흐리게 표시합니다.
- Google AI에서는 월 지급분과 체험 크레딧을 구분합니다. 만료일이 다른 월 지급분도 한 막대로 합산하고, 남은 지급분 중 가장 빠른 만료일을 표시합니다. 이 막대에는 경과선을 그리지 않습니다. Welcome credit은 ‘Vertex 체험’으로 따로 표시합니다.
- Google Cloud 크레딧에 이름이 하나도 없으면 월 지급분을 분류할 수 없어 전체 잔액과 가장 빠른 만료일을 표시합니다. 원격 송수신 형식은 유지합니다.
- 2026-12-13 사용자 확인(기기 미지정) — 운영 앱 Google 로그인 정상. Windows 운영 앱에서의 성공 여부는 미확인입니다. [해당 배포 기록](docs/archive/MAINTENANCE_2_19_0.md)

## 변경 파일

- 기존 공통 원본·검사 — `ApiCreditPanelModel.cs`, `ApiCreditPanelModelTests.cs`, `ApiCreditExportTests.cs`
- 기존 Windows 버전 파일 — `AiBurgerClock.csproj` (#336)
- 같은 기간의 기존 Mac 파일 — `Mac/MacApiCreditSmoke.cs`, `Mac/AiBurgerClock.Mac.csproj`, `MACOS_PORT.md` (#333~#335). 이번 배포 대상은 Windows입니다.
- 신규 제품·검사 파일은 없습니다. 배포 기록으로 `MAINTENANCE_2_23_0.md`를 추가했습니다.

## 검증과 배포

- #333의 첫 검증 HEAD에서 Smoke 1·2회차는 각각 1,277건 통과했습니다. 3회차는 69건 통과 뒤 `StatusToolTipUiChecks.cs:371`에서 상태 카드 상세 팝업 전환을 기다리다 시간 초과로 실패했습니다. 최종 PR HEAD는 빌드 경고·오류 0건, 자체 검사 294,193건 통과이며 이때 Smoke는 실행하지 않았습니다.
- #336 HEAD와 병합본 모두 .NET SDK 10.0.405에서 저장소 불변성 검사 통과, Release 빌드 경고 0건·오류 0건입니다. 자체 검사는 일반 빌드와 병합본의 단일 EXE 각각 294,193건 통과, 종료 코드 0입니다. 임시 파일 시스템의 심볼릭 링크 생성 제약으로 진단 관련 검사 4건을 건너뛰었습니다.
- `artifacts/release-2.23.0-preparation-20261216/`에 빌드·게시·자체 검사 로그, `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`을 보관했습니다. 이전 신원은 2.22.0 원본 영수증과 대조했습니다.
- 교체 전 세션 2에서 PID 30848 한 개가 실행 중이었습니다. 고정 Quit 종료 코드 0, 19:30:51 KST에 운영 프로세스가 0개가 됐고 DB WAL·SHM 부재를 확인했습니다.
- Smoke 요청 `9fa21a6fb645408f86389aa9e3a5dd1e`과 결과 ID가 일치했습니다. 종료 코드 0, 연속 3회 모두 1,277건 통과, 회당 PNG 76개, 첫 실행 이후 트레이 기록 증가 0건입니다. 재시도 없이 #333의 3회 연속 검증을 마쳤습니다. 툴팁 시간 초과는 재발하지 않았고 앞선 실패 원인은 미확정입니다. 보고서는 `artifacts/is-9fa21a6f/windows-tests/after/`에 있습니다.
- Deploy 요청 `a162da0396a34dc09ffdaf0b1346d49d`과 결과 ID가 일치했습니다. 종료 코드 0, Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed입니다. 알림 대상과 자동 시작 경로를 유지했습니다. 등록 해제 dry-run은 종료 코드 0이며 실제 등록·해제는 하지 않았습니다.
- Deploy 내부의 Run으로 19:34:49 KST에 세션 2에서 시작된 프로세스 1개(PID 27772)가 정상 응답했습니다. 운영 파일의 버전과 SHA-256이 후보 영수증과 일치했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 작업 전 main · 2.22.0 EXE | `bf108d4366cd50fb11cdb61d4178a95e692f4a60` |
| #333 첫 Windows 검증 | `29c77462036c6ed3104e81ea2a5332e4290c8931` |
| #333 최종 Windows 검증 HEAD | `a4b5dfb1f0c71b77055f08345ccd1a9bc509d291` |
| #333 병합 | `013dd2c85eac23f7cc3a9c8e1189e70bd1f314f2` |
| #334 Mac 버전 병합 | `f014e5c5048f313c058b872ecc25760e45008478` |
| #335 Mac 기록 병합 | `96997deb729976dc9ce92ed3092cec9ded8bf649` |
| #336 Windows 버전 변경·검증 HEAD | `a70895ca4771549618564042e4b481afd59f7e55` |
| #336 병합 · 최종 EXE 소스 | `4f1d173877a5fb555057ce5902c0cbeb8afd2345` |

이전 EXE의 FileVersion은 `2.22.0.0`입니다. 운영 앱 종료와 DB WAL·SHM 부재를 확인한 뒤 DB를 포함한 복구 자료를 로컬 `../backups/release-2.23.0.0-20261216-193443-47638008/`에 보관했습니다. 배포 도구의 백업 해시 대조를 통과했습니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `B82209E5BEB1FF5452A5BEA9EBD03BA8D742084FCABCFEC92A412A73509D8558` |
| previous-dist.zip | `48B613E35F4CA884DCF78418B5B8A7B7A157100AAF3ECA1749EEDB05A7DF3E3D` |
| source-before.zip | `64487F306366A28BE1FAA32250B53428301A6B5FF0BC3888A6220EB92192FF85` |
| source-candidate.zip | `77432601FDCEA2CBDFD50448FB5C51D3971BBFCF3E7C4F9E2899333A7FD89DAA` |
| deployed.exe | `32E977C917956054948EA779B7A6D6599D6BC8C3C874F49A9EBAD172AB85A423` |

2.22.0으로 되돌릴 때는 Quit으로 정상 종료하고 `previous.exe`의 SHA-256을 대조한 뒤 [Windows 배포 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.0.0`
- ProductVersion `2.23.0+4f1d173877a5fb555057ce5902c0cbeb8afd2345`
- 크기 32,216,463바이트
- SHA-256 `32E977C917956054948EA779B7A6D6599D6BC8C3C874F49A9EBAD172AB85A423`

## 수행하지 않은 검증

운영 화면의 크레딧 표시, 실제 알림 노출, 재부팅 후 자동 시작, 절전 복귀, 실제 복원은 확인하지 않았습니다.
