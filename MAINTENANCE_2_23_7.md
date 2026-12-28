# Windows 2.23.7 배포 기록

2026-12-29에 Windows 운영 앱을 2.23.6에서 2.23.7로 교체했습니다. 시각은 모두 KST입니다.

## xAI 판정 변경

xAI JSON 사건이나 갱신 이력에 `identified`가 있으면 응답을 형식 이상으로 판단해 CHECK가 표시될 수 있었습니다. #392부터 현재 단계가 `identified`이면 진행 중인 사건으로 보고 영향도에 따라 판정합니다. 이미 해결된 사건의 갱신 이력에만 이 단계가 있으면 해결 판정을 유지합니다. 알 수 없는 단계는 계속 형식 이상으로 처리합니다. [xAI 판정 기준](XAI_STATUS.md)

## 변경 파일

- 기존 수정 — #392의 `XaiStatusFeed.cs`, `XaiStatusTests.cs`, `XAI_STATUS.md`와 #393의 `AiBurgerClock.csproj`, `Mac/AiBurgerClock.Mac.csproj`.
- 기록 갱신 — `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `AGENTS.md`, [2.23.0 기록](MAINTENANCE_2_23_0.md)의 링크 및 [2.19.0 기록](docs/archive/MAINTENANCE_2_19_0.md)의 보관 위치와 링크.
- 신규 — `MAINTENANCE_2_23_7.md`.

## 검증과 배포

- .NET SDK 10.0.405로 Release 빌드 후 별도 후보를 게시했습니다. 경고 0건, 오류 0건, 내장 PDB 확인. 빌드와 후보의 self-test는 각각 294,723건 통과, SKIP 4건, 종료 코드 0입니다. 임시 파일 시스템에서 심볼릭 링크를 만들 수 없어 조회 주기·조기 초기화 진단의 파일·폴더 링크 검사를 건너뛰었습니다.
- 교체 전 2.23.6.0은 세션 2에서 한 개 실행 중이었습니다. 06:58:36 Quit 종료 코드 0과 프로세스 부재, DB의 WAL·SHM 부재를 확인했습니다.
- Smoke 요청과 결과의 ID가 일치했습니다. 3회 모두 종료 코드 0, PASS 1,293건, SKIP 0건, PNG 76개, `SMOKE_COMPLETE` 1회였습니다. 첫 회 대비 트레이 기록 증가가 없었습니다.
- Deploy는 영수증·사전 검사·백업·교체·검사·실행 단계를 모두 통과했습니다(종료 코드 0). 백업 해시와 자동 시작 경로가 일치했습니다. 알림 등록 대상은 그대로였고 해제 dry-run은 변경 없이 종료 코드 0이었습니다.
- Deploy가 Run을 호출해 07:02:32에 앱을 시작했습니다. 운영 경로에서 세션 2의 프로세스 한 개가 응답했고 버전과 SHA-256이 후보 영수증과 일치했습니다. 복원은 필요하지 않았습니다.
- 배포 전 xAI는 CHECK였습니다. 배포 뒤 07:02:33 첫 조회에서 Windows 상태 캐시의 `OfficialStatus`는 `Operational`, 사유는 “정상 · 진행 중 장애 없음(공식 사건 피드 기준)”이었습니다.
- 로컬 검사 기록은 `artifacts/release-2.23.7-20261229/`, `artifacts/is-fa676393/windows-tests/after/`에 있습니다.

모바일 사이트는 07:08에 v32(기준 `f57e896`)로 게시했고 기존 비공개 접근 설정을 유지했습니다. 사이트 검사 219건이 통과했고 게시한 코드로 공식 피드를 조회한 결과는 `Operational`이었습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE 소스 | `d634918b2b70464bdd40d679f4295074030ab22a` |
| 작업 전 main | `3ee14b3d1109a8dafdb4c48f04622ca79eb199a1` |
| #392 HEAD | `e39e537c1179fee2bc4893d143c786f6b51e2ce0` |
| #392 병합 | `b2d6f6ae79461f4bd8eab8005870a57d1c9edce0` |
| #393 버전 변경 HEAD | `d690a984e73eed71477681892424d26e706520d4` |
| #393 병합 및 최종 EXE 소스 | `f57e8960df4ff184ab4bdca8e0ed95e04f02faa2` |

로컬 백업은 `../backups/release-2.23.7.0-20261229-070227-711e91a2/`에 있습니다. DB와 로그의 해시는 로컬 명세에만 보관합니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `C58A22281BCDD1CBC2026320A67465F7350D94A984A507BEEAB3505A51D4D594` |
| previous-dist.zip | `69A531093769F5FD8B2EBFF2831F544451D14B145AFB5E6FFC076EAF87A343F2` |
| source-before.zip | `584C6281E198F36514CDAE81DB6C31427181798588A6C0F82C3BF593EC8EE7A7` |
| source-candidate.zip | `8401E032EB9DF65C05ECEA7B045BB2972A3393F113D6626228184BA8F131EA98` |
| deployed.exe | `7323825B3E1FAEE0618BC5086708CB45F0C4C6F03177482F2C87871E33C23DCF` |

2.23.6으로 되돌릴 때는 Quit으로 정상 종료하고 운영 프로세스 부재와 `previous.exe`의 해시를 확인합니다. [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 DB와 로그를 유지하고 EXE만 복원합니다. Run으로 시작한 뒤 프로세스 수, 세션, 버전과 해시를 대조합니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.7.0`
- ProductVersion `2.23.7+f57e8960df4ff184ab4bdca8e0ed95e04f02faa2`
- 크기 32,527,759바이트
- SHA-256 `7323825B3E1FAEE0618BC5086708CB45F0C4C6F03177482F2C87871E33C23DCF`

## Mac·Windows 앱의 xAI 카드

사용자 확인: 정상(2026-12-29 07:09 KST, xAI 카드)

## 수행하지 않은 검증

- 두 앱의 다른 화면과 모바일 사이트 실제 화면, 계정 조회는 확인하지 않았습니다.
- 실제 알림 표시, 계정 로그인·로그아웃, 모바일 한도·크레딧 송수신, 재부팅 후 자동 시작, 절전 복귀와 백업 복원은 검증하지 않았습니다.
