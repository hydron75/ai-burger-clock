# Windows 2.14.2 배포 기록

## 변경 범위

- #223·#224에서 Windows와 Mac의 공식 상태 표시 이름을 `Gemini`에서 `Google AI`로 바꿨습니다. 공통 이름은 상태 카드·트레이 툴팁·알림·기록·통계에 적용합니다. Windows 트레이 툴팁이 127자를 넘어가는 경우 전환 시각 줄을 짧게 표시합니다.
- 상태 상세의 대상 줄은 “Google 공식 대시보드의 Gemini 제품 기준 · Gemini 앱·Antigravity 공통 · Gemini Notebook·기타 제품 제외”입니다. 메인 결정에 따라 `ProviderStatusClient`가 제공하는 상태 사유와 관련 구성 요소의 공식 제품명 `Gemini`를 유지합니다. Gemini·Antigravity 한도 박스와 공식 상태 판정도 그대로입니다.
- `AiBurgerClock.csproj`의 Release 빌드와 Portable 게시가 모두 `DebugType=embedded`를 쓰도록 맞췄습니다. `Test-WindowsCandidatePdb.ps1`로 후보 EXE 내부의 앱 DLL을 검사하고, 내장 PDB와 후보 해시를 JSON으로 남긴 뒤 영수증을 생성합니다. [Windows 배포 준비 절차](../../WINDOWS_DEPLOYMENT.md#준비와-사용자-실행)
- 사이트 v22에 공식 상태 제목과 상세 대상 문구를 반영했습니다. 사유의 `Gemini`, 한도 박스 이름, 수신 계약은 유지했습니다. 사이트 소스는 `410af1436a0f867301513d7447cbeb31303cb351`이며, 화면 하단에는 #223 병합 커밋 `37173c4`가 표시됩니다.
- 앱의 공통 표시는 `ProviderNames.cs`와 `StatusPanelModel.cs`, 툴팁은 `TrayPresentation.cs`에서 바꿨습니다. #226에서 Windows 버전 필드 세 개를 올렸습니다. 이 문서 PR의 신규 파일은 이 배포 기록입니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK와 Windows 빌드·Portable publish | `10.0.404`, 둘 다 `-warnaserror` 통과, 빌드 경고 0·오류 0 |
| 단일 EXE `--self-test` | 293,151건 통과, 종료 코드 0 |
| 고정 after 슬롯 합성 `--smoke-test` | 첫 실행 1,229건 전체 통과, 종료 코드 0, PNG 76장. Google AI 권고와 상세 팝업 Esc 검사 포함 |
| 후보 내장 PDB | 종료 코드 0, `EmbeddedPdb=true`, `EmbeddedPdbBytes=254613`. 검사 JSON의 SHA-256이 후보와 일치 |
| 사이트 v22 | 합성 검사 104건 통과, 상태 상세 47건 C#과 일치. 360·430px에서 v2·v3 모두 잘림 없이 표시 |

로컬 `artifacts/release-2.14.2-preparation-20261130/`에 빌드·게시·self-test·smoke 로그와 `candidate-pdb.json`을 보관합니다. 고정 after smoke 상세는 후보 작업트리의 `artifacts/r2142/windows-tests/after/20261130-225230-829-a517e3/`에 있습니다.

## 외부 배포와 사용자 확인

- **2026-11-30 KST 사용자 확인.** Codex 밖 PowerShell의 배포 스크립트 결과는 `Succeeded=true`였습니다. 운영 상태창에는 **Google AI**가 표시됐고, 한도 박스에는 **Gemini·Antigravity** 이름이 유지됐습니다.
- **실행 전 검증.** 영수증의 `.run/verified-before-launch.json`에서 `Receipt`, `Preflight`, `Backup`, `Replace`, `Inspect` 모두 `Passed`였습니다. 이 단계에 운영 DB 경로와 WAL/SHM 부재, 백업 해시, 알림 등록·자동 시작 대상 불변, 알림 해제 dry-run이 포함됩니다.
- **사이트 v22 확인.** 사이트 배포 후 당시 운영 앱 2.14.1의 새 v3 송신이 저장됐습니다. Google AI 카드, 하단 기준 커밋과 Gemini·Antigravity 한도 행 표시는 사용자 확인입니다.

## Git 기준점과 백업

| 항목 | 전체 커밋 |
|---|---|
| #223 작업 시작점 | `2a5b7814935c7e77a9abed971eaa67f356b5eca4` |
| #223 최종 검증 HEAD 및 #224 병합 | `aec6cf477541059ca494663a874ee71624a2ad77` |
| #223 main 병합 및 사이트 v22 기준 | `37173c43b892718b1ee8de43dc6a8f2ae4972567` |
| #226 Windows 버전 변경 | `1f9a0a457dba5f3e70b54fcd7f98d6eaee830153` |
| #226 main 병합 및 최종 EXE 소스 | `a6cef993e496c8520d5dba7a75ad2c56575db8ab` |

배포 영수증은 `artifacts/release-2.14.2-preparation-20261130/deployment-receipt.json`입니다. 이전 신원은 2.14.1 원본 영수증에서 읽었습니다. 로컬 백업 `../backups/release-2.14.2.0-20261130-230044-39308d0b/`에 아래 파일과 `data/`의 DB·로그 복사본, `data-manifest.json`을 보관합니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `D037EB423223A4ADEF42D67B5FC7C6372B45494A727AE53793BF7603831A7A29` |
| `previous-dist.zip` | `BE026763356C0BAA26C396026E35B76154579C0B7FEFE4CF166F8F78EF75DA7B` |
| `source-before.zip` | `970AAA681F1476A1B4FDBAD9D2A5FC7D5C6E173394CB48077DEF1083CD065F36` |
| `source-candidate.zip` | `E9E384782561951AA5CBE5874A18513BCF5CB7F938A4DB6584F27AC69F9A20DB` |
| `deployed.exe` | `E7814A570305F3D6B0000B782E3421C973511F9EEEA4C5FA09450C3D4E7351B5` |

복원이 필요하면 Codex 밖에서 앱을 종료하고 `previous.exe`의 신원을 확인한 뒤 운영 경로의 EXE를 교체합니다. 교체 후 `2.14.1.0`과 이전 SHA-256을 대조합니다. DB·로그·등록은 보존합니다. [외부 배포와 복원 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

운영 EXE의 버전·크기·SHA-256이 후보와 일치했고, 백업의 `deployed.exe`도 같은 해시였습니다.

| 항목 | 값 |
|---|---|
| 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.14.2.0` |
| ProductVersion | `2.14.2+a6cef993e496c8520d5dba7a75ad2c56575db8ab` |
| 크기 | 31,528,335바이트 |
| SHA-256 | `E7814A570305F3D6B0000B782E3421C973511F9EEEA4C5FA09450C3D4E7351B5` |

내장 PDB가 없던 2.14.1(31,274,383바이트)보다 **253,952바이트** 늘었고, 내장 PDB를 포함했던 2.14.0(31,524,239바이트)보다 **4,096바이트** 큽니다. 이번 후보는 내장 PDB **254,613바이트**를 포함해 약 31.5MB 수준으로 돌아왔습니다. [2.14.1 번들 비교](MAINTENANCE_2_14_1.md#2140-대비-exe-크기)

## 수행하지 않은 검증

- 임시 파일 시스템 제약으로 self-test의 심볼릭 링크 검사 1건을 건너뛰었습니다.
- Windows smoke는 1회 실행했습니다. 반복 실행 시 트레이 이력 증가는 확인하지 않았습니다.
