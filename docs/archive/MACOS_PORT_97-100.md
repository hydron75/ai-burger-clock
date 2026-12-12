# macOS preview — 소스 준비와 검증 기록 (97~100절 보관본)

이 문서는 [MACOS_PORT.md](../../MACOS_PORT.md)의 97~100절을 절 번호·제목을 바꾸지 않고 옮긴 보관본입니다(2026-12-12, [AGENTS.md](../../AGENTS.md)의 이력 보관 규칙). 1~96절은 [MACOS_PORT_1-96.md](MACOS_PORT_1-96.md)에 있습니다.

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
