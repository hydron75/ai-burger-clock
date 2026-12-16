# Windows 2.16.0 배포 기록

## 변경 범위

- P6(#236·#237)는 Google AI 상태 카드에 Gemini 앱(Workspace)과 Gemini API·AI Studio의 공식 상태를 함께 표시합니다. AI Studio는 로그인 없는 별도 WebView2로 공개 화면을 읽습니다. UTC 날짜 기준 7일 전부터 내일까지의 사건을 판정하고, 15분마다 조회하며 제한은 60초입니다.
- 확인된 상태 중 더 심한 장애를 카드에 반영합니다. AI Studio만 확인할 수 없으면 상세에 표시하고 Workspace 판정을 유지합니다. 카드 클릭은 Workspace를 열며, 상세의 별도 링크는 AI Studio 공식 상태 페이지를 엽니다.
- #235는 앱이 실행하는 `agy`의 환경에 `AGY_CLI_DISABLE_AUTO_UPDATE=true`를 넣습니다. Antigravity의 두 한도 행과 30분 예약 조회 및 모바일 송신 v3 계약을 유지합니다.
- #238에서 Windows 프로젝트의 버전 필드 세 개를 올렸습니다. #237의 Mac 호스트는 공통 변경 이력에 포함되며, 이 기록의 외부 배포는 Windows입니다.

## 변경 파일

- 추가한 공통·Windows 파일은 `AiStudioStatusPage.cs`, `AiStudioStatusTests.cs`, `WindowsAiStudioStatusReader.cs`입니다. Mac 호스트는 `MacAiStudioStatusReader.cs`와 `MacAiStudioSmoke.cs`를 추가했습니다.
- 수정 범위는 상태 모니터·패널 모델·공식 주소·상세 팝업과 Windows 트레이 호스트, Mac 호스트와 팁, 공통 소스 등록·합성 검사, `AccountQuotaClient.cs`와 Antigravity 검사, `AiBurgerClock.csproj`와 상태 상세 문서입니다.
- 배포 기록 PR은 이 문서와 `README.md`, `CODE_GUIDE.md`, `BACKLOG.md`만 바꿉니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK·Portable 게시 | SDK `10.0.404`, `-warnaserror` 종료 코드 0, 경고·오류 0 |
| 게시 EXE `--self-test` | 293,161건 통과, 종료 코드 0. 심볼릭 링크 검사 1건 건너뜀 |
| 고정 after 슬롯 합성 `--smoke-test` | 첫 실행 1,235건 통과, 종료 코드 0, 합성 PNG 76장 |
| 후보 내장 PDB | `EmbeddedPdb=true`, 261,467바이트. 검사 JSON의 후보 해시와 영수증 일치 |

게시·자체 검사·내장 PDB·영수증은 `artifacts/release-2.16.0-preparation-20261201/`에 보관합니다. 고정 after smoke의 로그 그룹은 별도 배포 작업트리의 `artifacts/r2160/windows-tests/after/`입니다.

## 외부 배포

- 2026-12-01 19:35 KST에 사용자가 Codex 밖 PowerShell에서 영수증으로 배포했습니다. `Succeeded=true`와 여섯 단계 `Passed`는 사용자 확인입니다.
- 실행 전 증거 `verified-before-launch.json`에서 Receipt·Preflight·Backup·Replace·Inspect가 통과했습니다. 운영 EXE의 FileVersion·ProductVersion·크기·SHA-256과 백업의 배포 EXE·이전 EXE 해시를 영수증과 따로 대조했습니다. 운영 프로세스 1개를 확인했습니다.

## 운영 확인

- Google AI 상세에 `Gemini 앱`과 `Gemini API·AI Studio` 두 줄 및 AI Studio 확인 시각이 표시됐습니다. 사용자가 실제 마우스로 상세 링크를 눌러 기본 브라우저에서 공식 상태 페이지가 열리는 것을 확인했습니다.
- AI Studio 전용 WebView2는 시작 직후와 19:50 KST 예약 조회에서 관찰됐고, 각 조회가 끝난 뒤 전용 프로필 프로세스가 모두 종료됐습니다. 사용자 확인으로 수동 새로 고침 없이 상세의 확인 시각이 19:50으로 갱신됐으며 새 창·작업 표시줄 변화가 없었습니다.
- 사용자 확인으로 Antigravity 5시간·주간 두 행과 다른 Provider 카드가 정상입니다. 시작 직후 Antigravity 조회 성공 시각은 19:35:38 KST였습니다. 수동 새로 고침 없이 다음 30분 예약 조회가 20:05:38 KST에 시작됐고 성공 시각이 20:05:43으로 갱신됐습니다. 성공 시각 필드만 읽기 전용으로 확인했습니다.
- 시작 및 예약 조회의 `agy.exe`는 각각 약 5초 실행됐습니다. 프로세스 트리를 25ms 간격으로 표본 관찰한 동안 앱이 실행한 `agy`의 자식은 관찰되지 않았으며, 각 조회가 끝난 뒤 `agy.exe`는 0개였습니다. 표본 간격보다 짧은 프로세스는 이 방법으로 확인할 수 없습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| #235 전 main | `d0644d8aa2fbefe4108406a88a9e074ed6fa27f9` |
| #235 병합 | `886fbfe40dcb20d42973610878c2c3a2874a3f99` |
| #236 검증 HEAD | `b8d26346370861b960d75d27df62490748341f71` |
| #236 병합 | `1291e983c1e0a00a31110c5bf275330b6dcad5d0` |
| #237 병합 및 #238 기준 main | `54c9e9bfef989364571b374e5b327bb101758ab2` |
| #238 버전 검증 HEAD | `6080ec3274b8d7ecbb4d86998cee55d6bd08d82d` |
| #238 병합 및 최종 EXE 소스 | `b0241b5a9b9fc8e25a246dab207c2b9d998c008a` |

배포 영수증은 `artifacts/release-2.16.0-preparation-20261201/deployment-receipt.json`입니다. 이전 신원은 2.15.0 원본 영수증에서 읽었습니다. 로컬 백업 경로는 `../backups/release-2.16.0.0-20261201-193526-34a09570/`입니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe`·`replaced.exe` | `B8C935EC2CA8ADDA0AA867456C4EB43AFA3F78878FBDD56422BBBDA4CC961F56` |
| `previous-dist.zip` | `E4DE5E67C6D88EA6138D9D35C418BA95753A089EDE68F8EE1D403142B2A12020` |
| `source-before.zip` | `ECAA141D398E8A61120762FAD663FE2D756F7933948F180F103688BFBCB4CDC6` |
| `source-candidate.zip` | `B31D7D0C6EC787B9F6843C378826BC2139C2031E940AFA5B2B73E41C2289F285` |
| `deployed.exe` | `5C9711FF5FFA26A199256AAD2AF52263109126B84E9D5CDB4003C3F0F4429BA1` |

이전 버전 복원이 필요한 경우 사용자가 운영 앱을 종료한 뒤 백업의 `previous.exe` 해시를 대조하고 Windows 외부 복원 절차를 적용합니다. [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

| 항목 | 값 |
|---|---|
| 운영 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.16.0.0` |
| ProductVersion | `2.16.0+b0241b5a9b9fc8e25a246dab207c2b9d998c008a` |
| 크기 | 31,561,103바이트 |
| SHA-256 | `5C9711FF5FFA26A199256AAD2AF52263109126B84E9D5CDB4003C3F0F4429BA1` |

## 수행하지 않은 검증

- Windows 재부팅·절전 복귀, 실제 장애·완화 페이지 및 운영 알림 노출, 반복 smoke의 트레이 기록 증가 비교는 검증하지 않았습니다.
- Google·agy 로그인 및 로그아웃은 하지 않았습니다. 계정 값이나 실제 사용량을 기록하지 않았습니다.
