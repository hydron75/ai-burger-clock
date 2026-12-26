# Windows 2.19.0 배포 기록

2026-12-13 KST에 Windows 2.18.0에서 2.19.0으로 교체했습니다.

## 변경 범위와 파일

#294에서 한도 화면에 Google AI API 크레딧 행을 추가했습니다. 트레이의 **API 크레딧 · Google AI**에서 로그인하고 결제 계정을 선택한 뒤 **크레딧 열기**로 확정합니다. 선택 정보는 로컬 설정에만 보관합니다. 계정을 변경할 때 이전 계정의 잔액 캐시를 삭제합니다. 로그아웃하면 선택 정보와 캐시, 전용 프로필을 정리합니다.

Claude·OpenAI와 마찬가지로 로그인 직후 한 번 조회하고 이후 **지금 조회**로 갱신합니다. 로그인 직후 조회도 제공사별 60초 간격과 하루 20회(KST) 제한을 따릅니다. 재시작과 구독 한도 새로고침으로는 크레딧을 조회하지 않습니다.

- 기존 수정(#294) — `WindowsClaudeCredits.cs`, `WindowsClaudeCreditWeb.cs`, `WindowsClaudeCreditChecks.cs`, `SelfTest.cs`.
- 기존 수정(#296 및 기록) — `AiBurgerClock.csproj`, `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`, `MAINTENANCE_2_18_0.md`.
- 신규 — `MAINTENANCE_2_19_0.md`.

## 배포 전 확인

- [2.18.0 사용자 확인](docs/archive/MAINTENANCE_2_18_0.md#배포-후-사용자-확인) — 12월 13일 08:24에 OpenAI 로그인과 크레딧 행 표시, Claude 재로그인 없는 수동 재조회 성공을 확인했습니다.
- #294 별도 시험 빌드에서 Google 로그인과 결제 계정 선택, 창 자동 닫힘, 로그인 직후 조회, 재시작 후 로그인 유지와 자동 조회 생략, 숨은 수동 조회, 쿨다운 안내, 로그아웃 정리 모두 통과했습니다. Claude·OpenAI 합성 행 유지도 통과했습니다.

## 빌드와 검사

- .NET SDK 10.0.405. 별도 작업 트리에서 `build.ps1 -Publish`로 Release 빌드와 단일 EXE 게시를 진행했습니다. 경고 0건, 오류 0건, 종료 코드 0. 운영 dist는 Deploy에서만 교체했습니다.
- 게시 후보 자체 검사 293,904건 통과(Windows API 크레딧 합성 43건 포함), 종료 코드 0. 링크 생성 권한이 필요한 심볼릭 링크 검사 4건 SKIP.
- `Test-WindowsCandidatePdb.ps1` 종료 코드 0, `EmbeddedPdb=true`, 319,489바이트.
- 후보, 빌드·게시·자체 검사 로그, `candidate-pdb.json`, `deployment-receipt.json`은 `artifacts/release-2.19.0-preparation-20261213/`에 있습니다. 이전 EXE는 2.18.0 원본 영수증과 대조했습니다.

## 배포와 운영 확인

- 운영 저장소 main을 #296 병합 커밋으로 fast-forward하고 변경이 없음을 확인했습니다. 교체 전 2.18.0은 세션 2에서 한 개(PID 42532) 실행 중이었습니다.
- 08:44:15 Quit 종료 코드 0, 운영 프로세스 0개, DB WAL·SHM 없음 확인.
- 08:47:36 Smoke 요청 `b1fdb7e3f046493b9d684ddf3b7b52a1`과 결과 ID 일치, 종료 코드 0. 세 회차 모두 1,272건 통과, PNG 각 76개. 트레이 기록 증가 검사 통과. 보고서 경로는 `artifacts/is-b1fdb7e3/windows-tests/after/`입니다.
- 08:47:58 Deploy 요청 `84f75cf954dc431fb7ee85885b46df09`과 결과 ID 일치, 종료 코드 0, `Succeeded=true`, `Failure=null`. Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed. 알림 대상과 자동 시작 경로가 유지됐고 등록 해제 dry-run 종료 코드 0, 변경 없음. 복원은 필요하지 않았습니다.
- Deploy 내부 Run으로 세션 2에 운영 프로세스 한 개(PID 16272)가 실행됐습니다. Run은 앱 상주 중으로 종료 코드가 아직 없습니다. 운영 EXE의 버전과 해시가 영수증과 일치했고 Claude·OpenAI 크레딧 설정은 교체 전후 모두 활성 상태였습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 작업 전 main | `11259f1bb4ae99fc2137ad6abdbc8f4eedb2836d` |
| #294 검증 HEAD | `a26642913723d64244d6855016c2e66cf5135174` |
| #294 병합 | `7dce7870e7428d2dd06f9294fb5905e570f6e6e5` |
| #296 버전 변경 | `8a4b856b88d4413d2d30446825c9283e03101e55` |
| #296 병합 및 최종 EXE 소스 | `8a17f5ad28b3e01cc3e0206f9427ce116bd259ab` |

로컬 백업은 `../backups/release-2.19.0.0-20261213-084750-f329ff8e/`에 있습니다. 배포 도구가 실제 데이터 경로와 DB를 포함한 백업의 해시 일치를 확인했습니다. 백업은 GitHub에 올리지 않습니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe`, `replaced.exe` | `60BA99728CE98B11CA573AE6B6B8D73E0DE723C9CE11BA61D50E0AAC590B608B` |
| `previous-dist.zip` | `8BFC17F53EA768653152D2AABF0473B4D9A0556F45B3E6A9C59008873EAF373A` |
| `source-before.zip` | `4E2238679817EBAB5620F98E6211799BC4514233A2428D5631C8CF031A1E59F4` |
| `source-candidate.zip` | `32ECC8A00E16898CA6E001432DCC60BCB473981AC71722448C42622BCCD31727` |
| `deployed.exe` | `8E8C8DC6766A397EFAC73BBC086B25ACCBBB4E627AFA06B02BEADD4E29A2FE89` |

2.18.0으로 되돌릴 때는 Quit으로 정상 종료하고 `previous.exe` 해시를 대조한 뒤 [Windows 배포 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 복원합니다.

## 최종 EXE

- `dist/win-x64/AI Burger Clock.exe` · 31,982,991바이트
- FileVersion `2.19.0.0`
- ProductVersion `2.19.0+8a17f5ad28b3e01cc3e0206f9427ce116bd259ab`
- SHA-256 `8E8C8DC6766A397EFAC73BBC086B25ACCBBB4E627AFA06B02BEADD4E29A2FE89`

## 사용자 확인 기록

2026-12-13 사용자 확인(기기 미지정) — 운영 앱 Google 로그인 정상. Windows 운영 앱에서의 성공 여부는 미확인입니다.

## 수행하지 않은 검증

교체 후 Claude·OpenAI 실제 조회, 일일 제한 소진, 알림 노출, 재부팅 후 자동 시작과 절전 복귀는 확인하지 않았습니다.
