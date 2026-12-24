# macOS preview — 소스 준비와 검증 기록 (110절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 110절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-24, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md), 101~103절은 [MACOS_PORT_101-103.md](MACOS_PORT_101-103.md), 104~108절은 [MACOS_PORT_104-108.md](MACOS_PORT_104-108.md), 109절은 [MACOS_PORT_109-109.md](MACOS_PORT_109-109.md)에 있습니다.

## 110. 0.14.0 배포 (main `ca53a26`)

2026-12-01. 메인 배포 지시에 따라 Claude Code가 Mac 0.13.2 / build 43을 **0.14.0 / build 44**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #232 병합) | `ca53a268a1a2c94bc2b0e3f0f0fdee891d3bdcc3`(파일 트리 `066f52a5fe928ccf912250d02e60a0e4ad0dfb7a`) |
| PR #232 HEAD | `6f663879a66665ba310cb0a877d4906058b5b06c` |
| PR #231 병합(Windows 2.15.0 버전) | `c65991501f4312ee3450a87fe054a4b5b7dfacdb` |

- Mac에서 마지막으로 native smoke를 통과한 것은 `1273e48785a2db7aa135b3659d3bdfa3e7e0eb68`의 실행이다(109절). 그 커밋과 `ca53a26`의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`와 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다.

### 이번 번들에 실리는 변경
109절의 "이번 번들에 실리는 변경"과 같다(Antigravity를 공식 `agy` CLI로 조회).

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-12-01)
main `ca53a26`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다. 시각은 KST다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.13.2 / 43 앱 실행 중(PID 40898). 실행 파일·앱 DLL의 SHA-256이 107절 기록과 같음. LaunchServices 등록 수 1. `agy` CLI 프로세스 0개(Antigravity 데스크톱 앱은 따로 실행 중이었고 건드리지 않음) |
| 빌드 | `bash Mac/build.sh --quit-running`(14:38:35~14:39:13). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,814 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.14.0**, `CFBundleVersion` **44**, `codesign --verify --deep --strict` 통과(실행 전, 실행 후, 15:19) |
| 실행 | `open`으로 실행(14:39:27). 프로세스 **1개**(PID 70975). 15:19에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `95dbfa7c9908e5a167724b36c492760fd1bf9636bfe950c22360090ecd5f976e` |
| SHA-256 앱 DLL | `c95181d8c6f6da0e1b2cb7fbf767a4dabd1394adffae2966a034eb9b88ee1233` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.13.2 번들의 사본은 따로 만들지 않았다.

### 이전 저장값이 남은 상태의 시작
운영 데이터는 읽기 전용으로 항목 이름과 SHA-256만 대조했다(값은 출력·기록하지 않음).

| 항목 | 배포 전 | 배포 뒤(14:40, 15:19) |
|---|---|---|
| `gemini-web.settings`의 `antigravity=` 줄 | 있음 | 파일과 그 줄의 SHA-256 같음(14:40), 파일 SHA-256 같음(15:19) |
| 이전 웹 조회 저장 값 `AccountQuota.v1.AntigravityWeb` | 있음 | 저장 값 SHA-256 같음 |
| 새 저장 값 `AccountQuota.v1.Antigravity` | 없음 | 생성. 행 ID `antigravity-web:five-hour`·`antigravity-web:weekly` |

시작은 정상이었다. 첫 Antigravity 조회가 14:39:34에 성공했고, 같은 시작의 Codex·Claude·xAI 조회도 진단 로그에 성공으로 남았다.

### `agy` 프로세스 관찰
`open` 전에 시작한 관찰 스크립트가 `ps`를 짧은 간격(대기 0.05~0.15초)으로 읽어 PID·부모·인자·작업 폴더를 기록했다(14:39:23~15:19:24). 인자의 토큰류는 가리도록 했고, `agy` 인자에는 가릴 값이 없었다. 아래는 앱에서 이어진 프로세스만 적었다(그 밖의 일치는 Claude Code의 확인 명령 셸이었다). 시간은 감시에 보인 길이다.

| 조회 | 시작 | 앱의 자식 `agy -p /usage --output-format json --print-timeout 20s` | 그 자식 `agy --bg-updater …` |
|---|---|---|---|
| 1 (앱 시작) | 14:39:28 | PID 70995, 약 5.6초 | PID 71015, 약 0.4초 |
| 2 (수동 Refresh) | 14:46:45 | PID 74616, 약 5.7초 | 관찰 안 됨 |
| 3 (자동 재조회) | 15:16:50 | PID 85457, 약 5.9초 | PID 85461, 약 0.2초 |

- **정체:** 짧게 나타나는 프로세스는 `~/.local/bin/agy --bg-updater --app_data_dir=antigravity-cli --gemini_dir=.gemini`다. 부모는 앱이 띄운 `agy -p /usage …`이고 그 부모는 앱(PID 70975)이다. 작업 폴더는 앱의 `~/Library/Application Support/AIBurgerClock/quota-cli`다. 인자에 계정 값·토큰은 없다. 부모가 `agy -p` 프로세스이고 앱 코드에는 이 인자가 없으므로, 앱이 아니라 `agy` CLI가 띄운 것이다.
- 109절에서 확인하지 못한 약 0.5초 프로세스도 이것으로 판단한다. 당시에는 부모와 인자를 기록하지 않았으므로 직접 대조한 것은 아니다.
- 이름으로는 CLI의 백그라운드 업데이터다. 실제로 무엇을 하는지는 확인하지 않았다. 관찰 동안 `~/.local/bin/agy`의 크기와 수정 시각은 바뀌지 않았다.
- 세 번 중 두 번 나타났다. 나타나는 조건은 확인하지 않았다.
- 앱은 Claude CLI에는 `DISABLE_AUTOUPDATER`, `grok`에는 `--no-auto-update`를 주지만 `agy`에는 업데이트 관련 옵션을 주지 않는다(`AccountQuotaClient.CreateStartInfo`). `agy`에서 끄는 방법이 있는지는 확인하지 않았다.

### 잔류와 30분 자동 재조회
- 세 번의 조회 모두 `agy` 프로세스가 끝났고, 15:19의 확인에서 `agy` CLI 프로세스는 **0개**였다.
- 14:46:45의 조회에서는 Codex·Claude·`grok`이 같은 순간에 시작했고 `claude auth status`가 함께 실행됐다. 예약 시각 밖에서 Antigravity를 읽는 앱 코드 경로는 수동 Refresh(버튼·메뉴)뿐이고 절전 복귀·네트워크 복구는 읽지 않으므로 수동 Refresh로 판단한다. Claude Code가 누른 것은 아니며 누른 동작을 직접 확인하지는 않았다.
- 15:16:50.920의 조회는 앞 조회의 `agy`가 끝난 14:46:50.912에서 **30분 0.008초** 뒤에 시작했고, 15:16:56에 성공해 저장 값이 갱신됐다. 이때 Codex·Claude 조회는 함께 시작하지 않았다. **30분 자동 재조회를 확인했다.** 수동 Refresh로 예약이 다시 잡혔으므로 첫 조회의 30분 뒤(15:09)에는 조회가 없었다.

### 사용자 확인 항목 (팝오버의 실제 화면)
근거는 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| Antigravity 박스의 행 | 5시간·주간 두 행 | 기대와 같음(사용자 확인, 2026-12-01) |
| 리셋 문구 | `약` 없음 | 기대와 같음(사용자 확인, 2026-12-01) |

### 수행하지 않은 검증 (0.14.0 배포)
배포 번들의 native smoke, 창 목록 확인(투명 창), 값의 직접 대조, `agy` 업데이터가 실행 파일을 바꾸는 경우·나타나는 조건·끄는 방법, 두 번째 이후의 자동 재조회, 실제 CLI의 로그인 필요 출력·로그아웃·만료 상태, 절전 복귀·네트워크 복구 뒤 동작, VoiceOver 실사용, 재부팅 뒤 로그인 자동 실행, 0.13.2로 되돌리기.
