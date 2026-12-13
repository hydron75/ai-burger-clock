# macOS preview — 소스 준비와 검증 기록 (101~103절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 101~103절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-13, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md), 97~100절은 [MACOS_PORT_97-100.md](MACOS_PORT_97-100.md)에 있습니다.

## 101. 0.13.0 배포 (main `1e9f97c`)

2026-11-30. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.12.0 / build 40을 **0.13.0 / build 41**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절, `Mac/README.md` 제목).

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #213 병합) | `1e9f97cf041b64e05c0a28f452893c7188cb749a`(파일 트리 `b6e9fe2ba29149003d02c0931e7489e7bb433e44`, #213 HEAD `6c436904ea78010092fbedd9ac6b6d2634ea34b7`와 같음) |
| PR #211 병합(한도 박스 분리, #212 포함) | `7ed585acf71640f0a88efcb09b7e3eb566bcea69` |
| PR #212 병합(#211 브랜치로) | `39287c58ca01dfbbcc33a78a7db1f86c71d5c6be` |

- main을 받은 뒤, 빌드 시작 전인 20:40:21(KST)에 PR #214(Windows 2.14.0 버전, 병합 `e7328189cb0b0de317f9be6bd6812efe862e0ce8`)가 병합됐다. 빌드 소스는 지시대로 #213 병합 커밋 `1e9f97c`다. 두 커밋의 차이는 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다.
- Mac에서 마지막으로 native smoke를 통과한 것은 #212 작업의 1회다(99절). 그 뒤 `1e9f97c`까지 문서가 아닌 변경은 smoke의 검사 조건 한 줄(커밋 `a8375fa8f6576c73ec249e53b81d7bbc5f876507`), `QuotaPanelModel.cs`의 미사용 선언 제거, `UIRegressionChecks.cs`(Windows 검사), `Mac/AiBurgerClock.Mac.csproj`의 버전 필드다.

### 이번 번들에 실리는 변경
100절의 "이번 번들에 실리는 변경"과 같다(한도 박스 다섯 개, xAI `로그인 상태` 절). DB 이관은 없다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-30)
main `1e9f97c`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.12.0 / 40 앱 실행 중(PID 56875). 실행 파일·앱 DLL의 SHA-256이 98절 기록과 같음. `codesign` 통과, LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(20:40:45~20:41:25 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,834 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.13.0**, `CFBundleVersion` **41**, `codesign --verify --deep --strict` 통과(실행 전과 후) |
| 실행 | `open`으로 실행(20:41:31). 프로세스 **1개**(PID 29433). 20:42:01에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `efe4e3ea4f716abeda4db3b80744d710c983c46b3f7e5207746417a284feb9ad` |
| SHA-256 앱 DLL | `dd8f59aabb4dbd5e48cafae84e0a6c1725323c2b3204dfefd55fbe035eef47f6` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다. 0.12.0 번들의 사본은 따로 만들지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면 문구)
근거는 메인 지시로 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 상세는 한도 박스에 마우스를 올리면 나온다. 결과만 적고 실제 계정 값은 적지 않는다. 기대 문구는 `QuotaPanelModel`의 코드를 따른다.

| 항목 | 기대 | 결과 |
|---|---|---|
| 한도 영역의 박스 | 위에서부터 `ChatGPT`(Codex) → `Claude` → `Gemini` → `xAI` → `Antigravity` 다섯 개(영역이 낮으면 아래 박스는 스크롤) | 기대와 같음(사용자 확인, 2026-11-30) |
| Gemini 박스 | 단일 박스. 그 안에 `Antigravity` 부분이 없음 | 기대와 같음(사용자 확인, 2026-11-30) |
| Antigravity 박스(켠 경우, 조회 뒤) | 값 행에 사용률과 `약 … 후 리셋`, 상세의 리셋 시각이 `약 yyyy-MM-dd HH:mm KST`. 행의 `약`은 다른 박스에도 나올 수 있고, 추정 표시는 상세의 리셋 시각이다 | 기대와 같음(사용자 확인, 2026-11-30) |
| xAI 박스의 상세(첫 조회 뒤) | 이번 실행의 조회가 성공하면 `로그인 상태` 절의 `로그인 확인`과 `로그인 상태 마지막 확인` 줄. 로그인 필요 응답이면 `로그인 필요`. 조회 전이나 상태를 알 수 없으면 절 없음 | 기대와 같음(사용자 확인, 2026-11-30) |

### 수행하지 않은 검증 (0.13.0 배포)
배포 번들의 native smoke, CLI·사용량 페이지의 값을 직접 조회해 화면과 대조하는 것, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, 실제 1280×800·1024×640 디스플레이, 화면 잠금·디스플레이 잠자기에서의 미루기, 재부팅 뒤 로그인 자동 실행, 0.12.0으로 되돌리기.

## 102. 한도 박스 화면 순서 변경(PR #216)의 Mac 호스트

2026-11-30. 기준은 #216의 브랜치 `codex/quota-box-display-order` HEAD `4b6faa1e53c4ed56c3e7ea32af486d3869967aad`이다. 이 PR(Mac 파일·Mac 문서)의 base는 #216의 브랜치다. 버전은 올리지 않았다(0.13.0 / 41 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

#216의 브랜치는 #215 병합 전의 main(`e732818`)에서 갈라졌다. 이 절을 101절 뒤에 쓰고 병합 충돌을 피하려고 main `175d0451be16636ae280c1a978637c33c32c617e`(#215, Mac 문서 2개)를 이 브랜치에 병합했다(커밋 `30e8b1c85775478b9843a16a103cca1bc013dc83`). 그래서 이 PR의 차이에는 101절과 `Mac/README.md`의 #215 변경도 보인다.

### 동작
- **팝오버 한도 영역:** 위에서부터 `ChatGPT`(Codex) → `Claude` → `Gemini` → `Antigravity` → `xAI`. 공통 `QuotaProviders.Boxes`가 바뀐 결과다(2026-11-30 사용자 결정).
- **Mac 앱 코드:** 박스 순서를 따로 고정한 곳이 없다. 박스는 공통 `QuotaPanelModel.Sections` 순서로 쌓이고 상세도 같은 섹션에서 오므로 제품 동작을 위한 Mac 코드 변경은 없다. `Boxes`를 쓰는 다른 두 곳(모니터가 없을 때의 대기 상태, 조기 초기화 기록 사전)은 순서에 따라 결과가 달라지지 않는다.
- **바꾸지 않은 것:** 박스 내용과 문구, 한도 영역의 최대 높이(340pt)와 스크롤 방식, 조회 일정, 모니터 스냅샷 순서(`QuotaProviders.All`).

### 변경 파일
수정: `Mac/MacAntigravitySmoke.cs`, `Mac/MacApplication.cs`(smoke의 주석·메시지), `Mac/MacQuotaLayoutKeySmoke.cs`(주석), `Mac/MacQuotaRowImages.cs`(주석), `Mac/MacStatusPanel.cs`(주석), `Mac/README.md`, `MACOS_PORT.md`. 신규 파일은 없다.

### native 검사
- **시작 스냅샷:** 실제 공통 monitor의 스냅샷 순서를 `QuotaProviders.Boxes` 대신 `QuotaProviders.All`과 대조한다.
- **Antigravity 패널:** Gemini·Antigravity 섹션을 위치(세 번째·다섯 번째) 대신 Provider로 고른다.
- **화면 순서(추가):** Codex, Claude, Gemini, Antigravity, xAI를 검사에 직접 적어, 공통 섹션 순서와 화면에 쌓인 박스 순서(`NSStackView` 배치)를 대조한다. 검사에 넣는 상태는 다른 순서(xAI가 Antigravity 앞)다.
- 로그인 상태·상세 팁·박스 구조 키 등 나머지 검사는 화면 위치에 의존하지 않아 기대값을 바꾸지 않았다.

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 검사한 커밋은 `85c8aa55ad1be870999babe5276ea0de6a5dbf97`이며, 그 뒤의 커밋(위 main 병합과 이 기록)은 Markdown만 바꾼다.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,834건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0. 전체 화면 앱이 없는 디스플레이에서 창 검사(다른 한 대는 전체 화면 앱이 덮고 있어 건드리지 않음). 팝오버는 이 화면의 936pt 사용 높이에서 380×899pt |
| 1280×800에 해당하는 751pt | 팝오버 751pt로 잘리지 않음, 한도 영역 192pt 스크롤. 표준 구성(Antigravity 꺼짐)과 행이 가장 많은 구성(박스 합계 474pt) 모두 다섯 박스의 모든 줄(맨 아래 xAI 포함)이 스크롤로 닿음 |
| 1024×640에 해당하는 591pt | 팝오버 591pt로 잘리지 않음, 한도 영역 340pt, 팝오버 전체 899pt 스크롤. 두 구성 모두 다섯 박스의 모든 줄이 스크롤로 닿음 |
| 번들 | 0.13.0 / 41, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | smoke가 저장한 다크 그림 3장: 값이 있는 구성의 위·아래에서 새 순서를 확인. 591pt 화면에서 한도 영역을 위에 둔 그림은 xAI가 영역 아래에 걸쳐 있다(닿는 것은 위의 위치 검사로 확인) |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1** |
| 운영 앱 | 0.13.0 프로세스 유지(같은 PID), 실행 파일·앱 DLL SHA-256이 101절 값과 같음. 이 앱의 충돌 보고 없음 |

### 수행하지 않은 검증
- 실제 계정의 팝오버 화면, 실제 1280×800·1024×640 해상도 디스플레이(높이를 주입해 계측), VoiceOver 실사용.
- 검사를 고치기 전 상태(#216 HEAD 그대로)의 smoke. 이전 기대값 두 곳이 새 순서와 맞지 않는 것은 코드로 확인했다.
- Windows 빌드(이 PR은 Mac 파일만), 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #216의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #216을 main에 병합한다(AGENTS 종속 PR 순서).

## 103. 0.13.1 정리 (한도 박스 화면 순서)

2026-11-30. Mac 0.13.0 / build 41 → **0.13.1 / build 42**. 한도 박스 화면 순서 변경(공통 PR #216, Mac 호스트 PR #218)을 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.13.1, `AssemblyVersion` 0.13.1.0, `FileVersion` 0.13.1.0, `ApplicationVersion` 42(`CFBundleVersion`).

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #216 병합) | `59a18be55d116c6a655b0006af38055876517493`(#216 HEAD `944a4b51cad5e4e2c51b0de1464f668b5d3dd39b`와의 차이는 #217의 Markdown뿐) |
| 버전 변경 커밋(앱 소스) | `75c5c45c9ad03169afdf6f0b1a0d80eca8110eb0`(브랜치 `claude/mac-0-13-1`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.13.0 배포 소스 `1e9f97c` 대비)
팝오버 한도 박스의 화면 순서가 Codex → Claude → Gemini → Antigravity → xAI가 된다(102절). 박스 내용·문구·조회 일정은 바꾸지 않았다.

### 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `75c5c45`)
Shared.Tests **291,834건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.13.1 / 42, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.13.0 앱은 건드리지 않았다(프로세스 유지, 실행 파일·앱 DLL SHA-256이 101절 값과 같음). native smoke는 지시에 따라 생략했다. 마지막 native smoke는 102절의 1회(커밋 `85c8aa5`)이며, 그 커밋과 `75c5c45`의 Markdown 밖 차이는 Mac 버전 필드뿐이다.

### 수행하지 않은 검증 (0.13.1)
버전 변경 커밋의 native smoke. 배포와 운영 앱 교체, 102절의 미확인 항목(실제 계정의 팝오버 화면, 실제 저해상도 디스플레이, VoiceOver 실사용), 0.13.0으로 되돌리기.
