# Windows 외부 배포 실행 묶음

## 목적별 대화형 예약 작업 (2026-12-02)

기존에 사용자가 맡던 단계와 사용자 세션이 필요한 이유를 아래에 정리했습니다.

| 단계 | 사용자 세션이 필요한 이유 | 고정 작업 |
|---|---|---|
| 운영 앱 정상 종료·재실행 | `Local\` 이름의 Mutex와 종료 이벤트는 같은 로그온 세션에 있습니다. SSH 세션 0에서는 대화형 세션의 객체와 트레이를 사용할 수 없습니다. | Quit / Run |
| 후보 GUI smoke | WinForms·Explorer의 트레이와 고정 before/after 슬롯 확인에는 대화형 Windows 데스크톱과 해당 사용자의 레지스트리가 필요합니다. | Smoke |
| 운영 데이터 백업·교체·검사·실행 | 패키지된 Codex 프로세스의 AppData 경로와 HKCU 보기가 실제 사용자의 DB·WAL·SHM, 시작 메뉴·알림 등록과 다를 수 있습니다. 기존 배포 절차는 비패키지 64비트 대화형 PowerShell을 확인합니다. | Deploy / Run |
| 실행 후 확인 | 작업 시작 요청만으로 상주 여부를 알 수 없습니다. 대화형 세션의 프로세스 수·세션 ID·실제 EXE 해시·버전을 확인합니다. 화면이나 알림을 직접 보지 않았다면 미확인으로 기록합니다. | Run / Deploy 결과 |

[등록·삭제 스크립트](tools/Manage-WindowsRuntimeTasks.ps1)는 현재 사용자, `Interactive` 로그온 토큰(`/IT`에 해당), `Limited` 실행 수준을 사용합니다. 자동 실행 트리거가 없으며 등록은 병합 후 별도 지시에 따릅니다. 미리보기는 `-Operation Register -WhatIf` 또는 `-Operation Unregister -WhatIf`로 합니다. [Microsoft 예약 작업 주체 문서](https://learn.microsoft.com/en-us/powershell/module/scheduledtasks/new-scheduledtaskprincipal)

- Smoke·Deploy는 예약 작업 정의에 저장한 검사로 **저장소 스크립트를 읽기 전에** 작업 폴더가 `main`이고 `tools/`·`test-windows.ps1`·`deploy-windows.ps1`·`build.ps1`에 미추적 파일을 포함한 변경이 없는지 확인합니다. 실제 Register와 요청 처리 잠금 뒤에도 같은 검사로 확인합니다. 절대 경로의 Git을 찾지 못하면 중단합니다. 첫 검사 실패 시 안전하게 쓸 수 있는 결과 폴더에 `RequestId=null`과 실패 코드를 남깁니다.
- **기존 작업 전환**은 병합과 별도 승인 뒤에 합니다. 이전 `-File` 방식에는 사전 검사가 없으므로 재등록 전에는 Quit으로 앱을 종료하거나 Smoke·Deploy를 요청하지 않습니다. 기존 네 작업의 신원과 실행 중이 아님을 대조한 뒤 관리 스크립트의 Unregister와 Register로 교체하고 동작 정의를 다시 확인합니다. 이전 동작은 삭제할 때만 정확히 일치하는 경우에 허용합니다.
- Smoke와 Deploy는 각각 `artifacts/windows-interactive/smoke/request.json`, `artifacts/windows-interactive/deploy/request.json`만 읽습니다. 모든 요청은 새 32자리 소문자 16진수 `RequestId`를 사용합니다. Smoke 필드는 `RequestId`, `SourceCommit`(40자리), `SourceDirectory`(artifacts 기준 상대 경로), `ExeSha256`과 `PayloadSha256`(각 64자리)입니다. Deploy 필드는 `RequestId`, `ReceiptPath`(artifacts 기준 상대 경로)입니다.
- 검토한 빌드 결과에서 복사 전에 `. ./tools/WindowsSmokePayload.ps1`을 불러와 `(Get-WindowsSmokePayload $sourceDirectory).PayloadSha256`을 구합니다. 단일 EXE도 동일합니다. 각 파일의 SHA-256과 상대 경로를 공백으로 잇고, 전체 줄을 `StringComparer.Ordinal`로 정렬한 뒤 LF로 연결한 UTF-8 바이트의 SHA-256입니다. 실행기는 요청과 대조한 파일 목록을 복사 및 매회 실행 직전에 검사합니다. 기본 3회 모두 `SMOKE_COMPLETE`가 있어야 합니다.
- 요청 대상은 검토한 소스에서 빌드한 산출물과 영수증입니다. 커밋 표기·해시 비교는 서로 다른 산출물을 섞는 일을 방지합니다. 요청은 명령줄이나 스크립트 본문을 받지 않습니다.
- 각 디렉터리의 `result.json`과 `<RequestId>/runner.log`에 결과를 남깁니다. 요청 ID를 대조해 이전 결과와 구분하고, smoke는 `artifacts/is-<RequestId 앞 8자리>/windows-tests/after/`의 요약도 읽습니다. 같은 보고서 그룹이 이미 있으면 `SmokeReportGroupExists`, 예상 캡처 경로가 248자를 넘으면 `ReportPathTooLong`으로 중단합니다. Quit/Run의 실행 결과는 Task Scheduler의 완료 상태와 실제 프로세스로 대조합니다.
- Deploy에서 `runner.log`를 쓰지 못해도 실행 확인을 계속합니다. `result.json`의 `Details.LogFailure`가 `RunnerLogWriteFailed`이면 `Details.Deployment`와 `Details.Runtime`을 확인하고 실행 요청을 반복하지 않습니다.
- 시작 전에 Quit 작업으로 운영 앱이 정상 종료됐는지 확인합니다. Smoke와 Deploy의 시간 초과는 멈춘 상태로 보고하며 프로세스를 강제 종료하지 않습니다. Deploy는 기존 영수증 검사를 마친 뒤 Run 작업을 요청하고 같은 세션의 새 EXE를 대조합니다. Run 요청 뒤에는 화면·상주 검증과 실행 요청 성공을 구분합니다.
- 아래는 기존 외부 PowerShell 호출의 계약·실행 기록입니다. 현재 절차는 이 절의 목적별 작업을 사용합니다.


2026-11-05 [AGENTS.md의 Windows 배포](AGENTS.md#windows-배포) 절을 구현한 Windows 전용 PowerShell 도구입니다. 버전·앱 동작·운영 등록은 바꾸지 않습니다. 다음 배포부터 기존 버전별 `Backup-OutsideCodex` → `Replace-VerifiedExe` → `Inspect-ProductionOutsideCodex` → 실행 대신 저장소의 [deploy-windows.ps1](deploy-windows.ps1)을 재사용합니다. 아래 경로·버전은 **합성 예시**입니다.

## 준비와 사용자 실행

1. Codex는 승인된 후보를 별도 `artifacts/<배포>/candidate/AI Burger Clock.exe`에 빌드·검사합니다. `build.ps1 -Publish`로 운영 dist를 바꾸는 대신 해당 배포의 후보 경로를 사용합니다. 빌드·self-test·smoke 통과 근거는 해당 버전 기록에 남깁니다.
   - [Test-WindowsCandidatePdb.ps1](tools/Test-WindowsCandidatePdb.ps1)로 후보 EXE 내부의 `AI Burger Clock.dll`에 내장 PDB가 있는지 확인합니다. 종료 코드 0과 `EmbeddedPdb=true`를 확인하고 SHA-256이 포함된 JSON 결과를 후보 폴더의 상위에 `candidate-pdb.json`으로 보관합니다. 검사가 실패하면 영수증 생성을 보류합니다.
2. Codex가 [New-WindowsDeploymentReceipt.ps1](tools/New-WindowsDeploymentReceipt.ps1)로 영수증을 만듭니다. 후보의 FileVersion·ProductVersion·소스 커밋·SHA-256·크기를 파일에서 읽고, 이전 배포의 `candidate.json` 또는 이 계약의 영수증에서 이전 EXE 신원을 가져옵니다. 생성기는 운영 dist·DB·레지스트리를 읽거나 앱을 실행하지 않습니다. 이전 기록을 잃었으면 임의 추정하지 않고 준비를 중단합니다.
3. 사용자는 운영 앱을 트레이 → 종료로 정상 종료합니다. Codex가 제공한 **명령 한 줄**을 Codex 밖 비패키지 64비트 MSI PowerShell 7에서 실행합니다. 후보 경로·버전·해시를 직접 입력하지 않습니다. 관리자 권한은 필요 없습니다.

준비 시 Codex가 사용하는 합성 예시:

```powershell
& 'C:\Program Files\PowerShell\7\pwsh.exe' -NoLogo -NoProfile -File ./tools/Test-WindowsCandidatePdb.ps1 -CandidatePath 'C:/Example/AiBurgerClock/artifacts/release-next/candidate/AI Burger Clock.exe' > 'C:/Example/AiBurgerClock/artifacts/release-next/candidate-pdb.json'
if ($LASTEXITCODE -ne 0) { throw '후보 EXE의 내장 PDB 확인 실패' }
pwsh -NoLogo -NoProfile -File ./tools/New-WindowsDeploymentReceipt.ps1 -CandidatePath 'C:/Example/AiBurgerClock/artifacts/release-next/candidate/AI Burger Clock.exe' -PreviousIdentityPath 'C:/Example/AiBurgerClock/artifacts/release-previous/candidate.json' -ReceiptPath 'C:/Example/AiBurgerClock/artifacts/release-next/deployment-receipt.json'
```

사용자에게 제공할 외부 명령의 합성 예시:

```powershell
& 'C:\Program Files\PowerShell\7\pwsh.exe' -NoLogo -NoProfile -File 'C:/Example/AiBurgerClock/deploy-windows.ps1' -ReceiptPath 'C:/Example/AiBurgerClock/artifacts/release-next/deployment-receipt.json'
```

**PowerShell 실행 경로(2026-11-09):** 사용자 PC에는 `C:\Program Files\PowerShell\7\pwsh.exe`의 MSI PowerShell 7.6.9가 설치·확인돼 있다. 배포 명령은 이 전체 경로를 사용하며 추가 설치를 안내하지 않는다. Microsoft Store/MSIX 판은 `PackagedProcessRefused`로 거부한다. `pwsh`라는 이름만 쓰면 PATH에 따라 Store 판을 고를 수 있으므로 사용자에게는 항상 전체 경로를 제공한다. Store 판은 그대로 둔다. 이 문서 갱신은 검사 동작이나 스크립트 코드를 바꾸지 않는다.

이 명령을 **Codex가 실행하지 않습니다**. 운영 앱 실행은 새 조회·캐시 쓰기·설정에 따른 실제 알림·사이트 전송을 일으킬 수 있습니다. 등록·실제 해제·시험 알림 명령은 포함하지 않습니다. 알림 등록이 없거나 다른 경로를 가리키면 자동으로 고치지 않고 실패합니다.

## 영수증 계약

`Schema=aiburgerclock.windows-deployment`, `SchemaVersion=1`, `Repository`, `Candidate`, `Previous`만 생성합니다.

| 필드 | 내용 |
|---|---|
| Candidate | `Path`, `FileVersion`, `ProductVersion`, `SourceCommit`, `SHA256`, `Bytes` |
| Previous | `FileVersion`, `ProductVersion`, `SourceCommit`, `SHA256` |

소스 커밋은 ProductVersion의 `+<40자리 커밋>`에서 읽습니다. 이전 EXE도 배포 시 같은 FileVersion·ProductVersion·SHA-256이어야 합니다. 버전 증가·후보 크기·해시를 재검사합니다. 영수증은 해당 저장소의 `artifacts` 아래, 후보는 영수증이 있는 폴더의 하위여야 합니다. 교체 대상은 영수증에서 받지 않고 저장소의 `dist/win-x64/AI Burger Clock.exe`로 고정합니다. DB는 실제 사용자 `LocalApplicationData/AIBurgerClock/burgerclock.db`로 고정합니다. 재분석 지점(junction·symlink)과 열린 파일의 경로 리디렉션은 거부합니다.

영수증은 서명이 아니므로 로컬 파일을 변조할 수 있는 공격자를 인증하지 않습니다. Codex가 생성한 영수증·스크립트를 검토한 사용자만 외부에서 실행합니다. 토큰·사이트 주소·계정 값은 계약에 넣지 않습니다.

## 단계별 확인과 보존물

| 단계 | 수행 내용 |
|---|---|
| Receipt | 비패키지·대화형·64비트 외부 PowerShell 확인, 영수증/후보 신원 확인, dist별 배포 잠금, 영수증 재사용 금지 |
| Preflight | 운영/시험 앱 프로세스 부재, DB·WAL/SHM, 실제 열린 경로 확인, 이전 EXE 신원, 기존 바로가기·AUMID·COM·자동 시작 대상 확인 |
| Backup | `../backups/release-<FileVersion>-<KST>-<임의값>`에 이전 EXE, dist ZIP, DB, 모든 로그, 이전/후보 소스 ZIP 보존. EXE·DB·로그 해시, ZIP 속 EXE, 원본 데이터 불변 확인 |
| Replace | 프로세스·WAL/SHM·데이터 불변·등록 불변·이전/후보 신원 재확인 후 같은 볼륨의 staging 파일로 `File.Replace`. 교체된 이전 EXE와 저장한 새 EXE의 버전·해시 확인 |
| Inspect | 실제 시작 메뉴 바로가기 대상·인자·작업 폴더·AUMID·CLSID, HKCU 소유 표식·AUMID·COM 대상·명령, 자동 시작 대상 불변 확인. 실제 배포 EXE로 **해제 dry-run만** 실행하고 종료 코드 0·확인 문구·등록/자동 시작/DB/로그 불변 확인 |
| Launch | 모든 검사와 실행 전 증거 저장이 끝난 뒤 같은 dist EXE를 외부 컨텍스트에서 한 번 실행 요청 |

자동 시작이 원래 꺼져 Run 항목이 없으면 그대로 허용합니다. 있으면 정확한 `"<배포 EXE>" --autostart`여야 합니다. 바로가기 파일 해시, AUMID/COM의 모든 값·하위 키, 해당 Run 값과 StartupApproved 값은 교체 전·후·dry-run 후 동일해야 합니다. 레지스트리 원문은 기록하지 않고 비교용 해시만 내부에서 사용합니다. 기존 등록을 다시 만들지 않습니다.

WAL/SHM은 0바이트라도 존재하면 중단하며 지우지 않습니다. 원본 DB·로그와 복사본의 상대 경로·크기·해시를 대조합니다. 백업은 덮어쓰지 않는 고유 폴더이며 소스 ZIP은 영수증의 두 커밋으로 `git archive`합니다. Git이 없거나 커밋을 찾지 못하면 교체 전에 멈춥니다.

## 실패·복원·결과

- 첫 실패 단계에서 멈추고 이후 단계는 `NotRun`으로 출력합니다. 단계별 `Passed/Failed/NotRun`, `Checks`, 실패 코드, 백업 위치, 후보 신원과 실행 요청 여부를 JSON으로 출력합니다. 성공 종료 코드 0, 실패 1입니다. 예외 원문·알림 본문·계정 값·토큰·사이트 주소는 출력하지 않습니다.
- 교체 시도 뒤 실패하면 검증한 `previous.exe`로 **EXE만 복원**하고 다시 버전·해시를 검사합니다. DB·캐시·로그·WAL/SHM·등록은 복원/수정하지 않습니다. 정상 EXE 복원 결과는 `Rollback=RestoredPreviousExe`입니다. 새 앱은 실행하지 않습니다.
- 외부에서 앱을 동시에 켰거나 파일 잠금/권한/디스크 문제로 복원이 막히면 강제 종료하지 않습니다. `Rollback=FailedPreserveBackupAndStop`을 출력하고 검증한 이전 EXE·백업을 보존합니다. 성공으로 처리하거나 DB를 되돌리지 말고 사용자에게 수동 복구가 필요함을 보고합니다.
- 해제 dry-run은 30초를 넘기면 **이 스크립트가 시작한 dry-run 자식만** 종료한 뒤 실패·EXE 복원을 처리합니다. 운영 앱 프로세스는 종료하지 않습니다.
- 영수증당 한 번만 실행합니다. `<영수증 이름>.run/verified-before-launch.json`은 실행 요청 전 증거이며 실행 성공/화면 확인을 뜻하지 않습니다. 실패한 영수증·백업은 남기고, 원인을 확인한 뒤 Codex가 새 이름의 영수증을 준비합니다. dist의 `.deployment.lock` 파일 자체는 남아도 잠금은 열린 핸들 동안만 유지됩니다.
- `AppLaunchRequested=true`는 `Start-Process`의 실행 요청 성공입니다. 이후 상주·트레이·상태 창·한도 화면은 사용자 확인입니다. 사용자 외부 컨텍스트에서 단일 프로세스·버전·해시와 기본 DB/로그 갱신도 대조하고, 화면 확인과 구분해 버전 기록에 적습니다. 시작 후 앱이 스스로 종료한 것을 이 결과만으로 정상 상주라고 하지 않습니다.

## 검사 경계

[Test-WindowsDeployment.ps1](tools/Test-WindowsDeployment.ps1)은 고정 `~/.ai-burger-clock-tests/deployment-fixtures/before|after/<임의값>` 아래 가짜 저장소·텍스트 EXE·가짜 DB/로그로 실행합니다. 슬롯의 기존 앱/산출물을 덮어쓰지 않고, fixture를 자동 삭제하지 않습니다. 실제 파일 복사·해시·WAL/SHM·ZIP·원자적 교체·EXE 복원을 실행하며 소스 archive는 각 fixture의 작은 실제 Git 저장소/두 커밋을 사용합니다. 프로세스·등록·dry-run·버전 읽기 경계만 가짜로 대체합니다. 운영 dist/DB 읽기·쓰기, 실제 앱 실행·운영 등록·OS 알림 호출은 0건입니다. 프로덕션 스크립트에는 `-SkipChecks`·테스트 우회 옵션이 없습니다.

```powershell
pwsh -NoLogo -NoProfile -File ./tools/Test-WindowsDeployment.ps1 -Slot before
pwsh -NoLogo -NoProfile -File ./tools/Test-WindowsDeployment.ps1 -Slot after
```

검사 결과는 `artifacts/windows-external-deployment/summary-before.json`·`summary-after.json`에 남깁니다. 실제 외부 배포·AppData/HKCU 뷰·운영 EXE dry-run·앱 실행은 이번 PR에서 수행하지 않으며 다음 승인된 배포의 사용자 외부 실행으로 확인합니다.

2026-11-05 검증: before/after 각각 **33개 시나리오·186개 검사 PASS·종료 코드 0**. 실행 중 앱, WAL/SHM, 영수증 경로/신원/재사용, 후보/이전 해시·버전, 잠금, reparse, 백업 손상, 로그 변경, 소스 ZIP 실패, 등록 변경, dry-run 실패/DB 쓰기/WAL 생성, 실행 요청 실패, EXE 복원 및 복원 불가, 오류 원문 비노출을 확인했습니다. 빈 등록 키·같은 텍스트의 값 유형 변경·영수증 생성/덮어쓰기 거부도 포함합니다. PowerShell 파서 **4개 파일·오류 0**이며 운영 경로 접근·실제 앱 실행·운영 등록·OS 알림은 0건입니다. PowerShell 7.0 API 호환성은 정적 검토이며 해당 구버전 런타임 실행은 하지 않았습니다. C#·UI·버전 변경이 없어 앱 build/self-test/native smoke는 실행하지 않았습니다.

## 2026-11-09: 저장소 밖 실행의 소스 archive 실패 수정

2.9.0 배포를 사용자가 외부 MSI PowerShell 7.6.9에서 `C:\Windows\System32`를 현재 폴더로 두고 실행했을 때
Receipt/Preflight는 통과했지만 **Backup / SourceArchiveFailed**로 중단됐습니다. Git 호출이 저장소를 `-C`로 지정하지 않아
호출자의 현재 폴더에서 `.git`을 찾았던 것이 원인입니다. `safe.directory`는 소유권 검사 예외일 뿐 저장소를 선택하지 않습니다.
두 소스 커밋이 모두 존재함을 확인했습니다. 기존 검사는 소스 ZIP을 가짜 압축으로 대체해 이 결함을 잡지 못했습니다.

**교체 전 중단:** Replace/Inspect/Launch는 NotRun, Rollback=NotNeeded, DatabaseRestored=false,
RegistrationPerformed=false, AppLaunchRequested=false였습니다. 운영 EXE는 기존 2.8.9·기록 해시 그대로였으며
운영 DB·등록·자동 시작을 변경하지 않았습니다. `BackupHashesMatch=false` 등은 완료 전 기본값이므로 해당 불일치의 증거가 아닙니다.
미완료 백업 `../backups/release-2.9.0.0-20261109-100221-9ce2af1e/`의 첫 `source-before.zip`은 0바이트이고 후보 소스 ZIP은 생성되지 않았습니다.
이 폴더와 사용 표식 `artifacts/release-2.9.0-preparation-20261109/deployment-receipt.run/`은 지우거나 덮어쓰지 않습니다.

### 현재 폴더 의존성 점검

| 호출/경로 | 확인과 조치 |
|---|---|
| `Invoke-WDSourceArchive`의 외부 `git archive` | **수정:** `git -C $Repository -c safe.directory=... archive`로 저장소를 명시. 기존 안전 검사와 목적지·커밋 검증은 유지 |
| `Invoke-WDDryRun`의 `ProcessStartInfo` | **수정:** `WorkingDirectory`를 EXE 부모 폴더로 지정. 기존 절대 FileName·인자·숨김/리다이렉션·30초 제한·자신의 자식만 정리하는 방식은 유지 |
| `Start-WDApp`의 `Start-Process` | 이미 절대 EXE와 부모 `WorkingDirectory`를 지정함. 가짜 발송 경계로 호출 인자를 확인, 코드 변경 없음 |
| 배포 입구/receipt 생성기의 dot-source와 저장소 기준 | `$PSScriptRoot`로 모듈·저장소를 선택함. 저장소 밖 호출 검사 통과, 코드 변경 없음 |
| receipt 생성기의 후보·이전 신원·출력 경로 | 모두 절대 경로/승인된 하위 경로를 검사함. 저장소 밖 생성 통과 및 세 상대 경로 입력의 `AbsolutePathRequired` 거부 유지 |
| 백업·임시 교체·ZIP·DB/로그 경로 | 검증된 절대 저장소/데이터 폴더로 구성함. 현재 폴더를 전역 변경하는 우회는 추가하지 않음 |

### 회귀 검사와 다음 재시도

- 수정 전 새 회귀 검사는 저장소 밖 현재 폴더에서 **SourceArchiveFailed / 종료 코드 1**로 실패했습니다.
  별도의 가짜 프로세스 검사에서도 dry-run의 WorkingDirectory가 비어 있음을 확인했습니다. 실제 앱/등록 명령은 실행하지 않았습니다.
- 수정 뒤 고정 before/after **각각 35개 시나리오·202개 검사 PASS·종료 코드 0**입니다(기존 33개 시나리오/186개 검사 유지 + 경로 회귀 검사).
  슬롯마다 실제 `git archive`를 **31회** 호출했습니다. 순서 기록용 경계는 실제 운영 archive 함수를 호출하며 소스 ZIP 자체를 가짜로 만들지 않습니다.
- 각 fixture에서 두 커밋을 만든 뒤 Git 저장소 밖의 공백·한글 폴더를 현재 폴더로 두고 전체 배포를 실행합니다.
  두 ZIP의 단일 파일/내용이 이전·새 커밋과 각각 같은지 검증합니다. Git 실패 사례도 없는 커밋을 이용한 실제 Git 오류입니다.
- 자식 프로세스의 작업 폴더/인자는 가짜 프로세스로 검사합니다. receipt 생성도 저장소 밖에서 실행하고 상대 경로 거부·기존 영수증 덮어쓰기 거부를 확인합니다.
  운영 dist·운영 DB·등록 접근/변경, 실제 앱 실행·OS 알림은 **0건**입니다. 파서 4개 파일 오류 0이며 앱/버전 변경이 없어 앱 빌드·native smoke는 반복하지 않습니다.
- 결과는 `artifacts/windows-external-deployment/summary-before.json`·`summary-after.json`,
  수정 전 재현은 저장소 밖 `diagnostics/deployment-cwd-fix-20261109/`에 보관합니다. 테스트 fixture도 보존합니다.
- 이 수정 PR 병합 뒤 **기존 2.9.0 후보를 재빌드/교체하지 않고** 공식 생성기로 새 이름의 receipt를 준비합니다.
  이미 사용한 receipt/`.run`/미완료 백업을 재사용·삭제하지 않습니다. 운영 재시도는 새 receipt와 MSI PowerShell 전체 경로의 한 줄 명령으로 사용자가 외부에서 수행합니다.

## Receipt 파일 누락의 실패 코드 (2026-11-09, Draft)

`Read-WDReceipt`는 기존 절대 경로·허용된 artifacts 하위 경로·reparse 검사를 먼저 유지한 뒤, receipt가 없으면 `ReceiptNotFound`로 중단합니다. 이전에는 `Get-Item`의 파일 없음 예외가 일반 `UnexpectedFailure`로 표시됐습니다. 다른 파일 읽기 오류·형식/신원·후보·프로세스·DB/WAL·백업·교체·등록·dry-run·복원 검사는 바꾸지 않습니다.

- 누락 시 `Receipt=Failed`, 나머지 다섯 단계는 `NotRun`입니다. 백업·`.run`·교체·복원·등록 조회·dry-run·앱 실행을 하지 않습니다.
- 같은 새 합성 검사가 수정 전 코드에서는 `missing receipt has a specific failure code`로 실패했습니다.
- 수정 뒤 고정 before/after 각각 **36개 시나리오·208개 검사 PASS·종료 코드 0**입니다. 기존 35개 시나리오·202개 검사에 누락 1개 시나리오·6개 검사를 더했습니다. 실제 fixture Git archive는 각 슬롯 31회로 같습니다.
- 누락 코드·단계 중단·가짜 EXE/DB 해시 불변·후속 호출 0회·백업/복원 없음·`.run` 미생성을 확인합니다. 파서 4개 파일 오류 0과 기존 실패/복원 시나리오도 유지합니다.
- 운영 dist·DB·등록 접근, 실제 앱 실행·OS 알림 호출은 **0회**입니다. 앱 코드·패키지·버전 변경이 없어 앱 build/self-test/smoke는 이 PR에서 반복하지 않습니다.
- 로그는 `artifacts/receipt-not-found-red.txt`, `artifacts/receipt-not-found-before.txt`, `artifacts/receipt-not-found-after.txt`, 요약은 `artifacts/windows-external-deployment/summary-before.json`·`summary-after.json`입니다. 이번에 만든 가짜 fixture는 삭제하지 않고 `artifacts/preserved-fixtures/`로 옮겨 보관했으며 원래 경로 대응은 `artifacts/fixture-preservation.json`에 남겼습니다. 고정 앱 슬롯의 기존 실행 파일은 변경하지 않았습니다.
- 실제 외부 배포는 수행하지 않습니다. 다음 승인된 배포에서 사용자가 MSI PowerShell 전체 경로로 실행합니다.
