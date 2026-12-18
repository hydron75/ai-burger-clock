# API 크레딧 모바일 사이트 송수신 계약 (v3, v1·v2 수신 호환)

Windows 앱에서 조회한 API 크레딧(`Claude` · `OpenAI` · `GoogleAi`)을 개인 비공개 모바일 조회 사이트(Sites)를 거쳐 아이폰과 macOS 앱에서 읽기 전용으로 조회하기 위한 공통 계약입니다.

- 기존 구독 한도 송신 계약([WINDOWS_QUOTA_EXPORT.md](WINDOWS_QUOTA_EXPORT.md), `PUT /api/quota`, `schemaVersion=3`, 15분 하트비트)과는 **완전히 분리**합니다.
- 공용 합성 테스트 데이터는 [v3](testdata/api-credits-export-v3/cases.json), v2 [testdata/api-credits-export-v2/cases.json](testdata/api-credits-export-v2/cases.json)과 하위 호환 v1 [testdata/api-credits-export-v1/cases.json](testdata/api-credits-export-v1/cases.json)입니다. Windows 송신기, 모바일 사이트, Mac 수신기 모두 같은 파일로 계약 일치를 검증합니다.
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

## JSON 스키마 (`schemaVersion = 3`, v1·v2 읽기 호환)

Windows는 v3를 송신합니다. 사이트는 v1·v2·v3를 각각 검증해 원본으로 저장하고 소유자 브라우저에 원본을 반환합니다. Mac은 OpenAI만 원격으로 읽습니다. 서비스 토큰 GET은 항상 v2로 반환합니다. v3에서는 각 버킷의 `googleCreditCategory` 키를 제거하고 v1에서는 `grantedAtUtc`·`groupId`를 null로 채우며, 버전을 2로 맞춥니다. 잔액·만료·시각·순번은 바꾸지 않습니다. v3 GET 협상은 보류합니다.

| 위치 | 허용 필드 | 규칙 |
|---|---|---|
| 봉투 | `schema`, `schemaVersion`, `type`, `sourceId`, `seq`, `appVersion`, `generatedAtUtc`, `providers` | `schema="aiburgerclock.export"`, `schemaVersion=3`(수신기 v1·v2 호환), `type="api-credits"`, `sourceId`는 소문자 하이픈 UUID(`D`), `seq`는 `1..9007199254740991`, `appVersion`은 제어문자 없는 1~64자, `generatedAtUtc`는 명시적 UTC ISO 8601(`Z` 또는 `+00:00`) |
| `providers` | 정확히 3개 | 고정 순서 **`Claude` → `OpenAI` → `GoogleAi`** (중복·누락·순서 변경 불가) |
| Provider 항목 | `provider`, `state`, `checkedAtUtc`, `currency`, `totalAvailable`, `soonestExpiryUtc`, `buckets` | `state`는 `"ok"`, `"none"`, `"off"`, `"loginRequired"` 중 하나 |
| `buckets[]` (v3) | v2의 7개 필드와 `googleCreditCategory` | 키 필수. `"monthly"`, `"vertexTrial"`, `"other"`, `null`만 허용 |
| `buckets[]` (v2) | `kind`, `currency`, `remainingAmount`, `grantedAmount`, `expiresAtUtc`, `grantedAtUtc`, `groupId` | 최대 64개. `kind`는 `"purchased"`, `"promotional"`, `"cloudCredit"` 중 하나. `grantedAtUtc`는 `null` 또는 명시적 UTC ISO 8601. `groupId`는 `null` 또는 `1..64` 정수(같은 이름의 반복 크레딧을 이름 없이 묶기 위한 비식별 번호) |
| `buckets[]` (v1 호환) | `kind`, `currency`, `remainingAmount`, `grantedAmount`, `expiresAtUtc` | v1에서는 `grantedAtUtc`·`groupId` 필드를 포함하지 않음 |

### Google 분류와 표시

- Windows는 GoogleAi의 `cloudCredit` 이름 양끝 공백을 제거하고 대소문자를 무시합니다. 전체가 `Welcome credit`이면 `vertexTrial`, `CREDIT_TYPE_MONTHLY`를 포함하면 `monthly`, 나머지 이름은 `other`입니다. 이름이 없거나 공백이면 null입니다. 다른 제공사나 종류에는 null만 허용합니다. 이름 원문·해시·영구 식별자는 전송하지 않습니다.
- 송신 합계와 가장 이른 만료는 체험을 포함한 전체 기준입니다. 화면의 대표 잔액·지급액·첫 만료만 Vertex 체험을 제외합니다. 따라서 `other`와 분류가 `null`인 항목도 대표 잔액과 첫 만료 계산에 포함합니다. 체험만 있으면 대표 잔액은 0이며 Danger를 유지합니다. 분류 정보가 전혀 없으면 전체 기준을 유지합니다.
- 월 지급분은 만료일·그룹 번호가 달라도 통화별 한 막대로 합치고 경과선을 숨깁니다. Vertex 체험은 별도로 표시합니다. other와 미분류는 월 지급분으로 합치지 않고 기존 그룹·KST 만료일 기준을 따릅니다.
- 합성 사례의 `expectedGoogleRow`는 화면에 표시할 대표 잔액과 첫 만료의 기대값입니다. 송신 본문(`body`)에는 넣지 않습니다.
- v2 사례의 `invalid-schema-version-3`은 버킷 없는 전부 꺼짐 상태이므로 v3 수신기에서는 유효합니다. 버전별 필드 누락·추가, 잘못된 분류와 미지원 버전은 거부합니다.

### 상태별 규칙

- `state == "ok"`
  - `checkedAtUtc`는 Windows가 해당 제공사에서 실제로 조회에 성공한 시각(명시적 UTC)입니다. 사이트 수신 시각이나 Mac 조회 시각으로 덮어쓰지 않습니다.
  - `currency`는 대문자 ISO 3자리 통화 코드(`[A-Z]{3}`)이며 모든 버킷의 `currency`가 일치해야 합니다.
  - `totalAvailable`과 각 버킷의 `remainingAmount`·`grantedAmount`(null 허용)는 `0..1_000_000_000_000` 범위입니다.
  - 모든 버킷의 `remainingAmount` 합계는 `totalAvailable`과 정확히 같아야 합니다.
  - `soonestExpiryUtc`는 `remainingAmount > 0`이고 `expiresAtUtc != null`인 버킷 중 가장 이른 시각(UTC)과 정확히 같아야 하며, 없으면 `null`입니다.
  - v2·v3의 `grantedAtUtc`는 결제 페이지의 시작/부여/수령 날짜(명시적 UTC)이며 없으면 `null`입니다.
  - v2·v3의 `groupId`는 이름이 있는 버킷 중 같은 `(kind, name, currency)`에 같은 정수(`1..64`)를 부여하며, 이름이 없는 버킷은 `null`입니다.
- `state`가 `"none"` · `"off"` · `"loginRequired"`인 경우
  - `checkedAtUtc`, `currency`, `totalAvailable`, `soonestExpiryUtc`는 모두 `null`, `buckets`는 `[]`여야 합니다.
  - `loginRequired` 전환 시 이전 잔액은 절대 보내지 않습니다.

### 허용 목록 외 필드 제외(개인정보 보호)

다음 필드는 와이어 형식에 포함하지 않으며, 파서와 사이트 수신기는 알 수 없는 필드가 들어오면 거부합니다.

- `AccountLabel` (계정/조직 이름)
- 버킷 `Name` (프로모션·크레딧 이름 — 비식별 그룹 번호와 허용된 분류만 사용)
- Google 결제 계정 ID (`GoogleBillingAccountId`)
- 오류 원문, 진단 규칙 문자열, 쿠키·토큰, 페이지 HTML/텍스트

## 송신·수신 수명 규칙

- 매시간 Windows는 11분, Mac은 32분에 자동 조회합니다. 제공사별 하루 30회(KST 자정 초기화), 수동 조회 대기 60초입니다. Windows는 조회 완료·끄기·로그아웃 때 송신하며 별도의 15분 하트비트는 없습니다.
- **전환 순서**는 공통 PR 검증·병합 → 사이트 선배포와 기존 Mac OpenAI 조회 확인 → Windows v3 송신 배포입니다. 복귀 시 먼저 Windows 송신을 v2로 되돌리고 `sourceId`·`seq`를 이어 갑니다. v3 송신을 중단하고 v2 스냅샷 수신을 확인한 뒤 사이트를 되돌립니다.
- **수신기 응답 처리 (`GET /api/api-credits`):**
  - `200 OK`: 본문을 최대 64 KiB까지 읽고 [`ApiCreditExportContract.ParseEnvelope`](ApiCreditExport.cs)로 엄격 검증합니다.
  - `204 No Content` / `404 Not Found`: 아직 Windows에서 송신된 스냅샷이 없는 정상 빈 상태(`Empty`)로 처리합니다.
  - `401` / `403`: 토큰 인증 실패(`Unauthorized`, 본문 미출력).
  - `3xx`: 리다이렉트 거부(`Redirect`).
  - `5xx` / 시간 초과 / 네트워크 오류: 일시 실패로 처리하고 기존 로컬 캐시가 있으면 그대로 유지합니다.
- **오래된 값 및 만료 판정:** Mac과 모바일 사이트 모두 수신 시각이 아니라 `checkedAtUtc`를 기준으로 기존 공통 규칙(24시간 경과 시 이전 값 표시, 만료 시각 지난 활성 버킷이 있으면 `만료된 항목 포함 · 다시 조회 필요` 표시)을 그대로 적용합니다.
- **순서 보장 (`PUT`):** 사이트는 `sourceId`별로 `seq`가 기존보다 크고 `generatedAtUtc`가 이전보다 과거가 아닐 때만 원자 UPSERT하며, 중복/과거 `seq`는 `2xx`로 무시하고 서버 시각보다 5분 초과 미래 `generatedAtUtc`는 `4xx`로 거부합니다.
