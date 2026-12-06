# Windows 2.13.0 배포 기록

## 변경 범위

- #205와 #206에서 한도 조회 재설계 P3의 로그인 상태를 공통화했습니다. Claude와 Codex는 앱 시작, 6시간 주기, 수동 Refresh, 한도 조회 실패·회복 때 별도 경량 루프에서 로그인 상태를 확인합니다. Claude의 기존 7일 전 경고와 알림 중복 방지 규칙을 유지합니다.
- Codex는 공식 `codex login status`의 종료 코드와 허용된 출력으로 상태를 판단합니다. Gemini 앱·Antigravity는 마지막 실시간 조회 결과로 판단합니다. xAI는 로그인 상태가 미확인이면 상세 절을 표시하지 않습니다. 모바일 송신 계약은 그대로입니다. [설계와 공식 출력 근거](../../QUOTA_SOURCES_DESIGN.md)
- 새 공통 타입·파서·검사는 `QuotaAuth.cs`, `CodexAuth.cs`, `QuotaAuthTests.cs`에 있습니다. `AccountQuotaClient.Auth.cs`, `AccountQuotaMonitor.Auth.cs`, `ClaudeAuth.cs`는 기존 Claude 전용 파일을 일반화하거나 이름을 바꾼 파일입니다. `QuotaSources.cs`, `AccountQuotaMonitor.cs`, `QuotaPanelModel.cs`와 Windows 트레이 코드가 조회원·상세·알림을 연결합니다. #206에서 Mac 호스트와 합성 검사를 연결했고, #207에서 `AiBurgerClock.csproj` 버전 필드 세 개를 올렸습니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK와 Windows Portable publish | `10.0.404`, `-warnaserror` 통과, 경고 0·오류 0 |
| 단일 EXE `--self-test` | 293,089건 통과, 종료 코드 0. 공통 인증·Codex 합성 검사 37건 포함 |
| 고정 after 슬롯 합성 `--smoke-test` | 최초 시도는 운영 앱 실행 중이라 슬롯 복사 전에 거부됨. 사용자가 앱을 종료한 뒤 같은 SHA-256 후보로 1회 실행, 1,222건 통과·PNG 76장·종료 코드 0 |

빌드·self-test와 smoke 실행 로그는 `artifacts/release-2.13.0-preparation-20261129/`에 있습니다. 성공한 smoke 요약은 `artifacts/r2130/windows-tests/after/20261129-212923-928-ed8b7c/summary.json`에 있습니다.

## 외부 배포와 사용자 확인

- **2026-11-29 KST 사용자 확인.** Codex 밖 PowerShell에서 배포 스크립트 결과는 `Succeeded=true`였습니다. 트레이에 상주했고 프로세스는 1개였습니다.
- **실행 전 검증.** 영수증의 `.run/verified-before-launch.json`에서 `Receipt`, `Preflight`, `Backup`, `Replace`, `Inspect` 모두 `Passed`였습니다. DB 경로와 WAL/SHM 부재, 백업 해시, 알림 등록·자동 시작 대상 불변, 알림 해제 dry-run이 이 단계에 포함됩니다.
- **한도 화면 사용자 확인.** Claude·Codex 상세에 로그인 상태가 표시됐습니다. Gemini 앱·Antigravity는 첫 조회 뒤 표시됐고, xAI에서는 해당 절이 숨겨졌습니다.

## Git 기준점과 백업

| 항목 | 전체 커밋 |
|---|---|
| P3 작업 전 main | `7bac8cd7b86df61c56f4d645b28d9b2cff179295` |
| #205 Windows 코드 검증 HEAD | `9789d4c803dba6d2d9d8f10f5f6616ccc355ebb7` |
| #205 검증 기준 HEAD 및 #206의 base | `9d465c4c36608ac19e18915138265f7a891e5f78` |
| #206 병합 및 양쪽 확인을 마친 #205 HEAD | `8132ebf010f8740109cd4762ba5af41641dd9ef3` |
| #205 main 병합 | `0ae41542b13268e9acc1c27c4f7345ae227cdce1` |
| #207 버전 변경 | `b4e08f6fa6503fa5132c1e10d8da811afd1d8ae1` |
| #207 main 병합 | `4e918a65f8a961a8c3778b493998f39841d3c099` |
| 후보·최종 EXE 소스 (#208 병합) | `a372a654e598383a4a2d9838525b14eb6fa6aaed` |
| 이전 2.12.0 EXE 소스 | `c827795326f844b9503a7c3c29696b447eb4a409` |

`9d465c4`는 Windows 코드 검증 뒤 `AGENTS.md`만 바꾼 커밋입니다. #207 병합과 최종 EXE 소스 사이에는 Mac 프로젝트·문서만 달라 Windows 컴파일 입력은 같습니다.

배포 영수증은 `artifacts/release-2.13.0-preparation-20261129/deployment-receipt.json`입니다. 이전 신원은 2.12.0 원본 영수증에서 읽었습니다. 로컬 백업 `../backups/release-2.13.0.0-20261129-213613-79b16bfa/`에 아래 파일과 `data/`의 DB·로그 복사본 및 `data-manifest.json`을 보관합니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `71D2E188B058D8173201BCBB76E011C93B215D3B45703BEDA7F330C61834CC75` |
| `previous-dist.zip` | `62B7077A2324949E0BF58A5473AF668190E1AEB6971F793673890C9D3CA9534E` |
| `source-before.zip` | `E4BDE88BF092A56C5BA8267E2D553A4F3823578BEF1F0FCC2569E01F56B9E7CE` |
| `source-candidate.zip` | `2AAD27FE2765535C13435F7371D3FCFBD83725C40FEC2D6304DE5EB655E8E60E` |
| `deployed.exe` | `4918BA24880ED008697139171E7FDF80979BF5AFFDAA134F4ACDEA883567339F` |

복원이 필요하면 Codex 밖에서 앱을 정상 종료하고 `previous.exe`의 버전·해시를 대조한 뒤 운영 경로의 EXE를 교체합니다. 교체 후 `2.12.0.0`과 이전 SHA-256을 대조합니다. DB·로그·등록은 보존합니다. [외부 배포와 복원 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

배포 후 운영 EXE를 읽기 전용으로 확인했습니다. 버전·크기·SHA-256이 후보와 일치했고, 백업의 `deployed.exe`도 같은 해시였습니다.

| 항목 | 값 |
|---|---|
| 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.13.0.0` |
| ProductVersion | `2.13.0+a372a654e598383a4a2d9838525b14eb6fa6aaed` |
| 크기 | 31,503,759바이트 |
| SHA-256 | `4918BA24880ED008697139171E7FDF80979BF5AFFDAA134F4ACDEA883567339F` |

## 수행하지 않은 검증

- 임시 파일 시스템 제약으로 self-test의 심볼릭 링크 검사 1건을 건너뛰었습니다.
- 실제 로그아웃·만료 상태와 Codex의 6시간 재확인 주기 실측은 하지 않았습니다. 상태 판정은 합성 입력으로, 공통 6시간 일정은 가짜 시계로 검사했습니다.
- 배포 후 한도 기록 CSV 누적 확인 결과는 아직 기록되지 않았습니다.
