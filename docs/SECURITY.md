# 보안 원칙과 위협 모델

앱이 지키는 것, 막는 방법, 남는 위험을 정리합니다. 2026-12-24의 코드와 문서로 확인했으며 추정은 "(추정)"으로 표시합니다. 외부 보안 감사를 받은 결과가 아닙니다.

## 신고할 때

이 저장소는 공개 상태입니다. 이슈나 PR에 토큰, 실제 한도와 잔액, 계정 ID, 이메일, 사이트 주소, DB, 로그 원문을 올리지 마세요. 비공개 신고 창구는 아직 없습니다. 민감한 내용이 필요한 문제라면 공개 이슈에는 내용을 빼고 연락 방법만 요청해 주세요.

## 지켜야 할 것

| 대상 | 위치 |
|---|---|
| 모바일 사이트 서비스 토큰 | Windows 자격 증명 저장소, Mac Keychain |
| Gemini·결제 페이지 로그인 세션 | Provider별 앱 전용 WebView2 프로필, WebKit 저장소 |
| 사용 기록·메모·상태 이력·한도·크레딧 캐시 | 사용자 폴더의 SQLite DB |
| Google 결제 계정 ID | DB 옆 로컬 설정 파일 |
| CLI 로그인 | 각 공식 CLI가 관리하며 앱은 읽지 않음 |
| 운영 실행 파일과 사용자 데이터 | 배포 PC |

## 경계별 위협과 대책

| 경계 | 위협 | 대책 | 근거 |
|---|---|---|---|
| 공식 상태 응답 | 변조되거나 너무 큰 응답, 본문 속 링크 | HTTP 응답 4 MiB 제한, RSS의 DTD와 외부 참조 금지, 판정할 수 없으면 UNKNOWN, 브라우저는 코드에 고정한 주소만 열기. AI Studio는 로그인 없는 숨은 WebView로 고정 주소만 읽고 글자 수를 제한 | [ProviderStatusClient.cs](../ProviderStatusClient.cs), [XaiStatusFeed.cs](../XaiStatusFeed.cs), [ProviderStatusPages.cs](../ProviderStatusPages.cs), [AiStudioStatusPage.cs](../AiStudioStatusPage.cs) |
| 공식 CLI 실행 | 명령 주입, 의도하지 않은 모델 호출, 끝나지 않는 실행 | 셸 없이 절대 경로와 고정 인자로 실행, 출력 크기와 시간 제한, 앱이 띄운 프로세스만 종료. Claude는 훅·MCP·도구를 끄고 턴 0 | [AccountQuotaClient.cs](../AccountQuotaClient.cs) |
| 로그인 WebView | 권한 요청, 다운로드, 외부 앱 실행, 다른 페이지 읽기 | Windows는 권한·다운로드·외부 앱 실행을 거부하고, Mac은 새 창과 카메라·마이크를 거부하며 주 프레임은 HTTPS 이동만 허용. 결제 화면은 허용한 HTTPS 주소와 경로에서만 읽음. 쿠키와 토큰을 꺼내지 않음 | [WindowsWebProfile.cs](../WindowsWebProfile.cs), [MacGeminiWebKit.cs](../Mac/MacGeminiWebKit.cs), [ApiCreditPages.cs](../ApiCreditPages.cs) |
| 모바일 사이트 송수신 | 토큰 유출, 다른 서버로 전달, 과다 정보 전송 | 기본 꺼짐, HTTPS만 허용, 리다이렉트와 쿠키 금지, OS 인증서 검증 유지, 정해진 필드만 전송. 계정과 크레딧 이름, 계정 ID, 오류 원문은 제외. 한도 행 이름은 전송 | [WINDOWS_QUOTA_EXPORT](../WINDOWS_QUOTA_EXPORT.md), [API_CREDITS_EXPORT](../API_CREDITS_EXPORT.md) |
| 로컬 기록 | 로그에 민감 정보가 남음 | 토큰, 전송 본문, CLI 원문을 저장하지 않음. 진단 파일은 크기를 제한하고 한도 조회 실패는 분류 코드로 기록. 공식 상태 조회 실패는 짧은 예외 문구가 DB에 남음 | [QuotaFailure.cs](../QuotaFailure.cs), [DiagnosticLogFile.cs](../DiagnosticLogFile.cs) |
| 배포와 개발 도구 | 잘못된 실행 파일로 교체, 데이터 손상, 실행 중인 앱 덮어쓰기 | 후보 해시 대조, 교체 전 백업, 정해진 예약 작업만 사용, 저장소 경로의 Mac 빌드 차단 훅 | [WINDOWS_DEPLOYMENT](../WINDOWS_DEPLOYMENT.md), [AGENTS](../AGENTS.md#windows-배포) |
| 공개 저장소 | 계정 정보나 비밀값이 커밋됨 | 합성 데이터만 사용, DB·로그·인증 파일을 `.gitignore`로 제외, 게시 전 확인 | [AGENTS](../AGENTS.md#공개-저장소-계정-정보-보호) |

## 남는 위험

- **같은 사용자 권한의 악성 프로그램은 막지 못합니다.** DB와 로그, 설정 파일을 앱이 따로 암호화하지 않습니다. 메모에 민감한 내용을 적지 않습니다.
- **PATH의 CLI를 신뢰합니다.** CLI 파일이 바꿔치기되면 앱이 그 파일을 실행할 수 있습니다. 앱은 CLI의 서명을 확인하지 않습니다.
- **`agy`는 설정을 완전히 격리하지 못합니다.** 사용자의 훅과 MCP 설정을 읽을 수 있습니다([설명](../GEMINI_ANTIGRAVITY_QUOTAS.md)).
- **배포 파일에 공인 서명이 없습니다.** Mac 앱은 ad-hoc 서명이고 App Sandbox를 쓰지 않습니다. Windows 빌드 스크립트에는 코드 서명 단계가 없습니다. 배포 영수증은 해시 대조용이며 로컬 파일을 바꿀 수 있는 공격자를 인증하지 않습니다.
- **모바일 사이트는 토큰 하나를 여러 기기에서 함께 씁니다.** 토큰이 새면 크레딧 조회와 한도·크레딧 송신에 쓰일 수 있으므로 Sites에서 토큰을 바꿔야 합니다. 송신을 꺼도 사이트가 이미 받은 값은 남을 수 있습니다.
- **공개 커밋 이력은 되돌리기 어렵습니다.** 비밀값이 올라가면 커밋을 지우기 전에 그 값부터 폐기합니다.

## 바꿀 때 확인할 것

다음 중 하나라도 바뀌면 이 문서를 함께 고치고 PR 본문에 적습니다.

- 새로 저장하거나 외부로 보내는 항목
- 새로 접속하는 주소나 실행하는 프로그램
- 로그인 세션, 토큰, 자격 증명을 다루는 방식
- 기본값이 꺼짐에서 켜짐으로 바뀌는 기능
