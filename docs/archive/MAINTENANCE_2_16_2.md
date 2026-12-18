# Windows 2.16.2 배포 기록

## 변경 범위

- #250은 xAI가 사건을 새 제품 경로나 구성 요소로 옮긴 뒤 같은 공개 ID를 해결로 표시해도 기존 미해결 추적을 해제합니다. 이전 버전은 그 ID가 피드에 계속 남으면 소실 만료도 시작하지 않아 Windows 카드가 CHECK에 머물 수 있었습니다.
- RSS는 신뢰하는 공식 링크와 링크 경로의 사건 ID가 일치해야 합니다. JSON은 필드 검증을 통과한 해결 사건에 적용합니다. 진행 중 사건 범위, 필수 구성 요소, 대상 밖으로 확인된 제품의 제외 규칙은 유지합니다.
- #252는 Windows 버전을 2.16.2로 올렸습니다. 이번 배포부터 2.16.1의 `--quit-running`을 사용하는 Quit 작업으로 운영 앱을 정상 종료했습니다.

## 변경 파일

- 수정은 `XaiStatusFeed.cs`, `XaiStatusTests.cs`, `AiBurgerClock.csproj`입니다.
- 이 기록 PR은 `MAINTENANCE_2_16_2.md`를 추가하고 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`를 갱신합니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK·빌드·Portable 게시 | SDK `10.0.404`. `-warnaserror` 빌드·게시 종료 코드 0, 경고·오류 0건. 게시 후보는 별도 작업트리에서 `artifacts/`로 생성 |
| 게시 EXE `--self-test` | 293,188건 통과, 종료 코드 0. 심볼릭 링크 검사 1건 건너뜀 |
| 고정 after 슬롯 합성 Smoke | 3회 모두 1,235건 통과, 종료 코드 0, PNG 76개. 첫 실행 뒤 트레이 기록 키 증가 없음(비교 2회). 최장 PNG 경로 227자, 전체 보고 파일 경로 239자 |
| 후보 내장 PDB | `EmbeddedPdb=true`, 262,526바이트. `candidate-pdb.json`의 후보 해시와 영수증 일치 |

빌드·자체 검사·내장 PDB·영수증은 `artifacts/release-2.16.2-preparation-20261204/`에 있습니다. 합성 Smoke 요약은 `artifacts/is-7284d505/windows-tests/after/`에, Smoke·Deploy 작업 결과는 `artifacts/windows-interactive/` 아래에 보관합니다.

## 배포와 운영 확인

- 2026-12-04 KST에 운영 저장소가 `main`이고 배포·검사 스크립트의 로컬 변경이 없음을 확인했습니다. 기존 2.16.1은 PID `44868`, 세션 `2`에서 단일 프로세스로 실행 중이었으며 EXE 해시가 원본 영수증과 같았습니다.
- Quit 작업은 19:31:05에 요청했고 종료 코드가 0이었습니다. 19:31:35에 운영 프로세스 0개와 DB의 WAL·SHM 부재를 확인했습니다.
- Smoke 작업의 요청 ID는 일치했고 종료 코드는 0이었습니다. `is-7284d505` 그룹에서 세 회차 결과를 확인했습니다.
- 19:35:55에 확인한 Deploy 결과는 `Succeeded=true`, `ExitCode=0`, `Failure=null`입니다. Receipt·Preflight·Backup·Replace·Inspect·Launch 여섯 단계가 모두 `Passed`였습니다. 알림·자동 시작 등록 대조와 등록 해제 dry-run 검사도 통과했습니다. 복원은 필요하지 않았습니다.
- Deploy 안에서 Run이 시작한 운영 앱은 19:35:52에 시작한 PID `55092`, 세션 `2`의 단일 프로세스였습니다. 운영 EXE의 버전·크기·해시를 후보와 대조했습니다.
- 첫 xAI 조회는 19:35:53에 `Operational / Go`였습니다. 운영 DB에서 SQLite 읽기 전용으로 캐시와 같은 조회 시각의 `XaiPendingIncidents.v2`를 대조했습니다. `PendingIds`가 비어 있어 `ps_bb3214ac7cb07b60`이 미해결 추적에서 해제된 것을 확인했습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 작업 전 main (#249 병합) | `09b7d3e104ef8697ea44adf3a9e937ee1cc1eaab` |
| #250 검증 HEAD | `b873ac8abf2c1ac22395badfb0944e290ab5a7ca` |
| #250 병합 | `1ad5337816ae494ef866fe9b4c31f0a2dbc2533e` |
| #251 Mac 버전 병합 | `c63967ec492d8368e80ba549742a1af5153c9ec1` |
| #252 Windows 버전 변경 | `55fba01b36129acb794fd83e0525b88821bedc31` |
| #252 병합 및 최종 EXE 소스 | `df3d68bc35dde25f5fa4e5b36aeaee7e8c74b135` |

영수증은 `artifacts/release-2.16.2-preparation-20261204/deployment-receipt.json`입니다. 이전 EXE의 신원은 2.16.1 원본 영수증에서 가져왔습니다. 로컬 백업은 저장소 기준 `../backups/release-2.16.2.0-20261204-193547-6086ad58/`에 있습니다. 이전 EXE·DB 백업을 대조했고 소스 ZIP 해시도 기록했습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `BBE7FB8C38722225BFE5AC0F022DE78151274DD78B97F6DFF7E7E8F23A97B997` |
| `replaced.exe` | `BBE7FB8C38722225BFE5AC0F022DE78151274DD78B97F6DFF7E7E8F23A97B997` |
| `previous-dist.zip` | `869F8AA8DE407FEBA5B3AAEB418D30CA49393DC30DA642DC40E7D5997A9C5924` |
| `source-before.zip` | `9604BC4901FF9AC65A7B25C3B4230A5128E9DCEB8E0A752B8ED5DA7449DEC0CD` |
| `source-candidate.zip` | `CA3F3C3F263E9C180298AFC79309A2DCCD118A42C0525ACCA06B0C2476ADAC51` |
| `deployed.exe` | `BA38B4A5E4059EEBB42A849CC593FAB925DD870821BA096A6E32068A4F408F2B` |

이전 버전으로 돌아가야 하면 운영 앱을 정상 종료한 뒤 백업의 `previous.exe` 해시를 확인하고 EXE 복원 절차를 따릅니다. [Windows 배포 절차의 실패·복원 절](../../WINDOWS_DEPLOYMENT.md#실패복원결과)

## 최종 EXE

| 항목 | 값 |
|---|---|
| 운영 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.16.2.0` |
| ProductVersion | `2.16.2+df3d68bc35dde25f5fa4e5b36aeaee7e8c74b135` |
| 크기 | 31,569,295바이트 |
| SHA-256 | `BA38B4A5E4059EEBB42A849CC593FAB925DD870821BA096A6E32068A4F408F2B` |

## 수행하지 않은 검증

- 사용자 트레이·상태 창 실화면, 실제 재부팅 뒤 자동 시작, 실제 알림 노출은 미확인입니다. 자체 검사에서 심볼릭 링크 검사 1건을 건너뛰었습니다. 사이트 배포는 이번 작업 범위 밖입니다.
