# macOS preview 0.1.5 — 소스 준비와 검증 기록

기록일: 2026-10-03 KST. Windows 기준 버전: 2.2.2.

Apple Silicon / macOS 27용 **native AppKit 메뉴바 호스트**를 별도 프로젝트로 준비했다. 기존 Windows WinForms UI·배포본은 유지한다. 앞선 0.1.1의 한 화면 배치·두 계정 한도 수신을 확인한 뒤, 작은 검은 F와 비활성 모니터의 아이콘 누락 보고를 받아 0.1.2에서 20-point 컬러 bitmap으로 수정했다. **0.1.2의 실제 Mac 공통 검사 244,347건·Release `.app`·서명·ARM64 SQLite·native smoke에 이어 일반 컬러 아이콘과 양쪽 메뉴막대 표시까지 확인**했다. OS 알림·재로그인·절전 복귀와 장기 사용은 남아 있다. 앞선 검증은 17~19절, 아이콘 수정은 20절, 새 실제 빌드는 21절, native 검사는 22절, 실제 메뉴막대는 23절에 구분한다. 24절은 이전 빌드에서 bundle 버전이 0.1.0으로 남던 문제의 수정과, 사용자 Mac에서 직접 실행한 첫 로컬 빌드·검사 기록이다. 25절은 PR #12 코드 리뷰 10건의 반영 기록, 26절은 연결 복구·절전 복귀, 27절은 로그아웃 정상 종료와 재로그인 자동 실행 실제 확인, 29절은 알림 권한 확인, 30절은 UI 조작 확인과 Tooltip·ChatGPT 표시 이름·앱 아이콘 수정, 31절은 0.1.3 버전 정리, 32절은 PR #14 병합과 0.1.4 정리, 33절은 PR #15 연결 판정 보완, 34절은 0.1.5 정리, 35절은 main 병합 준비다(28절은 PR #14의 공통 원본 정리).

Mac 개발 도구 준비와 실행 순서는 [Mac/README.md](Mac/README.md)를 따른다.

> 1~96절은 [docs/archive/MACOS_PORT_1-96.md](docs/archive/MACOS_PORT_1-96.md)로 옮겼습니다(2026-12-06). 절 번호와 제목은 그대로이며, 이 문서에는 최근 20절만 둡니다([AGENTS.md](AGENTS.md)의 이력 보관 규칙).

## 97. 0.12.0 정리 (로그인 상태 일반화)

2026-11-29. Mac 0.11.1 / build 39 → **0.12.0 / build 40**. 로그인 상태 일반화(P3, 공통 PR #205, Mac 호스트 PR #206)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.12.0, `AssemblyVersion` 0.12.0.0, `FileVersion` 0.12.0.0, `ApplicationVersion` 40(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| #206 병합(#205 브랜치로) | `8132ebf010f8740109cd4762ba5af41641dd9ef3` |
| 기준 main(PR #205 병합) | `0ae41542b13268e9acc1c27c4f7345ae227cdce1` |
| 버전 변경 커밋(앱 소스) | `115bc7cc0bcf244ff9bf2e030cc93a42e733c00d`(브랜치 `claude/mac-0-12-0`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

기준 main의 파일 트리는 `8132ebf`, #206 HEAD `97292a9fdeb02a74a3e12c41570e5e2a37b43381`와 같다(`763524ce417f5a840091f93456f62f260ab01b0b`). `8132ebf`에서는 메인 결정으로 `Mac/build.sh`만 다시 실행했다(291,793건, 경고 0·오류 0, #205 코멘트). native smoke는 #206에서 `c6ced50`의 소스로 1회 통과했다(96절).

### 이번 번들에 실리는 변경
Codex·Gemini 앱·Antigravity 박스 상세에 `로그인 상태` 절이 생긴다. Mac 앱이 `codex login status`를 시작, 6시간, 수동 Refresh, 한도 조회 실패·회복 때 실행한다. Gemini 앱·Antigravity는 마지막 실시간 조회 결과로 판단한다. Claude 로그인 만료 알림의 동작은 그대로다. DB 저장 코드는 바꾸지 않는다.

### 배포 전 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `115bc7c`)
Shared.Tests **291,793건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.12.0 / 40, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.11.1 앱은 건드리지 않았다. native smoke는 지시에 따라 생략했다(코드 변경 없음).

### 수행하지 않은 검증 (0.12.0)
버전 변경 커밋의 native smoke, 배포와 운영 앱 교체, 96절의 미확인 항목(실제 계정의 CLI 로그인 상태 조회와 Codex 표시, 만료 알림의 실제 연결, 설명창 육안 확인 등), 0.11.1로 되돌리기.

## 98. 0.12.0 배포 (main `a372a65`)

2026-11-29. 메인 "배포 진행" 지시에 따라 Claude Code가 Mac 0.11.1 / build 39를 **0.12.0 / build 40**으로 교체했다. 이 PR은 문서만 바꾼다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #208 병합) | `a372a654e598383a4a2d9838525b14eb6fa6aaed` |
| PR #207 병합(Windows 2.13.0 버전) | `4e918a65f8a961a8c3778b493998f39841d3c099` |
| PR #205 병합(로그인 상태 일반화, #206 포함) | `0ae41542b13268e9acc1c27c4f7345ae227cdce1` |

- `Mac/` 트리는 #208 HEAD `6a824b0eb03a481dbedbd7aed253738838ddd8b4`와 `a372a65`가 같다(`bec43d24a123b8c4c48f49728c2db5c373bebb42`). 두 커밋의 차이는 #207이 바꾼 Windows `AiBurgerClock.csproj`뿐이다.
- Mac에서 마지막으로 native smoke를 통과한 소스는 `c6ced508a1644f1f20fa0e5ffbd649fd0ba71c6d`(96절)이다. `c6ced50`과 `a372a65`의 차이 가운데 문서가 아닌 파일은 `AiBurgerClock.csproj`(Windows)와 `Mac/AiBurgerClock.Mac.csproj`(버전 필드)다.

### 이번 번들에 실리는 변경
97절의 "이번 번들에 실리는 변경"과 같다(로그인 상태 일반화, `codex login status` 실행). DB 저장 코드는 바뀌지 않았다.

### 저장소 경로 빌드와 실행 (Claude Code 수행, 2026-11-29)
main `a372a65`, 작업 트리 깨끗한 상태에서 AGENTS.md "Mac 배포" 절 순서로 진행했다.

| 항목 | 결과 |
|---|---|
| 시작 전 | 0.11.1 / 39 앱 실행 중(PID 45448). 실행 파일·앱 DLL의 SHA-256이 95절 기록과 같음. `codesign` 통과, LaunchServices 등록 수 1 |
| 빌드 | `bash Mac/build.sh --quit-running`(21:09:20~21:09:59 KST). `--quit-running`의 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,793 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.12.0**, `CFBundleVersion` **40**, `codesign --verify --deep --strict` 통과 |
| 실행 | `open`으로 실행(21:10:06). 프로세스 **1개**(PID 56875). 21:10:53에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `26aced0e8ca216a0dc220b8159c75e893ab60666e398a5f4b7b47a8418b66163` |
| SHA-256 앱 DLL | `168fd7ccaa420154b4e2d5fddaa56720219aa469e8755b80125923c4d14aff3a` (`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

native `--smoke-test`는 배포 지시의 확인 항목이 아니어서 실행하지 않았다.

### 사용자 확인 항목 (팝오버의 실제 화면 문구)
근거는 메인 지시로 전달받은 사용자 확인이며, Claude Code는 팝오버를 열거나 화면을 확인하지 않았다. 상세는 한도 박스에 마우스를 올리면 나온다. 결과만 적고 실제 계정 값은 적지 않는다. 기대 문구는 `QuotaPanelModel`의 코드를 따른다.

| 항목 | 기대 | 결과 |
|---|---|---|
| Claude 박스의 상세 | `Claude CLI 로그인 상태` 절(이전부터 있던 제목)과 `로그인 상태 마지막 확인` 줄 | 기대와 같음(사용자 확인, 2026-11-29) |
| Codex 박스의 상세 | `로그인 상태` 절, `로그인 확인` 줄(인증 방식이 함께 나올 수 있음) | 기대와 같음(사용자 확인, 2026-11-29) |
| Gemini 박스 `Gemini 앱` 부분의 상세(켠 경우) | 앱 시작 뒤 첫 조회가 끝나면 `로그인 상태` 절과 `로그인 확인` | 기대와 같음(사용자 확인, 2026-11-29) |
| Gemini 박스 `Antigravity` 부분의 상세(켠 경우) | 위와 같음 | 기대와 같음(사용자 확인, 2026-11-29) |
| xAI(Grok) 박스의 상세 | `로그인 상태` 절 없음 | 기대와 같음(사용자 확인, 2026-11-29) |

- Gemini 앱·Antigravity의 절은 이번 실행에서 조회한 결과로만 만든다. 캐시 값만 복원한 상태에서는 절이 없고, Antigravity는 Gemini 로그인 필요나 세션 잠금 때 조회를 미룬다.
- 정상 로그인 상태에서 `로그인 상태 확인 불가`나 `로그인 필요`가 나오면 기대와 다른 결과다.

### 수행하지 않은 검증 (0.12.0 배포)
배포 번들의 native smoke, 실제 계정의 `claude auth status`·`codex login status`를 직접 실행해 화면과 대조하는 것, 만료 알림의 실제 연결, 실제 로그아웃·만료 상태, 운영 DB·로그 확인, 화면 잠금·디스플레이 잠자기·덮인 디스플레이에서의 미루기, 재부팅 뒤 로그인 자동 실행, 0.11.1로 되돌리기.

## 99. 한도 박스 분리(P4, PR #211)의 Mac 호스트

2026-11-30. 기준은 #211의 브랜치 `codex/quota-sources-p4` HEAD `b10228980406a5d939ff3a983cf2d8dd6a86a368`(main `a9c393b311f040a078975073391a48956835061c` 위)이다. 이 PR(Mac 파일·이 기록)의 base는 #211의 브랜치다. 버전은 올리지 않았다(0.12.0 / 40 그대로). 공통 원본과 Windows 파일은 고치지 않았다.

### 동작
- **팝오버 한도 영역:** 공통 `QuotaProviders.Boxes` 순서의 다섯 박스(Codex → Claude → Gemini → xAI → Antigravity). Gemini는 Gemini 앱 단일 박스로 돌아갔고, P2.5의 두 부분 표시 코드는 지웠다. 한도 영역의 최대 높이(340pt)와 스크롤 방식은 그대로다.
- **Antigravity 박스:** 값이 있으면 다른 박스와 같은 5시간·주간 행과 막대(색은 Gemini와 같은 파랑)이고, 추정 리셋의 `약`은 공통 문구 그대로다. 꺼져 있으면 `꺼짐 · Gemini 사용량 메뉴에서 Antigravity 조회 켜기` 한 줄, 사용할 수 없으면 `Gemini 웹 조회를 먼저 켜세요.` 한 줄이며 막대와 성공·다음 조회 줄이 없다. 켠 적이 없어도 이 박스는 보인다. Gemini 로그인이 필요하면 값 대신 `Gemini 로그인 필요 · Antigravity 사용량`을 보인다(공통 판정).
- **바꾸지 않은 것:** 메뉴 위치, Antigravity 켜기·끄기, 로그아웃 순서(두 조회원 끄기, 두 캐시 삭제), 두 리더가 같은 Google 로그인 저장소를 쓰는 것, 조회 일정. 이 코드는 수정하지 않았다.
- **xAI 로그인 상태 절:** 박스 상세는 공통 문자열이라 표시 코드는 바꾸지 않았다. 조회 성공 뒤 `로그인 확인`, 로그인이 필요하다는 응답 뒤 `로그인 필요`, 상태를 알 수 없으면(`Unknown`) 절이 없다.

### 변경 파일
수정: `Mac/MacStatusPanel.cs`, `Mac/MacApplication.cs`, `Mac/MacAntigravitySmoke.cs`, `Mac/MacClaudeAuthSmoke.cs`, `Mac/MacDetailTipSmoke.cs`, `Mac/MacGeminiQuotaOffSmoke.cs`, `Mac/MacGeminiWebSmoke.cs`, `Mac/MacPollingDiagnosticSmoke.cs`, `Mac/MacQuotaAuthSmoke.cs`, `Mac/MacQuotaLayoutKeySmoke.cs`, `Mac/MacQuotaRowImages.cs`, `Mac/MacXaiQuotaSmoke.cs`, `Mac/README.md`, `MACOS_PORT.md`. 신규 파일은 없다.

### native 검사
합성 값만 쓰며 CLI·web view·계정을 쓰지 않는다.
- **순서:** 패널 검사가 박스의 쌓인 순서를 공통 섹션 순서와 대조한다.
- **화면 크기(다섯 박스):** 메뉴 막대·여백을 뺀 높이 751pt(1280×800)와 591pt(1024×640)에서 팝오버가 잘리지 않고, 다섯 박스의 **모든 줄**이 스크롤로 보이는 영역에 들어오는지 검사한다. 표준 구성(Antigravity 꺼짐, 전체 899pt)은 751pt에서 한도 영역 192pt가 스크롤되고, 591pt에서 한도 영역 340pt를 둔 채 팝오버 전체가 스크롤된다. 행이 가장 많은 구성(Gemini 앱·Antigravity 모두 값)은 박스 합계 474pt이며 한도 영역은 각각 192pt, 340pt다.
- **Antigravity 박스:** 꺼짐, 사용 불가, 값 있음(Gemini 박스는 불변), 대기, Gemini 로그인 필요, 자체 로그인 필요. 두 웹 박스의 모든 실패 종류에서 한 줄 안내가 잘리지 않는다. 값만 바뀌면 박스를 다시 만들지 않는다.
- **xAI 로그인 상태:** 합성 CLI 응답을 실제 공통 monitor에 넣어 조회 전(절 없음) → 성공(`로그인 확인`) → 로그인 필요(`로그인 필요`) → 거부(절 없음) → 성공 → 시간 초과(절 없음)를 팝오버 상세에서 확인한다.
- 네 박스를 전제하던 기존 검사(Claude 로그인, Gemini 웹, Gemini 조회 중지, xAI, 상세 팁, 박스 구조 키, 조회 진단)를 다섯 박스 기준으로 바꿨다.

### 검증 (임시 worktree, 저장소 경로 아님)
환경: Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000.

| 항목 | 결과 |
|---|---|
| `bash Mac/build.sh` 옵션 없음 | Shared.Tests **291,834건 PASS**, 경고 0 / 오류 0 |
| native `--smoke-test` 1회 | 종료 코드 0, PASS, SKIP 0(디스플레이 2대). 팝오버는 이 화면의 936pt 사용 높이에서 380×899pt |
| smoke 뒤 변경 | smoke에서 `section.Parts` 확인 조건 하나를 지웠다(Mac 코드가 이 속성을 참조하지 않게 함). 그 소스(커밋 `a8375fa8f6576c73ec249e53b81d7bbc5f876507`)로 `Mac/build.sh`를 다시 실행해 291,834건 PASS, 경고 0 / 오류 0. **smoke는 다시 실행하지 않았다** |
| 번들 | 0.12.0 / 40, `codesign --verify --deep --strict` 통과 |
| 합성 그림 확인 | smoke가 저장한 그림 일부를 확인: 다섯 박스 순서, Gemini 로그인 필요 상태, 591pt 화면의 아래쪽(다섯 번째 박스는 한도 영역 스크롤 아래). 시스템이 다크일 때 라이트 그림은 보조 글자색 줄이 비어 보인다(그림 렌더의 문제로 추정, 이번에 바꾸지 않음) |
| 임시 사본 정리 | smoke 뒤 `lsregister -u`, LaunchServices 등록 수 2 → **1**(재빌드 뒤에도 1) |
| 운영 앱 | 0.12.0 프로세스 유지, 실행 파일·앱 DLL SHA-256이 98절 값과 같음. 이 앱의 충돌 보고 없음 |

### 수행하지 않은 검증
- 실제 계정의 팝오버 화면, Antigravity·Gemini 앱 실제 조회, 실제 로그아웃(금지), 같은 Google 로그인의 실제 동작(코드 불변).
- 실제 1280×800·1024×640 해상도 디스플레이(높이를 주입해 계측), VoiceOver 실사용.
- 실제 Grok CLI에 따른 xAI 로그인 상태 표시.
- Windows 빌드(이 PR은 Mac 파일만), 병합해 합친 HEAD의 확인, 운영 앱 교체.

### 병합 순서
이 PR을 #211의 브랜치에 먼저 병합하고, 합친 HEAD를 Windows·Mac에서 확인한 뒤 #211을 main에 병합한다(AGENTS 종속 PR 순서).

## 100. 0.13.0 정리 (한도 박스 분리)

2026-11-30. Mac 0.12.0 / build 40 → **0.13.0 / build 41**. 한도 박스 분리(P4, 공통 PR #211, Mac 호스트 PR #212)를 싣는 버전 올림이다. 이 PR은 버전 필드와 문서만 바꾼다. 배포는 메인 지시를 받고 한다.

### 버전 필드
`Version` 0.13.0, `AssemblyVersion` 0.13.0.0, `FileVersion` 0.13.0.0, `ApplicationVersion` 41(`CFBundleVersion`). `Info.plist`에는 적지 않는다.

### 기준
| 항목 | 값 |
|---|---|
| 기준 main(PR #211 병합) | `7ed585acf71640f0a88efcb09b7e3eb566bcea69`(파일 트리 `ba2c95da88d666ac692217c478fc8f4f2490ca49`, #211 HEAD `e32d17d3f9c5a1a820c106dc46a15ffa8e5d7245`와 같음) |
| 버전 변경 커밋(앱 소스) | `c41b1f24b6384b52b12791ed2b75bd4fbd526aec`(브랜치 `claude/mac-0-13-0`, 기준 main과의 차이는 `Mac/AiBurgerClock.Mac.csproj`의 버전 필드뿐. 이 절의 기록 커밋은 문서만 바꿈) |

### 이번 번들에 실리는 변경 (0.12.0 배포 소스 `a372a65` 대비)
- 팝오버 한도 박스가 Codex → Claude → Gemini → xAI → Antigravity 다섯 개가 된다. Gemini 박스는 Gemini 앱 한도만 보인다(99절).
- xAI 박스 상세에 조회 성공이나 로그인 필요 근거가 있을 때 `로그인 상태` 절이 생긴다.
- 공통 한도 기록은 리셋 시각과 허용 오차가 지난 열린 주기를 닫는다. 웹 한도 캐시의 추정 리셋 정밀도는 이전 캐시와 호환되는 선택 필드다. DB 이관은 없다(PR #211).

### 배포 전 검증 (임시 worktree, 저장소 경로 아님, 버전 변경 커밋 `c41b1f2`)
Shared.Tests **291,834건 PASS**, `bash Mac/build.sh` 옵션 없음 경고 0 / 오류 0, 번들 0.13.0 / 41, `codesign --verify --deep --strict` 통과. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000. 빌드만 했고 LaunchServices 등록 수는 1이다. 실행 중인 0.12.0 앱은 건드리지 않았다(프로세스 유지, 실행 파일·앱 DLL SHA-256이 98절 값과 같음). native smoke는 지시에 따라 생략했다(이 PR에 코드 변경 없음).

### 수행하지 않은 검증 (0.13.0)
버전 변경 커밋의 native smoke. 마지막 native smoke는 #212 작업의 1회(99절)이며, 그 뒤 검사 조건 한 줄과 공통의 미사용 선언을 지운 소스로는 실행하지 않았다. 배포와 운영 앱 교체, 99절의 미확인 항목(실제 계정의 팝오버 화면·조회, 실제 저해상도 디스플레이, 실제 Grok CLI의 로그인 상태 표시 등), 0.12.0으로 되돌리기.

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

## 113. 0.15.0 배포 (main `813b1dd`)

2026-12-01. 메인 배포 지시에 따라 Claude Code가 Mac 0.14.0 / build 44를 **0.15.0 / build 45**로 교체했다. 이 PR은 문서만 바꾼다(`MACOS_PORT.md` 이 절). 시각은 KST다. 실제 계정 값은 읽어 출력하거나 기록하지 않았다.

### 기준
| 항목 | 값 |
|---|---|
| 빌드 소스 main(PR #239 병합) | `813b1dd61cb6612619be0ae43d5252b3e0611bd7`(파일 트리 `94cc09e234dd752ecaa611a1711cb0bdd985aed5`) |
| PR #239 HEAD | `f444d0f04e4a16891a3be3cb0aa2d0e49e4268b4` |
| PR #238 병합(Windows 2.16.0 버전) | `b0241b5a9b9fc8e25a246dab207c2b9d998c008a` |

- 112절의 검사 커밋 `04a7c91`과 `813b1dd`의 Markdown 밖 차이는 Windows `AiBurgerClock.csproj`의 버전 필드뿐이다. native smoke는 112절의 실행(`04a7c91`)이 마지막이다.
- 이번 번들에 실리는 변경은 112절과 같다.

### 저장소 경로 빌드와 실행
| 항목 | 결과 |
|---|---|
| 시작 전 | 0.14.0 / 44 앱 실행 중(PID 70975). 실행 파일·앱 DLL의 SHA-256이 110절 기록과 같음. LaunchServices 등록 수 1. `agy` CLI 프로세스 0개(Antigravity 데스크톱 앱은 따로 실행 중이었고 건드리지 않음) |
| 되돌리기 준비 | 0.14.0 번들을 압축해 세션 임시 폴더에 둠(SHA-256 `ada630ee6b461d6fe90788a83d37a81275940e57645105d85d54aee262d70722`). 사용하지 않음 |
| 빌드 | `bash Mac/build.sh --quit-running`(19:28:52~19:29:30). 종료 요청 뒤 앱 종료 확인. Shared.Tests 291,865 PASS, 경고 0 / 오류 0, 종료 코드 0. Xcode 27.2(27B52), .NET SDK 10.0.404, macos 워크로드 27.2.10000 |
| 번들 | `CFBundleShortVersionString` **0.15.0**, `CFBundleVersion` **45**, `codesign --verify --deep --strict` 통과(실행 전, 20:36, 20:54) |
| 실행 | 터미널 환경을 넘기지 않는 `env -i /usr/bin/open`(19:29:42). 프로세스 **1개**(PID 96833). 20:36과 20:54에도 같은 PID, 자식 프로세스 0, 앱의 충돌 보고서 없음 |
| SHA-256 실행 파일 | `7d680bdf5b764cef32cfa36d0d67a0ea02892cdaf3c3ac6dd2d2dab39ad49398` |
| SHA-256 앱 DLL | `4d78173214c0f989983bec0dff71d6e0d4645896e11cfe12cb8726d98590b01e`(`Contents/MonoBundle/AI Burger Clock.dll`) |
| LaunchServices 등록 수 | **1** |

### 확인 방법
`open` 전에 시작한 감시 스크립트(커밋하지 않음)가 약 20ms 간격으로 앱의 자손 프로세스, 앱이 책임 프로세스인 WebKit 서비스, 모든 `agy`를 기록했다. `agy`는 인자를 기록하고, 환경 변수 가운데서는 `AGY_CLI_DISABLE_AUTO_UPDATE`의 값만 꺼내 기록했다. 별도 감시가 0.2초 간격으로 앱 소유 창(크기·표시 여부), 앱의 활성화 정책, 앱과 기본 브라우저가 앞에 있는지를 기록했다(제목·내용은 읽지 않음). 배포 전에 모의 프로세스로 약 0.1초 사는 자식과 그 인자가 잡히는 것을 확인했다. 감시 구간은 19:29:38~20:35:38이며, 그 뒤 20:37:03~20:54:00를 더 보았다.

### 1) Google AI 카드의 두 줄과 15분 예약 조회
| 확인 | 결과 | 근거 |
|---|---|---|
| 상세의 `Gemini 앱`·`Gemini API·AI Studio` 두 줄과 확인 시각 | 정상 | 사용자 확인 |
| Refresh 없이 다음 예약 조회 뒤 확인 시각 갱신 | 정상 | 사용자 확인(19:45경). 시작 조회 뒤 그때까지 `agy` 실행이 없어 Refresh는 없었던 것으로 판단 |
| 15분 주기 | AI Studio 읽기 창(1000×832)이 19:29:43, 19:44:43, 19:59:43, 20:14:43, 20:29:43, 20:44:43에 열림. 여섯 번 모두 1.5~3.0초 뒤 닫힘 | 창 감시 |
| 수동 Refresh(20:21:34) | AI Studio 읽기 없음, 주기 그대로 | 창 감시 |

### 2) 상세 팁의 AI Studio 링크
실제 마우스로 카드에서 상세 팁으로 옮겨 `AI Studio 공식 상태 페이지 열기`를 누르면 기본 브라우저(Safari)에 공식 페이지가 열렸다(**사용자 확인**, 19:45경).

### 3) `agy`의 자동 업데이터
| 조회 | 시작 | 앱의 자식 `agy -p /usage --output-format json --print-timeout 20s` | `--bg-updater` | `agy` 아래의 다른 자손 |
|---|---|---|---|---|
| 1 (앱 시작) | 19:29:43 | 약 4.4초, 변수 `true` | 없음 | `security` 2회, 부모와 같은 인자의 `agy` 사본 1개(0.1초 미만) |
| 2 (30분 자동) | 19:59:47 | 약 5.1초, 변수 `true` | 없음 | `security` 2회 |
| 3 (수동 Refresh) | 20:21:34 | 약 4.7초, 변수 `true` | 없음 | `security` 4회, 0.1초 미만의 `agy` 자식 1개(인자를 읽기 전에 끝남) |
| 4 (30분 자동) | 20:51:38 | 약 4.7초, 변수 `true` | 없음 | `security` 2회 |

- **네 번의 조회에서 `--bg-updater`는 관찰되지 않았다.** 0.14.0에서는 세 번 중 두 번 약 0.2~0.4초 나타났다(110절).
- 조회 3의 0.1초 미만 자식은 무엇인지 확인하지 못했다. 조회 1의 사본은 부모와 같은 인자였으므로 다른 프로그램을 실행하기 전의 복제로 보이지만, 확인한 것은 아니다.
- 조회가 끝난 뒤 `agy` CLI 프로세스는 0개였다.
- 수동 Refresh는 감시의 기록(Codex·Claude·`grok`·Gemini 웹이 같은 순간에 시작, 직전에 팝오버 열림)으로 판단했다.
- 배포 전 확인에서 `~/.local/bin/agy`의 수정 시각은 2026-12-01 17:24:57(0.14.0 운영 중)이었다. 무엇이 바꿨는지는 확인하지 않았다. 감시가 끝난 뒤에도 크기와 수정 시각은 그대로였다.

### 4) 숨은 조회의 창·Dock·포커스·잔류
| 확인 | 결과 |
|---|---|
| 숨은 읽기 창(AI Studio 1000×832, Gemini 웹 1100×832) | 화면에 표시된 기록 없음 |
| Dock | 활성화 정책이 Dock에 나타나는 값으로 바뀐 기록 없음(보조 앱 값. 조회 실패 표본 2개 제외) |
| 포커스 | 앱이 앞에 온 8회는 모두 팝오버를 여는 시점. AI Studio 읽기 여섯 구간에서는 앱이 앞으로 오지 않았고 기본 브라우저의 앞 여부도 바뀌지 않음 |
| WebContent·Networking | 28개 모두 종료. 각 읽기 시작 뒤 약 5초 안에 끝남. 두 감시의 끝에 남은 WebKit 프로세스 없음 |
| GPU 보조 프로세스 | 8개 모두 마지막 WebContent·Networking이 끝난 약 58~60초 뒤 종료(잔류 아님) |

### 5) Antigravity 두 행, 30분 조회, 다른 카드
| 확인 | 결과 | 근거 |
|---|---|---|
| Antigravity 두 행과 다른 카드·박스 | 평소와 같음 | 사용자 확인(19:45경) |
| 저장 행 | `antigravity-web:five-hour`·`antigravity-web:weekly`, 리셋 추정 정밀도 없음 | DB 읽기 전용(항목 이름만) |
| 30분 자동 조회 | 시작 조회가 끝난 30분 0.02초 뒤(19:59:47) 실행. 같은 때 xAI·Gemini 웹도 조회. Refresh 조회가 끝난 30분 0.05초 뒤(20:51:38)의 자동 조회는 성공해 저장 값의 성공 시각이 20:51:43으로 갱신. 19:59 조회의 성공 여부는 저장 값이 뒤에 덮여 직접 확인하지 않음 | 프로세스·창 감시, 진단 로그 |
| Codex·Claude·xAI | 시작과 Refresh의 조회 성공 | 진단 로그 |
| 공식 상태 | 네 Provider의 확인 시각이 시작 뒤에도 갱신(19:30과 20:36에 읽어 비교) | DB 읽기 전용 |
| 이전 저장 값 | `gemini-web.settings`의 SHA-256과 이전 웹 조회 저장 값의 성공 시각이 배포 전과 같음 | 읽기 전용 대조 |

감시 구간에 절전 기록은 없었다.

### 수행하지 않은 검증 (0.15.0 배포)
배포 번들의 native smoke, 팝오버 화면과 값의 직접 대조(Claude Code는 팝오버를 열지 않음), 카드 판정과 공식 페이지 내용의 대조, 실제 장애·완화 화면과 상태 변화 알림, 조회 중 앱 종료, 절전·네트워크 끊김 중의 조회, `agy` 업데이트 대상이 있을 때의 동작, VoiceOver 실사용, 재부팅 뒤 로그인 자동 실행, 0.14.0으로 되돌리기.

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
