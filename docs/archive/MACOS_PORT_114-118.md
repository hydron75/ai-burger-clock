# macOS preview — 소스 준비와 검증 기록 (114~118절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 114~118절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2027-01-01, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md), 101~103절은 [MACOS_PORT_101-103.md](MACOS_PORT_101-103.md), 104~108절은 [MACOS_PORT_104-108.md](MACOS_PORT_104-108.md), 109절은 [MACOS_PORT_109-109.md](MACOS_PORT_109-109.md), 110절은 [MACOS_PORT_110-110.md](MACOS_PORT_110-110.md), 111절은 [MACOS_PORT_111-111.md](MACOS_PORT_111-111.md), 112절은 [MACOS_PORT_112-112.md](MACOS_PORT_112-112.md), 113절은 [MACOS_PORT_113-113.md](MACOS_PORT_113-113.md)에 있습니다.

## 114. 0.15.1 정리 (xAI 해결 사건의 추적 해제)

2026-12-04. Mac 0.15.0 / build 45 → **0.15.1 / build 46**. 공통 원본의 xAI 판정 수정(PR #250)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 사용자 승인 뒤 별도 지시로 한다.

### 버전 필드
`Version` 0.15.1, `AssemblyVersion` 0.15.1.0, `FileVersion` 0.15.1.0, `ApplicationVersion` 46(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #250 병합) | `1ad5337816ae494ef866fe9b4c31f0a2dbc2533e` |
| PR #250 HEAD | `b873ac8abf2c1ac22395badfb0944e290ab5a7ca` |
| 버전 변경 커밋(앱 소스) | `eb16e2ba5fe19f54e7b86643393194e470b5c14f`(브랜치 `claude/mac-0-15-1`. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.15.0 배포 소스 `813b1dd` 대비)
- `XaiStatusFeed.cs`(PR #250): 같은 공개 ID의 사건이 명시적으로 해결되면, 새 제품 경로·구성 요소로 와도 미해결 추적을 해제한다. RSS는 공식 HTTPS 링크의 경로 ID가 guid와 일치할 때, JSON은 필드 검증을 통과할 때만 적용한다. ID 불일치·신뢰할 수 없는 링크는 해제하지 않고, 알려진 제외 제품(Imagine 등)만 있는 JSON 사건은 기존대로 건너뛴다. 진행 중 사건의 서비스 매핑과 필수 구성 요소 규칙은 그대로다.
- 같은 구간에서 Mac 번들에 컴파일되는 원본을 바꾼 것은 위 파일뿐이다. 나머지는 Windows 전용 파일(`Program.cs`, `WindowsRunningInstance*.cs`, `tools/`, `test-windows.ps1` 등)과 문서, 공통 검사(`XaiStatusTests.cs`)다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `eb16e2b`)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,883건 PASS**(xAI RSS·네이티브 JSON 647건 포함), 경고 0 / 오류 0 |
| 번들 | 0.15.1 / 46, `codesign --verify --deep --strict` 통과 |
| native `--smoke-test`(1회) | 종료 코드 0, PASS, SKIP 0, 약 21초 |
| 도구 | Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |

- 끝난 뒤 임시 사본의 LaunchServices 등록을 해제(2 → 1)하고 worktree를 지웠다. 실행 중인 0.15.0 앱은 건드리지 않았다(실행 파일·앱 DLL SHA-256 앞 16자리가 113절 값과 같음).

### 수행하지 않은 검증 (0.15.1)
실제 xAI 사건에서의 추적 해제, 버전 변경 커밋의 실제 실행, 배포와 운영 앱 교체, 0.15.0으로 되돌리기.

## 115. 0.15.1 배포 (main `df3d68b`)

2026-12-04. 메인 배포 지시(다른 Claude Code 세션이 전달, 사용자가 이 세션에서 진행을 확인)에 따라 Claude Code가 Mac 0.15.0 / build 45를 **0.15.1 / build 46**으로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `df3d68bc35dde25f5fa4e5b36aeaee7e8c74b135`(파일 트리 `99f66ae945077ae8c920af7eee6c253664384619`, PR #252 Windows 2.16.2 버전 병합) |
| PR #251 병합 | `c63967ec492d8368e80ba549742a1af5153c9ec1`(HEAD `18e51a25c3b34847f413437470dbca1d99eb198f`) |

- `c63967e`와 `df3d68b`의 차이는 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다. 114절의 검사 커밋 `eb16e2b`와의 Markdown 밖 차이도 같은 Windows 버전 필드뿐이며, native smoke는 114절의 실행이 마지막이다.
- 이번 번들에 실리는 변경은 114절과 같다(`XaiStatusFeed.cs`, PR #250).

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.0 / 45 앱 실행 중(PID 1256). 실행 파일·앱 DLL의 SHA-256이 113절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.0 번들을 압축해 세션 임시 폴더에 둠(SHA-256 `f73dffd1506374b532eb256548d7318a7608d353b901ad092169de9773fbd719`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(19:29:25~19:30:05). 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,883 PASS(xAI 647건 포함), 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.15.1**, `CFBundleVersion` **46**, `codesign --verify --deep --strict` 통과 |
| 실행 | `env -i /usr/bin/open`(19:30:10). 프로세스 **1개**(PID 58511), 25초 뒤 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `1327a111ccfa79b8f2231340be5ab12d1806a242938d346d0f8e98462c0c4e66` |
| SHA-256 앱 DLL | `ef8a6254ab95be43ea7c969eadb8eb4661f503484f2fb203824a7fe3849fc924`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### xAI 확인 (DB 읽기 전용)
| 항목 | 배포 전(0.15.0, 19:29) | 배포 뒤 첫 조회(19:30:11) |
|---|---|---|
| xAI 공식 상태 캐시 | 정상, 권고 GO | 정상, 권고 GO |
| `XaiPendingIncidents.v2`의 `PendingIds` | 0개 | 0개(`Missing` 0개, 확인 시각이 첫 조회 시각으로 갱신) |

- 배포 전에 이미 미해결 추적이 비어 있었으므로, 이번 배포에서 PR #250의 해제 동작이 실제 사건에 적용되는 것은 확인하지 못했다.
- 같은 첫 조회에서 OpenAI·Claude·Google AI도 정상(GO)으로 갱신됐다.

### 수행하지 않은 검증 (0.15.1 배포)
배포 번들의 native smoke, 팝오버 화면의 사용자 확인, 실제 xAI 사건에서의 추적 해제, 15분·30분 주기 재조회의 장시간 관찰, 0.15.0으로 되돌리기.

## 116. 0.15.2 배포 (main `741257c`)

2026-12-06. 메인 배포 지시(다른 Claude Code 세션이 전달, 사용자가 이 세션에서 "smoke 후 배포"를 선택)에 따라 Claude Code가 Mac 0.15.1 / build 46을 **0.15.2 / build 47**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `741257cbb7183db805ffa6a870ed4bb8edb0744f`(파일 트리 `89aedd0865a8db1ceed657cfc688f334320162f0`, PR #262 Windows 2.16.3·Mac 0.15.2 버전 병합, HEAD `41e4994b75282f02357d0e8de7728db0ba51dea5`) |
| PR #259 병합 | `24fda77ae57132fec2abdd41a40f12667c69cb1d`(HEAD `54ed529a3a7b300a21789a4c24109e2d2674b951`) |

- `24fda77`와 `741257c`의 차이는 Windows·Mac csproj의 버전 필드와 `Mac/README.md`뿐이다.
- 이번 번들에 실리는 기능 변경은 PR #259(Antigravity 한도의 조기 초기화·회복 알림 판정 포함, 상세의 최근 조기 초기화 표시)다.

### 임시 사본 확인 (배포 전)
| 항목 | 결과 |
|---|---|
| 위치 | 세션 임시 폴더의 `git worktree`(커밋 `741257c`), 옵션 없는 `bash Mac/build.sh` |
| 빌드 | 종료 코드 0. Shared.Tests 292,159 PASS(Antigravity CLI 36건 포함), 경고 0 / 오류 0 |
| 번들 | 0.15.2 / 47, `codesign --verify --deep --strict` 통과 |
| native smoke | 1회(08:25:53~08:26:15, 전체 화면 앱 없는 보조 디스플레이). 종료 코드 0, PASS 1줄, SKIP·FAIL 없음 |
| 정리 | 사본 앱 `lsregister -u` 뒤 등록 수 1, worktree 삭제 |

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.1 / 46 앱 실행 중(PID 58511). 실행 파일·앱 DLL의 SHA-256이 115절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.1 번들을 압축해 세션 임시 폴더에 둠(`unzip -t` 통과, SHA-256 `63097f205d7565425c5b136515fe0eb7a861f0081c340b5b7d0905485597e74a`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(08:27:20 시작). 종료 요청 뒤 앱 종료 확인. Shared.Tests 292,159 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.15.2**, `CFBundleVersion` **47**, `codesign --verify --deep --strict` 통과 |
| 실행 | `env -i /usr/bin/open`(08:28:04). 프로세스 **1개**(PID 70290). 5초 시점에 짧게 사는 자식 프로세스 1개가 보였고 곧 종료됨(종류는 확인 전에 끝남), 30초 이상 뒤 자식 0. 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `d319000c0ea0f938f90326003422ef942980b0e311231b2231d217e64375588e` |
| SHA-256 앱 DLL | `a6238f0faed10ee7ba28f84e3c3ac53d5f8629ef2c1131c34e22e4a53a7f8d9f`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### Antigravity 판정 기록 확인
| 항목 | 배포 전(0.15.1) | 배포 뒤 |
|---|---|---|
| `quota-early-reset-decisions-v2.jsonl`의 Antigravity 줄 | 0개 | 1개(실행 약 35초 뒤 첫 조회, `Succeeded` 참) |

- 줄이 생겼는지만 확인했고 값은 기록하지 않았다. 알림 설정 값은 바꾸지 않았다.

### 수행하지 않은 검증 (0.15.2 배포)
배포 번들의 native smoke(임시 사본에서 1회만 실행), 팝오버 Antigravity 상세 화면의 사용자 확인, 실제 Antigravity 조기 초기화·회복 알림 발생, 장시간 주기 조회 관찰, 0.15.1로 되돌리기.

## 117. 0.15.3 배포 (main `8ce214b`)

2026-12-07. 메인 배포 지시(다른 Claude Code 세션이 전달, 사용자가 이 세션에서 "smoke 후 배포"를 선택)에 따라 Claude Code가 Mac 0.15.2 / build 47을 **0.15.3 / build 48**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `8ce214b1985be09bd8d202cb00e2825a4c378990`(PR #269 Windows 2.16.4·Mac 0.15.3 버전 병합) |
| 기능 변경 | PR #268 주간 조기 초기화 알림 반복 수정(모든 Provider: 사용률 감소 + 다음 주간 초기화가 새 7일일 때만 알림, 사유 `ResetNotAdvanced`) |

- 116절의 `741257c` 이후 main에는 저장소 점검 도구(`tools/`)와 문서 정리 등 다른 PR도 함께 들어 있다. Mac 앱 번들에 실리는 변경은 위 기능 변경과 버전 필드다.

### 임시 사본 확인 (배포 전)
| 항목 | 결과 |
|---|---|
| 위치 | 세션 임시 폴더의 `git worktree`(커밋 `8ce214b`), 옵션 없는 `bash Mac/build.sh` |
| 빌드 | 종료 코드 0. Shared.Tests 292,309 PASS, 경고 0 / 오류 0 |
| 번들 | 0.15.3 / 48, `codesign --verify --deep --strict` 통과 |
| native smoke | 1회(00:17:41~00:18:03, 상태 항목 디스플레이에 전체 화면 앱 없음). 종료 코드 0, PASS 1줄, SKIP·FAIL 줄 없음 |
| 정리 | 사본 앱 `lsregister -u` 뒤 등록 수 1, worktree 삭제 |

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.2 / 47 앱 실행 중(PID 70290). 실행 파일·앱 DLL의 SHA-256이 116절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.2 번들을 압축해 세션 임시 폴더에 둠(`unzip -t` 통과, SHA-256 `70883d8504f38c7e80d6efd7960f84b49ac62dc8c11733cddf39160359c31255`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(00:18:26 시작). 종료 요청 뒤 앱 종료 확인. Shared.Tests 292,309 PASS, 경고 0 / 오류 0, 종료 코드 0 |
| 번들 | `CFBundleShortVersionString` **0.15.3**, `CFBundleVersion` **48**, `codesign --verify --deep --strict` 통과 |
| 실행 | `env -i /usr/bin/open`(00:19:00). 프로세스 **1개**(PID 29919), 6초·30초 시점 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `339e51f51a8c02b93ba87b392f27959a8fae8201040eccc02737d32996ab58f7` |
| SHA-256 앱 DLL | `c44b35cb11f28b52220b2c42b7318c97848befbabd687baa0c7e5f44a36e6e6f`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### 조기 초기화 판정 기록 확인
| 항목 | 결과 |
|---|---|
| 실행 뒤 첫 조회 | 실행 약 30초 뒤 새 판정 줄 4개(Provider별 1개씩: Claude·Codex·Antigravity·xAI), 사유는 모두 `UsageNotDecreased`(사용률이 줄지 않아 알림 대상 아님) |
| `ResetNotAdvanced` 줄 | 0개 |

- 새 줄이 생기는 것만 확인했고 값은 기록하지 않았다. 알림 설정 값은 바꾸지 않았다.
- 사용률이 줄고 초기화 시각이 그대로인 실제 조회가 아직 없어서 `ResetNotAdvanced` 사유가 기록되는 장면은 실제 환경에서 확인하지 못했다. 이 사유는 공통 검사(`QuotaEarlyResetNotificationTests`, `AntigravityUsageTests`)와 Mac smoke에서 다룬다.

### 수행하지 않은 검증 (0.15.3 배포)
배포 번들의 native smoke(임시 사본에서 1회만 실행), 실제 계정에서 `ResetNotAdvanced` 사유가 기록되는 장면, 실제 조기 초기화·회복 알림 발생, 장시간 주기 조회 관찰, 0.15.2로 되돌리기.

## 118. 0.15.4 배포: .NET 10.0.16 보안 업데이트 (main `795f46b`)

2026-12-09. 사용자 승인("진행", 병합 뒤 배포)에 따라 Claude Code가 Mac 0.15.3 / build 48을 **0.15.4 / build 49**로 교체했다. 앱 코드는 바뀌지 않았고, .NET 10.0.16 보안 릴리스(2026-12-08)를 번들 런타임에 넣으려고 새 SDK로 다시 빌드했다(`SelfContained`). 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `795f46bfd7692d64bd0cffd66afb28a6d0e6bcd0`(PR #272 Mac 0.15.4 버전 병합) |
| 도구 | .NET SDK 10.0.405(런타임 10.0.16), workload set 10.0.405.1(macOS 워크로드 27.2.10029, 요구 Xcode 27.2), Xcode 27.2. 이전 기준은 SDK 10.0.404 / workload set 10.0.404(27.2.10000) |
| 도구 설치 | SDK pkg는 공식 SHA-512와 Microsoft 서명(Apple 공증)을 확인한 뒤 설치, `sudo dotnet workload update`는 사용자가 실행. 이전 워크로드 롤백 정보는 저장소 밖에 보관 |

### 임시 사본 확인 (배포 전)
| 항목 | 결과 |
|---|---|
| 위치 | 세션 임시 폴더의 `git worktree`(main `6894d5b`, 새 SDK), 옵션 없는 `bash Mac/build.sh` |
| 빌드 | 종료 코드 0. 경고 0 / 오류 0. 번들 `System.Private.CoreLib.dll`이 10.0.16(Crossgen2 10.0.1626) |
| native smoke | 1회(07:19, 상태 항목 디스플레이에 전체 화면 앱 없음). 종료 코드 0, PASS 1줄, SKIP·FAIL 줄 없음 |
| 정리 | 사본 앱 `lsregister -u` 뒤 등록 수 1(smoke 뒤 2), worktree 삭제 |
| PR 브랜치 | PR #272 HEAD도 임시 사본에서 빌드만 확인(경고 0 / 오류 0, 0.15.4 / 49, 서명 통과, 실행 안 함) |

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.3 / 48 앱 실행 중(PID 29919). 실행 파일·앱 DLL의 SHA-256 앞부분이 117절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.3 번들을 압축해 세션 임시 폴더에 둠(`unzip -t` 통과, SHA-256 `69f5ef677cdf111ed7ce602026d44eb7700b343f8ef19a347c8d509daadb501c`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`. 종료 요청 뒤 앱 종료 확인. Shared.Tests 292,309 PASS, 경고 0 / 오류 0, 종료 코드 0 |
| 번들 | `CFBundleShortVersionString` **0.15.4**, `CFBundleVersion` **49**, `codesign --verify --deep --strict` 통과, 번들 런타임 **10.0.16**(CoreLib Crossgen2 10.0.1626) |
| 실행 | `open`(07:31:29). 프로세스 **1개**(PID 76744), 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `6415c68442e62c5df1268e066c264131c5a3f4308def25eb678c03e546384e2c` |
| SHA-256 앱 DLL | `f73b6b3e0b80cb53965089648d6087d514704b9215c86d1ffefa4067453e4094`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### Windows
Windows 2.16.4는 `SelfContained=false`라 앱을 다시 빌드하지 않고 설치된 Desktop Runtime의 최신 패치를 쓴다. Windows의 런타임 10.0.16 설치 확인과 운영 앱 재시작은 Windows 담당에 요청했다(이 절 범위 밖).

### 수행하지 않은 검증 (0.15.4 배포)
배포 번들의 native smoke(임시 사본에서 1회만 실행), 팝오버 실제 화면 문구 확인, 장시간 주기 조회 관찰, 0.15.3으로 되돌리기.

이력 보관 규칙상 이 파일은 최근 20절을 넘었다(97~118절). 다른 문서 PR이 없을 때 보관 PR로 옮긴다.
