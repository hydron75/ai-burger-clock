# macOS preview — 소스 준비와 검증 기록 (111절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 111절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-26, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md), 101~103절은 [MACOS_PORT_101-103.md](MACOS_PORT_101-103.md), 104~108절은 [MACOS_PORT_104-108.md](MACOS_PORT_104-108.md), 109절은 [MACOS_PORT_109-109.md](MACOS_PORT_109-109.md), 110절은 [MACOS_PORT_110-110.md](MACOS_PORT_110-110.md)에 있습니다.

## 111. Google AI 카드의 AI Studio 공식 상태(PR #236)의 Mac 호스트

2026-12-01. 공통 원본의 `AiStudioStatusPage`(읽기 스크립트·판정·합치기)와 `StatusMonitor`(15분 주기·60초 한도)는 PR #236으로 main에 있다. Mac은 `IAiStudioStatusReader`를 구현해 넘기고 상세 팁에 AI Studio 링크를 붙인다. 버전은 바꾸지 않고 배포하지 않는다. 공통 원본과 Windows 파일은 바꾸지 않는다.

| 항목 | 값 |
|---|---|
| 기준 main(PR #236 병합) | `1291e983c1e0a00a31110c5bf275330b6dcad5d0` |
| 앱 소스 커밋 | `512495ad9917e58e13567b7cc88a471e44985cfb`(브랜치 `claude/mac-ai-studio-status-p6`. 뒤의 커밋은 문서만 바꿈) |

### 바뀐 파일
| 파일 | 내용 |
|---|---|
| `Mac/MacAiStudioStatusReader.cs`(신규) | 조회마다 비영속 데이터 저장소의 WKWebView(1000×800) 하나. 화면에 올리지 않는 창, 새 창·미디어 권한 거부, 자동 재생 차단. 고정 URL만 허용(프레임 포함), `Accept-Language: en-US`, 300ms 간격 읽기, 취소 즉시 중단, 결과를 돌려주기 전에 해제 |
| `Mac/MacApplication.cs` | `StatusMonitor`에 `aiStudioReader` 전달, 종료 때 진행 중 조회의 해제를 최대 5초 대기, 링크가 부르는 `OpenAiStudioPage`, smoke 연결 |
| `Mac/MacDetailTip.cs` | 상세 팁의 링크 한 개(본문의 같은 주소 줄은 생략). 링크가 있거나 스크롤하는 팁만 마우스를 받음. 링크 팁은 카드 가장자리에 붙여 엶 |
| `Mac/MacStatusPanel.cs` | AI Studio를 보여 주는 동안 Google AI 카드의 팁에만 링크. 카드 클릭은 그대로 Workspace 페이지 |
| `Mac/Program.cs` | `--check-ai-studio`: 상태 항목·창·DB·`instance.lock` 없이 실제 페이지 1회 읽기 |
| `Mac/MacAiStudioSmoke.cs`(신규), `Mac/MacQuotaLayoutKeySmoke.cs` | native smoke(합성 페이지·합성 판정)와 `--check-ai-studio` 본문, 패널 생성 인수 |

- 읽지 않는 것: 쿠키·토큰·키·저장소 값, 내부 RPC. Referer는 지정하지 않고 Google 로그인과 Gemini 웹 프로필(`MacGeminiWebKit.DataStoreId`)을 쓰지 않는다.
- Windows와 다른 점: Windows는 InPrivate WebView2의 언어 설정, Mac은 비영속 저장소와 `Accept-Language` 헤더다. 스크롤이 없는 Windows 팝업은 링크 밖에서 마우스를 통과시키지만 Mac의 링크 팁은 팁 전체가 마우스를 받는다. 그래서 팁이 열린 동안 그 아래의 카드·박스는 호버되지 않으며, 커서를 팁과 카드 밖으로 옮기면 닫힌다.

### 실제 페이지 확인 (`--check-ai-studio`, 임시 worktree 빌드)
운영 0.14.0이 실행 중인 상태에서 실행했다. 확인 모드는 데이터 폴더를 열지 않으므로 `instance.lock` 충돌이 없다. 프로세스는 확인 중인 PID의 launchd 도메인과 `ps`를 밖에서 읽어 보았다.

| 조회 | 읽기 | `lang` | 사건 로그 / 날짜 읽기 | 판정 |
|---|---|---|---|---|
| 1 (`Accept-Language` 지정 전, 커밋 전 소스) | 성공, 1.55초 | `ko` | 94 / 94 | Unknown(페이지 문구 또는 구조 미확인) |
| 2 (`Accept-Language: en-US`) | 성공, 2.23초 | `en-US` | 94 / 94 | **정상**, 진행 중 사건 없음 |
| 3 (확인 모드의 대기만 200초로 늘린 임시 수정, 커밋 안 함) | 성공, 3.87초 | `en-US` | 94 / 94 | **정상** |

- 세 번 모두 선택 등급 `All Tiers`, 배너 `All Systems Operational`, 세 서비스의 Today 칸은 상태 문구 없음, 거부한 탐색 0건, 조회 중 보인 창 0개, 앱 활성화 없음, 해제 뒤 남은 읽기 0.
- 조회마다 WebContent 2개, Networking 1개, GPU 1개의 WebKit 프로세스가 생겼다. **WebContent와 Networking은 해제 1초 뒤 확인에서 이미 없었다.** GPU는 해제 18초(조회 1·2)와 30초(조회 3) 뒤에는 남아 있었고, 조회 3의 60·120·195초 뒤에는 없었다(그때 확인 프로세스는 계속 실행 중). 세 번 모두 프로세스 종료 뒤 남은 WebKit 프로세스는 없었다.

### 검증 (임시 worktree, 저장소 경로 아님, 앱 소스 커밋 `512495a`)
| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,865건 PASS**, 경고 0 / 오류 0 |
| 번들 | 0.14.0 / 44(버전 변경 없음), `codesign --verify --deep --strict` 통과 |
| native `--smoke-test` | 종료 코드 0, PASS, SKIP 0 |
| 도구 | Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |

smoke가 새로 확인하는 것(합성 데이터):
- 고정 주소로 넣은 합성 페이지를 실제 WKWebView로 읽기, 렌더링 전 다른 주소로의 이동과 프레임 거부, 준비되지 않는 페이지의 취소, 이미 취소된 요청과 다른 주소의 거절, 매번 해제, 보이는 창 없음.
- 공용 `StatusMonitor`가 리더 결과를 Google AI 상태에 합치는 것, 두 상태 줄, Google AI 카드에만 링크, 팁 폭 320pt와 스크롤 시 링크 유지, 카드에 붙어 열리는 위치, 링크에 보낸 클릭 → 페이지 요청 1회·팁 닫힘·팝오버 유지(브라우저는 열지 않음).

smoke는 이 작업에서 두 번 실행했다(커밋 전 1회, 커밋 `512495a` 1회. 사이의 변경은 `MacApplication.cs`의 필드 위치·주석). 두 번 모두 종료 코드 0, SKIP 0이었다. 합성 판정의 링크 팁 렌더(라이트·다크)는 눈으로 확인했다.

### 수행하지 않은 검증 (111)
실제 마우스로 카드에서 링크 팁으로 옮겨 누르기와 기본 브라우저 열기, 실제 앱의 15분 주기 재조회와 상태 변화 알림, 조회 중 앱 종료, 실제 장애·완화 화면, 영어가 아닌 다른 시스템 언어, 절전·네트워크 끊김 중의 조회, VoiceOver 실사용, 배포.
