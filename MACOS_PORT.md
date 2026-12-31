# macOS preview 0.1.5 — 소스 준비와 검증 기록

기록일: 2026-10-03 KST. Windows 기준 버전: 2.2.2.

Apple Silicon / macOS 27용 **native AppKit 메뉴바 호스트**를 별도 프로젝트로 준비했다. 기존 Windows WinForms UI·배포본은 유지한다. 앞선 0.1.1의 한 화면 배치·두 계정 한도 수신을 확인한 뒤, 작은 검은 F와 비활성 모니터의 아이콘 누락 보고를 받아 0.1.2에서 20-point 컬러 bitmap으로 수정했다. **0.1.2의 실제 Mac 공통 검사 244,347건·Release `.app`·서명·ARM64 SQLite·native smoke에 이어 일반 컬러 아이콘과 양쪽 메뉴막대 표시까지 확인**했다. OS 알림·재로그인·절전 복귀와 장기 사용은 남아 있다. 앞선 검증은 17~19절, 아이콘 수정은 20절, 새 실제 빌드는 21절, native 검사는 22절, 실제 메뉴막대는 23절에 구분한다. 24절은 이전 빌드에서 bundle 버전이 0.1.0으로 남던 문제의 수정과, 사용자 Mac에서 직접 실행한 첫 로컬 빌드·검사 기록이다. 25절은 PR #12 코드 리뷰 10건의 반영 기록, 26절은 연결 복구·절전 복귀, 27절은 로그아웃 정상 종료와 재로그인 자동 실행 실제 확인, 29절은 알림 권한 확인, 30절은 UI 조작 확인과 Tooltip·ChatGPT 표시 이름·앱 아이콘 수정, 31절은 0.1.3 버전 정리, 32절은 PR #14 병합과 0.1.4 정리, 33절은 PR #15 연결 판정 보완, 34절은 0.1.5 정리, 35절은 main 병합 준비다(28절은 PR #14의 공통 원본 정리).

Mac 개발 도구 준비와 실행 순서는 [Mac/README.md](Mac/README.md)를 따른다.

> 1~96절은 [docs/archive/MACOS_PORT_1-96.md](docs/archive/MACOS_PORT_1-96.md)로 옮겼습니다(2026-12-06). 97~100절은 [docs/archive/MACOS_PORT_97-100.md](docs/archive/MACOS_PORT_97-100.md)로 옮겼습니다(2026-12-12). 101~103절은 [docs/archive/MACOS_PORT_101-103.md](docs/archive/MACOS_PORT_101-103.md)로 옮겼습니다(2026-12-13). 104~108절은 [docs/archive/MACOS_PORT_104-108.md](docs/archive/MACOS_PORT_104-108.md)로 옮겼습니다(2026-12-21). 109절은 [docs/archive/MACOS_PORT_109-109.md](docs/archive/MACOS_PORT_109-109.md)로 옮겼습니다(2026-12-24). 110절은 [docs/archive/MACOS_PORT_110-110.md](docs/archive/MACOS_PORT_110-110.md)로 옮겼습니다(2026-12-24). 111절은 [docs/archive/MACOS_PORT_111-111.md](docs/archive/MACOS_PORT_111-111.md)로 옮겼습니다(2026-12-26). 112절은 [docs/archive/MACOS_PORT_112-112.md](docs/archive/MACOS_PORT_112-112.md)로 옮겼습니다(2026-12-29). 113절은 [docs/archive/MACOS_PORT_113-113.md](docs/archive/MACOS_PORT_113-113.md)로 옮겼습니다(2026-12-29). 절 번호와 제목은 그대로이며, 이 문서에는 최근 20절만 둡니다([AGENTS.md](AGENTS.md)의 이력 보관 규칙).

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

## 119. Claude API 크레딧의 Mac 호스트 (PR #280의 Mac 쪽)

2026-12-12. 메인 채팅의 Phase 2 Mac 지시에 따라 Claude Code가 작업했다. 공통 계층(PR #280)과 Windows 호스트(PR #281)가 병합된 main(`0d79504`)에서 Mac 파일과 Mac 문서만 바꿨다. 공통 원본·버전·배포는 바뀌지 않았다. 실제 금액·계정·조직 값은 기록하지 않았다.

### 1단계: 로그인 시험
시험 전용 데이터 저장소와 임시 빌드의 `WKWebView` 창에서 사용자가 직접 로그인했다.

| 확인 | 결과 |
|---|---|
| 이메일 코드 로그인 | 완료. 브라우저의 코드를 ⌘V로 붙여 넣음(`편집` 메뉴가 있어야 동작). 첫 시도는 로그인 시도 제한에 걸려 30분가량 뒤 다시 함 |
| 결제 화면 도착 | 도착. 앱을 다시 실행해도 로그인 유지 |
| 공통 파서 | 처음에는 `claude.missing-promo-columns`로 실패. 읽기 스크립트에서 표를 탭 구분 줄로 바꾸자 성공(bucket 2개) |
| 봇 확인 화면 | 확인 문구는 나타나지 않음(로그인 화면에 확인 서비스 프레임은 있었고 로그인은 완료됨). User-Agent 변경·우회는 하지 않음 |

### 구현
- `MacClaudeCredits`(오른쪽 클릭 메뉴 `API 크레딧 · Claude`, 설정 파일, 공통 `ApiCreditMonitor`), `MacClaudeCreditWeb`(로그인 창·조회용 창·읽기 규칙), 팝오버의 `API 크레딧` 영역, `MacClaudeCreditSmoke`.
- 데이터 저장소 제거와 스크립트 실행 함수는 Gemini 읽기에서 `MacGeminiWebKit`으로 옮겨 함께 쓴다.
- 자세한 동작은 [Mac/README](Mac/README.md)의 "Claude API 크레딧"에 있다.

### 실사용에서 발견해 고친 것
| 증상 | 원인과 수정 |
|---|---|
| 로그인 뒤 창이 닫히지 않고 설정이 켜지지 않음 | 창을 닫을 때 원래 없던 `MainMenu`(null)를 되돌려 넣어 `ArgumentNullException`이 났고 창 해제를 건너뜀. 빈 메뉴로 되돌리고, 창 해제를 메뉴 복원보다 먼저 함. smoke에 검사 추가(가짜 웹을 쓰는 검사는 이 코드를 지나가지 않았음) |
| `지금 조회`가 `FormatChanged` | 화면에서 뺀 창은 `visibilityState`가 `hidden`이라 잔액이 그려지지 않음. 투명·클릭 통과 창을 올려 읽도록 바꾸고 smoke에 창 속성 검사 추가 |
| 상태 조회 시각 줄이 크레딧의 것처럼 보임 | 크레딧 영역을 `최근 조회 시도` 줄 아래, 버튼 위로 옮기고 smoke에 순서 검사 추가 |

### 실사용 확인
운영 앱과 번들 ID·데이터 폴더가 다른 임시 빌드로 했다. 상태·구독 한도 조회는 꺼 두었다.

| 확인 | 결과 |
|---|---|
| 로그아웃 상태에서 로그인 → 창 자동 닫힘 → 1회 조회 표시 | 확인(사용자 로그인, 팝오버 값 확인) |
| 재시작해도 로그인 유지, 시작 때 조회 없음 | 확인 |
| 투명 창으로 `지금 조회` | 성공(bucket 2개) |
| 60초 안 재조회 | 막힘. 팝오버에 남은 초 안내 표시(사용자 확인) |
| 로그아웃 | 정리 완료(저장 값 삭제와 데이터 저장소 제거 확인까지 통과) |

### 미확인
화면이 잠긴 상태의 조회, 며칠 뒤 로그인 만료와 재로그인, 프로모션 크레딧이 없는 화면 구성의 Mac 읽기, 실제 화면의 형식 불일치 안내, 운영 번들 배포.

## 120. 0.16.0 배포: Claude API 크레딧 (main `b741e35`)

2026-12-12. 메인 채팅의 배포 지시를 전달받고, 이 세션에서 사용자가 "smoke 후 배포"를 선택해 Claude Code가 Mac 0.15.4 / build 49를 **0.16.0 / build 50**으로 교체했다. 0.16.0은 PR #282의 Claude API 크레딧 연결을 싣는다(버전 PR #283). 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `b741e357d586ef98837b17ad5a8a15e4ae60116e`(PR #283 병합). 함께 들어온 PR #284는 Windows 버전 변경 |
| 도구 | .NET SDK 10.0.405(런타임 10.0.16), workload set 10.0.405.1, Xcode 27.2(27B52) |

### 임시 사본 확인 (배포 전)
| 항목 | 결과 |
|---|---|
| 위치 | 세션 임시 폴더의 `git worktree`(main `b741e35`), 옵션 없는 `bash Mac/build.sh` |
| 빌드 | 종료 코드 0. Shared.Tests 292,542 PASS, 경고 0 / 오류 0 |
| native smoke 1·2회 | **FAIL** `AI Studio: the read showed a window.` 두 번 모두 팝오버가 두 번째 디스플레이에 열렸다 |
| native smoke 3회 | **PASS**(사용자 승인 뒤). 임시 사본에만 보이는 창 목록을 출력하는 줄을 넣고 실행. 첫 번째 디스플레이에 열렸고, 읽기 전후 보이는 창은 8개로 같았다 |
| 정리 | 사본 앱 `lsregister -u` 뒤 등록 수 1, worktree 삭제 |

smoke 실패 원인은 **확정하지 못했다.** 2회째 직후 확인한 커서 위치가 두 번째 디스플레이의 팝오버 영역 안이어서, 커서 때문에 상세 팁 창이 떠 창 개수 비교가 실패한 것으로 추정한다. 이 검사는 크레딧 검사보다 먼저 실행되고, 같은 앱 코드는 PR #282에서 2회 통과했다.

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.15.4 / 49 앱 실행 중(PID 76744). 실행 파일·앱 DLL의 SHA-256 앞부분이 118절 기록과 같음. LaunchServices 등록 수 1. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.15.4 번들을 압축해 세션 임시 폴더에 둠(`unzip -t` 통과, SHA-256 `037ae9efa983bb7744cd79dfe4a61be24550d92e6ef67a5f64d0037f3cae4266`). 사용하지 않음 |
| 빌드 | 20:01:36 `bash Mac/build.sh --quit-running`. 종료 요청 뒤 앱 종료 확인. Shared.Tests 292,542 PASS, 경고 0 / 오류 0, 종료 코드 0 |
| 번들 | `CFBundleShortVersionString` **0.16.0**, `CFBundleVersion` **50**, `codesign --verify --deep --strict` 통과, 번들 CoreLib Crossgen2 10.0.1626(.NET 10.0.16) |
| 실행 | 20:02:14 `env -i /usr/bin/open`. 프로세스 **1개**(PID 69371), 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `6b850e4573af5286cd22206c89be4cc071c3023f12ce369c5d336219871c2060` |
| SHA-256 앱 DLL | `509e69330fbda87b6c796bfc72028ae016db9ed8f90333f1bfb4d9ab437c3595`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |
| 오른쪽 클릭 메뉴 | `API 크레딧 · Claude` 항목이 보임(사용자 확인) |
| API 크레딧 | 설정 파일 없음(기본 꺼짐). 로그인은 사용자가 따로 한다 |

### 수행하지 않은 검증 (0.16.0 배포)
배포 번들의 native smoke, 운영 앱에서의 크레딧 로그인·조회·로그아웃, 팝오버 실제 화면 문구 확인, 장시간 주기 조회 관찰, 0.15.4로 되돌리기.

이 절로 `MACOS_PORT.md`는 24절(97~120절)이 되어 이력 보관 한도에 닿았다. 다음 절을 쓰기 전에 보관 PR이 필요하다.

## 121. smoke의 AI Studio 창 개수 검사 진단 (원인 미확정)

2026-12-12. 메인 채팅의 지시(다른 세션이 전달)로, 간헐적으로 실패하는 `--smoke-test`의 AI Studio 창 개수 검사에 진단을 더했다. `Mac/`과 이 문서만 바꾼다. 검사의 통과 기준, 앱 동작, 버전은 그대로이며 배포하지 않았다. 시각은 KST다.

### 지금까지의 실패
| 언제 | 대상 | 상태 항목 / 팝오버 | 결과 |
|---|---|---|---|
| #278 검증 16:16 | PR `e66f81b` 1회 | 디스플레이 2 / 2 | `the read showed a window` |
| #278 검증 16:18 | main `99af2d5` 1회 | 디스플레이 2 / 1(Windows App이 2를 덮어 보조 창에 붙임) | `the reads left a window on screen` |
| #278 검증 16:22 | PR `e66f81b` 1회 | 디스플레이 1 / 1(Windows App을 내린 뒤) | PASS |
| 0.16.0 배포 전(120절) | main `b741e35` 3회 | 1·2회 디스플레이 2 / 2, 3회 1 / 1 | 1·2회 `the read showed a window`, 3회 PASS |

그때는 어떤 창이 개수를 바꿨는지 출력하지 않았다.

### 바꾼 것
- 검사가 실패하면 `WINDOWS:` 줄을 출력한다. 읽기 전에는 있었는데 없어진 창(`missing`), 그대로인 창(`same`), 새로 생긴 창(`new`)을 나눈다.
- 창마다 디스플레이 번호, level, frame, 커서가 frame 안인지, 클래스, 제목을 적는다. 목록에 있는 창은 모두 보이는 창이다.
- 첫 줄에는 기대 개수와 센 개수, 상태 항목의 디스플레이, 커서의 디스플레이, 읽기 창이 로드 시점에 보였는지를 적는다.
- 앱 자신의 창 정보만 적는다. 페이지 내용과 계정 값은 없다.
- 읽기 전 창 정보는 문자열로 떠 둔다. 뒤에 닫힌 창 객체를 다시 읽지 않는다.
- 출력은 실패할 때만 나오므로, 매 실행에서 진단 문구를 만드는 자체 검사를 한 번 한다.

### 원인 판단: 미확정
- **확인한 것:** 카드 위에 커서가 0.6초 머물면 뜨는 상세 팁(`MacDetailTip`)은 `OrderFront`되는 보이는 창이라 개수에 들어간다. 합성 읽기는 1초가 넘게 걸리므로 그 사이에 팁이 뜰 수 있다. 읽는 도중 팁을 띄운 임시 실행에서 같은 `the read showed a window`가 났고, 진단은 `new … MacDetailTip_TipPanel`(기대 8, 센 9, 읽기 창 보임 False)을 찍었다.
- **디스플레이 2만으로는 실패하지 않는다:** 이번 확인 1회는 상태 항목과 팝오버가 모두 디스플레이 2인 상태로 PASS였다. #278의 main 실패는 팝오버가 디스플레이 1에 있었다.
- **확인하지 못한 것:** 과거 실패 때 실제로 상세 팁이나 다른 창(버튼의 시스템 툴팁 등)이 떴는지. 커서 위치는 0.16.0 배포 전 2회째 직후에 한 번 확인한 것뿐이다.

그래서 검사가 세는 창의 범위는 바꾸지 않았다. 다음 실패의 `WINDOWS:` 줄에 상세 팁이나 툴팁이 `new`·`missing`으로 나오면, 그 창 종류를 개수에서 빼는 것을 검토한다.

### 검증
| 항목 | 결과 |
|---|---|
| 빌드(임시 `git worktree`, `bash Mac/build.sh`) | 종료 코드 0, 경고 0 / 오류 0, Shared.Tests 292,542 PASS |
| native smoke 1회(커밋한 소스) | **PASS** / 종료 코드 0, SKIP 0, 디스플레이 2 |
| native smoke 2회(읽는 도중 팁을 띄우는 임시 한 줄, 커밋하지 않음) | 의도한 **FAIL** / 종료 코드 1, 위 진단 출력. 그 뒤의 smoke 항목은 실행되지 않음 |
| 정리 | 사본 앱 `lsregister -u` 뒤 등록 수 1. 운영 앱은 그대로 둠 |

## 122. Google AI 크레딧의 Mac 호스트

2026-12-13. API 크레딧 호스트에 Google AI를 더했다. 버전은 올리지 않았고 배포하지 않았다. Mac 파일만 바꿨다.

### 구현 전 로그인 시험 (저장소 밖 임시 앱)
- 앱과 같은 `WKWebView` 기본 설정·기본 User-Agent로 Google에 로그인했다. 패스키는 macOS가 거부했고(`ASAuthorizationError 1004`), 패스키가 아닌 방법으로 로그인했다. 로그인 차단 화면은 없었다.
- 결제 계정을 연 뒤 `credits/all`의 표를 앱의 읽기 스크립트와 공통 파서로 해석했다. 보이는 창, 투명 창, 앱을 다시 켠 뒤의 투명 창에서 모두 성공했다. 시험 앱과 로그인 저장소는 지웠다.

### 바꾼 것
- 여러 제공사를 다루는 구조(보류한 #289의 호스트)를 가져오고 OpenAI 연결은 넣지 않았다. `MacClaudeCredit*` 파일이 `MacApiCredit*`가 됐다. Claude의 저장소 ID, 설정 파일 이름과 형식, 읽기 스크립트는 그대로다.
- Google 사이트는 결제 계정마다 만든다. ID는 공통 규칙으로 검사한 뒤에만 주소와 읽기 스크립트에 넣고, 사이트의 `ToString`은 이름만 돌려준다.
- 로그인 창은 결제 홈에서 시작한다. 주소에 결제 계정이 있을 때만 [이 결제 계정 확인]이 켜지고, **누르기 전에는 읽지 않는다.** 누른 순간의 주소에서 ID를 잡는다.
- ID는 `google-api-credit-settings.json`에만 저장한다. `끄기`는 남기고 `로그아웃`이 지운다. 켜짐인데 ID가 없는 설정 파일은 "읽지 못함"으로 알린다.
- 저장 잔액은 제공사 단위 하나라, 다른 결제 계정을 확인하면 Windows(PR #294)와 같은 순서로 끄고 이전 잔액을 지운 뒤 켠다(`끄기` 뒤 60초 안에 다시 로그인하면 공통 대기 시간 때문에 첫 조회가 건너뛰어진다).
- 조회 규칙(수동, 로그인 직후 1회, 60초, 하루 20회)은 공통 모니터 그대로다.
- Windows와 다른 점: 확정 버튼 이름([이 결제 계정 확인] / [크레딧 열기]), 켜짐인데 ID가 없거나 틀린 설정 파일(Mac은 "읽지 못함"으로 알리고 Windows는 안내 없이 끈다), 설정 파일 이름(`google-api-credit-settings.json` / `google-ai-api-credit-settings.json`).

### 검토
작업에 참여하지 않은 검토 1회에서 치명적 결함과 결제 계정 ID 유출 경로는 나오지 않았다. 지적 중 "`끄기` 뒤 다른 계정의 첫 조회가 실패하면 재시작 때 이전 계정의 잔액이 보인다"를 위와 같이 고쳤고, 확인 뒤 안내 문구와 ID 없는 설정 파일도 고쳤다.

### 검증
| 항목 | 결과 |
|---|---|
| 빌드(임시 `git worktree`, `bash Mac/build.sh`) | 종료 코드 0, 경고 0 / 오류 0, Shared.Tests 292,542 PASS |
| native smoke 3회 | 1회째는 새 검사 문장의 잘못으로 FAIL, 고친 뒤 PASS. **최종 소스 1회 PASS** / 종료 코드 0, SKIP 0 |
| 정리 | 시험 앱 종료, 시험 번들의 WebKit 데이터·환경설정·데이터 폴더 삭제, `lsregister -u` 뒤 등록 수 1. 운영 앱은 그대로 둠 |

### 실사용 (2026-12-13)
시험 빌드는 번들 ID와 데이터 폴더를 따로 두고 상태·한도 조회와 알림 권한 요청을 껐다. 로그인과 화면 확인은 사용자가 했다.

| 항목 | 결과 |
|---|---|
| 로그인 | 차단 화면 없이 통과. 결제 계정을 열고 [이 결제 계정 확인]을 누른 뒤 크레딧 항목을 읽음 |
| 숨김 조회 | 성공. 팝오버의 값이 콘솔의 잔액과 같음(사용자 확인) |
| 재시작 | 켜짐 유지, 시작 때 자동 조회 없음, `(이전)`으로 저장 값 표시. `지금 조회`가 로그인 창 없이 성공 |
| 60초 안 재조회 | 다시 조회할 수 있을 때까지의 안내가 보임(사용자 확인) |
| 로그아웃 | 팝오버에서 `Google AI` 행이 사라짐(사용자 확인). 설정 파일과 DB에 결제 계정 ID 없음, 저장 잔액 없음, 로그인 데이터 저장소 0개 |

### 확인하지 못한 것
- Claude 행에 영향이 없는지는 합성 검사로만 확인(시험 앱은 Claude 로그인 저장소가 따로다)
- 로그인 세션이 며칠 유지되는지, 화면 잠금·절전 상태의 조회
- 한 저장소에 Google 계정을 여러 개 로그인한 경우(조회 주소에 계정 선택 값이 없다)

## 123. 0.17.0 배포: Google AI API 크레딧 (main `ad63b34`)

2026-12-13. 메인 채팅의 배포 지시(사용자가 "병합 뒤 바로 배포"를 선택)를 전달받고 Claude Code가 Mac 0.16.0 / build 50을 **0.17.0 / build 51**로 교체했다. 0.17.0은 PR #295의 Google AI API 크레딧을 싣는다(버전 PR #298). OpenAI는 들어 있지 않다(PR #289 보류). 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `ad63b34ed39eb202c13ffb44283fb0df99b4c951`(PR #298 병합). 파일 내용은 PR HEAD `627c7d4`와 같다 |
| 도구 | .NET SDK 10.0.405, workload set 10.0.405.1, Xcode 27.2(27B52), 번들 런타임 10.0.16 |

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.16.0 / 50 앱 실행 중(PID 69371). 실행 파일·앱 DLL의 SHA-256 앞부분이 120절 기록과 같음. 작업 트리 깨끗한 `main` |
| 되돌리기 준비 | 0.16.0 번들을 압축해 세션 임시 폴더에 둠(`unzip -t` 통과, SHA-256 `ff131df5def0ec282a181386b114570c3b32982050ab4ed725ec1bd1cda48a99`). 사용하지 않음 |
| 빌드 | 09:00:12 `bash Mac/build.sh --quit-running`. 종료 요청 뒤 앱 종료 확인. Shared.Tests 292,542 PASS, 경고 0 / 오류 0, 종료 코드 0 |
| 번들 | `CFBundleShortVersionString` **0.17.0**, `CFBundleVersion` **51**, `codesign --verify --deep --strict` 통과, 번들 CoreLib 10.0.1626(.NET 10.0.16) |
| 실행 | 09:00:47 `env -i /usr/bin/open`. 프로세스 **1개**(PID 56202), 자식 프로세스 0, 메뉴바 항목 있음, 새 충돌 보고서 없음 |
| SHA-256 실행 파일 | `524bef760ed6c4be03a135d8eeea3321d755d95013daa5067423773e4d0801a1` |
| SHA-256 앱 DLL | `fe035b5a1fb9c8e67caaa54936dae94e211c09629c895af0cb667bdb854fb79c`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |
| API 크레딧 | Claude는 켜짐 유지(설정 파일 확인). Google AI는 설정 파일 없음(기본 꺼짐) |
| Google AI 로그인(배포 뒤) | 운영 앱에서 로그인 정상 완료(09:11 사용자 확인). 설정 파일이 켜짐인 것을 켜짐 여부만 읽어 확인 |

### 수행하지 않은 검증 (0.17.0 배포)
배포 번들의 native smoke, 운영 앱에서의 Google AI `지금 조회`·로그아웃, 배포 뒤 Claude `지금 조회`, 팝오버 실제 화면 문구, 장시간 주기 조회 관찰, 0.16.0으로 되돌리기.

## 124. 0.18.0 배포: OpenAI API 크레딧 원격 읽기 (main `01b0d6d`)

2026-12-13. Mac 0.17.0 / build 51을 **0.18.0 / build 52**로 교체했다. OpenAI Daybreak(고급 보안 기능 + 물리 FIDO2 키 필수) 환경에서 macOS `WKWebView`가 `ASAuthorizationError 1004`로 패스키와 USB 보안 키를 모두 차단하는 제약 때문에, 계정 보안 설정을 건드리지 않고 **Windows 2.20.0 → 개인 비공개 모바일 사이트(v26) → Mac 원격 읽기(`GET /api/api-credits`)** 방식으로 전환했다(기존 `WKWebView` 기반 Draft PR #289는 닫음). 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST이며 실제 사이트 주소·서비스 토큰·잔액·만료일은 기록하지 않았다.

### 포함된 변경과 기준점
| 항목 | 커밋 / PR |
|---|---|
| 공통 v1 송수신 계약·합성 픽스처·`ApiCreditRemoteClient` | PR #301 (`42e9dc8`, 검증 HEAD `5ce0c13`) |
| `API_CREDITS_EXPORT.md` Sites 단일 서비스 토큰 반영 | PR #303 (`a19ffe6`, HEAD `a7157a5`) |
| 공통 원격 상태 환원·패널 문구(`ApiCreditRemotePolicy`) 추출 | PR #307 (`469ba0f`, 검증 HEAD `f894782`) |
| Mac OpenAI 원격 읽기 호스트·Keychain·smoke (`MacOpenAiRemoteCredits.cs` 등) | PR #304 (`25bad39`, 검증 HEAD `b0a05a4`) |
| macOS `CheckCertificateRevocationList` 강제 제거(OS 기본 TLS 검증 유지, 검증 우회 없음) | PR #308 (`5c094a0`, 검증 HEAD `9fa762c`) |
| Mac 버전 `0.18.0 / build 52` 및 `Mac/README.md` 갱신 | PR #309 (`01b0d6d`, HEAD `665da71`) |

### 실기 진단과 수정 (PR #308)
- PR #304 병합 후 첫 실기 조회에서 동일 Keychain 토큰·`siteOrigin`으로 `curl`은 `HTTP 200`이었으나 앱에서는 `remote.network`가 발생했다.
- macOS `.NET 10` 진단에서 `UseNetworkFramework` 여부와 무관하게 `CheckCertificateRevocationList = true`가 `HttpRequestException (SecureConnectionError)` → `AuthenticationException`을 일으키고, `CheckCertificateRevocationList = false`(OS 기본 TLS 검증 유지)에서는 `HTTP 200`으로 통과함을 확인했다.
- PR #308에서 인증서 검증 우회 없이 온라인 CRL 강제를 Windows(`OperatingSystem.IsWindows()`)에만 유지하고 macOS/Linux는 공식 상태 조회(`ProviderStatusClient`)와 동일하게 OS 기본 TLS 검증을 쓰도록 수정했다.

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 빌드 소스 main | `01b0d6d4c7d53d75176e04dd6fb6bd4c9970aa1a` (PR #309 병합) |
| 도구 | .NET SDK 10.0.405, Xcode 27.2(27B52) |
| 사전 임시 worktree 검증 | PR #304(`b0a05a4`) · PR #307(`f894782`) · PR #308(`9fa762c`) · PR #309(`665da71`) 각각 `check_repo_invariants.py` PASS, `bash Mac/build.sh` 경고·오류 0(`Shared.Tests` 292,673 PASS), `--smoke-test` 종료 코드 0, `lsregister -u` 후 등록 수 1 |
| 운영 빌드·실행 | `bash Mac/build.sh --quit-running` 뒤 `env -i /usr/bin/open` 실행 |
| 번들 | `CFBundleShortVersionString` **0.18.0**, `CFBundleVersion` **52**, 실행 후 `codesign --verify --deep --strict` 통과(종료 코드 0) |
| SHA-256 실행 파일 | `9461081563bba94650cfed41cebe9b49b155cfdb93ef69ce01d130e52dcfb5f9` |
| SHA-256 앱 DLL | `050ee21c6659aad49b3d4abc6c2927c6a86d7024d218f52e82ceee58a5c1ea98` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 / LaunchServices | 실행 프로세스 **1개**, LaunchServices 등록 수 **1** |
| 실사용 확인 | PR #308 반영 후 운영 Mac 앱에서 `API 크레딧 · OpenAI` → `지금 조회` 정상 표시 확인(사용자 확인) |

### 수행하지 않은 검증 (0.18.0 배포)
배포 번들 자체의 native smoke, `0.18.0` 교체 직후 Claude·Google AI 재조회 및 OpenAI `연결 해제` 실기 확인, 장시간·절전 복귀 관찰, 0.17.0으로 되돌리기.

## 125. 0.19.0 배포: API 크레딧 잔액 바와 경과선 (main `98d771e`)

2026-12-13. Mac 0.18.0 / build 52를 **0.19.0 / build 53**으로 교체했다. API 크레딧(`Claude` · `OpenAI` · `Google AI`)도 구독 한도와 같은 사용률 바(채움 = 사용%, 세로선 = 조회 시점 기준 기간 경과%, 남은 일수)로 표시하며, 같은 이름의 반복 크레딧(예: 매달 누적되는 Cloud 크레딧)은 바 1개로 자동 합산해 `(N건)`과 부여액 가중 평균 경과선을 표시한다. 이름 없는 OpenAI 크레딧은 개별 바를 유지하고, 항목이 만료·재조회로 사라지면 `LayoutKey` 변화로 팝오버 높이가 자동 재조정된다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST이며 실제 잔액·만료일·결제 계정 ID·사이트 주소·서비스 토큰은 기록하지 않았다.

### 포함된 변경과 기준점
| 항목 | 커밋 / PR |
|---|---|
| 공통 바 모델(`ApiCreditBarText`)·시작일 파싱(`GrantedAtUtc`)·v2 송신 계약(`grantedAtUtc` · 비식별 `groupId`, v1 호환) | PR #311 (`58b67f2`, 검증 HEAD `14b5095`) |
| Mac AppKit API 크레딧 바 UI·`LayoutKey` 자동 `FitContent()`·`ScrollAudit()`·합성 smoke (`Mac/MacStatusPanel.cs`, `Mac/MacApiCreditSmoke.cs`) | PR #313 (`066e26b`, 검증 HEAD `6ed5ec1`) |
| Mac 버전 `0.19.0 / build 53` 및 `Mac/README.md` 갱신 | PR #314 (`98d771e`, HEAD `817d19c`) |

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 빌드 소스 main | `98d771e4003a5c288b87c5f7c948743e03965fa5` (PR #314 병합; 모바일 사이트 v27 및 Windows `2.21.0`과 v2 계약 연동) |
| 사전 임시 worktree 검증 | PR #311(`14b5095`) · PR #313(`6ed5ec1`) 각각 일반 터미널에서 `check_repo_invariants.py` PASS, `bash Mac/build.sh` 경고·오류 0(`Shared.Tests` 292,744 PASS, IL2026 trimming 경고 없음), `--smoke-test` 종료 코드 0, `lsregister -u` 후 등록 수 1 |
| 운영 빌드·실행 | `check_repo_invariants.py` PASS 뒤 `bash Mac/build.sh --quit-running` (종료 코드 0) 및 `open` 실행 |
| 번들 | `CFBundleShortVersionString` **0.19.0**, `CFBundleVersion` **53**, 실행 후 `codesign --verify --deep --strict` 통과(종료 코드 0) |
| SHA-256 실행 파일 | `0b20aee835815ab04271e6ccb6d0d4530b75f6011fce44fd07d75c771717b06c` |
| SHA-256 앱 DLL | `7ce55d6cd30bd27f12b5fd9bb1688c6b7f8aa909ec6a116084df82bb2d9a4222` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 / LaunchServices | 실행 프로세스 **1개**, LaunchServices 등록 수 **1** |

### 수행하지 않은 검증 (0.19.0 배포)
배포 번들 자체의 native smoke, `0.19.0` 교체 직후 운영 앱에서의 3개 제공사 실조회 바·경과선 화면 확인, 장시간·절전 복귀 관찰, 0.18.0으로 되돌리기.
## 126. 2.23.0 배포 (main `f014e5c`)

2026-12-16. 사용자 승인(배포 진행 및 `--allow-xcode-mismatch` 사용 승인, 2026-12-16)에 따라 Mac 2.21.2 / build 54를 **2.23.0 / build 55**로 교체했다. PR #333(API 크레딧 막대·행 색 기준 보완, Google `CREDIT_TYPE_MONTHLY` 단일 `"월 지급분"` 막대 통합, `"Welcome credit"` 분리 및 이름 없는 원격 v2 폴백)과 PR #334(Mac 버전 `2.23.0 / build 55`)를 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST이며 실제 금액·계정 정보·화면 원문·로컬 절대 경로는 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main | `f014e5c` (PR #334 병합, 앞선 PR #333 `013dd2c` 포함) |
| 도구 (`--allow-xcode-mismatch` 사용) | Xcode **27.3 (27C47)**, `.NET macos` 워크로드 **`27.2.10029/10.0.100`** (요구 Xcode **27.2**), `.NET SDK` **`10.0.405`** |

### 저장소 경로 빌드와 실행 (2026-12-16)
`main` `f014e5c`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.21.2 / 54 앱 실행 중(PID 18886). `--quit-running`의 종료 요청 뒤 정상 종료 확인 |
| 빌드 | `bash Mac/build.sh --quit-running --allow-xcode-mismatch` (19:14:17~19:14:54 KST, `artifacts/mac-build/xcode-mismatch.log` 기록 확인, 종료 코드 0). Shared.Tests **292,778 PASS** (`API credit panel wording/tones/details` 66건, `API credit export v1/v2` 175건 포함), 경고 0 / 오류 0, `libe_sqlite3.dylib` arm64 확인 |
| `--allow-xcode-mismatch` | 사용(`-p:ValidateXcodeVersion=false`). Xcode 27.3(27C47) / macos 워크로드 27.2.10029(요구 Xcode 27.2) / .NET SDK 10.0.405 조합. 같은 조건에서의 native smoke는 배포 확인 범위 밖이라 미실행 |
| 번들 | `CFBundleShortVersionString` **2.23.0**, `CFBundleVersion` **55**, `codesign --verify --deep --strict` 통과(종료 코드 0) |
| 실행 | `open`으로 실행. 프로세스 **1개**(PID 91136) |
| SHA-256 실행 파일 | `e2f111032c27fc650491b9a84719bdc49a61f2ea1f2620d02e6c97b740ce0419` |
| SHA-256 앱 DLL | `d8780db0a6e757152ad8228d1cf3a32948e97ca116cce01fe09b70055296083f` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** (`lsregister -dump \| grep -c 'identifier:.*com.hydron75.aiburgerclock'`) |
| 로그인 항목 (`sfltool dumpbtm`, sudo 없음) | `AI Burger Clock` (`Type: app (0x2)`, `Bundle Identifier: com.hydron75.aiburgerclock`, `Identifier: 2.com.hydron75.aiburgerclock`, `Disposition: [enabled, allowed, not notified] (0x3)`, `Generation: 0`) |

### 수행하지 않은 검증 (2.23.0 배포)
운영 앱 실행 중이므로 배포 번들의 native `--smoke-test` 미실행. 실행 후 팝오버의 실제 화면 문구 및 자동 실행 표시 문구(12/14 재빌드 뒤 서명 변경에 따른 자동 실행 풀림 여부 포함), 재로그인 뒤 실제 자동 실행 동작, 2.21.2로 되돌리기.

## 127. 2.23.1 배포 (main `a48ff3a`)

2026-12-18. 사용자 승인에 따라 Mac 2.23.0 / build 55를 **2.23.1 / build 56**으로 교체했다. 새 기능 없이 결함 수정과 빌드 대상 변경을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST이며 실제 금액·계정 정보·로컬 절대 경로는 기록하지 않았다.

### 포함된 변경
| PR | 내용 |
|---|---|
| #338 | 대상 프레임워크를 `net10.0-macos27.3`으로 변경(번들 폴더 이름도 바뀜) |
| #339 | API 크레딧 로그인 창의 복귀 페이지 판정을 공통 코드로 정리 |
| #340 | OpenAI 고객지원 문의 장애를 판정 범위에서 제외 |
| #342 | 로그인 필요로 멈춘 OpenAI 원격 크레딧 자동 조회를 수동 조회 성공 뒤 재개 |
| #343 | Google 결제 계정 변경 직후의 첫 조회 누락, OpenAI 빈 표의 잔액 0 확정 수정 |
| #344 | AI Studio 장애 뒤 조회 실패는 CHECK, Google 행 합계는 Vertex 체험만 제외, xAI 추적값 손상은 정상 응답 24시간 뒤 해제 |
| #345 | Mac 버전 2.23.1 / build 56 |

#341은 Windows 전용 수정이라 Mac 동작에 영향이 없다.

### 저장소 경로 빌드와 실행 (2026-12-18)
새 번들 폴더가 실행 중인 앱의 폴더(`net10.0-macos27.2`)와 달라, 기존 앱을 켜 둔 채 빌드한 뒤 교체했다. `--quit-running`은 새 번들 경로의 앱만 종료 대상으로 보므로, 기존 앱에는 같은 방식의 종료 요청(`NSRunningApplication.terminate`)을 PID로 따로 보냈다.

| 항목 | 결과 |
|---|---|
| 도구 | Xcode 27.3 (27C47), `.NET macos` 워크로드 27.3.10074, .NET SDK 10.0.405. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (22:20:04~22:20:36, 종료 코드 0). Shared.Tests **292,905 PASS**, 경고 0 / 오류 0 |
| 교체 | 2.23.0(PID 91136) 정상 종료 확인 뒤 `open`으로 실행(22:20:50) |
| 번들 | `CFBundleShortVersionString` **2.23.1**, `CFBundleVersion` **56**, 실행 후 `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `4f8b106397a36ddebc09e788908f1779c27f15c96cd86d2c3fdc6dc334870406` |
| SHA-256 앱 DLL | `30836362bfef5a05cbb652d540b5101acc867a17533dc2372bbf2c85cf3e37e2` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 / LaunchServices | 실행 프로세스 **1개**(PID 97072), 등록 수 **1** |
| 이전 번들 | `net10.0-macos27.2` 폴더를 `lsregister -u` 뒤 저장소 밖 백업으로 이동(삭제하지 않음) |
| 로그인 항목 (`sfltool dumpbtm`) | 교체 직후에는 이전 `net10.0-macos27.2` 경로를 가리켜 사용자에게 자동 실행을 껐다 켜 달라고 요청. 이후 `net10.0-macos27.3` 경로로 다시 등록된 것을 확인(`[enabled, allowed, not notified]`) |
| 실사용 확인 | 교체 뒤 팝오버에서 API 크레딧 세 제공사의 합계와 막대가 정상으로 표시됨(사용자 화면 확인, 실제 값은 기록하지 않음) |

native smoke는 같은 코드인 PR #344 HEAD(`28ed1db`)의 임시 사본에서 1회 통과했다(종료 코드 0). 이후 변경은 버전 필드뿐이다.

### 수행하지 않은 검증 (2.23.1 배포)
배포 번들 자체의 native smoke, 다음 로그인 때의 실제 자동 실행, 실제 장애 때의 상태·알림 동작, 2.23.0으로 되돌리기.

## 128. 2.23.3 배포 (main `55f340a`)

2026-12-21. 사용자 승인에 따라 Mac 2.23.1 / build 56을 **2.23.3 / build 57**로 교체했다. Windows와 버전을 `2.23.3`으로 정렬하고, PR #352의 Google API 크레딧 분류 공통화·원격 export round-trip 보존·캐시 검증 보강을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절 및 104~108절 보관 정리). 시각은 KST이며 실제 금액·계정 정보·로컬 절대 경로는 기록하지 않았다.

### 포함된 변경
| PR | 내용 |
|---|---|
| #352 | Google API 크레딧 버킷 분류(`ApiCreditPanelModel.ClassifyGoogleBucket`·`ApiCreditGoogleCategory`) 공통화, `ApiCreditExportContract.ToProviderSnapshot`의 `googleCreditCategory` 보존, `UsageStore.ValidateApiCreditCache` 검증 및 round-trip 테스트 보강 |
| #353 | Windows(`2.23.3`)와 Mac(`2.23.3 / build 57`) 버전 정렬 |

### 저장소 경로 빌드와 실행 (2026-12-21)
`main` `55f340a`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.1 / 56 앱 실행 중(PID 97072). `--quit-running`의 종료 요청 뒤 정상 종료 확인 |
| 도구 | Xcode 27.3 (27C47), `.NET SDK 10.0.405`. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). Shared.Tests **292,952 PASS** (`API credit panel wording/tones/details` 67건, `API credit export v1/v2 contract/fixtures/remote client` 222건 포함), 경고 0 / 오류 0, `libe_sqlite3.dylib` arm64 확인 |
| 번들 | `CFBundleShortVersionString` **2.23.3**, `CFBundleVersion` **57**, 실행 후 `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `4949647166d509aaeab95f4f8f5d5b4cf603c184778ea54a14faa1672c94d296` |
| SHA-256 앱 DLL | `f5612e0a49f533f43dfe78941c58ac8f90521b25f8f13d026a743d2f9f968e23` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 / LaunchServices | 실행 프로세스 **1개**(PID 81826), 등록 수 **1** |

사전 native smoke는 같은 기능 코드인 PR #352 HEAD(`4ab1536`)의 임시 사본에서 1회 통과했다(종료 코드 0, `lsregister -u` 해제 완료). 이후 변경은 버전 필드뿐이다.

### 수행하지 않은 검증 (2.23.3 배포)
배포 번들 자체의 native smoke, 교체 뒤 팝오버 실제 화면 문구 및 실조회 확인, 다음 로그인 때의 실제 자동 실행, 2.23.1로 되돌리기.

## 129. 2.23.4 배포 (main `eb930a2`)

2026-12-24. 사용자 승인("지금 배포", 06:27 KST)에 따라 Mac 2.23.3 / build 57을 **2.23.4 / build 58**로 교체했다. 2026-12-23 Codex 전체 리뷰에서 나온 지적의 수정을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절 및 109절 보관 정리). 시각은 KST이며 실제 금액·계정 정보·사이트 주소·로컬 절대 경로는 기록하지 않았다.

### 포함된 변경
| PR | 범위 | 내용 |
|---|---|---|
| #356 | 공통 | OpenAI 크레딧 만료일 당일에도 잔액을 계속 표시 |
| #357 | Mac | OpenAI 원격 연결: 끝나지 않은 주소·토큰 변경(`configurePending`)이 남으면 토큰을 다시 입력할 때까지 저장된 토큰 유지·전송을 막음. 로그인 필요로 지워야 할 잔액의 삭제가 실패하면 표식을 남겨 다음 시작 때 복원하지 않고 삭제. Gemini: 로그인 창을 연 뒤 누른 끄기·로그아웃이 그 로그인의 완료보다 우선. 시작 중에 고른 사용 경험 기록을 고른 시각으로 저장하고 종료가 그 저장을 기다림 |
| #358 | 공통 | 공식 상태 판정과 재시작 뒤 미해결 사건 추적 수정 |
| #359 | Mac 검사 도구 | 빌드 차단 훅이 셸 변수 경로를 펼쳐 판정, `build.sh`는 `ps` 실패를 실행 중으로 봄, smoke는 검사 통과 전 종료 코드 1, smoke 실행은 전용 Gemini WebKit 저장소 사용, Google 결제 계정 변경 smoke의 경쟁 제거 |
| #360 | 공통 | 로그인 필요 상태에서 API 크레딧 잔액 복원·재송신 방지 |
| #364 | 버전 | Windows `2.23.4`, Mac `2.23.4 / build 58` |

#361~#363은 Windows 파일만 바꾸므로 Mac 번들 동작에는 영향이 없다.

### 배포 전 확인
- 7건(#357~#363)을 main `c58843e`에 차례로 합친 임시 사본(tree `b4ea3d1d752a…`)에서 충돌 없음, Mac 빌드 경고 0 / 오류 0, Shared.Tests **293,009 PASS**, Windows 컴파일(`-p:EnableWindowsTargeting=true`) 경고 0 / 오류 0, `check_repo_invariants` 통과.
- 같은 사본에서 Mac native smoke 1회 **PASS(종료 코드 0)**, 화면 검사 SKIP 0건. 이 리뷰 수정에서 더한 검사가 모두 PASS 출력에 포함됐다. 끝난 뒤 사본의 LaunchServices 등록을 해제하고 사본을 지웠다.
- Windows 합본(같은 tree)은 Windows 채팅이 `build.ps1`·`--self-test`(294,475건)와 Smoke 3회를 통과시켰다([PR #363 코멘트](https://github.com/hydron75/ai-burger-clock/pull/363)).
- 이후 main의 변경은 버전 필드(#364)뿐이다.

### 저장소 경로 빌드와 실행 (2026-12-24 06:29~06:33)
`main` `eb930a2`(fast-forward, 작업 트리 깨끗함)에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.3 / 57 앱 1개 실행 중. `--quit-running`의 종료 요청 뒤 정상 종료 확인 |
| 도구 | Xcode 27.3, `.NET SDK 10.0.405`. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). Shared.Tests **293,009 PASS**, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **2.23.4**, `CFBundleVersion` **58**, 실행 후 `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `2ef294b0363a3c90c43046fbcc000ffc9abf3bd4abac6b4142654651c5d27461` |
| SHA-256 앱 DLL | `42cb97a6aa6dfd5f807ea06ca2bb3936e571a672f2a4cb5944b922d07bdc23b5` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 | 실행 프로세스 **1개**(저장소 경로 번들) |
| LaunchServices | 같은 번들 ID 등록 배포 전·직후 **5건**. 이 중 2건은 이번 리뷰 수정용 임시 작업트리(M1·M2)의 빌드 번들이라, 작업트리를 지우면서 `lsregister -u`로 해제해 **3건**이 됐다. 남은 등록은 이전부터 있던 다른 폴더(백업 사본, 다른 작업용 사본)의 것이며 이번 작업에서는 건드리지 않았다 |
| 자동 실행 | 로그인 항목의 AI Burger Clock 유지(배포 전과 같음) |
| 실제 화면 | 2026-12-24 06:39 사용자가 정상으로 확인 |

### 수행하지 않은 검증 (2.23.4 배포)
배포 번들 자체의 native smoke(합본 사본에서 통과), 항목별 실조회 대조, 다음 로그인 때의 실제 자동 실행, 2.23.3으로 되돌리기.

## 130. 2.23.5 배포 (main `6caa4a2`)

2026-12-24. 사용자 승인("지금 배포", 19:36 KST)에 따라 Mac 2.23.4 / build 58을 **2.23.5 / build 59**로 교체했다. 2026-12-23 Codex 전체 리뷰의 낮은 항목을 재검증해 고르기로 한 12건의 수정을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절 및 110절 보관 정리). 시각은 KST이며 실제 금액·계정 정보·사이트 주소·로컬 절대 경로는 기록하지 않았다.

### 포함된 변경
| PR | 범위 | 내용 |
|---|---|---|
| #370 | Mac | OpenAI 원격 연결: 저장된 토큰은 확인된 같은 사이트 주소에만 유지한다. 기존 주소를 모르거나 주소가 다르면 토큰을 다시 받고, Keychain 읽기 오류를 "토큰 없음"으로 보지 않는다. 기존 주소를 모르는 상태에서 설정하면 저장된 잔액을 지운다. API 크레딧: 설정 파일을 읽지 못하면 로그아웃할 때까지 로그인을 막고, 꺼진 상태에서 Claude에 다시 로그인하면 이전 잔액을 지운다. 해당 검사 추가 |
| #371 | 공통 | xAI 시작 캐시 읽기를 재시도할 때도 사건 추적을 함께 복원해 잘못된 정상화 알림을 막음. 예정 시각을 5분 넘긴 한도 값은 조회 중에도 이전 값으로 표시. Gemini 앱·Antigravity가 로그인 필요가 되면 저장 캐시도 삭제 |
| #372 | Windows | Windows 파일 수정. #371을 먼저 합쳐 병합했다 |
| #373 | 버전 | Windows `2.23.5`, Mac `2.23.5 / build 59` |

#372는 Windows 파일만 바꾸므로 Mac 번들 동작에는 영향이 없다.

### 배포 전 확인
- main `e299383`에 #370(`8fafba5`)과 #372(`06c470b`, #371 포함)를 합친 임시 사본(tree `9ab7655a47a3…`)에서 `Mac/build.sh` 경고 0 / 오류 0, Shared.Tests **293,036 PASS**, `check_repo_invariants` 통과.
- 합본의 Mac native smoke는 두 번 실행했다. 첫 번째는 **실패(종료 코드 1)** 했다. #370에서 더한 로그인 차단 검사가 동작이 끝난 뒤 메뉴 상태를 갱신하지 않고 비교한 검사 코드의 실수였고, 앱 코드는 바꾸지 않고 검사 순서만 고쳤다(`8fafba5`). 고친 합본에서 두 번째는 **PASS(종료 코드 0)**. 끝난 뒤 사본의 LaunchServices 등록을 해제하고 사본을 지웠다.
- Windows는 Windows 채팅이 #372 HEAD `06c470b`(#370 제외)에서 빌드 경고 0 / 오류 0, `--self-test` 294,544건(SKIP 4건)과 Smoke 3회를 통과시켰다.
- 세 PR을 병합한 main `caf1cfe`의 tree는 위 합본과 같고, 이후 변경은 버전 필드(#373)뿐이다.
- Codex 코드 리뷰는 세 PR 모두 지적 없음. #370의 검사 순서 수정과 #372의 병합 커밋은 리뷰 뒤에 추가됐다. Codex 보안 리뷰는 사용 한도로 실행되지 않았다.

### 저장소 경로 빌드와 실행 (2026-12-24 19:40~19:41)
`main` `6caa4a2`(fast-forward, 작업 트리 깨끗함)에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.4 / 58 앱 1개 실행 중. `--quit-running`의 종료 요청 뒤 정상 종료 확인 |
| 도구 | Xcode 27.3, `.NET SDK 10.0.405`. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). Shared.Tests **293,036 PASS**, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **2.23.5**, `CFBundleVersion` **59**, 실행 후 `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `3a1a901d66d94b11e394697bae6cebd0006a00c3aad5e0edae56331a9b2784e3` |
| SHA-256 앱 DLL | `2ca065d1c8a893e0126041837fe6abe7b09ba619d53645b4b51f732a139dabd7` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 | 실행 프로세스 **1개**(저장소 경로 번들) |
| LaunchServices | 같은 번들 ID 등록 배포 전·후 **3건**. 저장소 번들 외 2건은 이전부터 있던 다른 폴더의 것이며 건드리지 않았다 |
| 자동 실행 | 로그인 항목의 AI Burger Clock 유지(배포 전과 같음) |
| 실제 화면 | 2026-12-24 20:03 사용자가 정상으로 확인 |

### 수행하지 않은 검증 (2.23.5 배포)
배포 번들 자체의 native smoke(합본 사본에서 통과), 실제 설정 창·Keychain·계정 로그인 조작, 항목별 실조회 대조, 다음 로그인 때의 실제 자동 실행, 2.23.4로 되돌리기.

## 131. 2.23.6 배포 (main `d634918`)

2026-12-26. 사용자 승인("지금 양쪽 배포", 18:32 KST)에 따라 Mac 2.23.5 / build 59를 **2.23.6 / build 60**으로 교체했다. 2.23.5 뒤의 결함 수정과 검사 보강을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절, 111절 보관과 그 링크). 시각은 KST이며 실제 금액·계정 정보·사이트 주소는 기록하지 않았다.

### 포함된 변경
| PR | 범위 | 내용 |
|---|---|---|
| #376 | 공통 | 늦게 읽은 xAI 추적 기록이 최신 상태를 덮어쓰지 않게 하고, 로그인 회복 직후의 첫 크레딧 조회가 막히지 않게 함 |
| #379 | 공통 | xAI 늦은 복원 추가 수정. 빌드 차단 훅과 테스트 등록 검사도 수정 |
| #381 | Mac | 앱 종료가 진행 중인 Gemini 로그아웃을 기다림 |
| #383 | 공통·Mac | 삭제와 표시 파일 저장이 함께 실패했을 때 옛 값이 복원되는 문제, 조회 횟수 저장 실패가 가려지는 문제, OpenAI 만료일의 시간대(KST) 수정 |
| #384 | Mac | OpenAI 원격 읽기: 지우기로 한 옛 잔액의 복원 방지, 조회 횟수 저장 오류 유지 |
| #387 | 공통·Mac | 손상된 조회 횟수가 다음 날에도 조회를 막던 문제, 가려진 손상 안내, 초기화 전 Gemini 로그아웃의 삭제 실패를 수정. Mac의 크레딧 모니터는 담당 서비스의 횟수만 읽음 |
| #389 | 버전 | Windows `2.23.6`, Mac `2.23.6 / build 60` |

#377은 Windows 앱만, #378·#380·#382·#385·#388은 검사와 도구만 바꾸므로 Mac 번들 동작에는 영향이 없다.

### 배포 전 확인
- #387 HEAD `4218891`의 임시 사본에서 `Mac/build.sh --allow-xcode-mismatch` 경고 0 / 오류 0, Shared.Tests **293,163 PASS**. 이 옵션은 필요하지 않았는데 붙였다.
- 같은 사본의 Mac native smoke는 두 번 실행했다. 첫 번째는 "API credits: a second read within 60 s was not explained"로 **실패(종료 코드 1)** 했고, 단독으로 실행한 두 번째는 **PASS(종료 코드 0)**. 잔액 표시 직후 DB 저장이 끝나기 전에 다시 조회하면 "조회 중" 안내가 나오는 검사의 타이밍 문제로 판단했으나, 실패 순간의 문구는 확인하지 못했다. 같은 처리 순서는 #387 전의 main에도 있다.
- #387·#388을 병합한 main `22e0e86`은 Windows에서 빌드 경고 0 / 오류 0, `--self-test` 294,717건(SKIP 4건)과 Smoke 3회를 통과했다(Windows 채팅 보고). 이후 main의 변경은 버전 필드(#389)뿐이다.

### 저장소 경로 빌드와 실행 (2026-12-26 18:33~18:34)
`main` `d634918`(fast-forward, 작업 트리 깨끗함)에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.5 / 59 앱 1개 실행 중. 번들을 압축 파일로 백업하고 압축 검사를 통과. `--quit-running`의 종료 요청 뒤 정상 종료 확인 |
| 도구 | Xcode 27.3, `.NET SDK 10.0.405`. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). Shared.Tests **293,163 PASS**, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **2.23.6**, `CFBundleVersion` **60**, 실행 후 `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `9ec3f1dd3f5cbb8651eee4619c838ea566820d523c931848546d67a270642909` |
| SHA-256 앱 DLL | `fbe111311fd7f2fe4900b2ee9dcadedd82218dde0561cc6fab436c924ccd0d4d` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 | 실행 프로세스 **1개**(저장소 경로 번들) |
| LaunchServices | 같은 번들 ID 등록 배포 전·후 **3건**. 저장소 번들 외 2건은 이전부터 있던 다른 폴더의 것이며 건드리지 않았다 |
| 자동 실행 | 배포 뒤 로그인 항목에 AI Burger Clock 있음 |
| 실제 화면 | 사용자 확인: 정상(2026-12-26 18:50, 화면·한도 조회) |

### 수행하지 않은 검증 (2.23.6 배포)
배포 번들 자체의 native smoke(#387 사본에서 통과), 실제 계정 로그인·로그아웃과 Keychain 조작, 항목별 실조회 대조, 실제 알림 표시, 모바일 연동, 다음 로그인 때의 실제 자동 실행, 2.23.5로 되돌리기.

## 132. 2.23.7 배포 (main `f57e896`)

2026-12-29. 사용자 승인("병합하고 모두 배포", 06:51 KST)에 따라 Mac 2.23.6 / build 60을 **2.23.7 / build 61**로 교체했다. xAI 공식 사건의 `identified` 단계를 인식하지 못해 xAI 카드가 CHECK로 남던 문제의 수정(#392)을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절, 112절 보관과 그 링크). 시각은 KST이며 실제 금액·계정 정보·사이트 주소는 기록하지 않았다.

### 포함된 변경
| PR | 범위 | 내용 |
|---|---|---|
| #392 | 공통 | xAI JSON 사건과 갱신 이력의 `identified` 단계를 허용. 이전에는 해결된 사건이라도 이력에 이 단계가 있으면 응답 형식 이상으로 처리 |
| #393 | 버전 | Windows `2.23.7`, Mac `2.23.7 / build 61` |

### 배포 전 확인
- #392 HEAD `e39e537`의 임시 사본에서 `bash Mac/build.sh` 종료 코드 0, 경고 0 / 오류 0, Shared.Tests **293,169 PASS**.
- 같은 사본의 Mac native smoke 1회 **PASS(종료 코드 0, SKIP 없음)**. 처음에는 한 디스플레이에 전체 화면 앱이 있어 실행하지 않았고, 해제된 뒤 실행했다. 사본은 등록을 해제하고 지웠다.
- `e39e537`과 배포한 main의 차이는 두 프로젝트의 버전 필드뿐이다.

### 저장소 경로 빌드와 실행 (2026-12-29 06:55)
`main` `f57e896`(fast-forward, 작업 트리 깨끗함)에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.6 / 60 앱 1개 실행 중. 번들을 압축 파일로 백업하고 압축 검사를 통과. `--quit-running`의 종료 요청 뒤 정상 종료 확인 |
| 도구 | Xcode 27.3. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). Shared.Tests **293,169 PASS**, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **2.23.7**, `CFBundleVersion` **61**, `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `d1e155ac1fa4a594945be7746f8e821c30ca538fa4f06411c0deebf58eac576f` |
| SHA-256 앱 DLL | `9d5cda23f003cfd11dc609c39b597affb37a2ac0dee094854c214bd08c244f06` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 | 실행 프로세스 **1개**(저장소 경로 번들) |
| LaunchServices | 같은 번들 ID 등록 배포 전·후 **3건**. 저장소 번들 외 2건은 이전부터 있던 다른 폴더의 것이며 건드리지 않았다 |
| 자동 실행 | 배포 뒤 로그인 항목에 AI Burger Clock 있음 |
| 실제 화면 | 사용자 확인: 정상(2026-12-29 07:09, xAI 카드) |

### xAI 상태 확인 (앱 DB, 읽기 전용)
| 시점 | OfficialStatus | 사유 |
|---|---|---|
| 배포 전(2.23.6, 06:47 조회) | `Unknown` | xAI incidents 응답 형식 이상 |
| 배포 뒤(2.23.7, 06:55 조회) | `Operational` | 정상 · 진행 중 장애 없음(공식 사건 피드 기준) |

06:50에 xAI 공개 상태 페이지의 호환 API를 한 번 조회했을 때 사건 50건은 모두 `resolved`였고, 갱신 이력에 `identified`가 1건 있었다(12-29 04:05에 해결된 사건). 앱이 읽는 `data.x.ai`의 JSON은 직접 열어 보지 않았다.

### 수행하지 않은 검증 (2.23.7 배포)
배포 번들 자체의 native smoke(#392 사본에서 통과), xAI 카드 외의 화면, 진행 중인 `identified` 사건의 실제 표시, 실제 계정 로그인·로그아웃, 실제 알림 표시, 다음 로그인 때의 실제 자동 실행, 2.23.6으로 되돌리기.

## 133. 2.23.8 배포 (main `c725de4`)

2026-12-29. 사용자 승인("병합+모바일+앱 배포", 17:38 KST)에 따라 Mac 2.23.7 / build 61을 **2.23.8 / build 62**로 교체했다. 이슈 #396, #398~#402의 수정(#403, #404)을 싣는다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절, 113절 보관과 그 링크). 시각은 KST이며 실제 한도 값·조회 횟수·계정 정보·사이트 주소는 기록하지 않았다.

### 포함된 변경
| PR | 범위 | 내용 |
|---|---|---|
| #404 | 공통 + Mac 검사 | 조회 횟수 누락을 손상으로 처리(#396), 날짜가 하루 뒤로 가도 횟수 유지(#398), 겹칠 수 있는 Claude 주간 한도 ID만 해시 사용(#399), 취소된 한도 캐시 삭제의 의사 유지(#400), xAI 미해결 목록을 줄일 때 부재 시각 보존(#401), Mac 크레딧 검사의 쿨다운 대기(#402) |
| #403 | Windows 검사 | #402·#400의 Windows 검사. Mac 앱에는 영향 없음 |
| #405 | 버전 | Windows `2.23.8`, Mac `2.23.8 / build 62` |

### 배포 전 확인
- #404 HEAD `5a59190`과 같은 내용의 임시 사본에서 `bash Mac/build.sh` 종료 코드 0, 경고 0 / 오류 0, Shared.Tests **293,301 PASS**.
- 같은 사본의 Mac native smoke 1회 **PASS(종료 코드 0, SKIP 없음)**. 전체 화면 앱이 없는 상태에서 실행했고, 사본은 등록을 해제하고 지웠다.
- 배포한 main은 #403·#404 병합 뒤의 main과 두 프로젝트의 버전 필드만 다르다.

### 저장소 경로 빌드와 실행 (2026-12-29 17:42)
`main` `c725de4`(fast-forward, 작업 트리 깨끗함)에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.7 / 61 앱 1개 실행 중. 번들과 데이터 폴더를 저장소 밖에 백업하고, 번들 사본의 파일별 해시 일치와 DB `quick_check` 정상을 확인 |
| 도구 | Xcode 27.3. `--allow-xcode-mismatch` 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). Shared.Tests **293,301 PASS**, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **2.23.8**, `CFBundleVersion` **62**, `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `05c3f1b52fce981281742db16ce2dfb11cb5ff828d6924f490120a9abc2335a4` |
| SHA-256 앱 DLL | `5c22827654708deead9e4381846c1e5aa08449c7456f4c8f6bacef207a515732` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 | 실행 프로세스 **1개**(저장소 경로 번들) |
| LaunchServices | 같은 번들 ID 등록 배포 전·후 **3건**. 저장소 번들 외 2건은 이전부터 있던 다른 폴더의 것이며 건드리지 않았다 |
| 자동 실행 | 배포 뒤 로그인 항목에 AI Burger Clock 있음 |
| 실제 화면 | 사용자 확인 전 |

### 재시작 뒤 데이터 확인 (앱 DB, 읽기 전용)
- Codex·Claude·Gemini 웹·Antigravity·xAI 한도의 마지막 성공 시각이 모두 재시작 뒤로 갱신됐다.
- OpenAI·Claude·Google AI·xAI 공식 상태가 재시작 직후 다시 조회됐고 모두 `Operational`이었다.
- API 크레딧의 오늘 조회 횟수 기록 3건(Claude·Google AI·OpenAI)은 배포 전과 같았다.

### 알려진 한계
- 시계가 하루 되돌아간 상태에서 하루 조회 한도를 다 쓰면 안내는 "자정 이후"라고 하지만 실제로는 그다음 자정에 풀린다. 횟수를 이어 쓰는 기준(#398)에 따른 것으로, 제한 자체는 의도대로 동작한다.

### 수행하지 않은 검증 (2.23.8 배포)
배포 번들 자체의 native smoke(#404 사본에서 통과), 팝오버의 실제 화면, 실제 시계 변경, 실제 계정 로그인·로그아웃, 실제 알림 표시, #402 Mac 검사의 수정 전 실패, 다음 로그인 때의 실제 자동 실행, 2.23.7로 되돌리기.

## 134. 화면이 꺼진 동안의 Claude 크레딧 조회

2026-12-31. Mac에서 Claude API 크레딧만 갱신되지 않고 이전 값이 남는 증상을 조사하고, `Mac/`만 고쳤다. 버전 변경과 배포는 하지 않았다. 실제 잔액·계정 정보는 기록하지 않았다.

### 원인 (운영 앱 2.23.8의 macOS 통합 로그와 `pmset -g log`, 읽기 전용)
2026-12-30 07:32부터 12-31 02:43까지 남아 있던 로그를 화면 켜짐·꺼짐 시각과 대조했다.

| 조회 창 | Claude | Google AI |
|---|---|---|
| 화면이 켜져 있어 창이 '보임' | 성공으로 확인된 조회는 모두 이 상태. 약 2~3초 | 약 4초 |
| 조회 내내 화면이 꺼져 '가려짐' | 8회 모두 14~17초에 종료 | 약 4초에 종료(보일 때와 같음) |

- 02:32에는 두 창이 모두 끝까지 가려져 있었고, Google AI는 DB의 마지막 성공 시각이 02:32:03으로 남았다. Claude는 남지 않았다.
- Claude는 불러오기가 끝난 뒤 약 12초에 종료했다. "결제 주소에 있지만 값을 읽지 못하면 12초 뒤 종료"와 맞고, 다른 주소로 이동(5초)이나 불러오기 지연(30초)과는 맞지 않는다. 실패 종류는 기록에 남지 않으므로 시간과 코드로 추론한 것이다.
- 12-30 09:32에는 9.5초 동안 가려져 있다가 창이 '보임'으로 바뀌고 0.6초 뒤 끝났다. 가려진 페이지에서는 Claude 콘솔이 잔액을 그리지 않는 것으로 추정한다.
- 실패하면 이전 값을 유지하고 다음 매시 32분까지 다시 읽지 않아, 화면을 켠 뒤에도 최대 1시간 이전 값이 보였다. 실패한 조회도 하루 횟수에 들어갔다.
- OpenAI는 Mac에서 웹 페이지를 열지 않으므로 해당하지 않는다. 읽기 코드는 2.23.7과 같다.

### 변경
- `MacVisibleReads`: 공통 `ApiCreditMonitor`가 이미 받는 대기 함수(`waitForWake`)로 Claude에만 연결했다. 공통 원본은 바꾸지 않았다. 자동 조회 시각에 화면이 꺼졌거나 잠겨 있으면 조회를 시작하지 않아 횟수도 쓰지 않는다. 여러 시각을 넘겨도 다시 보일 때 한 번만 읽는다.
- 조회 중 화면이 꺼져 실패했으면 다시 보일 때 한 번 더 읽는다(60초 대기를 지킴). 그 재시도까지 끊기면 다음 32분을 기다린다. 화면이 켜진 상태의 실패는 전과 같이 다음 32분에 읽는다.
- 화면 상태는 알림을 구독하지 않고, 미룬 조회가 있을 때만 5초마다 본다. 연속 두 번 보여야 읽으므로 켠 뒤 5~10초쯤 걸린다. 켜짐·잠금 해제 알림의 중복·순서·구독 해제가 필요 없다.
- 로그인 필요·끄기·로그아웃·하루 30회·60초 규칙과 `지금 조회`, Google AI의 동작은 그대로다.
- 화면 상태(`MacScreenState`)는 켜진 디스플레이가 하나라도 있고, 이 사용자의 세션이 화면에 나와 있으며 잠기지 않았을 때 '보임'이다. 잠금 여부는 `CGSessionCopyCurrentDictionary`의 `CGSSessionScreenIsLocked`로 읽는다. 이 키는 Apple 문서에 없으며, 없으면 잠기지 않은 것으로 본다.

### 확인
- 합성 검사 `MacVisibleReadsSmoke`(가짜 화면·페이지·시계로 공통 모니터를 구동): 보일 때 그대로, 미룸과 1회, 여러 시각을 넘긴 1회, 잠깐 켜짐, 조회 중 꺼짐, 재시도 중 꺼짐, 60초, 로그인 필요, 하루 한도, 끄기, 수동 조회. 앱 없이 실행해 통과했고, 규칙을 하나씩 뺀 변형 6개는 모두 실패했다.
- 임시 사본에서 `bash Mac/build.sh` 종료 코드 0, 경고 0 / 오류 0, Shared.Tests **293,301 PASS**. native smoke 1회 **PASS(종료 코드 0)**. 사본은 등록을 해제하고 지웠다.

### 수행하지 않은 검증
실제로 화면을 끄거나 잠근 상태의 미룸과 재조회, 잠금 없이 화면 보호기만 켜진 경우, 덮개를 닫은 경우, 빠른 사용자 전환.

## 135. 2.23.9 배포 (main `63e33f1`)

2026-12-31. 사용자 승인("병합하고 Mac 배포" 03:05, "지금 병합하고 배포" 03:19 KST)에 따라 Mac 2.23.8 / build 62를 **2.23.9 / build 63**으로 교체했다. [134절](#134-화면이-꺼진-동안의-claude-크레딧-조회)의 수정(#409)을 싣는다. GitHub 검사가 15분째 시작되지 않아, 두 번째 승인대로 그 결과 없이 병합했다. 이 PR은 문서만 바꾼다. 시각은 KST이며 실제 잔액·한도 값·계정 정보는 기록하지 않았다.

### 포함된 변경
| PR | 범위 | 내용 |
|---|---|---|
| #409 | Mac | 화면이 꺼졌거나 잠긴 동안 Claude 크레딧 자동 조회를 미루고 다시 보이면 한 번 조회 |
| #410 | 버전 | Mac `2.23.9 / build 63` |

배포한 main은 #409 HEAD `2d31035`와 `Mac/AiBurgerClock.Mac.csproj`의 버전 네 필드만 다르다. #409의 빌드·합성 검사·native smoke 결과는 134절에 있다.

### 저장소 경로 빌드와 실행 (2026-12-31 03:20)
| 항목 | 결과 |
|---|---|
| 시작 전 | 2.23.8 / 62 앱 1개 실행 중. 번들과 데이터 폴더를 저장소 밖에 백업하고, 번들 사본의 파일별 해시 일치와 DB `quick_check` 정상을 확인 |
| 빌드 | `bash Mac/build.sh --quit-running` (종료 코드 0). 정상 종료 확인 뒤 빌드. Shared.Tests **293,301 PASS**, 경고 0 / 오류 0 |
| 번들 | `CFBundleShortVersionString` **2.23.9**, `CFBundleVersion` **63**, `codesign --verify --deep --strict` 통과 |
| SHA-256 실행 파일 | `af597869bea849a528ed7c318248dca261e5a733bfe5b05802e385865bd3b286` |
| SHA-256 앱 DLL | `308b08abd0572db8320cc644d42216f8e794f5a4eee67cbab58f1c2307002ef3` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| 프로세스 | 03:21:06 시작, 실행 프로세스 **1개**(저장소 경로 번들) |
| LaunchServices | 같은 번들 ID 등록 배포 전·후 **3건** |
| 자동 실행 | 배포 뒤 로그인 항목에 AI Burger Clock 있음 |
| 실제 화면 | 사용자 확인 전 |

### 재시작 뒤 데이터 확인 (앱 DB, 읽기 전용)
- 재시작 직후 세 API 크레딧의 마지막 성공 시각·오늘 조회 횟수와 설정 파일 해시가 배포 전과 같았다.
- Codex·Claude·Gemini 웹·Antigravity·xAI 한도가 03:21에 새로 조회됐다. 공식 상태도 다시 조회됐고, xAI만 `PartialOutage`, 나머지는 `Operational`이었다.

### 배포 뒤 첫 자동 조회 (03:32, 화면 켜짐)
- 두 화면이 켜져 있고 잠기지 않은 상태였다. Claude와 Google AI의 조회 창이 모두 바로 '보임'으로 바뀌었고, 둘 다 약 3.6초에 끝나 마지막 성공 시각이 03:32:03으로 갱신됐다. 화면이 켜져 있을 때의 매시 조회가 그대로임을 확인했다.
- 세 크레딧의 횟수는 배포 전보다 2씩 늘었다. 03:32 자동 조회 1회와, 메뉴를 조작한 03:23의 조회 1회로 본다. Claude와 Google AI는 통합 로그에서 조회 창이 열린 시각과 맞고, 웹 창을 쓰지 않는 OpenAI는 횟수만으로 추정했다.

### 화면이 꺼지고 잠긴 동안의 관측 (06:33~08:03, 읽기 전용)
평소 사용 중에 생긴 시간대를 통합 로그·`pmset -g log`·앱 DB로 확인했다. 화면을 일부러 끄거나 수동 조회를 하지 않았다.

| 시각 | 화면 | 조회 창 |
|---|---|---|
| 06:33:47 | 꺼짐과 동시에 잠김 | |
| 07:32:00 | 꺼짐·잠김 | 1개만 열림. 끝까지 '가려짐'이고 3.6초에 종료(Google AI). Claude 창은 열리지 않음 |
| 08:03:00 | 켜짐, 아직 잠김 | 열리지 않음 |
| 08:03:25 | 잠금 해제 | |
| 08:03:30 | 켜짐·잠금 해제 | 1개 열림. '보임'이고 2.1초에 종료(Claude). 이 시간대에 메뉴 조작 기록 없음 |
| 08:32:00 | 켜짐 | Claude·Google AI 모두 평소대로 조회 |

- 미룬 조회는 잠금 해제 약 5.6초 뒤 한 번만 있었고, 켜졌지만 잠겨 있던 25초 동안에는 시작하지 않았다.
- 03:33부터 10:41까지 Claude와 Google AI의 횟수가 똑같이 7회 늘었다. Claude는 매시 32분 6회와 08:03의 1회, Google AI는 매시 32분 7회로 로그와 맞는다. 07:32에 Claude 횟수를 쓰지 않았다.
- 창의 구분은 소요 시간과 횟수로 했다(로그에 주소가 드러나지 않음). 08:03의 성공 시각은 이후 조회가 덮어써 DB에 남아 있지 않으며, 실패라면 12초 넘게 걸리므로 2.1초 종료를 성공으로 본다.

### 수행하지 않은 검증 (2.23.9 배포)
조회 도중 화면이 꺼졌을 때의 재시도, 매시 32분을 두 번 이상 넘긴 경우, 잠금 없이 화면만 꺼진 경우, 배포 번들 자체의 native smoke(#409 사본에서 통과), 팝오버의 실제 화면, 다음 로그인 때의 실제 자동 실행, 2.23.8로 되돌리기.

## 136. 상세 팁의 창이 메모리에 쌓이는 문제

2026-12-31. 카드에 커서를 올리면 뜨는 상세 팁(`MacDetailTip`)의 창 처리만 바꾼다. 공통 원본과 표시 내용·위치·시간은 그대로다. 버전은 바꾸지 않는다.

### 원인
팁을 띄울 때마다 새 창(`TipPanel`)을 만들고, 닫을 때는 `Close`만 했다. 닫힌 창의 화면용 메모리(약 1MB)는 .NET이 그 객체를 수거할 때까지 남는다. 앱의 .NET 할당은 적어 수거가 드물기 때문에, 팁을 자주 띄우면 그만큼 쌓인다.

### 변경
- 창을 하나만 만들어 계속 다시 쓴다. 내용 뷰와 크기, 마우스를 받을지 여부는 팁마다 바꾼다.
- 창을 바로 `Dispose`하는 방법도 사본에서 효과가 같았지만 쓰지 않았다. 팁은 자기 링크의 클릭 처리나 이벤트 모니터 안에서도 닫히므로, 해제한 객체를 AppKit이 다시 부를 여지를 남기지 않기 위해서다.
- `MacDetailTipSmoke`에 회귀 검사를 더했다. 카드 넷의 팁을 서로 바꿔 띄우고 닫기를 10회 반복한 뒤, 앱이 가진 팁 창이 1개인지 본다. 메모리 크기는 기준으로 쓰지 않는다.

### 측정과 확인 (임시 사본, 다른 번들 ID, 격리 HOME, 합성 데이터)
| 항목 | 수정 전 | 수정 후 |
|---|---|---|
| 새 회귀 검사 | 실패(팁 창 **40개** 남음) | 통과(**1개**) |
| 카드·한도 상자 9개의 팁을 20회 돌린 뒤(팝오버 닫음) 푸트프린트 | 337MB | 192MB |
| 같은 때의 CoreAnimation 메모리 | 142MB | 5.4MB |
| 실행 중 최고 푸트프린트 | 342MB | 282MB |

- 팁이 떠 있는 동안 오른쪽 클릭, 키 입력, 팝오버 닫기, 연달아 바꿔 띄우기와 두 번 닫기를 40회 섞고 중간에 GC를 돌렸다. 충돌이나 남은 팁은 없었고 창은 1개였다.
- 팝오버가 닫히는 애니메이션 도중에는 팁이 뜨지 않는다. 수정 전 코드도 같다.
- `Mac/build.sh` 통과(경고 0 / 오류 0), Shared.Tests **293,301 PASS**.

### 추정으로 남는 것
운영 앱(2.23.9)의 242MB와 최고 419MB에 팁이 얼마나 들어 있는지는 직접 재지 않았다. 팁이 쌓인 사본과 모양이 비슷하다는 추정이다.

### 수행하지 않은 검증
팁 안의 링크를 실제 마우스로 누르기, 운영 앱에서의 장시간 메모리. native smoke 전체는 137절의 변경과 합친 상태에서 실행한다.

## 137. 쓰지 않는 .NET 코드를 bundle에서 제거

2026-12-31. `TrimMode`를 `copy`에서 `full`로 바꾼다. 바뀌는 파일은 `Mac/AiBurgerClock.Mac.csproj` 한 줄(과 주석)과 문서다. 소스 코드와 버전은 바꾸지 않는다. 2026-10-15에 후보로만 적었던 M1(BACKLOG)을 현재 코드에서 다시 쟀다.

### 측정 (임시 사본, 다른 번들 ID, 격리 HOME, CLI 조회 없음, 136절 수정 전 코드)
| 항목 | `copy` | `full` |
|---|---|---|
| bundle 크기 / 파일 수 | 126MB / 200개 | 27MB / 72개 |
| 클린 빌드 | 17.6~23.4초 | 약 11.7초 |
| 푸트프린트, 시작 20초 | 180MB | 72~73MB |
| 1분 | 128MB(DB를 넣은 1회는 152MB) | 62~63MB |
| 5분 | 128MB | 64MB |
| 팝오버 8회 뒤 | 160MB | 105MB |
| 이어서 통계 창 6회 뒤 | 165MB | 110MB |
| 이어서 숨은 웹 조회 8회 뒤 | 167MB | 112MB |
| 애니메이션·팁·새로 고침까지 섞은 뒤 | 189MB | 122MB |
| 준비까지 걸린 시간 | 0.74~0.77초(첫 실행 1.25초) | 0.46~0.88초 |

136절 수정을 넣은 코드로 팁을 약 180번 띄우고 닫은 뒤에는 `copy` 192MB, `full` 124MB였다.

### 확인
- 빌드: `dotnet build Mac/AiBurgerClock.Mac.csproj -c Release -warnaserror`에서 `full`은 경고 0. `partial`은 `Microsoft.Data.Sqlite`의 IL2104 1건으로 실패해 쓰지 않는다.
- 이름으로만 불리는 형식: Mac 앱에 들어가는 `JsonSerializer` 호출은 모두 소스 생성 컨텍스트를 쓴다. `Activator`·`Type.GetType`·`GetMethod`·`MakeGeneric` 사용은 검색되지 않았다. AppKit·WebKit 하위 클래스 15개의 이름이 `full` DLL에 남아 있다(메서드 단위로는 대조하지 않음). 추가 보존 설정은 넣지 않았다.
- `full` bundle에서 직접 확인: 운영 DB의 백업 사본으로 한도·크레딧·횟수를 읽고 다시 쓴 결과가 `copy`와 같음, 공식 상태 4곳 수신, 로그인 항목·알림 권한 상태 읽기, 없는 키체인 항목 읽기. native smoke 1회 종료 코드 0(136절 수정 전 코드).
- 공통 검사 293,301건은 앱 어셈블리를 보존한 별도 검사 빌드로 통과했다. 앱 자체 코드가 빠지는 문제는 이 검사로 잡히지 않는다.

### 배포 뒤 확인할 것
로그인된 CLI의 한도 조회, 로그인된 Claude·Google 크레딧 조회와 로그인 창, AI Studio·Gemini 웹 조회, 원격 OpenAI 크레딧, 알림 표시, 키체인 쓰기, 자동 실행 등록, 장시간 메모리.
