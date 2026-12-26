# 상태 카드 상세 (Draft #130)

사용자 정정: 크기·내용이 제각각이던 실제 대상은 **상단 공식 상태 카드**의 기본 ToolTip이었습니다. #130의 한도 상세 통일은 유지하고, 이 PR에 상태 상세의 공통 틀과 Windows 팝업 전환을 추가합니다. 버전·판정·조회 주기·알림·운영 등록·배포 EXE는 변경하지 않습니다.

## 원인과 Windows 전환

기존 상태 카드는 WinForms 기본 `ToolTip`에 상세 문자열을 그대로 넘겼습니다. 기본 ToolTip의 자동 폭이 가장 긴 줄을 따라 달라졌고, `Source`의 여러 URL이 ` + `로 한 줄에 합쳐져 xAI가 특히 넓었습니다. 고정 폭인 한도 상세와 다른 경로였습니다.

변경 전 제품 코드 `be58d8d`에 합성 캡처 검사만 추가해, 현재 시험 프로세스가 소유한 native ToolTip만 캡처했습니다. 192 DPI에서 실제 외곽 폭은 ChatGPT 1,624px, Claude 580px, Gemini 1,369px, xAI 2,337px으로 달랐습니다.

상태 카드도 기존 `QuotaDetailPopup`을 재사용합니다. 작업 영역이 충분하면 외곽 폭은 320 DIP이고 더 좁으면 기존 화면 내 축소 규칙을 따릅니다. 높이는 본문 길이에 따르며 긴 내용은 세로 스크롤합니다. 상태 상세의 기존 25초 표시 수명·OS 호버 지연을 유지하며, 이탈/숨김/스크롤/종료 시 정리합니다. 클릭·우클릭·Escape는 기존 상태 창으로 전달하고 Alt+Escape는 Windows에 맡깁니다. 시간표·설정 항목의 ToolTip은 바꾸지 않습니다.

## 공통 상세 틀

1. `클릭: 공식 상태 페이지 열기 · 우클릭: 사용 경험 기록`
2. `현재 판정:` 기존 사유
3. `대상:` 아래 고정 판정 범위
4. `조회 상태`: 최근 시도·마지막 응답 수신·마지막 확인 당시 상태와 그 시각. 기존 수신/판정 실패 이유도 이 구역에 유지
5. `사건`: 관련 component와 확인된/범위 미확인 사건·ID. 표시할 사건 메타데이터가 없으면 `진행 중 사건: 없음`. 과거 해제 기록은 있을 때만
6. `출처`: URL 한 줄에 하나. 수신 출처가 없으면 `—`

`진행 중 사건: 없음`은 표시할 현재 사건 기록이 없다는 뜻입니다. UNKNOWN·STALE·조회 실패를 정상으로 바꾸거나 실패 때 실제 장애가 없다고 새로 판정하지 않습니다. 과거 상태 시각·불확실성·관련 component·ID는 보존합니다.

### 대상 문구의 코드 근거

| Provider | 실제 판정 범위와 근거 |
|---|---|
| ChatGPT | `ProviderStatusClient.Relevant`·안정 ID 목록: ChatGPT/Work·대화·Agent·Deep Research·파일·검색·로그인·Apps/연결 서비스, Codex Web/Desktop/API/VS Code/CLI. `ExplicitlyUnrelated`의 Sora·음성·이미지·과금 전용 등 제외 규칙은 그대로 |
| Claude | `claude.ai`·Claude Code·Claude Cowork·Claude API(api.anthropic.com) 이름/ID. Console·Government 전용 제외는 그대로 |
| Gemini | Google 공식 제품 카탈로그의 Gemini ID/정확한 제품명으로 고른 사건. Gemini Notebook·다른 제품은 제외 |
| xAI | `XaiStatusFeed.Services`·호환 component 목록의 Grok·Cursor·Grok Bot, 공식 사건 피드 기준. `imagine` 제외는 그대로 |

`RelevantComponent`는 고정 범위와 달리 해당 응답에서 연결된 서비스이므로 사건 구역의 기존 `관련:` 정보로 유지합니다. 판정에 쓰는 ID·이름·심각도·최악 상태 집계는 수정하지 않습니다.

### 출처 수신 표시 추천: 전부 생략

모든 Provider에서 `[응답 수신]` 성공 표식을 생략합니다. 공통 조회 상태에 응답 수신 시각이 있고, 다른 세 Provider는 개별 URL 수신 상태를 따로 보관하지 않아 표시를 새로 추정할 필요가 없습니다. xAI의 `[수신 실패]` 표식은 부분 실패 근거이므로 지우지 않습니다. 원본 `ProviderStatus.Source`·캐시는 바꾸지 않고 상세의 표시만 정리합니다.

## 한국어 줄바꿈

Windows 상태·한도 상세의 공용 Measure/Draw가 같은 줄 나누기를 사용합니다. 공백이 있는 한국어 단어는 통째로 다음 줄로 옮깁니다. URL이나 폭보다 긴 단어만 Unicode 글자 묶음 단위로 나눠 이모지·결합문자가 분리되지 않게 합니다. 글꼴·320 DIP 폭·원문·접근성 문장·행 비교 필드는 유지합니다.

## 검사와 후속

- 최종 검증 코드: `9c4e5465efa5f1b97188e4ddcf824f7a1123aa6f`. 이후 커밋은 문서·합성 캡처만 추가합니다. [네 Provider 전후 합성 캡처와 결과](docs/reviews/status-provider-detail-20261109/README.md).
- 공통 합성 16상태(네 Provider × 정상/진행 사건/범위 미확인/조회 실패)의 전체 문구·구역 순서·원본 카드 필드 불변, 빈 값·부분 출처 실패·과거 해제를 검사합니다.
- Windows에서는 실제 상태 창의 카드별 호버·고정 폭·원래 클릭/기록 이벤트·긴 상세 스크롤·이탈/25초 수명·숨김/종료를 합성 입력으로 검사합니다. 실제 계정 조회·OS 알림·운영 등록은 없습니다.
- SDK 10.0.403의 `build.ps1`는 경고 0·오류 0, `--self-test` 293,027건, Shared.Tests 291,898건(기존 권한 제한 symlink 1건 제외), 최종 native smoke 1,141건·58 PNG가 모두 종료 코드 0입니다. 상태 화면·한도 화면의 기존 PNG는 변경 전과 파일 해시가 같습니다.
- Mac 파일은 수정하지 않습니다. 공통 문구·카드 필드·고정 폭/긴 내용 접근·VoiceOver, Shared.Tests·임시 빌드·native smoke를 Mac 담당이 확인해야 합니다.
- **모바일 사이트 반영 필요:** 현재 `src/app.ts`의 `detail(state)`가 상태 카드의 HTML `title` 상세를 별도로 만듭니다. 같은 대상/조회/사건/출처 문구 포트가 필요합니다. 이 작업에서는 사이트 소스를 변경하거나 배포하지 않습니다. 모바일에서 상세를 보여 주는 별도 UI까지 바꿀지는 메인에서 정합니다.

한도 상세의 계약·범위·기존 전후 기록은 [한도 Provider 상세](QUOTA_PROVIDER_DETAILS.md)에 유지합니다.

## #133 통합 후 실제 휠 추가 확인

위 검증 수치는 최초 단계 기록입니다. 후속 실제 휠 검사에서 새 팝업의 첫 긴 상세 높이가 64px 부족한 결함을 재현했고, 사용자 승인 후 네이티브 스크롤바 치수를 먼저 확보하도록 Windows 측정 순서를 보정했습니다. 첫 긴 한도·상태 팝업 모두 필요 높이와 저장 높이가 일치하고 실제 휠·투명 hit-test·아래 카드 호버/클릭이 통과했습니다. 최종 build 경고·오류 0, self-test 293,027건·공통 291,898건·전체 smoke 1,174건(60 PNG)이 통과해 이전 병합 보류 사유를 해소했습니다. [수정 전 재현·수정 후 결과·합성 캡처](DETAIL_OVERFLOW_VALIDATION.md)를 봅니다.

## P6 Google AI 상태 카드의 공식 출처

2026-12-01 사용자 결정. Google AI 카드에 Workspace의 Gemini 앱 상태와 Gemini API·Google AI Studio의 상태를 함께 표시한다. 카드 클릭은 기존 [Workspace 상태 대시보드](https://www.google.com/appsstatus/dashboard/)를 열고, 상세의 AI Studio 링크는 [Google AI Studio and the Gemini API Status](https://aistudio.google.com/status)를 연다.

### AI Studio 페이지와 읽는 범위

- 2026-12-01 공개 페이지와 Google 공개 문서에서 이 상태 페이지용 공식 RSS·JSON feed는 확인하지 못했다. 화면은 스크립트로 렌더링되며, Windows에서 영어 화면을 로그인 없는 별도 WebView2로 관찰했다. 공개 페이지에서 RSS·Atom·JSON 피드로 선언된 링크도 찾지 못했다. [공식 페이지](https://aistudio.google.com/status)
- `All Tiers`의 선택 상태를 확인한다. 읽기 스크립트는 등급과 UI를 조작하지 않고 렌더링 완료 뒤에만 내용을 읽는다.
- 전체 배너는 `.status-content`, 세 서비스 이름은 `data-testid="service-name"`이다. 각 `ms-status-dashboard`의 `Today` 축과 마지막 `ms-status-dashboard-day`를 함께 확인한다. 관찰한 정상 화면의 Today 칸들은 별도 상태 문구 없이 `xap-inline-dialog timeline-day` 형태였다. 설명의 “Press space for more information”은 상태가 아니다. 이 구조에 표시가 더해졌는데 사용할 상태 문구가 없으면 판정할 수 없다.
- `Past Incidents`의 `ms-status-daily-log`는 최신 날짜부터, 개별 `.daily-log` 안의 `.incident-update-status`도 최신 갱신부터 표시했다. 각 사건의 가장 안쪽 `.incident-title` 문구와 `.daily-log-date`를 읽는다. UTC 날짜 기준 7일 전부터 내일까지의 사건에서 제목의 앞뒤 공백·연속 공백·끝 마침표를 정리하고 대소문자를 무시해, 날짜별 최신 갱신만 사용한다. 내일까지 포함해 페이지의 현지 날짜가 UTC 날짜보다 하루 앞서도 판정한다. 날짜를 읽을 수 없거나 기간 밖인 행은 건너뛴다. 사건 행이 없으면 명시적인 “No incidents reported.” 안내가 있어야 빈 목록으로 인정한다.
- 브라우저 탐색은 고정 HTTPS URL에 한정한다. 앱은 내부 RPC를 직접 호출하거나, 키·쿠키·토큰을 읽거나, Referer를 바꾸거나, Google에 로그인하지 않는다. Vertex Gemini API가 있는 Google Cloud 장애 데이터는 범위 밖이다.

### 판정과 실패 처리

| 입력 | 판정 |
|---|---|
| 정상 배너, 오늘 칸 세 개와 알려진 구조, 미해결 갱신 없음 | 정상 |
| 허용 목록에 있는 성능 저하·일부 장애·주요 장애 문구 | 배너와 세 서비스 중 가장 심한 현재 상태 |
| UTC 기준 7일 전부터 내일까지의 최신 갱신이 알려진 진행 단계 | 진행 중 사건. 더 높은 장애 근거가 없으면 성능 저하 |
| 최신 갱신이 `Resolved` 또는 `Mitigated` | 해당 사건 종료. 이전 날짜의 진행 중 갱신은 합산하지 않음 |
| 사건 행은 있으나 모든 날짜 또는 모든 제목을 읽을 수 없음 | AI Studio 확인 불가(사건 목록 구조 미확인) |
| 비영어, 선택 등급·배너·오늘 칸·사건 목록 컨테이너를 읽을 수 없음, 배너·구성 요소의 새 상태 문구, 탐색·시간 초과 | AI Studio 확인 불가 |

Workspace와 AI Studio 중 확인된 장애가 더 심한 쪽으로 카드와 기존 상태 변화 알림을 계산한다. AI Studio 확인 불가는 상세의 AI Studio 줄에만 표시하고 Workspace 결과를 유지한다. 다만 마지막으로 읽은 AI Studio 상태가 장애였으면 카드를 CHECK로 표시하고, 정상 상태를 실제로 읽었을 때만 정상화 알림을 보낸다(2026-12-18 사용자 결정). Workspace가 미확인이고 AI Studio가 정상이면 카드가 정상으로 바뀌지 않는다. 카드 상세는 두 출처와 AI Studio 확인 시각을 구분한다. Workspace의 기존 로컬 상태 캐시와 공식 HTTP 조회는 독립적으로 동작한다.

### Windows·Mac과 송신

- Windows의 별도 `AiStudioStatusWeb` 폴더에서 InPrivate WebView2를 사용한다. Gemini 앱 WebView2의 사용자 데이터 폴더와 쿠키·세션을 공유하지 않는다. 숨은 호스트와 컨트롤러는 조회에만 사용하고 해제한다. 첫 조회 뒤 15분 고정 주기, 최대 60초다.
- Mac은 조회마다 비영속 데이터 저장소(`WKWebsiteDataStore.NonPersistentDataStore`)의 WKWebView 하나(1000×800)를 만들어 화면에 올리지 않는 창에 붙인다. Gemini 앱 리더의 데이터 저장소·쿠키와 공유하지 않는다. 탐색은 프레임을 포함해 고정 URL만 허용한다. 읽기 스크립트를 300ms 간격으로 평가하고, 결과를 받았거나 취소·시간 초과가 오면 메인 스레드에서 웹 화면·창·저장소를 해제한다. 15분 주기·60초 한도는 공용 `StatusMonitor`가 맡고, 앱 종료는 진행 중인 조회의 해제를 최대 5초 기다린다.
- Mac 요청에는 `Accept-Language: en-US`를 지정한다(다른 헤더는 지정하지 않는다). 지정하지 않은 조회는 시스템 언어의 `lang`(`ko`)으로 읽혀 확인 불가가 됐다.
- Mac의 AI Studio 링크는 Google AI 카드의 상세 팁 아래에 `AI Studio 공식 상태 페이지 열기`로 두고 본문의 주소 줄은 반복하지 않는다. 링크가 있는 팁은 카드의 아래(공간이 없으면 위) 가장자리에 붙여 열어 커서가 다른 카드를 거치지 않고 닿게 한다. 스크롤이 없는 Windows 팝업은 링크 밖에서 마우스를 통과시키지만 Mac의 링크 팁은 팁 전체가 마우스를 받으며, 커서가 팁과 카드를 모두 벗어나면 닫힌다.
- 모바일 송신 계약은 계정 한도만 담는다. 공식 상태를 송신하지 않으므로 이 PR에서 송신 계약과 사이트를 바꾸지 않는다. [Windows 모바일 송신 계약](WINDOWS_QUOTA_EXPORT.md)

### Windows 실페이지 확인

2026-12-01. 구조 관찰에서는 공개 페이지의 정상 배너와 세 Today 칸을 확인했다. 제품 리더 1회는 탐색 후 필요한 DOM 모양을 확인하지 못해 30초 기한에 이르렀다. 승인된 추가 조회에서 제목 요소가 정확히 하나라는 전제와 맞지 않는 사건 묶음을 확인했다. 그 페이지에서 개별 사건 범위로 좁혀 읽은 뒤에도 최종 판정은 **확인 불가**였다. 정상 배너만으로 누락된 사건 정보를 추정하지 않는다. 실제 장애·완화 화면의 Today 상태 문구와 전체 사건 목록 판정은 후속 확인이 필요하다.

같은 날 제목 추출과 최근 7일 판정을 보정한 뒤 Windows 제품 리더를 다시 확인했다. 공개 페이지 사건 로그 94개에 날짜가 있었고, 표기는 영문 월·일·연도(예: Oct 30, 2026)였다. 2.43초에 **정상**으로 판정했으며 진행 중 사건은 없었다. 실제 장애·완화 Today 칸의 상태 문구는 합성 검사로 확인했다.

### Mac 실페이지 확인

2026-12-01. `--check-ai-studio`(상태 항목·창·DB 없이 제품 리더 1회)로 확인했다. `Accept-Language`를 지정한 두 번의 조회(2.23초, 3.87초)는 `lang=en-US`, 정상 배너, 상태 문구가 없는 Today 칸 세 개, 사건 로그 94개(날짜 읽기 94개)로 **정상** 판정이었고 진행 중 사건은 없었다. 조회 중 보이는 창과 앱 활성화는 없었다. 조회의 WebContent·Networking 프로세스는 해제 1초 뒤 확인에서 이미 없었고, WebKit GPU 보조 프로세스는 해제 30초 뒤에는 있고 60초 뒤에는 없었다. 실제 장애·완화 화면은 확인하지 않았다. [MACOS_PORT 111절](docs/archive/MACOS_PORT_111-111.md#111-google-ai-카드의-ai-studio-공식-상태pr-236의-mac-호스트)
