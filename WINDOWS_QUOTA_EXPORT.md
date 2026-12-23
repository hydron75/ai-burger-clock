# Windows 모바일 사이트 한도 송신기

## P5 — Antigravity CLI 조회

스키마 v3의 Provider 순서·행 ID·`OnChange`·`webState`는 유지합니다. `loginRequired`는 Antigravity CLI의 인증 결과이며 Gemini 로그인과 독립적입니다. P5 Antigravity 행의 리셋은 정확한 시각이므로 `resetPrecisionMinutes`를 생략하고, 사이트는 "약" 없이 표시합니다. 기존 v2와 이전 버전의 v3(웹 조회·추정 리셋) 수신 규칙은 동일합니다.

## P4 계약 — schemaVersion 3

계약을 바꿀 때는 [공용 합성 데이터](testdata/quota-export-v3/cases.json)를 먼저 갱신하고, 같은 파일로 Windows `--self-test`와 사이트 수신 검사를 함께 통과시킵니다.

- `PUT /api/quota`의 봉투, 인증, 크기 제한, 재시도 및 15분 하트비트는 기존과 같습니다. `schemaVersion`은 3이며, `providers`는 `Codex` → `Claude` → `Gemini` → `Xai` → `Antigravity` 순으로 중복 없이 정확히 다섯 항목입니다. 다른 버전의 필수 목록과 서로 바꿔 쓸 수 없습니다.
- 브리지는 조회원의 `Traits.Export`를 따릅니다. CLI 세 곳은 완료마다, Gemini 앱과 Antigravity는 `webState`·`reading`·행이 바뀔 때 보냅니다. 조회 시작, 캐시 복원, 조회 시각만의 변경은 단독 송신을 만들지 않습니다. CLI 완료와 웹 변경이 겹치면 완료 스냅샷에 함께 들어갑니다.

| `webState` | 두 웹 조회원의 송신 내용 |
|---|---|
| 생략(아직 결과 없음 또는 리더 미등록) | `reading=none`, 빈 행과 null 시각 |
| `off`, `loginRequired` | `reading=none`, 빈 행과 null 시각 |
| `formatChanged`, `loadFailed` | 유효한 이전 조회값은 `previous`, 없으면 `none`과 빈 행. 다음 조회 시각 포함 |
| `ok` | 검증된 행과 성공·다음 조회 시각. 오래된 값은 기존 이전 값 표시 규칙 적용 |

- Antigravity는 `antigravity-web:five-hour`와 `antigravity-web:weekly` 순서입니다. 리셋 시각이 없는 행은 사용률 0%일 때만 허용합니다. 추정 리셋의 원본 정밀도를 알면 그 행에만 `resetPrecisionMinutes`(분 단위 양의 정수)를 씁니다. 리셋이 없거나 예전 캐시에 정밀도가 없으면 필드를 생략합니다. 사이트는 이 필드가 있을 때 추정 리셋에 "약"을 붙입니다.
- Antigravity 행의 사용률은 0~100 범위의 유한한 수이며 소수를 허용합니다.
- 켜진 Antigravity는 공유 세션의 Gemini 앱이 로그인 필요가 되면 사이트에도 `loginRequired`와 빈 행으로 보냅니다. Gemini 앱이 다시 로그인되면 Antigravity 자체 조회 상태를 따릅니다.
- 실패 종류·진단 코드·인증 상태·계정 정보는 송신 허용 목록에 포함되지 않습니다.
- 사이트는 v2(기존 네 Provider)와 v3(다섯 Provider)를 각각 검증해 모두 수신해야 합니다. 별도 Antigravity 박스와 추정 리셋 표시를 지원하는 사이트를 **먼저 배포**한 뒤 v3 Windows 앱을 배포합니다.

## Windows 2.9.7 후보와 사이트 v18

스키마 v2의 네 Provider 순서와 기존 전송 주기를 사용합니다. 선택 필드 `webState`는 Gemini에만 추가합니다. 상태가 아직 확정되지 않은 경우 사이트에 수신 대기를 표시합니다.

| `webState` | Gemini 송신 내용 |
|---|---|
| `off`, `loginRequired` | `reading=none`과 빈 행 |
| `formatChanged`, `loadFailed` | 검증된 직전 웹 한도만 `reading=previous`로 보냄. 직전 한도가 없으면 빈 행 |
| `ok` | 검증된 웹 한도와 성공·다음 조회 시각 |

웹 한도는 `gemini-web:five-hour`과 `gemini-web:weekly` 순서로 각각 300분과 10,080분입니다. 두 행의 ID·이름·기간·정수 사용률·UTC 초기화 시각을 공용 `GeminiUsagePage.IsWebReading`으로 검사합니다. 미등록 상태와 Antigravity 캐시의 행은 제외합니다.

- Gemini 단독 전송은 확정된 상태나 두 행의 값이 이전 스냅샷과 달라졌을 때만 예약합니다. 조회 시작과 성공·다음 조회 시각만 바뀐 경우에는 별도 요청을 예약하지 않습니다.
- 다른 Provider 조회 완료와 15분 하트비트 스냅샷에는 Gemini 상태를 함께 실어 보냅니다. 같은 콜백에서 다른 Provider 완료와 Gemini 변화가 함께 보이면 그 완료 스냅샷에 포함합니다.
- 사이트 v18을 먼저 배포했습니다. 사이트 v17은 알 수 없는 선택 필드를 저장에서 제외하며 기존 스키마 v2 요청을 수신합니다. [후보·검사·외부 배포](docs/archive/MAINTENANCE_2_9_7.md)

## 2026-11-16 Gemini 조회 중단

schemaVersion=2와 Provider 4개는 유지한다. Gemini는 입력에 이전 값이 있어도 `reading: none`, `lastSuccessUtc: null`, `nextCheckUtc: null`, `rows: []`로 보낸다. 시작/캐시 로드는 자동 전송을 만들지 않으며 다른 세 Provider의 조회 완료와 15분 하트비트는 그대로다. 사이트는 구형 v1/v2의 Gemini 값도 고정 조회 안 함 안내로 표시한다. 계정 값이나 오류 원문을 새 필드에 넣지 않는다. [근거와 캐시 보존 방안](GEMINI_ANTIGRAVITY_QUOTAS.md).

## 개발 중 PR A: v2 · xAI 주간 크레딧

버전·배포는 유지하며 [Grok 한도 계약](GROK_QUOTAS.md)을 추가합니다. 아래 #111/v1 절은 당시 기록으로 보존합니다.
새 Windows 송신기는 `schemaVersion=2`, Provider 순서 Codex → Claude → Gemini → Xai의 정확히 네 개를 보냅니다.
행/봉투의 나머지 필드는 v1과 같습니다. xAI는 `grok:weekly-credits` / `주간 크레딧` 한 행이며 창 길이는 검증한 start~end입니다.
요금제·잔액·계정 ID·토큰·CLI 원문은 보내지 않습니다.

- 사이트는 v1(정확히 세 개)과 v2(정확히 네 개)를 각각 엄격히 검증하여 함께 수신합니다.
  알 수 없는 필드는 허용 목록으로 제거하며 Provider 중복/누락/버전 불일치는 거부합니다.
- D1 테이블, 인증 경계, sourceId/seq·생성 시각 규칙, 요청 15초/1MiB, 15분 하트비트/30분 송신 끊김은 유지합니다.
- Windows 설정 파일과 자격 증명 대상의 v1 이름은 그대로입니다. wire 버전 변경 때문에 토큰을 재발급하지 않습니다.
- 사이트는 이번 작업에서 로컬 준비·C# 비교만 합니다. B→A 반영·양쪽 최종 확인·A main 병합 후 메인 지시에 따라
  v1/v2 수신기를 배포하고, 그 뒤 앱을 배포합니다. 사이트가 v2를 받기 전 앱을 배포하지 않습니다.

**현재 반영 상태(2026-11-02 KST):** #111은 main에 병합됐고 Windows 2.8.8 EXE를 교체했습니다.
이번 버전 PR은 버전 세 필드와 관련 문서만 변경합니다. 운영 실행·등록은 사용자 외부 수행이며
실제 사이트 연결은 별도 3단계로, 아직 확인하지 않았습니다.
[2.8.8 검사·해시·백업·외부 명령·3단계 연결 절차와 기대값/실패 확인](docs/archive/MAINTENANCE_2_8_8.md).

## #111 구현·검증 당시 범위 (보존)

Windows 전용 선택 기능입니다. 버전·배포 EXE·운영 등록은 바꾸지 않습니다.
공통 원본과 Mac은 변경하지 않으며, Sites 수신기는 별도 1단계에서 구현했습니다.
이 PR에서는 가짜 HTTP·자격 증명 저장소·합성 값만 사용합니다. 실제 연결은 3단계입니다.

## 설정과 보관

- 트레이 우클릭 → **모바일 사이트 연동…**. 기존 공휴일 메뉴 다음에 둡니다.
- 기본 꺼짐입니다. HTTPS 사이트 기본 주소와 켜짐 여부를 저장합니다.
  경로·쿼리·fragment·사용자 정보가 들어간 주소는 받지 않습니다.
  예시는 합성 주소 `https://quota.example.test`이며, 실제 주소는 사용자가 입력합니다.
- 토큰 값은 다시 보여주지 않습니다. 주소를 처음 저장하거나 바꿀 때는 ‘토큰 교체…’에서 해당 주소의 토큰을 입력합니다.
  구버전 ON 설정은 그대로 사용합니다. 구버전 OFF는 정상적으로 끈 경우와 교체에 실패한 경우를 구분할 수 없어
  토큰을 다시 입력해 저장해야 테스트 전송과 연동 켜기가 가능합니다.
- 기존 고정 대상 **`Hydron75.AIBurgerClock.SitesQuotaExport.v1`**을 그대로 사용합니다.
  `CRED_TYPE_GENERIC`, 사용자별 `CRED_PERSIST_LOCAL_MACHINE`, UTF-8이며 끝 NUL/개행은 없습니다.
  토큰 발급·회전 자체는 Sites에서 별도로 합니다. 새 토큰을 이 창에서 저장하면 됩니다.
- 설정 파일은 **실제 `UsageStore.DatabasePath`와 같은 폴더의
  `mobile-sites-windows-v1.json`**입니다. 정상 외부 운영의 기본 위치는
  `%LOCALAPPDATA%\AIBurgerClock`입니다. tests/smoke는 임시 DB 옆 임시 파일만 씁니다.
- 파일에는 `version`, `enabled`, `siteUrl`, `sourceId`, `seq`, `creditsEnabled`, `creditSeq`와
  주소와 토큰의 저장을 마쳤는지 나타내는 `credentialBound`를 기록합니다.
  무작위 설치 UUID와 단조 증가 seq를 같은 파일에 원자적으로 저장합니다.
  같은 폴더의 고유 임시 파일을 flush한 뒤 rename하며, **예약 seq를 저장한 다음에만 요청합니다.**
  실패한 요청의 seq를 재시작 뒤 새 자료에 재사용하지 않습니다. 허용 범위는 JS 안전 정수입니다.
- 새 설치에서 OFF인 동안 파일을 만들지 않습니다. 최초 저장/전송 때 설치 ID가 고정됩니다.
  손상된 기존 파일을 새 ID·seq로 조용히 초기화하지 않고 송신을 중지합니다.
- DB·로그·진단 파일에는 토큰·스냅샷 본문을 기록하지 않습니다. 전송 상태는 실행 중 메모리에만 둡니다.
  기존 DB/캐시 형식과 판정·조회·알림 정책은 그대로입니다.

토큰과 파일은 하나의 Windows 트랜잭션으로 저장할 수 없습니다. 교체 시 먼저 주소를 비운 OFF 설정을
원자 저장하고 자격 증명을 교체한 뒤 요청한 주소와 최종 설정을 저장합니다. 도중에 실패해 주소가 비어 있으면
주소와 토큰을 함께 다시 저장해야 합니다. OFF 선저장 자체가 실패하면 두 저장소를 바꾸지 않고
현재 실행의 자동 송신을 중지합니다. 테스트 전송으로 자동 송신이 다시 켜지지 않습니다. 새 주소·토큰을 저장한 뒤
**테스트 전송**으로 확인합니다. 입력 중인 미저장 값은 테스트에 쓰지 않습니다.

## 조회 연결과 실행 수명

- `WindowsQuotaExportBridge`가 기존 `AccountQuotaMonitor.Changed`의
  **Provider별 조회 중 → 완료 전이**를 동기적으로 읽습니다.
  모니터의 Provider runner는 이 콜백이 끝나기 전에 같은 Provider의 다음 조회를 시작하지 않습니다.
  UI 표시용 `Changed` 합치기와 독립적으로 원래 상태를 직접 캡처하며 UI 이벤트 대기열에 의존하지 않습니다.
- `CheckedAtUtc`와 `NextCheckUtc`가 있는 완료 결과만 취급합니다. 성공·실패 모두 대상입니다.
  앱 생성, 캐시 로드, 조회 시작, 결과를 확정하지 못한 취소는 전송 계기가 아닙니다.
  앱 시작 직후라도 **실제 새 조회가 완료되면** 정상적인 완료 계기로 보냅니다.
- 콜백에서는 메모리 스냅샷을 넘기기만 합니다. 설정 파일·자격 증명·직렬화·HTTP는 배경 작업입니다.
  느린 서버나 송신 실패가 기존 조회/알림/UI를 기다리게 하지 않습니다.
- 기존 1초 UI timer에서 15분 하트비트 기한과 재시도 기한만 확인합니다.
  켜짐/시작 후 15분 주기이며 변화가 없어도 마지막 스냅샷을 보냅니다.
  절전 등으로 여러 주기를 놓쳐도 복귀 후 한 번만 합칩니다.
  네트워크 복구로 재시도 간격을 우회하거나 CLI를 추가 조회하지 않습니다.
- 초기 설정 읽기가 늦어도 그동안 완료한 최신 스냅샷 1건은 메모리에 보관합니다.
  저장된 설정이 ON이면 처리하고, OFF이면 버립니다. 설정을 켜거나 저장하는 것만으로 즉시 보내지는 않습니다.
- 끄기/주소·토큰 변경은 대기 자료를 버리고 진행 요청을 취소합니다.
  변경 전 요청이 늦게 끝나도 새 설정의 성공/재시도 상태를 바꾸지 못하도록 세대를 대조합니다.
- 종료는 새 자료 수신을 끊고 대기 자료를 버린 뒤 진행 요청을 취소합니다.
  flush·추가 요청·HTTP 완료 대기를 하지 않습니다. 단일 인스턴스/무동작 COM 활성화 경로는 그대로입니다.

## 합치기와 재시도

- **진행 1건 + 대기 최신 1건**만 둡니다. 여러 Provider의 병렬 완료는 모두 관찰하되,
  송신 중 쌓인 중간 스냅샷은 마지막 것으로 합칩니다. 매 완료마다 별도 HTTP가 끝난다는 뜻은 아닙니다.
- 재시도는 **30초 → 2분 → 5분 → 15분**, 이후 15분 상한입니다.
  기한은 단조 시계로 계산하므로 단말 UTC 시각 이동으로 재시도가 몰리지 않습니다.
- 더 최신 대기 자료가 있으면 재시도 기한에 그것을 선택하고 새 seq를 예약합니다.
  없으면 **같은 본문·generatedAtUtc·seq**를 재전송합니다. 응답만 유실된 경우 수신기 중복 무시와 맞습니다.
- 2xx는 성공입니다(`applied:false` 중복 응답 포함). 응답 본문/오류 본문/ReasonPhrase는 읽지 않습니다.
  4xx와 리다이렉트는 해당 요청을 재시도하지 않습니다. 새 완료·하트비트·명시적 테스트는 별도 자료입니다.
  5xx·무응답·시간 초과는 재시도합니다. 파일 예약 실패도 HTTP와 별도 일반 사유로 재시도합니다.
- OFF에서는 자동 요청과 토큰 읽기가 0건입니다. **테스트 전송**은 사용자가 누른 1건만 허용하며
  OFF에서 실패해도 자동 재시도를 시작하지 않습니다. ON의 명시적 테스트는 기존 재시도 대기를
  우회할 수 있지만 진행 중인 HTTP와 병렬로 보내지는 않습니다.
- 화면은 마지막 전송 성공 시각·재시도 예정·일반화한 실패 사유만 보여줍니다.
  과거 성공 시각은 이번 실행 메모리에만 있으며 재시작하면 비어 있습니다.

## v1 수신 계약

`PUT /api/quota`, `OAI-Sites-Authorization: Bearer <서비스 토큰>`입니다.
Sites가 토큰을 검증·소비하며 서비스 요청에는 trusted visitor identity가 없습니다.
로그인 브라우저 PUT은 수신기가 거부합니다. 로그인한 소유자만 GET할 수 있습니다.
송신기는 GET·브라우저 쿠키·Windows 기본 인증을 사용하지 않습니다.

| 위치 | 허용 필드/값 |
|---|---|
| 봉투 | `schema="aiburgerclock.export"`, `schemaVersion=1`, `type="quota"`, `sourceId`, `seq`, `appVersion`, `generatedAtUtc`, `heartbeatSeconds=900`, `providers` |
| Provider (정확히 세 개) | `provider=Codex/Claude/Gemini`, `reading=ok/previous/none`, `lastSuccessUtc`, `nextCheckUtc`, `rows` |
| 행 | `id`, `label`, `usedPercent`, `resetsAtUtc`, `windowMinutes`, `isPrevious` |

- 시각은 UTC ISO 8601이며 null을 허용하는 시각은 null로 보냅니다.
- Provider 순서는 Codex → Claude → Gemini이고 행 순서/원본 창 ID는 유지합니다.
  모델 전용 주간 행도 같은 구조이며 모델 이름을 고정하지 않습니다.
- 읽기값 없음은 `none`, 빈 rows, lastSuccess null입니다. 0%를 만들어 내지 않습니다.
  실패 시 기존 값은 `previous`로 보내며 마지막 성공 시각을 하트비트 시각으로 바꾸지 않습니다.
  행의 이전 표시는 이전 조회값 또는 이미 지난 리셋을 뜻합니다.
- 수신기와 같은 필드 제약을 검사합니다: Provider별 최대 64행, 고유 ID 최대 512 UTF-16 단위,
  이름 최대 80, 유효 Unicode/제어문자 없음, 유한 사용률 0~100, 기간 null 또는 1~5,256,000분.
  기존 앱의 라벨/캐시 제한을 바꾸거나 이름을 몰래 자르지 않습니다. 계약을 벗어나면 송신만 실패합니다.
- DTO를 명시적으로 만들고 Windows 전용 소스 생성 `JsonSerializerContext`로 직렬화합니다.
  요금제·계정 ID·이메일·오류/CLI 원문·연속성/진단 필드는 보내지 않습니다.
- UTF-8 요청 본문은 **1MiB 이하**, HTTPS만, 요청 **15초**, 리다이렉트 금지입니다.
  Windows 기본 인증서/TLS 검증과 인증서 폐기 검사를 유지하고 검증 우회 callback은 없습니다.
- 수신기는 source별 최신 1건을 원자 UPSERT합니다. seq가 더 크고 생성 시각이 이전보다
  오래되지 않을 때만 갱신하며, 같은/과거 자료는 2xx로 무시합니다.
  서버보다 **5분 초과 미래 생성 시각은 4xx**입니다. 송신기가 서버 시각을 추측해 조작하지 않습니다.
  Mac이 후속 송신기를 만들면 설치별 별도 sourceId/seq로 같은 계약을 사용할 수 있습니다.

## 합성 검증과 미확인

- 가짜 HTTP로 2xx/4xx/5xx/리다이렉트/유실 응답/시간 초과·본문 제한을 검사합니다.
- 임시 파일로 source/seq 재시작 보존·원자 교체 실패·손상 파일/설정 OFF를 검사합니다.
- 실제 `AccountQuotaMonitor`와 가짜 CLI를 사용해 캐시/시작 제외와 40회 병렬 Provider 완료를 검사합니다.
  시간표·상태 조회·회복/조기 초기화 판정은 원본 그대로입니다.
- native smoke에서는 합성 설정 창, 가짜 자격 증명 교체, OFF 테스트, 느린 서버 중 UI timer와
  세 Provider 조회 완료, 재시도 표시를 확인합니다. 시험 토스트/등록은 만들지 않습니다.
- 기존 상태/한도 화면 PNG는 변경 전 고정 before 슬롯과 변경 후 after 슬롯으로 대조합니다.
  새 설정 창 이미지는 합성 자료라는 제목을 붙입니다.
- **미확인:** 실제 Sites 전송, 실제 Windows 자격 증명 read/replace, 실제 외부 앱의 절전/네트워크
  복귀·장시간 실행·수신 화면 갱신입니다. 이 단계에서 실제 계정 값이나 토큰을 전송하지 않습니다.
  실제 연결은 사용자가 외부에서 실행한 앱으로 3단계에서 확인합니다.

공통 제품 원본·공통 검사 목록·Mac 파일·사이트·버전·배포/운영 등록은 이 PR의 변경 범위가 아닙니다.
Mac native 검사는 이번 Windows 전용 변경의 병합 전 필수 항목이 아니며 후속 Mac 송신기에서 따로 합니다.
