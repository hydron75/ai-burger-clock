# Windows 2.23.3 배포 기록

2026-12-21 KST에 Windows 2.23.2를 2.23.3으로 교체했습니다.

## 변경 범위

원격 v3 스냅샷에는 Google Cloud 크레딧의 원래 이름 대신 분류가 들어 있습니다. 앱이 스냅샷을 변환하면서 이 분류를 잃으면 월 지급분과 Vertex 체험을 구분할 수 없었습니다.

#352에서 표시와 송신이 `ApiCreditPanelModel.ClassifyGoogleBucket`을 함께 사용하도록 했습니다. 로컬 이름이 있으면 이름으로 분류하고, 없으면 원격 `GoogleCategory`를 사용합니다. SQLite 캐시에서 다시 읽어도 분류를 유지합니다. 월 지급분 통합, Vertex 체험 분리, 분류 정보가 전혀 없을 때 전체 잔액 표시는 유지합니다. 모바일 송신 계약은 계속 v3입니다.

## 변경 파일

- 기존 수정 — #352의 `ApiCreditModels.cs`, `UsageStore.ApiCredits.cs`, `ApiCreditPanelModel.cs`, `ApiCreditExport.cs`, `ApiCreditExportTests.cs`.
- 버전 변경 — #353의 `AiBurgerClock.csproj`와 `Mac/AiBurgerClock.Mac.csproj`. 이번 배포 대상은 Windows입니다.
- 신규 — 제품·검사 파일 추가 없이 배포 기록 `MAINTENANCE_2_23_3.md`를 작성했습니다.

## 검증과 배포

- .NET SDK 10.0.405로 #352 HEAD에서 불변성 검사와 Release 빌드를 통과했습니다. Shared.Tests 292,952건, Windows 자체 검사 294,378건이 통과했습니다. API 크레딧 송신 검사 222건에 원격 v3 분류와 SQLite 캐시 왕복 검사가 포함됩니다. PR 검증 때는 운영 앱을 유지해 Smoke를 생략했습니다.
- #353 병합 후 변경 없는 main에서 별도 작업트리를 만들었습니다. `python -B tools/check_repo_invariants.py`와 `build.ps1 -Publish`를 실행했습니다. Release 빌드 경고 0건·오류 0건, 게시 후보 자체 검사 294,378건 통과, 종료 코드 0입니다. PR 검증과 배포 검증 모두 임시 파일 시스템의 링크 생성 제한으로 조회 주기·조기 초기화 진단의 파일 및 디렉터리 심볼릭 링크 검사 4건을 건너뛰었습니다.
- `artifacts/release-2.23.3-preparation-20261221/`에 자체 검사 결과, `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`과 후보 EXE를 보관했습니다. 이전 EXE는 2.23.2 원본 영수증과 일치했습니다.
- 교체 전 세션 2에서 2.23.2.0 프로세스 1개(PID 36276)가 실행 중이었습니다. 고정 Quit 작업이 종료 코드 0으로 끝났고 15:45:55 KST에 운영 프로세스와 DB WAL·SHM이 없음을 확인했습니다.
- Smoke 요청 `2c12288ad00843b6b0ea352a99eaa73a`과 결과 ID가 일치했습니다. 3회 모두 종료 코드 0, 각각 1,278건 통과, PNG 76개였습니다. 실행 로그와 요약을 대조했고 첫 실행 이후 트레이 기록 증가 검사도 통과했습니다. 보고서는 `artifacts/is-2c12288a/windows-tests/after/`에 있습니다.
- Deploy 요청 `d1c4dae3b9ee47c09eaf6424bff8b1a6`과 결과 ID가 일치했습니다. 종료 코드 0이며 Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed였습니다. 기존 데이터 경로와 백업 해시를 확인했고 알림 등록·해제와 자동 시작 설정 변경은 없었습니다.
- Deploy 내부 Run이 15:50:18 KST에 시작됐습니다. 15:50:28 KST에 세션 2의 운영 경로에서 프로세스 1개(PID 50736)가 정상 응답했고 버전과 SHA-256이 후보 영수증과 일치했습니다. 복원은 필요하지 않았습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE · 2.23.2 | `2962a4898aa550d0d4f5f0b8d3f3c1699cec4b2f` |
| 작업 전 main · #352 병합 직전 | `335f4df311f860b319c7fa0afec624340261a448` |
| #352 Windows 검증 HEAD | `4ab1536682b001d56ee615b57adc9127483192e2` |
| #352 병합 | `ac67604cf5d4357dbbc8c3457c3cf3a7930e48ba` |
| #353 버전 변경 PR HEAD | `da5c1720267b1b1573ee0178e6457e7506732cae` |
| #353 병합 · 최종 EXE 소스 | `55f340a579db1caded4bd74f3925973421c6876c` |

저장소 기준 `../backups/release-2.23.3.0-20261221-155012-992fb952/`에 이전 EXE·dist ZIP·DB·로그·소스 ZIP과 교체 파일을 보관했습니다. 백업은 로컬에만 둡니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `793D7D52CEDA16806934BA02E8F4AD474EF33610AE0E2C23921EFDA60FFBED27` |
| previous-dist.zip | `B614E38667DF455B53744348668BDB26952B9857BFB8C1A3673CAB391ECAC8DA` |
| source-before.zip | `5ED7FEDFDD397C5BAA85A5F2094C4C3EB2103A94F8628890D6F3C49780BD8C27` |
| source-candidate.zip | `A738A064B2D606EBEB8E17CDDABED5E3478526FC4B0BAA1346E8D532320663D4` |
| deployed.exe | `4C2734954978485E700354EE78612C758ADBC5FAAF14071DE3C55C6FDA944200` |

2.23.2로 돌아갈 때는 Quit으로 정상 종료한 뒤 백업 `previous.exe`의 해시를 대조합니다. [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB·로그를 유지하고 EXE를 복원한 뒤 Run으로 시작해 신원을 확인합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.3.0`
- ProductVersion `2.23.3+55f340a579db1caded4bd74f3925973421c6876c`
- 크기 32,310,671바이트
- SHA-256 `4C2734954978485E700354EE78612C758ADBC5FAAF14071DE3C55C6FDA944200`

## 수행하지 않은 검증

원격 v3 분류 보존은 합성 데이터로 검사했습니다. 실제 계정의 크레딧 화면, 트레이 표시와 알림 노출, 재부팅 후 자동 시작, 절전 복귀와 백업 복원은 이번에 확인하지 않았습니다.
