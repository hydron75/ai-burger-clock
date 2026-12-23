# macOS preview — 소스 준비와 검증 기록 (109절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 109절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-24, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md), 101~103절은 [MACOS_PORT_101-103.md](MACOS_PORT_101-103.md), 104~108절은 [MACOS_PORT_104-108.md](MACOS_PORT_104-108.md)에 있습니다.

## 109. 0.14.0 정리 (Antigravity 공식 CLI 조회)

2026-12-01. Mac 0.13.2 / build 43 → **0.14.0 / build 44**. Antigravity 사용량을 공식 `agy` CLI로 읽는 변경(공통 PR #229, Mac 호스트 PR #230)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.14.0, `AssemblyVersion` 0.14.0.0, `FileVersion` 0.14.0.0, `ApplicationVersion` 44(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #229 병합) | `82cbddfee9726245ac2ef21ed6194ae794103f52`(파일 트리 `2bb275bfe1a7711fe7082f0146153b0ce6b5a1c3`, #229 최종 HEAD `1273e48785a2db7aa135b3659d3bdfa3e7e0eb68`와 같음) |
| PR #230 병합(#229 브랜치로) | `1ec87fcec84969af68c8f85b5a7945d879fb0535`(파일 트리는 #230 HEAD `9a416ea09544ece7cd5777d6a619743e86373874`와 같음) |
| 버전 변경 커밋(앱 소스) | `547f6a956455719601266e9660332df533b5c5c6`(브랜치 `claude/mac-0-14-0`, `1273e48`과의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드 4개뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.13.2 배포 소스 `9a78678` 대비)
- Antigravity 박스는 설정 없이 항상 켜지고 `agy /usage`로 30분마다 읽는다. 웹 리더·투명 창·`Antigravity 사용량 조회` 메뉴는 없다. Gemini 앱 웹 조회는 그대로다(108절).
- 리셋 시각은 정확한 값이고 `약`이 붙지 않는다. 행 ID `antigravity-web:five-hour`·`antigravity-web:weekly`는 그대로다.
- 저장된 `antigravity=` 선택값과 이전 웹 조회 저장 값은 지우지 않고 쓰지 않는다. 새 값은 별도 항목에 저장한다.
- 같은 구간의 Windows 2.14.2 버전·문서 변경은 Mac 번들의 동작을 바꾸지 않는다.

### 합친 HEAD 확인 (2026-12-01, `1273e48`, 임시 worktree)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음(클린 빌드) | Shared.Tests **291,814건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` | 종료 코드 0, PASS, SKIP 0 |

### 격리 시험 빌드의 실제 `agy` 실행 (2026-12-01)
임시 사본을 그대로 띄우면 운영 앱과 데이터 폴더·`instance.lock`·번들 ID를 함께 써서 동시에 실행할 수 없다. 사용자의 선택에 따라 `1273e48`의 임시 worktree에서만 번들 ID(`com.hydron75.aiburgerclock.p5test`)와 데이터 폴더(`AIBurgerClock-P5Test`)를 바꾼 시험 빌드를 만들었다(커밋하지 않음, Shared.Tests 291,814건 PASS, 경고 0 / 오류 0). 터미널 환경을 넘기지 않는 `open`으로 실행해 앱의 PATH가 `/usr/bin:/bin:/usr/sbin:/sbin`뿐인 상태였다. 데이터 폴더가 비어 있어 Gemini 앱 조회는 꺼진 상태였고, Codex·Claude·xAI CLI 조회도 함께 실행됐다. 계정 값은 기록하지 않았다.

| 확인 항목 | 결과 | 근거 |
|---|---|---|
| `agy` 찾기 | `~/.local/bin/agy`를 정해진 인자로 실행 | 프로세스 감시 |
| Refresh 뒤 Antigravity 두 행의 실제 값 | 정상 | 사용자 확인. 시험 DB에 두 행(공통 ID, 사용률·리셋 있음)이 있고 Refresh 직후 갱신 |
| 리셋의 `약` | 없음 | 사용자 확인. 저장된 값에 리셋 추정 정밀도 없음 |
| 투명 창 | 없음 | 시작 조회 동안 앱 소유 창 0개. 이후에는 팝오버와 폭 320pt 상세 팁만 보였고, 불투명하지 않은 순간은 여닫는 전환뿐. 사용자 확인 |
| `agy` 잔류 | 없음 | 시작 조회 약 5.5초, Refresh 약 5.7초 뒤 종료, 이후 `agy` 프로세스 0 |

- **미확인:** 시작 때 위 조회와 별도로 `agy` 프로세스 1개가 약 0.5초 실행됐다. 첫 감시는 부모 프로세스와 인자를 기록하지 않아 무엇인지 확인하지 못했고, 부모를 기록한 Refresh 때에는 나타나지 않았다.
- 끝난 뒤 시험 앱을 정상 종료하고 LaunchServices 등록을 해제(등록 수 1)했으며, 시험 데이터 폴더·설정 파일·임시 worktree를 지웠다. 운영 앱(0.13.2)은 같은 PID로 유지됐고 실행 파일·앱 DLL SHA-256 앞 16자리가 107절 값과 같았다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `547f6a9`)
Shared.Tests **291,814건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.14.0 / 44, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.13.2 앱은 건드리지 않았다(같은 PID, 실행 파일·앱 DLL SHA-256 앞 16자리가 107절 값과 같음). native smoke는 지시에 따라 생략했다. 마지막 native smoke는 위 `1273e48`의 실행이며, 그 커밋과 `547f6a9`의 Markdown 밖 차이는 Mac 버전 필드뿐이다.

### 수행하지 않은 검증 (0.14.0)
- 버전 변경 커밋의 native smoke와 실제 `agy` 실행.
- 배포본 그대로(원래 번들 ID·데이터 폴더)의 실행. 기존 `antigravity=` 선택값(smoke)과 이전 웹 조회 저장 값(Shared.Tests)이 보존되는 것은 합성 값으로만 확인했다.
- 30분 자동 재조회(시험 앱 실행 약 3분), 실제 CLI의 로그인 필요 출력, VoiceOver 실사용.
- 배포와 운영 앱 교체, 0.13.2로 되돌리기.
