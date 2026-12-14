# Windows 2.15.0 배포 기록

## 변경 범위

- P5(#229·#230)는 Antigravity의 웹 화면 읽기를 공식 `agy -p /usage --output-format json --print-timeout 20s`로 전환합니다. CLI가 반환하는 Gemini Models의 5시간·주간 두 창과 정확한 리셋을 사용합니다. 시작과 수동 새로 고침에 조회하며, 예약은 30분 간격입니다. 로그인 필요가 확인되면 예약을 멈추고 수동 새로 고침에서 다시 확인합니다.
- Gemini 앱 웹 로그인과 Antigravity CLI 인증을 분리했습니다. Antigravity 웹 조회와 전용 켜기 메뉴를 제거하고, 기존 `AccountQuota.v1.AntigravityWeb`는 보존합니다. 새 응답은 `AccountQuota.v1.Antigravity`에 저장합니다.
- 한도 기록과 송신은 `antigravity-web:five-hour`·`antigravity-web:weekly`를 계속 씁니다. 모바일 송신 계약은 v3이며 새 응답은 `resetPrecisionMinutes`를 생략합니다. 사이트는 기존 v3를 계속 받으므로 사이트 배포 없이 진행했습니다. 앱·사이트의 반올림된 남은 시간 표시는 ‘약’을 유지합니다.
- #231·#232에서 Windows 2.15.0과 Mac 0.14.0 버전을 각각 올렸습니다. 이 기록의 배포 대상은 Windows입니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK·Windows Release 빌드·후보 Portable publish | SDK `10.0.404`, 빌드와 게시 모두 `-warnaserror`와 종료 코드 0, 경고·오류 0 |
| 단일 EXE `--self-test` | 293,110건 통과, 종료 코드 0. 심볼릭 링크 검사 1건은 임시 파일시스템 제약으로 건너뜀 |
| 고정 after 슬롯 합성 `--smoke-test` | 1회 1,233건 통과, 종료 코드 0, 합성 PNG 76장 |
| 후보 내장 PDB | `EmbeddedPdb=true`, 247,757바이트. 후보 SHA-256 및 검사 JSON 일치 |
| Windows agy 실응답(#229 검증 HEAD) | 별도 호출 종료 0, `SUCCESS`, 0턴·0토큰, 공통 파서 수락 |

로그·영수증·내장 PDB 검사는 `artifacts/release-2.15.0-preparation-20261201/`에 보관합니다.

## 외부 배포

- 2026-12-01 14:40 KST에 사용자가 Codex 밖 PowerShell에서 기존 외부 배포 스크립트를 실행했습니다. `Succeeded=true`와 여섯 단계 `Passed`는 사용자 확인입니다.
- `verified-before-launch.json`으로 Receipt·Preflight·Backup·Replace·Inspect까지 통과한 것을 별도로 확인했습니다. 실제 운영 경로 `%LOCALAPPDATA%/AIBurgerClock`의 DB·WAL/SHM 상태, 이전 EXE와 DB·로그 백업, 교체 후 알림 등록과 자동 시작 대상 불변은 실행 전 검사에 포함됩니다.
- 실제 운영 경로에 배치된 EXE의 버전·크기·해시와 백업의 `deployed.exe`가 영수증과 일치했습니다. 새 운영 프로세스 1개를 확인했습니다.

## 운영 확인

- **첫 조회:** 14:40:14 KST 시작 후 14:40:20에 CLI 전용 캐시가 처음 생성됐습니다. 두 행 모두 리셋 시각이 있고 추정 정밀도 필드는 없었습니다. 조회 완료 후 이 앱이 띄운 agy 자식 프로세스는 0개였습니다.
- **캐시 전환:** 배포 전 백업과 운영 DB를 읽기 전용으로 비교했습니다. 옛 웹 캐시가 동일하게 남아 있으며 배포 전 없던 CLI 캐시가 생성됐습니다.
- **한도 화면:** 사용자가 Antigravity 5시간·주간 두 행을 확인했습니다. 리셋 시각 앞에는 ‘약’이 없고, 반올림한 남은 시간에만 표시된다고 정정 확인했습니다.
- **모바일 사이트:** 사용자는 Antigravity의 남은 시간에 ‘약’이 남은 것을 확인했습니다. 사이트의 `compactResetCountdown`은 정밀도 필드가 없는 행도 남은 시간을 반올림해 이 문구를 표시합니다. 이번 배포에서 해당 문구와 사이트는 변경하지 않았습니다. 새 송신 수신 시각은 미확인입니다.
- **예약 재조회:** 첫 조회는 14:40:20 KST, 두 번째 조회 성공은 14:42:41 KST입니다. 두 번째 조회는 30분보다 앞서 발생했으며 트리거는 확인하지 못했습니다. 같은 프로세스에서 15:12:41 KST 예약 시각 뒤 15:12:47에 CLI 성공 캐시가 갱신됐습니다. 직전 성공으로부터 30분 6초 뒤입니다. agy가 시작되는 순간은 포착하지 못했으며 완료 후 `agy.exe`는 0개였습니다.

CSV 내보내기의 원본인 한도 주기 표에서 행 ID와 관측 시각만 비교했습니다. 아래 시각은 리셋 시각이 아니라 앱 관측 시각(KST)입니다.

| 행 ID | 배포 전 최신 관측 | 배포 후 관측 | 예약 시각 뒤 관측 | 결과 |
|---|---|---|---|---|
| `antigravity-web:five-hour` | 12-01 04:01:30 | 12-01 14:42:41 | 12-01 15:12:47 | 기존 행 보존, 같은 행 ID로 시작한 새 주기에 다음 관측 기록 |
| `antigravity-web:weekly` | 12-01 14:17:00 | 12-01 14:42:41 | 12-01 15:12:47 | 배포 전과 같은 주기 및 행 ID에 새 표본 기록 |

## Git 기준점과 백업

| 항목 | 커밋 |
|---|---|
| P5 합친 검증 HEAD | `1273e48785a2db7aa135b3659d3bdfa3e7e0eb68` |
| #229 main 병합 | `82cbddfee9726245ac2ef21ed6194ae794103f52` |
| #231 Windows 버전 변경 병합 | `c65991501f4312ee3450a87fe054a4b5b7dfacdb` |
| #232 Mac 버전 변경 병합·최종 EXE 소스 | `ca53a268a1a2c94bc2b0e3f0f0fdee891d3bdcc3` |

배포 영수증은 `artifacts/release-2.15.0-preparation-20261201/deployment-receipt.json`입니다. 이전 신원은 2.14.2 원본 영수증에서 읽었습니다. `../backups/release-2.15.0.0-20261201-144010-08f2a0c5/`에 이전 EXE·dist ZIP·신구 소스 ZIP·실제 배포 EXE와 DB·로그 복사본을 보관합니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `E7814A570305F3D6B0000B782E3421C973511F9EEEA4C5FA09450C3D4E7351B5` |
| `previous-dist.zip` | `40F196277C655B9EF9488F2CDB4362168EE60886A5754457D3327B68BB095139` |
| `source-before.zip` | `E9E384782561951AA5CBE5874A18513BCF5CB7F938A4DB6584F27AC69F9A20DB` |
| `source-candidate.zip` | `ECAA141D398E8A61120762FAD663FE2D756F7933948F180F103688BFBCB4CDC6` |
| `deployed.exe` | `B8C935EC2CA8ADDA0AA867456C4EB43AFA3F78878FBDD56422BBBDA4CC961F56` |

이전 EXE의 복원이 필요한 경우 사용자 외부 종료 뒤 백업의 `previous.exe`와 위 해시를 대조하는 기존 절차를 적용합니다. [Windows 배포 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

| 항목 | 값 |
|---|---|
| 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.15.0.0` |
| ProductVersion | `2.15.0+ca53a268a1a2c94bc2b0e3f0f0fdee891d3bdcc3` |
| 크기 | 31,479,183바이트 |
| SHA-256 | `B8C935EC2CA8ADDA0AA867456C4EB43AFA3F78878FBDD56422BBBDA4CC961F56` |

## 수행하지 않은 검증

- 실제 agy 로그인·로그아웃이나 만료 재현, 반복 smoke, 재부팅 뒤 자동 시작, 실제 알림 노출은 확인하지 않았습니다.
- CSV의 실사용률이나 리셋 값이 담긴 파일은 열거나 기록하지 않았습니다. 두 행은 CSV가 읽는 저장 원본에서 관측 시각만 확인했습니다.
