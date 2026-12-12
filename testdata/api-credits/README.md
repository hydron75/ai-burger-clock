# Synthetic API Credit Page Fixtures

이 폴더의 모든 텍스트 파일은 실제 계정과 무관한 **합성 데이터(synthetic data)**입니다.
실제 금액, 조직명, 결제 계정 ID, 크레딧 ID, 만료 시각을 포함하지 않습니다.

- `claude-ko-promo.txt`: Claude Billing 한국어 화면(구매 잔액 0 + 프로모션 크레딧 1건)
- `claude-en-purchased-and-promo.txt`: Claude Billing 영어 화면(구매 잔액 + 프로모션 크레딧 복수 건)
- `openai-credit-grants.txt`: OpenAI Credit Grants 화면(`Available` 2건 + `Inactive` 1건, `US$` 표기)
- `openai-all-expired.txt`: OpenAI Credit Grants 화면(`Expired`/`Inactive`만 존재, 잔여 0)
- `google-ko-cloud-credits.txt`: Google Cloud Billing 한국어 화면(원화 활성 크레딧 2건, 다중 줄 탭 셀)
- `google-en-cloud-credits.txt`: Google Cloud Billing 영어 `?hl=en` 화면(USD 활성 1건 + 만료 1건)
- `challenge-cloudflare.txt`: Cloudflare/Turnstile 봇 검증 화면
