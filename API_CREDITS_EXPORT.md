# API 크레딧 모바일 사이트 송수신 계약 (v2, v1 하위 호환)

Windows 앱에서 조회한 API 크레딧(`Claude` · `OpenAI` · `GoogleAi`)을 개인 비공개 모바일 조회 사이트(Sites)를 거쳐 아이폰과 macOS 앱에서 읽기 전용으로 조회하기 위한 공통 계약입니다.

- 기존 구독 한도 송신 계약([WINDOWS_QUOTA_EXPORT.md](WINDOWS_QUOTA_EXPORT.md), `PUT /api/quota`, `schemaVersion=3`, 15분 하트비트)과는 **완전히 분리**합니다.
- 공용 합성 테스트 데이터는 v2 [testdata/api-credits-export-v2/cases.json](testdata/api-credits-export-v2/cases.json)과 하위 호환 v1 [testdata/api-credits-export-v1/cases.json](testdata/api-credits-export-v1/cases.json)입니다. Windows 송신기, 모바일 사이트, Mac 수신기 모두 같은 파일로 계약 일치를 검증합니다.
- 이 문서와 테스트 데이터에는 합성 값만 사용합니다. 실제 잔액·만료일·계정 ID·이메일·토큰은 적지 않습니다.

## 엔드포인트와 인증

사이트 기본 주소는 HTTPS origin만 허용합니다(경로·쿼리·fragment·사용자 정보 금지, 최대 2,048자, 합성 예: `https://quota.example.test`).

| 경로 | 메서드 | 인증 | 용도 |
|---|---|---|---|
| `/api/api-credits` | `PUT` | `OAI-Sites-Authorization: Bearer <서비스 토큰>` | Windows 앱이 최신 API 크레딧 스냅샷을 저장 |
| `/api/api-credits` | `GET` | `OAI-Sites-Authorization: Bearer <서비스 토큰>` | Mac 앱이 저장된 최신 스냅샷을 읽기 전용으로 조회 |

- **단일 서비스 토큰(Sites 제약):** ChatGPT Sites는 사이트당 서비스 토큰을 하나만 지원하며 인증 헤더를 Worker에 전달하기 전에 소비합니다. 따라서 같은 비공개 사이트의 단일 서비스 토큰을 본인 기기(Windows 자격 증명 저장소 · Mac Keychain)에서 함께 사용합니다. 서비스 토큰의 `GET` 허용은 `/api/api-credits`로 한정하고, `/api/quota`·`/api/status`·홈은 계속 `403`으로 차단해 소유자 브라우저 전용으로 유지합니다.
- **브라우저 조회:** 모바일 사이트의 로그인한 소유자 화면은 기존 브라우저 세션으로 저장된 스냅샷을 함께 표시할 수 있으며, 로그인 브라우저의 `PUT`은 거부합니다.
- **전송 보안:** HTTPS 전용, 리다이렉트 금지(`AllowAutoRedirect=false`), 쿠키/기본 인증 미사용, OS 기본 TLS 검증 유지(Windows는 온라인 인증서 폐기 검사 포함, 인증서 검증 우회 금지), 요청 타임아웃 15초, 본문 크기 최대 **64 KiB(65,536B)**.
- **토큰 보관:** Windows는 Windows 자격 증명 저장소, Mac은 Keychain에만 저장하며 설정 파일·SQLite·로그·진단 파일에 토큰이나 본문을 남기지 않습니다.

## JSON 스키마 (`schemaVersion = 2`, v1 읽기 호환)

`PUT /api/api-credits` 요청 본문과 `GET /api/api-credits` 200 응답 본문은 동일한 JSON 객체입니다. Windows 송신기는 `schemaVersion = 2`를 전송하고, 모바일 사이트와 Mac 수신기는 전환 기간 동안 **`schemaVersion = 1`과 `2`를 모두 허용**합니다(v1 수신 시 `grantedAtUtc = null`, `groupId = null`로 처리).

| 위치 | 허용 필드 | 규칙 |
|---|---|---|
| 봉투 | `schema`, `schemaVersion`, `type`, `sourceId`, `seq`, `appVersion`, `generatedAtUtc`, `providers` | `schema="aiburgerclock.export"`, `schemaVersion=2`(수신기 v1 호환), `type="api-credits"`, `sourceId`는 소문자 하이픈 UUID(`D`), `seq`는 `1..9007199254740991`, `appVersion`은 제어문자 없는 1~64자, `generatedAtUtc`는 명시적 UTC ISO 8601(`Z` 또는 `+00:00`) |
| `providers` | 정확히 3개 | 고정 순서 **`Claude` → `OpenAI` → `GoogleAi`** (중복·누락·순서 변경 불가) |
| Provider 항목 | `provider`, `state`, `checkedAtUtc`, `currency`, `totalAvailable`, `soonestExpiryUtc`, `buckets` | `state`는 `"ok"`, `"none"`, `"off"`, `"loginRequired"` 중 하나 |
| `buckets[]` (v2) | `kind`, `currency`, `remainingAmount`, `grantedAmount`, `expiresAtUtc`, `grantedAtUtc`, `groupId` | 최대 64개. `kind`는 `"purchased"`, `"promotional"`, `"cloudCredit"` 중 하나. `grantedAtUtc`는 `null` 또는 명시적 UTC ISO 8601. `groupId`는 `null` 또는 `1..64` 정수(같은 이름의 반복 크레딧을 이름 없이 묶기 위한 비식별 번호) |
| `buckets[]` (v1 호환) | `kind`, `currency`, `remainingAmount`, `grantedAmount`, `expiresAtUtc` | v1에서는 `grantedAtUtc`·`groupId` 필드를 포함하지 않음 |

### 상태별 규칙

- `state == "ok"`
  - `checkedAtUtc`는 Windows가 해당 제공사에서 실제로 조회에 성공한 시각(명시적 UTC)입니다. 사이트 수신 시각이나 Mac 조회 시각으로 덮어쓰지 않습니다.
  - `currency`는 대문자 ISO 3자리 통화 코드(`[A-Z]{3}`)이며 모든 버킷의 `currency`가 일치해야 합니다.
  - `totalAvailable`과 각 버킷의 `remainingAmount`·`grantedAmount`(null 허용)는 `0..1_000_000_000_000` 범위입니다.
  - 모든 버킷의 `remainingAmount` 합계는 `totalAvailable`과 정확히 같아야 합니다.
  - `soonestExpiryUtc`는 `remainingAmount > 0`이고 `expiresAtUtc != null`인 버킷 중 가장 이른 시각(UTC)과 정확히 같아야 하며, 없으면 `null`입니다.
  - v2의 `grantedAtUtc`는 결제 페이지의 시작/부여/수령 날짜(명시적 UTC)이며 없으면 `null`입니다.
  - v2의 `groupId`는 이름이 있는 버킷 중 같은 `(kind, name, currency)`에 같은 정수(`1..64`)를 부여하며, 이름이 없는 버킷은 `null`입니다.
- `state`가 `"none"` · `"off"` · `"loginRequired"`인 경우
  - `checkedAtUtc`, `currency`, `totalAvailable`, `soonestExpiryUtc`는 모두 `null`, `buckets`는 `[]`여야 합니다.
  - `loginRequired` 전환 시 이전 잔액은 절대 보내지 않습니다.

### 허용 목록 외 필드 제외(개인정보 보호)

다음 필드는 와이어 형식에 포함하지 않으며, 파서와 사이트 수신기는 알 수 없는 필드가 들어오면 거부합니다.

- `AccountLabel` (계정/조직 이름)
- 버킷 `Name` (프로모션·크레딧 이름 — 대신 비식별 정수 `groupId`만 사용)
- Google 결제 계정 ID (`GoogleBillingAccountId`)
- 오류 원문, 진단 규칙 문자열, 쿠키·토큰, 페이지 HTML/텍스트

## 송신·수신 수명 규칙

- **수동 전용 유지:** API 크레딧은 자동 폴링을 하지 않습니다.
  - Windows 송신기는 사용자가 API 크레딧을 수동 조회해 결과가 확정되거나, 제공사를 끄기/로그아웃할 때만 `PUT /api/api-credits`를 보냅니다(15분 하트비트 없음).
  - Mac 수신기는 자동 폴링을 하지 않고 사용자가 **"지금 조회"**를 눌렀을 때만 `GET /api/api-credits`를 호출합니다.
- **수신기 응답 처리 (`GET /api/api-credits`):**
  - `200 OK`: 본문을 최대 64 KiB까지 읽고 [`ApiCreditExportContract.ParseEnvelope`](ApiCreditExport.cs)로 엄격 검증합니다.
  - `204 No Content` / `404 Not Found`: 아직 Windows에서 송신된 스냅샷이 없는 정상 빈 상태(`Empty`)로 처리합니다.
  - `401` / `403`: 토큰 인증 실패(`Unauthorized`, 본문 미출력).
  - `3xx`: 리다이렉트 거부(`Redirect`).
  - `5xx` / 시간 초과 / 네트워크 오류: 일시 실패로 처리하고 기존 로컬 캐시가 있으면 그대로 유지합니다.
- **오래된 값 및 만료 판정:** Mac과 모바일 사이트 모두 수신 시각이 아니라 `checkedAtUtc`를 기준으로 기존 공통 규칙(24시간 경과 시 이전 값 표시, 만료 시각 지난 활성 버킷이 있으면 `만료된 항목 포함 · 다시 조회 필요` 표시)을 그대로 적용합니다.
- **순서 보장 (`PUT`):** 사이트는 `sourceId`별로 `seq`가 기존보다 크고 `generatedAtUtc`가 이전보다 과거가 아닐 때만 원자 UPSERT하며, 중복/과거 `seq`는 `2xx`로 무시하고 서버 시각보다 5분 초과 미래 `generatedAtUtc`는 `4xx`로 거부합니다.
