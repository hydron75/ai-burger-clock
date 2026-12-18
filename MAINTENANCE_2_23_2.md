# Windows 2.23.2 배포 기록

2026-12-18 KST에 모바일 사이트 v30을 먼저 게시하고 Windows 2.23.1을 2.23.2로 교체했습니다.

## 사용자에게 보이는 변화

기존 송신 데이터로는 모바일 사이트가 Google AI 월 지급분과 Vertex 체험을 구별할 수 없었습니다. #349의 [API 크레딧 송신 v3](API_CREDITS_EXPORT.md)는 원본 이름과 결제 계정 ID를 보내지 않고 `googleCreditCategory`로 분류 결과만 전달합니다. 송신 본문의 `totalAvailable`과 `soonestExpiryUtc`는 계속 전체 지급분 기준입니다.

- **모바일 사이트 v29**(기준 `79b675e`)는 OpenAI 고객지원 문의 접수 장애만 가리키는 사건을 제외합니다. xAI 사건 추적값이 손상되면 첫 정상 응답에서 24시간을 세고, 이후 정상 응답에서 추적을 초기화합니다. 도중에 장애나 범위 미확인 사건이 나타나면 기존 타이머를 지우고 다음 정상 응답부터 다시 셉니다. 조회 실패만으로는 추적을 해제하지 않습니다.
- **모바일 사이트 v30**(기준 `74ceae6`)은 v1·v2·v3를 받아 원래 버전으로 저장합니다. Windows처럼 Google AI 대표 잔액·지급액·첫 만료에서 Vertex 체험만 제외하며 기타·미분류 항목도 포함합니다. 분류가 전혀 없으면 전체 기준을 유지합니다. 월 지급분은 통화별 한 막대로 합쳐 경과선을 숨기고, Vertex 체험은 별도 막대로 표시합니다.
- **Mac 원격 조회**에는 항상 v2로 응답합니다. v3에서 분류 키를 제거하고 v1에는 `grantedAtUtc`와 `groupId`를 `null`로 채웁니다. 잔액·만료·조회 시각·순번은 유지합니다.

## 변경 파일

- 기존 수정 — #349의 `ApiCreditExport.cs`, `ApiCreditExportTests.cs`, `AiBurgerClock.csproj`, `Shared.Tests/AiBurgerClock.Shared.Tests.csproj`, `API_CREDITS_EXPORT.md`와 #350의 `AiBurgerClock.csproj` 버전 세 필드입니다.
- 신규 — #349의 [v3 합성 사례 17개](testdata/api-credits-export-v3/cases.json)와 이 배포 기록입니다.

## 검증과 배포

- .NET SDK 10.0.405에서 저장소 불변성 검사를 통과했습니다. 별도 작업트리에서 `build.ps1 -Publish`로 게시한 Release 후보는 경고 0건·오류 0건, 자체 검사 294,363건 통과, 종료 코드 0입니다. 임시 파일 시스템이 링크 생성을 허용하지 않아 조회 주기·조기 초기화 진단의 파일 및 디렉터리 심볼릭 링크 검사 4건을 건너뛰었습니다.
- `artifacts/release-2.23.2-preparation-20261218/`에 빌드·게시·자체 검사 로그, `candidate-pdb.json`(EmbeddedPdb=true), `deployment-receipt.json`을 보관했습니다. 이전 EXE는 2.23.1 원본 영수증과 일치했습니다.
- 교체 전 세션 2에서 2.23.1.0 프로세스 1개(PID 51888)가 실행 중이었습니다. 고정 Quit 작업의 종료 코드는 0이었고 23:45:51 KST에 운영 프로세스와 DB WAL·SHM이 없음을 확인했습니다.
- Smoke 요청 `aac5f09bdcc84ab9ad14226f143a29e9`과 결과 ID가 일치했습니다. 3회 모두 종료 코드 0, 각각 1,278건 통과, PNG 76개였습니다. 첫 실행 이후 트레이 기록 증가 검사도 통과했습니다. 보고서는 `artifacts/is-aac5f09b/windows-tests/after/`에 있습니다.
- Deploy 요청 `733f18f8477749869ec8b9e6c0bc8a36`과 결과 ID가 일치했습니다. 종료 코드 0이며 Receipt·Preflight·Backup·Replace·Inspect·Launch 모두 Passed였습니다. 백업 해시가 일치했고 알림 등록·해제와 자동 시작 설정 변경은 없었습니다.
- Deploy 내부의 Run 작업이 23:49:37 KST에 시작됐습니다. 23:49:44 KST에 세션 2의 운영 프로세스 1개(PID 30656), 버전과 SHA-256이 후보 영수증과 일치함을 확인했습니다. 복원은 필요하지 않았습니다.
- 사용자가 **지금 조회**를 실행한 뒤 23:53:02 KST에 첫 `PUT /api/api-credits`가 HTTP 200으로 처리됐습니다. 같은 시각 저장본의 `schemaVersion`은 3이었습니다. 사용자가 아이폰에서 Vertex 체험을 제외한 합계가 Windows와 일치하고 월 지급분 한 막대와 별도 체험 막대가 표시됨을 확인했습니다.
- 사이트 v30 게시 후 v2 저장본에서 Mac의 OpenAI 원격 조회가 정상임을 사용자가 확인했습니다.
- 사용자 확인에 따르면 2026-12-19 00:11 KST에 Windows가 교체 후 첫 자동 조회로 갱신한 OpenAI 크레딧을 송신했고 사이트가 v3로 저장했습니다. 00:32 KST에 Mac이 자동으로 원격 조회해 해당 값을 저장했으며 OpenAI 조회 시각이 00:11 KST로 갱신됐습니다.

## Git 기준점과 백업

| 기준점 | 커밋 |
|---|---|
| 이전 운영 EXE · 2.23.1 | `79b675ecc204e77ea416a287e1f07e109725302e` |
| 작업 전 main · #349 병합 직전 | `a471d6eb834c48b1ff8371047948559591970eb6` |
| #349 검증 HEAD | `3b2f27e72d429333bb9ead50b727b30d0361ae63` |
| #349 병합 | `74ceae629150780cffd5b3de762e6b6b21e30095` |
| #350 버전 변경 · 검증 HEAD | `d3ee4690bb5631fc56a7fe9a3409f53d58d8b0a9` |
| #350 병합 · 최종 EXE 소스 | `2962a4898aa550d0d4f5f0b8d3f3c1699cec4b2f` |

저장소 기준 `../backups/release-2.23.2.0-20261218-234932-cf3b463b/`에 이전 EXE·dist ZIP·DB·로그·소스 ZIP과 교체 파일을 보관했습니다. 백업은 로컬에만 둡니다.

| 파일 | SHA-256 |
|---|---|
| previous.exe · replaced.exe | `9C88D695C52487172B7AE87CD609B5E7D633202BD0C66EBC8CF24A1B9475B9D3` |
| previous-dist.zip | `90AE7D20BF910C795C3555A61927D6C5A5CB9C7534A95FB9BF2DC4A44F5B2AD6` |
| source-before.zip | `25654B563CF9EB00A13A08E4BE32625436CA304A0740E5129114EEA64A89FD60` |
| source-candidate.zip | `5ED7FEDFDD397C5BAA85A5F2094C4C3EB2103A94F8628890D6F3C49780BD8C27` |
| deployed.exe | `793D7D52CEDA16806934BA02E8F4AD474EF33610AE0E2C23921EFDA60FFBED27` |

**복귀 순서**는 Windows 송신기, 모바일 사이트 순입니다. Quit으로 정상 종료하고 `previous.exe` 해시를 대조한 뒤 [Windows 복원 절차](WINDOWS_DEPLOYMENT.md#실패복원결과)에 따라 2.23.1 EXE를 복원합니다. DB·로그와 송신 원본 식별자·순번을 유지합니다. 사이트 v30에서 v2 송신과 최신 v2 저장본을 확인한 뒤에만 필요에 따라 사이트를 v29로 되돌립니다.

## 최종 EXE

- 경로 `dist/win-x64/AI Burger Clock.exe`
- FileVersion `2.23.2.0`
- ProductVersion `2.23.2+2962a4898aa550d0d4f5f0b8d3f3c1699cec4b2f`
- 크기 32,302,479바이트
- SHA-256 `793D7D52CEDA16806934BA02E8F4AD474EF33610AE0E2C23921EFDA60FFBED27`

## 수행하지 않은 검증

실제 알림 노출, 재부팅 후 자동 시작, 절전 복귀와 백업 복원도 시험하지 않았습니다.
