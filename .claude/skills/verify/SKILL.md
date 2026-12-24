---
name: verify
description: 커밋 전이나 PR을 올리기 전에 변경 범위에 맞는 검사만 골라 실행합니다. 코드, 프로젝트 파일, 검사 데이터, tools, 훅을 바꿨을 때 사용합니다. 앱은 띄우지 않습니다.
---

# 변경 검증

바꾼 파일을 보고 아래 표에서 해당하는 검사만 실행합니다. 규칙의 기준은 [AGENTS.md](../../../AGENTS.md)의 "빌드"·"검사"·"PR 확인 범위"입니다.

## 1. 범위 고르기

`git status --short`와 `git diff HEAD --stat`으로 바뀐 파일을 확인합니다. 여러 줄에 해당하면 각 줄의 검사를 합쳐 한 번씩 실행합니다.

| 바뀐 파일 | 실행할 검사 |
|---|---|
| 모든 변경(문서 포함) | A |
| `tools/*.py`, `.claude/hooks/`, `.claude/settings.json` | A, B |
| 루트의 `.cs`·`.csproj`·`.sln`·`app.manifest`, `Properties/`, `Shared.Tests/`, `testdata/` | A, C, D |
| 공통 원본(`Shared/SharedSources.props`와 그 목록의 파일), `global.json` | A, C, D, E |
| `Mac/`의 코드·프로젝트·`Info.plist`·이미지·`build.sh`·`tools/` | A, E |
| Windows 전용 동작, `*.ps1` | 위에서 고른 검사와 F |

통과한 뒤 파일이 바뀌지 않았으면 같은 검사를 다시 실행하지 않습니다.

## 2. 검사 명령

저장소 루트에서 실행합니다.

**A. 저장소 불변 조건** (1초 이내). 추적 중인 파일만 검사하므로 새 파일은 `git add`한 뒤 실행합니다.

```sh
python3 -B tools/check_repo_invariants.py
```

**B. 도구 검사** (약 3초)

```sh
python3 -B tools/test_check_repo_invariants.py && python3 -B tools/test_guard_mac_repo_build.py
```

**C. 공통 검사** (실측 클라우드 12~25초, Mac 14초). 마지막 줄이 `PASS ALL SHARED: … assertions`여야 합니다.

```sh
dotnet run --project Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release --property:TreatWarningsAsErrors=true
```

**D. Windows 컴파일** (클라우드 실측 약 13초). 경고 0, 오류 0이어야 합니다. 실행 검사가 아닙니다.

```sh
dotnet build AiBurgerClock.csproj -c Release -warnaserror -p:EnableWindowsTargeting=true
```

**E. Mac 빌드** (macOS만, 실측 48초). 커밋마다 하지 않고, 푸시하기 전 마지막 상태에서 한 번 실행합니다. 저장소 경로에서 빌드하면 실행 중인 앱의 번들이 덮어써지므로 임시 사본을 씁니다. `Mac/build.sh`가 C도 함께 실행하므로 C를 따로 돌리지 않아도 됩니다. `Mac/build.sh`를 바꿨으면 `bash Mac/tools/check-build-script.sh`도 실행합니다.

```sh
copy="$(mktemp -d)" && echo "사본: $copy" && rsync -a --exclude bin --exclude obj --exclude dist --exclude artifacts ./ "$copy/" && (cd "$copy" && bash Mac/build.sh)
```

종료 코드 0을 확인합니다. 결과를 확인한 뒤 직접 만든 사본만 지웁니다.

**F. Windows 실행 검사**. 여기서 실행하지 않습니다. `build.ps1`, `--self-test`, `--smoke-test`는 Windows 담당이 PR HEAD로 실행하므로 PR 본문에 확인 항목으로 적습니다.

## 3. 하지 않는 것

- 앱 실행과 `--smoke-test`는 이 스킬에서 하지 않습니다. 사용자 화면에 창과 알림이 뜹니다. Mac smoke는 작업의 마지막 확인으로 1~2회만, [Mac/README](../../../Mac/README.md)의 절차대로 따로 실행합니다.
- `--check-quotas`, `--check-providers`, 알림 등록·해제, 배포 스크립트를 실행하지 않습니다.
- 검사를 통과시키려고 검사를 건너뛰거나 기대값을 바꾸지 않습니다.

## 4. SDK가 없을 때

`dotnet`이 없는 클라우드 세션(Ubuntu 24.04)에서는 배포판 패키지를 설치합니다.

```sh
apt-get update && apt-get install -y dotnet-sdk-10.0
```

사용자 PC에는 SDK를 설치하지 않고 사용자에게 알립니다. 실행하지 못한 검사는 "미실행"과 이유를 적습니다.

## 5. 결과 보고

실행한 검사와 수치(assertion 수, 경고·오류 수), 실행하지 않은 검사와 이유를 적습니다. 실패하면 커밋하지 않고 원인을 고친 뒤 실패한 검사부터 다시 실행합니다.
