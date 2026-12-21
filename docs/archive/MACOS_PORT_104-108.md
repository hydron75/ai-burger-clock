# macOS preview — 소스 준비와 검증 기록 (104~108절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 104~108절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-21, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md), 101~103절은 [MACOS_PORT_101-103.md](MACOS_PORT_101-103.md)에 있습니다.

## 104. 0.13.1 배포 (main `332d1dc`)

2026-11-30. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.13.0 / build 41을 **0.13.1 / build 42**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #219 병합) | `332d1dc52d781aff30c9bf8e807f2349d69c7abe`(파일 트리 `55dbdf957bf5bbff85811d0ed0272032b8086e28`, #219 HEAD `18a2132a0e99661a0e5fa9a3ddb2798729350d1f`와 같음) |
| PR #216 병합(한도 박스 화면 순서, #218 포함) | `59a18be55d116c6a655b0006af38055876517493` |
| PR #218 병합(#216 브랜치로) | `944a4b51cad5e4e2c51b0de1464f668b5d3dd39b` |

- Mac에서 마지막으로 native smoke를 통과한 것은 #218 작업의 1회다(102절, 커밋 `85c8aa55ad1be870999babe5276ea0de6a5dbf97`). 그 커밋과 `332d1dc`의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐이다.

### 이번 번들에 실리는 변경
103절의 "이번 번들에 실리는 변경"과 같다(팝오버 한도 박스의 화면 순서).

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-30)
main `332d1dc`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.13.0 / 41 앱 실행 중(PID 29433). 실행 파일·앱 DLL의 SHA-256이 101절 기록과 같음. LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(21:31:18~21:31:58 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,834 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.13.1**, `CFBundleVersion` **42**, `codesign --verify --deep --strict` 통과(실행 전과 후) |
| 실행 | `open`으로 실행(21:32:05). 프로세스 **1개**(PID 35207). 21:32:45에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `89d6309f950b876cf6d60fbbf6b4c5ddacc97dd785f2d726a1312c46bebe24a8` |
| SHA-256 앱 DLL | `2b570ff43e11f5d1e6b65c492882a8bcdec26922b4a3734b168ea6a9bb5a28c4` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.13.0 번들의 사본은 따로 만들지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면)
근거는 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| 한도 영역의 박스 순서 | 위에서부터 `ChatGPT`(Codex) → `Claude` → `Gemini` → `Antigravity` → `xAI`(영역이 낮으면 아래 박스는 스크롤) | 기대와 같음(사용자 확인, 2026-11-30) |

### 수행하지 않은 검증 (0.13.1 배포)
배포 번들의 native smoke, 값의 직접 대조, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, 실제 1280×800·1024×640 디스플레이, VoiceOver 실사용, 재부팅 뒤 로그인 자동 실행, 0.13.0으로 되돌리기.

## 105. 공식 상태 Google AI 표시(PR #223)의 Mac 호스트

2026-11-30. 기준은 #223의 브랜치 `codex/google-ai-status-label` HEAD `5f4154558fc8fc3323a4f0909e38216b2561f68f`이다. 이 PR(Mac 파일·Mac 문서)의 base는 #223의 브랜치다. 버전은 올리지 않았다(0.13.1 / 42 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

### 동작
- **공통 변경:** `ProviderNames.Provider`가 `ProviderKind.Gemini`(저장 문자열 `Gemini` 포함)를 **Google AI**로 표시한다. 상태 상세의 대상 줄은 `Google 공식 대시보드의 Gemini 제품 기준 · Gemini 앱·Antigravity 공통 · Gemini Notebook·기타 제품 제외`다.
- **Mac 앱 코드:** 상태 쪽 표시에 `Gemini`를 직접 쓴 곳이 없다. 카드 제목, 메뉴바 툴팁, 상태 알림, 기록 메모 창 제목, 저장 안내, 통계 행이 모두 공통 함수를 거치므로 제품 동작을 위한 Mac 코드 변경은 없다. Mac 코드에 직접 쓴 `Gemini`는 한도 쪽(`Gemini 사용량` 메뉴와 로그인 창, 안내 문구, 막대 색 이름)과 smoke 검사의 문자열이다.
- **바꾸지 않은 것:** 한도 박스 이름 `Gemini`·`Antigravity`, 공식 상태 판정, 저장 값.
- **툴팁 길이:** 공통 `TrayPresentation.Tooltip`의 127자 처리가 Mac에도 적용된다. Mac은 분 단위 카운트다운이라 가장 긴 조합(네 Provider 모두 BURGER TIME의 STALE)에서도 `전환까지 HH:MM` 줄이 유지된다. 앞머리 `AI Burger Clock · `는 길면 빠지는 기존 규칙 그대로이며, 이름이 3자 길어졌다.

### 표시 위치와 확인 방법

| 위치 | 확인 |
|---|---|
| 상태 카드 제목(VoiceOver 라벨 포함) | native smoke: `Google AI   …` 제목, 가장 긴 `Google AI   BURGER + CHECK`가 잘리지 않음. 합성 그림 |
| 상태 상세 대상 줄 | native smoke: 새 문구. 합성 상세 그림 |
| 메뉴바 툴팁 | native smoke: `Google AI HOLD`, 가장 긴 조합의 줄 유지 |
| 상태 알림 | native smoke: 알림 요청의 제목 `Google AI 작업 권고 변경`·`Google AI 정상화`와 정상화 본문. 실제 배너는 띄우지 않음 |
| 통계 행 | native smoke: `Google AI · 전체`가 있고 Provider 비교 행에 `Gemini`가 없음 |
| 기록 메모 창 제목·저장 안내 | 코드 확인(`ProviderNames.Provider`, `FeedbackText.RecordSaved`). 모달 창은 smoke에서 띄우지 않음 |
| 카드의 오른쪽 클릭 기록 메뉴 | 항목에 Provider 이름이 없다. 공통 항목과 같은지는 기존 검사 |
| 한도 박스 이름 | native smoke: `Gemini`·`Antigravity`를 직접 적어 대조. 합성 그림 |

### 공통 상태 사유 문구 (고치지 않음)
`ProviderStatusClient`가 만드는 사유·관련 구성요소 문구는 `Gemini 진행 중 장애 없음`, `Gemini · <상태>`, `Gemini incident …`처럼 `Gemini`를 그대로 쓴다. 그래서 실제 조회 결과에서는 `Google AI` 카드의 사유 줄·상세·장애 알림 본문에 `Gemini`가 함께 보일 수 있다. 공통 원본이라 고치지 않았다.

### 변경 파일
수정: `Mac/MacApplication.cs`(smoke), `Mac/MacStatusPanel.cs`(smoke 검사), `Mac/MacAntigravitySmoke.cs`(smoke), `Mac/README.md`, `MACOS_PORT.md`. 신규 파일은 없다.

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 검사한 커밋은 `c4ee7a2d39d5382457f76bc220238cd29399f4d7`이며, 그 뒤의 커밋(이 기록)은 Markdown만 바꾼다.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,836건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 디스플레이에서 창 검사. 팝오버는 이 화면의 1026pt 사용 높이에서 380×899pt, 751pt·591pt에서 잘리지 않음 |
| 번들 | 0.13.1 / 42, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | smoke가 저장한 그림 중 팝오버 3장(라이트 2장·다크 1장)과 Gemini 상태 상세 1장: 카드 `Google AI`, 상세의 새 대상 줄, 라이트 팝오버의 한도 박스 `Gemini`·`Antigravity` |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1** |
| 운영 앱 | 0.13.1 프로세스 유지(같은 PID), 실행 파일·앱 DLL SHA-256 앞 16자리가 104절 값과 같음. 최근 30분의 이 앱 충돌 보고 없음 |

### 수행하지 않은 검증
- 실제 공식 상태 조회·장애 데이터, 실제 알림 배너, 기록 메모 창과 저장 안내의 화면, 실제 툴팁 화면, VoiceOver 실사용.
- 라이트 모드 합성 팝오버 그림에서는 카드 사유 줄 같은 보조 색 글자가 보이지 않는다. #218 작업(102절)의 그림에서도 같으며, 그림 저장 방식의 문제인지 실제 화면도 그런지는 확인하지 않았다.
- Windows 확인, 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #223의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #223을 main에 병합한다(AGENTS 종속 PR 순서).

## 106. 0.13.2 정리 (공식 상태 Google AI 표시)

2026-11-30. Mac 0.13.1 / build 42 → **0.13.2 / build 43**. 공식 상태 `Google AI` 표시(공통 PR #223, Mac 호스트 PR #224)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.13.2, `AssemblyVersion` 0.13.2.0, `FileVersion` 0.13.2.0, `ApplicationVersion` 43(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #223 병합) | `37173c43b892718b1ee8de43dc6a8f2ae4972567`(파일 트리 `5d42928e095f65de6fda1e4a88d6f47a23997e59`, 합친 HEAD `aec6cf477541059ca494663a874ee71624a2ad77`·#224 HEAD `55c1e88caaa3b8d623ba558dc779760ca8b86254`와 같음) |
| 버전 변경 커밋(앱 소스) | `22327701b2523e79d4fc534abbfdff1c261e5c4a`(브랜치 `claude/mac-0-13-2`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.13.1 배포 소스 `332d1dc` 대비)
공식 서비스 상태의 `Gemini` 표시가 `Google AI`가 되고 상태 상세의 대상 문구가 바뀐다. 한도 박스 이름, 공식 상태 판정, 저장 값은 그대로다(105절). 105절의 공통 상태 사유 문구(`Gemini 진행 중 장애 없음` 등)는 메인 결정(2026-11-30)으로 그대로 둔다. 공통 `TrayPresentation.Tooltip`의 127자 처리 변경도 함께 실린다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `2232770`)
Shared.Tests **291,836건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.13.2 / 43, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.13.1 앱은 건드리지 않았다(프로세스 유지, 실행 파일·앱 DLL SHA-256 앞 16자리가 104절 값과 같음). native smoke는 지시에 따라 생략했다. 마지막 native smoke는 105절의 1회(커밋 `c4ee7a2`)이며, 그 커밋과 `2232770`의 Markdown 밖 차이는 Mac 버전 필드뿐이다.

### 수행하지 않은 검증 (0.13.2)
버전 변경 커밋의 native smoke. 배포와 운영 앱 교체, 105절의 미확인 항목(실제 상태 조회·장애 데이터, 실제 알림·툴팁·기록 창 화면, VoiceOver 실사용, 라이트 모드 실제 화면의 카드 사유 줄), 0.13.1로 되돌리기.

## 107. 0.13.2 배포 (main `9a78678`)

2026-11-30. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.13.1 / build 42를 **0.13.2 / build 43**으로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #225 병합) | `9a78678258a056d903925adeab8bc6907aff548f`(파일 트리 `668a1dca0917b0b560154acd8aaeaea3849d7587`, #225 HEAD `e53b74c6c20b26d8c596141614572f8680ef7cbc`와 같음) |
| PR #223 병합(공식 상태 Google AI 표시, #224 포함) | `37173c43b892718b1ee8de43dc6a8f2ae4972567` |
| PR #224 병합(#223 브랜치로) | `aec6cf477541059ca494663a874ee71624a2ad77` |

- Mac에서 마지막으로 native smoke를 통과한 것은 #224 작업의 1회다(105절, 커밋 `c4ee7a2d39d5382457f76bc220238cd29399f4d7`). 그 커밋과 `9a78678`의 Markdown 밖 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐이다.

### 이번 번들에 실리는 변경
106절의 "이번 번들에 실리는 변경"과 같다(공식 상태의 `Google AI` 표시와 상태 상세 대상 문구, 공통 툴팁 길이 처리).

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-30)
main `9a78678`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.13.1 / 42 앱 실행 중(PID 35207). 실행 파일·앱 DLL의 SHA-256이 104절 기록과 같음. LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(22:44:08~22:44:45 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,836 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.13.2**, `CFBundleVersion` **43**, `codesign --verify --deep --strict` 통과(실행 전과 후) |
| 실행 | `open`으로 실행(22:44:51). 프로세스 **1개**(PID 40898). 22:45:31에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `89508e1484da4f5f70e946b7177c1d356a4506087b0eaba68629baffc7371bc8` |
| SHA-256 앱 DLL | `9b71418578b855a00d0c53af518e3a06b3ff7ae8a938b3b9ade4938103bc0984` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.13.1 번들의 사본은 따로 만들지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면)
근거는 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 결과만 적고 실제 계정 값은 적지 않는다.

| 항목 | 기대 | 결과 |
|---|---|---|
| 상태 패널의 세 번째 카드 제목 | `Google AI`로 시작(뒤에 권고) | 기대와 같음(사용자 확인, 2026-11-30) |
| 한도 박스 이름 | `Gemini`와 `Antigravity` 그대로 | 기대와 같음(사용자 확인, 2026-11-30) |

### 수행하지 않은 검증 (0.13.2 배포)
배포 번들의 native smoke, 값의 직접 대조, 실제 상태 장애 데이터·알림·툴팁·기록 창 화면, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, VoiceOver 실사용, 라이트 모드 실제 화면의 카드 사유 줄, 재부팅 뒤 로그인 자동 실행, 0.13.1로 되돌리기.

## 108. Antigravity 공식 CLI 조회(PR #229)의 Mac 호스트

2026-12-01. 기준은 #229의 브랜치 `codex/quota-sources-p5-antigravity-cli` HEAD `966e45c7903ea90849cf0422cca5d49c71e735f0`이다. 이 PR(Mac 파일·Mac 문서)의 base는 #229의 브랜치다. 버전은 올리지 않았다(0.13.2 / 43 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

공통 원본에서 Antigravity 웹 파서·웹 조회원과 `CreateSources`의 Antigravity 인자 3개가 없어져, 이 PR 전의 `966e45c`에서는 Mac 호스트가 빌드되지 않는 상태였다.

### 동작
- **조회:** 공통 `CliQuotaSource`가 `agy -p /usage --output-format json --print-timeout 20s`를 실행한다. 설정 없이 항상 켜져 있고 30분 고정이며, 로그인 필요가 확인되면 예약을 멈춘다. Mac 호스트는 `CreateSources(client, store, gemini, 켜짐)`만 넘긴다.
- **수동 Refresh:** 버튼과 오른쪽 클릭 메뉴의 Refresh가 Gemini 앱과 Antigravity에 각각 조회를 요청한다(`MacApplication.RequestManualSourceRefresh`).
- **메뉴:** `Gemini 사용량`은 `로그인…`·`끄기`·`로그아웃` 세 항목이다. `Antigravity 사용량 조회` 항목과, Gemini 끄기·로그아웃이 Antigravity 선택·저장 값을 함께 바꾸던 연결을 없앴다.
- **저장값:** `gemini-web.settings`의 `antigravity=` 줄은 읽어 두었다가 그대로 다시 쓴다. 동작에는 쓰지 않는다. 이전 웹 캐시도 지우지 않는다.
- **제거:** `MacAntigravityUsageReader`(웹 리더와 투명 창), `MacScreenCoverage`의 제품용 화면 준비 판정(잠금·디스플레이 잠자기·전체 화면 덮임). 후자의 창 목록 조회는 smoke가 창을 열 디스플레이를 고를 때(39절·74절) 계속 필요해 `MacScreenGuard`로 옮겼다. Gemini 앱 웹 조회·로그인 창은 그대로다.
- **표시:** 첫 조회 전 `한도 조회 대기` 한 줄, 로그인 필요는 공통 안내 한 줄이다. 상세의 리셋 시각은 초 단위의 정확한 값이고 `약`이 붙지 않는다. 행의 남은 시간은 Codex·Claude와 같은 공통 `약 N 후 리셋` 형식이다.

### agy 경로 (이 Mac, 2026-12-01)

| 후보(공통 `MacCliPaths`) | 결과 |
|---|---|
| 터미널 PATH의 `agy` | `~/.local/bin/agy` |
| `~/.local/bin/agy` | 있음(실행 권한 있음) |
| `/opt/homebrew/bin/agy` | 없음 |
| `/usr/local/bin/agy` | 없음 |

실제 위치가 후보에 들어가므로 공통 후보를 더하지 않았다. Finder 실행의 기본 PATH에서도 `~/.local/bin`을 함께 찾는 것은 smoke가 합성 홈 경로로 확인한다.

### 실제 CLI 응답의 구조 확인 (한 번 실행)
`agy -p /usage --output-format json --print-timeout 20s`를 앱 밖에서 한 번 실행했다. 앱과 같은 인자, 닫힌 입력, 빈 임시 작업 폴더, Finder 실행에 가까운 환경 변수를 썼다. 응답은 메모리에서만 검사했고 원문·값은 저장하거나 출력하지 않았다.

| 항목 | 결과 |
|---|---|
| 종료 | 코드 0, 약 6초, 표준 오류 0바이트 |
| 봉투 | `status` SUCCESS, `num_turns` 0, 토큰 항목 모두 0, 명령 `usage` |
| 묶음 | 그룹 2개, 버킷 4개(아래 표의 4개뿐) |
| 공통 파서(`966e45c` 소스의 빌드) | 수락. `antigravity-web:five-hour`(300분)·`antigravity-web:weekly`(10080분) 두 행, 두 행 모두 리셋 시각 있음 |
| 남은 프로세스 | 같은 프로세스 그룹 0, 새로 남은 `agy` 관련 프로세스 0, 작업 폴더에 생긴 파일 0 |

| 버킷 | `Gemini Models` 그룹 | `remaining_fraction` | `reset_time` | `window` |
|---|---|---|---|---|
| `gemini-5h` | 예 | 있음 | 있음 | `5h` |
| `gemini-weekly` | 예 | 있음 | 있음 | `weekly` |
| `3p-5h` | 아니요 | 있음 | 있음 | `5h` |
| `3p-weekly` | 아니요 | 있음 | 있음 | `weekly` |

앱은 `Gemini Models` 그룹의 두 버킷만 쓴다. `agy` 로그인·로그아웃은 하지 않았다.

### 한도 기록의 행 ID
Mac은 한도 주기 기록기와 CSV 내보내기가 없다(`QuotaCycles` 기록은 Windows만). 그래서 "기존 CSV에서 같은 ID로 이어지는지"는 Mac에서 확인할 수 없다. 행 ID `antigravity-web:five-hour`·`antigravity-web:weekly`는 공통 원본에서 그대로이며, Mac에서는 smoke의 합성 응답과 위 실제 응답의 파서 결과로만 확인했다. 이력 연속성은 #229의 Windows 쪽 확인 대상이다.

### native 검사의 변경
- `MacAntigravitySmoke`를 CLI 기준으로 다시 썼다. 합성 대역 스크립트(`agy`라는 이름의 셸 스크립트)와 실제 공통 클라이언트·조회원·모니터, 임시 DB를 쓰며 설치된 `agy`는 실행하지 않는다.
  - 설정 없이 시작 조회, 인자와 빈 입력, 두 행의 공통 ID·정확한 리셋·30분 예약, 상세에 `약` 없는 시각, 호스트 수동 Refresh, 로그인 필요에서 예약 중단과 회복.
  - 조회 동안 새 앱 창 없음, 실행한 명령 4개 모두 종료, 응답하지 않는 명령과 그 자식 프로세스 종료(시간 초과), 명령 없음은 설치 없음.
  - 박스: 네 번째 자리, 대기·값 있음·로그인 필요, Gemini 앱 박스와 서로 영향 없음, 실패 문구가 잘리지 않음, 값만 바뀌면 박스를 다시 만들지 않음.
- `MacGeminiWebSmoke`: 메뉴 세 항목, 저장된 `antigravity=1` 줄 보존, Gemini 로그아웃 뒤 Antigravity CLI 캐시 보존.
- 다른 smoke의 합성 입력은 "꺼진 Antigravity"에서 "첫 조회 전 Antigravity"로 바꿨다.

### 변경 파일
- 수정(앱): `Mac/MacApplication.cs`, `Mac/MacGeminiWebController.cs`, `Mac/MacGeminiWebSettings.cs`, `Mac/MacScreenGuard.cs`
- 수정(smoke): `Mac/MacAntigravitySmoke.cs`, `Mac/MacClaudeAuthSmoke.cs`, `Mac/MacDetailTipSmoke.cs`, `Mac/MacGeminiQuotaOffSmoke.cs`, `Mac/MacGeminiWebSmoke.cs`, `Mac/MacQuotaLayoutKeySmoke.cs`, `Mac/MacQuotaRowImages.cs`, `Mac/MacXaiQuotaSmoke.cs`
- 삭제: `Mac/MacAntigravityUsageReader.cs`, `Mac/MacScreenCoverage.cs`
- 문서: `Mac/README.md`, `MACOS_PORT.md`

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드·smoke는 커밋 `53a5289`의 코드 내용(커밋 직전 작업 트리)에서 했고, 그 뒤의 커밋(이 기록)은 Markdown만 바꾼다.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,814건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 디스플레이에서 창 검사. 팝오버 380×899pt(사용 높이 936pt), 800pt 화면 751pt(한도 영역 192pt / 박스 474pt), 640pt 화면 591pt(340pt / 474pt) |
| 번들 | 0.13.2 / 43, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | Antigravity 값 있음·로그인 필요의 다크 그림 2장: 네 번째 박스의 두 행과 안내 한 줄 |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1** |
| 운영 앱 | 0.13.2 프로세스 유지(같은 PID), 실행 파일·앱 DLL SHA-256 앞 16자리가 107절 값과 같음 |

Mac 앱에는 `--self-test`가 없고 공통 검사는 Shared.Tests가 맡는다.

### 수행하지 않은 검증
- 이 코드의 앱이 실제 `agy`를 실행해 실제 계정 값을 팝오버에 보이는 것(Finder 실행 포함). smoke는 대역 스크립트를 썼고, 실제 응답은 앱 밖에서 구조만 확인했다.
- 실제 CLI의 로그인 필요 출력(합성 문구만 검사), 시간 초과·형식 변경의 실제 발생, 장시간 30분 반복, VoiceOver 실사용.
- Windows 확인, 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #229의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #229를 main에 병합한다(AGENTS 종속 PR 순서).
