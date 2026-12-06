# Windows 2.12.0 배포 기록

## 변경 범위

- **2.11.1의 조회 간격 변경(#197).** xAI·Gemini 앱·Antigravity는 사용량이나 리셋 시각과 관계없이 자동으로 30분마다 조회하고 실패해도 30분 뒤 재시도합니다. Antigravity 수동 Refresh의 10분 제한을 제거했습니다. Codex·Claude는 기존 사용량·소진·리셋 구간·실패 재시도 규칙을 유지합니다. Windows 2.11.1은 별도 배포를 생략하고 이 변경을 2.12.0에 함께 배포했습니다.
- **2.12.0의 한도 주기 기록·CSV 내보내기(#201).** Windows에서 Codex·Claude·Gemini 앱·Antigravity의 실시간 성공 조회를 한도 창별로 기록합니다. 캐시 복원과 실패·취소는 기록 대상에서 제외합니다. xAI는 기록 대상에서 제외하며, Mac에는 기록기를 연결하지 않습니다. 주기별 관측 수·최대/최종 사용률·조기 종료 여부를 로컬 SQLite에 저장하고 닫힌 지 400일이 지난 주기를 정리합니다. 트레이의 **한도 기록 내보내기…**에서 UTF-8 CSV를 저장합니다. 모바일 송신 계약은 유지합니다.
- 새 공통 파일은 `QuotaHistory.cs`, `UsageStore.QuotaHistory.cs`, `QuotaHistoryTests.cs`입니다. 기존 `QuotaSources.cs`, `AccountQuotaPolicy.cs`, `QuotaPanelModel.cs` 등은 주기와 표시를, `AccountQuotaMonitor.cs`와 Windows 트레이 코드는 기록기와 저장 메뉴 연결을 담당합니다. #202에서 `AiBurgerClock.csproj`의 버전 필드 세 개를 올렸습니다.

## 빌드와 검사

| 검사 | 결과 |
|---|---|
| .NET SDK와 Windows Portable publish | `10.0.404`, `-warnaserror` 통과, 경고 0·오류 0 |
| 단일 EXE self-test | 293,051건 통과, 한도 주기 기록·보관·CSV 합성 검사 51건 포함, 종료 코드 0 |
| 고정 after 슬롯 합성 smoke | 1회, 1,222건 통과, PNG 76장, 종료 코드 0 |

준비 로그는 `artifacts/release-2.12.0-preparation-20261129/`, smoke 요약은 `artifacts/r2120/windows-tests/after/20261129-193545-200-b083e0/summary.json`에 보관했습니다.

## 외부 실행과 사용자 확인

- **2026-11-29 KST 사용자 확인.** 사용자가 Codex 밖 PowerShell에서 배포를 완료했습니다. 트레이 상주와 프로세스 1개를 확인했습니다.
- **실행 전 증거.** `deployment-receipt.run/verified-before-launch.json`에서 `Receipt`, `Preflight`, `Backup`, `Replace`, `Inspect`가 모두 `Passed`입니다. 배포 스크립트가 이 단계에서 운영 프로세스 부재, DB 경로와 WAL/SHM 부재, 백업 해시, 후보 일치, 알림 등록·자동 시작 대상 불변, 해제 dry-run을 확인했습니다. 증거 파일은 실행 요청 전에 저장되므로 앱 실행은 위 사용자 확인으로 기록합니다. 최종 콘솔 JSON과 스크립트 종료 코드는 별도로 확인하지 못했습니다.
- **한도 화면 사용자 확인.** 상세에서 xAI·Gemini 앱·Antigravity는 자동 30분, Codex·Claude는 기존 사용량 기준으로 표시됐습니다.
- **CSV 사용자 확인.** 19:37 KST경 배포한 2.12.0의 첫 실시간 성공 조회부터 주기 기록이 시작됩니다. 사용자는 배포 30분 뒤 CSV를 저장해 사용 중인 대상의 행이 생성됐음을 확인했습니다. 첫 행의 정확한 기록 시각은 조회하지 않았습니다.

## Git 기준점과 백업

| 항목 | 커밋 |
|---|---|
| 조회 간격 변경 전 main | `30bbee848f04f9132fef6a7e0d03c3699075fed2` |
| #197 검증 HEAD | `5dd1af4c2ae3303a1fd0400a098d47713ac8c783` |
| #197 병합 | `36f17118626922fa729f8db3e0424f7ec8e54fe6` |
| #201 검증 HEAD | `581c9a20e2716758bc1cd87c4aefb5245864ee4d` |
| #201 병합 | `068c0862f71eb6f58caa574c2d38b58f1afa5093` |
| #202 버전 변경 | `8122e5bcb38d168d33e634022f85692d44d61ab2` |
| #202 병합 및 후보·최종 EXE 소스 | `c827795326f844b9503a7c3c29696b447eb4a409` |
| 이전 2.11.0 EXE 소스 | `40687b23e2efd7442f8348067117ce5b8675a44d` |

배포 영수증은 `artifacts/release-2.12.0-preparation-20261129/deployment-receipt.json`입니다. 이전 신원은 실제 2.11.0 배포에 사용한 원본 영수증에서 읽었습니다. 로컬 백업 `../backups/release-2.12.0.0-20261129-193742-aac20632/`에는 아래 파일과 `data/`의 DB·로그 복사본, `data-manifest.json`이 있습니다. 백업은 로컬에 보관합니다.

| 로컬 백업 파일 | SHA-256 |
|---|---|
| `previous.exe` | `F815E75DDE7750DCC80D74FFA6FFFE6B23413A64F6909A3C2111E9BF373BB5AD` |
| `previous-dist.zip` | `208710022681422D3E29EB2842A2FCA4F9CAE8CC3793EE3B60963CCC8BD3593C` |
| `source-before.zip` | `8FEF1E258E04E8FC8CEC868DB3BC9FB19D4E818738ABCA4C056BF96A858567B1` |
| `source-candidate.zip` | `E4BDE88BF092A56C5BA8267E2D553A4F3823578BEF1F0FCC2569E01F56B9E7CE` |
| `deployed.exe` | `71D2E188B058D8173201BCBB76E011C93B215D3B45703BEDA7F330C61834CC75` |

복원이 필요하면 Codex 밖에서 앱을 정상 종료하고 `previous.exe`의 버전·해시를 대조한 뒤 아래 운영 경로의 EXE를 교체합니다. 교체 후 `2.11.0.0`과 이전 SHA-256을 대조합니다. DB·로그·등록은 보존합니다. [외부 배포와 복원 절차](../../WINDOWS_DEPLOYMENT.md)

## 최종 EXE

배포 후 운영 EXE를 읽기 전용으로 확인했습니다. 후보와 백업의 `deployed.exe`도 같은 SHA-256입니다.

| 항목 | 값 |
|---|---|
| 경로 | `dist/win-x64/AI Burger Clock.exe` |
| FileVersion | `2.12.0.0` |
| ProductVersion | `2.12.0+c827795326f844b9503a7c3c29696b447eb4a409` |
| 크기 | 31,483,279바이트 |
| SHA-256 | `71D2E188B058D8173201BCBB76E011C93B215D3B45703BEDA7F330C61834CC75` |

## 수행하지 않은 검증

- self-test의 심볼릭 링크 검사 1건은 임시 파일 시스템에서 링크를 생성할 수 없어 건너뛰었습니다.
- 반복 smoke와 반복 실행 시 트레이 기록 증가 여부는 평가하지 않았습니다.
- 재부팅 뒤 자동 시작과 실제 OS 알림 노출은 확인하지 않았습니다.
