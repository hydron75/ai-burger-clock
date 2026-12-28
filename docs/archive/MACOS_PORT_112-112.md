# macOS preview — 소스 준비와 검증 기록 (112절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 112절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-29, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md), 101~103절은 [MACOS_PORT_101-103.md](MACOS_PORT_101-103.md), 104~108절은 [MACOS_PORT_104-108.md](MACOS_PORT_104-108.md), 109절은 [MACOS_PORT_109-109.md](MACOS_PORT_109-109.md), 110절은 [MACOS_PORT_110-110.md](MACOS_PORT_110-110.md), 111절은 [MACOS_PORT_111-111.md](MACOS_PORT_111-111.md)에 있습니다.

## 112. 0.15.0 정리 (AI Studio 공식 상태, `agy` 자동 업데이트 끄기)

2026-12-01. Mac 0.14.0 / build 44 → **0.15.0 / build 45**. Google AI 카드의 AI Studio 공식 상태(공통 PR #236, Mac 호스트 PR #237)와 앱의 `agy` 조회에서 자동 업데이트를 끄는 변경(공통 PR #235)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 이 PR 병합 뒤에 진행한다.

### 버전 필드
`Version` 0.15.0, `AssemblyVersion` 0.15.0.0, `FileVersion` 0.15.0.0, `ApplicationVersion` 45(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #237 병합) | `54c9e9bfef989364571b374e5b327bb101758ab2`(파일 트리 `fcc3986b28fcd50670a65664cd42c048f64b84c5`, #237 HEAD `208f6a8f9e6731deb99e030315737f3b8eb7cd80`과 같음) |
| 버전 변경 커밋(앱 소스) | `04a7c91196a77671a07fc505f55a01d5f841ed71`(브랜치 `claude/mac-0-15-0`, `512495a`와의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드 4개뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.14.0 배포 소스 `ca53a26` 대비)
- Google AI 카드가 Workspace 상태와 AI Studio 공식 상태를 합쳐 판정한다. 앱 시작 때와 15분마다 공개 상태 페이지를 보이지 않는 WKWebView로 읽는다. 상세에 두 줄과 AI Studio 링크가 생긴다(111절).
- 앱이 실행하는 `agy` 조회에 `AGY_CLI_DISABLE_AUTO_UPDATE=true`를 지정한다(PR #235). 110절에서 본 `agy --bg-updater` 자식이 없어지는지는 배포 뒤에 확인한다.
- 같은 구간에서 Mac 번들에 컴파일되는 원본을 바꾼 것은 위 변경뿐이다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `04a7c91`)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,865건 PASS**, 경고 0 / 오류 0 |
| 번들 | 0.15.0 / 45, `codesign --verify --deep --strict` 통과 |
| native `--smoke-test`(1회) | 종료 코드 0, PASS, SKIP 0, 약 22초 |
| 도구 | Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |

- smoke 때 상태 항목이 있는 화면은 전체 화면의 다른 앱이 덮고 있어, 검사 코드의 화면 보호에 따라 팝오버와 통계 창은 다른 화면의 검사 전용 창 위치에 열렸다.
- 끝난 뒤 임시 사본의 LaunchServices 등록을 해제(등록 수 1)하고 worktree를 지웠다. 실행 중인 0.14.0 앱은 건드리지 않았다(같은 PID, 실행 파일·앱 DLL SHA-256 앞 16자리가 110절 값과 같음).

### 수행하지 않은 검증 (0.15.0)
버전 변경 커밋의 실제 실행과 실제 페이지 읽기, 111절의 미확인 항목, 배포와 운영 앱 교체, 0.14.0으로 되돌리기.
