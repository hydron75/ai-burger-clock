# 버전 기록 절차

[AGENTS.md](AGENTS.md)의 "작업을 마칠 때: 버전 기록"에서 옮긴 절차입니다.

Windows 버전 작업은 다음 방식으로 기록합니다. 최근 예: [MAINTENANCE_2_16_2.md](docs/archive/MAINTENANCE_2_16_2.md)(2.16.2).

1. **버전 올리기:** [AiBurgerClock.csproj](AiBurgerClock.csproj)의 `Version`, `AssemblyVersion`, `FileVersion`을 함께 바꿉니다. 버전은 이 파일에서만 관리합니다.
2. **작업 기록 문서 만들기:** 루트에 작업별 Markdown을 새로 만듭니다. 제목에 버전을 적고 다음을 담습니다.
   - 동작 또는 수정 범위, 원인.
   - 변경 파일: 기존 수정 / 신규로 나눈 목록.
   - 검증 결과: SDK 버전, 경고·오류 수, 자체 검사 assertion 수와 종료 코드, smoke 결과, 로그 위치(`artifacts/<작업명>/`).
   - 수행하지 않은 검증: 실제 재부팅·절전 복귀·알림 노출 등 확인하지 못한 것을 명시합니다.
   - 기준점과 복원: “Git 기준점과 백업” 절에 다음을 적습니다.
     - Git 기준점 표: 작업 전 main, 검증한 PR HEAD, PR 병합, 버전 변경(별도 커밋이면), 최종 EXE의 소스 커밋. 전체 커밋 해시로 적습니다.
     - 로컬 백업: 앱 종료와 DB의 활성 WAL 없음을 확인한 뒤 `../backups/release-<버전>-<날짜>/`에 이전 dist ZIP, DB, 소스 ZIP, 교체된 EXE를 두고 경로와 SHA-256을 적습니다. 백업은 GitHub에 올리지 않습니다.
     - 이전 버전으로 되돌리는 방법.
   - 최종 EXE: 경로, FileVersion, ProductVersion(`+커밋 해시` 포함), 크기, SHA-256.
3. **README 갱신:** 제목의 버전, 상단의 “최신 변경과 검사 결과” 링크, 사용법 변경, 끝의 “더 자세히 보기” 목록에 새 문서를 반영합니다.
4. **CODE_GUIDE 갱신:** 상단의 “N.N.N 기준” 표기와 소스 파일 지도(파일 수 포함)를 맞춥니다.
5. **BACKLOG 갱신:** 반영한 항목의 상태를 “N.N.N에 반영”으로 바꾸고 기록 문서를 가리킵니다. 보류한 항목은 이유와 함께 남깁니다.

2.1.0까지의 기록은 Git 도입 전이라 백업 ZIP(`../backups/…`)만으로 기준점을 남겼습니다. 2.1.1부터는 위와 같이 Git 커밋을 기준점으로 적고 로컬 백업을 함께 남깁니다. 예: [RELIABILITY_FIX.md](RELIABILITY_FIX.md)(2.1.1), [MAINTENANCE_2_1_2.md](docs/archive/MAINTENANCE_2_1_2.md)(2.1.2)의 “Git 기준점과 백업” 절.
