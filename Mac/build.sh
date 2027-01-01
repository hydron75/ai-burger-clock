#!/usr/bin/env bash
set -euo pipefail

task_quit_running=false
task_allow_xcode_mismatch=false
for task_arg in "$@"; do
  case "$task_arg" in
    --quit-running) task_quit_running=true ;;
    --allow-xcode-mismatch) task_allow_xcode_mismatch=true ;;
    *)
      echo "지원 옵션:" >&2
      echo "  --quit-running          이 bundle로 실행 중인 앱을 묻지 않고 종료한 뒤 빌드" >&2
      echo "  --allow-xcode-mismatch  Xcode와 .NET macOS 워크로드가 요구하는 Xcode 버전이 다를 때 그 버전 검사만 건너뜀" >&2
      echo "                          (기본 꺼짐. 켜면 경고와 로그를 남기며 두 버전을 MACOS_PORT에 기록해야 함: Mac/README 참조)" >&2
      exit 2
      ;;
  esac
done

# $1 text of `xcodebuild -version`, $2 true when --allow-xcode-mismatch was given.
# Echoes: ok (Xcode 27) | not27-allowed (a newer major, and the caller explicitly allowed a mismatch) | not27-blocked.
task_xcode_major_gate() {
  local major
  major="$(printf '%s\n' "$1" | awk 'NR == 1 { split($2, v, "."); print v[1] }')"
  if [[ "$1" == Xcode\ 27* ]]; then
    echo ok
  elif [[ "$2" == true && "$major" =~ ^[0-9]+$ && "$major" -gt 27 ]]; then
    # Only a NEWER major can plausibly carry the macOS 27 SDK; an older Xcode never can.
    echo not27-allowed
  else
    echo not27-blocked
  fi
}

echo "AI Burger Clock macOS 빌드 준비를 확인합니다."
task_script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
task_app="$task_script_dir/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"

if [[ "$(uname -s)" != "Darwin" || "$(uname -m)" != "arm64" ]]; then
  echo "Apple Silicon macOS에서 실행하세요. Windows/Linux 빌드는 네이티브 검증이 아닙니다." >&2
  exit 2
fi
if [[ "$EUID" -eq 0 ]]; then
  echo "앱 빌드는 sudo 없이 실행하세요. 관리자 권한은 workload 설치 때만 필요할 수 있습니다." >&2
  exit 2
fi

# A build rewrites the bundle in place. An app running from that bundle can then read replaced
# code or resources (macOS may kill it on a code-signature mismatch), so never overwrite it silently.
# Only processes started from this exact bundle count; a copy in /Applications is not touched.
task_executables=(
  "$task_app/Contents/MacOS/AI Burger Clock"
  "$(cd -- "$task_script_dir" && pwd -P)/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app/Contents/MacOS/AI Burger Clock"
)
# Fails when the process list cannot be read: callers then treat the app as possibly running.
task_running_pids() {
  local pid command listing
  listing="$(/bin/ps -axo pid=,comm=)" || return 1
  while read -r pid command; do
    if [[ "$command" == "${task_executables[0]}" || "$command" == "${task_executables[1]}" ]]; then
      printf '%s\n' "$pid"
    fi
  done <<< "$listing"
}
# Stops (or asks to stop) an app running from the bundle about to be rewritten. It runs twice: at the start,
# and again right before the compile, because Shared.Tests take a while and the app can be started meanwhile.
task_ensure_app_not_running() {
  local task_pids task_pid_list task_quit task_answer
  if ! task_pids="$(task_running_pids)"; then
    echo "프로세스 목록을 읽지 못해 실행 중인 앱이 없는지 확인할 수 없습니다. 빌드를 시작하지 않았습니다." >&2
    exit 2
  fi
  if [[ -n "$task_pids" ]]; then
    task_pid_list="$(printf '%s' "$task_pids" | tr '\n' ' ')"
    echo "실행 중인 AI Burger Clock(PID ${task_pid_list% })이 빌드할 bundle을 사용 중입니다: $task_app" >&2
    task_quit=false
    if [[ "$task_quit_running" == true ]]; then
      task_quit=true
    elif [[ -t 0 ]]; then
      # EOF (Ctrl-D) counts as No instead of ending the script through set -e.
      read -r -p "종료하고 빌드할까요? [y/N] " task_answer || task_answer=""
      if [[ "$task_answer" == [yY] || "$task_answer" == [yY][eE][sS] ]]; then
        task_quit=true
      fi
    else
      echo "대화형 터미널이 아니어서 묻지 않고 멈춥니다. 앱을 메뉴바 아이콘 오른쪽 클릭 → 종료로 닫은 뒤 다시 실행하거나, --quit-running으로 종료 후 빌드하세요." >&2
      exit 2
    fi
    if [[ "$task_quit" != true ]]; then
      echo "빌드를 시작하지 않았습니다. 앱을 종료한 뒤 다시 실행하세요." >&2
      exit 2
    fi
    # A normal quit request (NSRunningApplication terminate) to exactly these PIDs, never by bundle id:
    # another copy of the app may be running elsewhere. The app finishes pending writes before it exits.
    echo "앱에 종료를 요청합니다..."
    # shellcheck disable=SC2086 # One argument per PID.
    if ! /usr/bin/osascript - $task_pids <<'APPLESCRIPT'
use framework "AppKit"
on run argv
  repeat with pidText in argv
    set target to current application's NSRunningApplication's runningApplicationWithProcessIdentifier:(pidText as integer)
    if target is missing value then error "PID " & pidText & " is not a running application."
    if not ((target's terminate()) as boolean) then error "PID " & pidText & " did not accept the quit request."
  end repeat
end run
APPLESCRIPT
    then
      echo "종료 요청에 실패했습니다. 앱을 직접 종료한 뒤 다시 실행하세요. 빌드를 시작하지 않았습니다." >&2
      exit 2
    fi
    # A failed process listing counts as still running.
    for _ in $(seq 1 40); do
      if task_pids="$(task_running_pids)" && [[ -z "$task_pids" ]]; then break; fi
      sleep 0.5
    done
    if ! task_pids="$(task_running_pids)" || [[ -n "$task_pids" ]]; then
      echo "20초 안에 앱이 종료되지 않았습니다. 앱을 직접 종료한 뒤 다시 실행하세요. 빌드를 시작하지 않았습니다." >&2
      exit 2
    fi
    echo "앱이 종료되었습니다. 빌드를 계속합니다."
  fi

}

# dotnet build only adds and replaces files in the bundle; files the new version no longer has stay behind. So the old
# bundle is removed right before the compile, with obj/Release, whose stamps would make the build skip steps such as
# signing. A copy is kept (not named .app, so macOS does not take it for another app) and is put back if the build or the
# bundle checks do not finish, so a failed build still leaves the app that worked before. A copy already there means an
# earlier build was killed before it could do that: it stays the one to put back. The copy is made and removed under
# another name, so the real name never holds an incomplete one.
task_previous_bundle="$task_script_dir/../artifacts/mac-build/previous-bundle"
task_bundle_set_aside=false
task_set_aside_bundle() {
  rm -rf -- "$task_previous_bundle.partial"
  if [[ ! -d "$task_previous_bundle" && -d "$task_app" ]]; then
    mkdir -p -- "$(dirname -- "$task_previous_bundle")"
    cp -pR -- "$task_app" "$task_previous_bundle.partial"
    mv -- "$task_previous_bundle.partial" "$task_previous_bundle"
  fi
  if [[ -d "$task_previous_bundle" ]]; then task_bundle_set_aside=true; fi
  rm -rf -- "$task_app"
  rm -rf -- "$task_script_dir/obj/Release"
}
task_restore_bundle() {
  [[ "$task_bundle_set_aside" == true ]] || return 0
  if rm -rf -- "$task_app" && mkdir -p -- "$(dirname -- "$task_app")" && cp -pR -- "$task_previous_bundle" "$task_app"; then
    task_discard_previous_bundle
    echo "빌드를 마치지 못해 이전 bundle을 되돌려 놓았습니다: $task_app" >&2
  else
    echo "빌드를 마치지 못했고 이전 bundle을 되돌리지도 못했습니다. 사본: $task_previous_bundle" >&2
  fi
}
task_discard_previous_bundle() {
  task_bundle_set_aside=false
  if [[ -d "$task_previous_bundle" ]]; then mv -- "$task_previous_bundle" "$task_previous_bundle.partial"; fi
  rm -rf -- "$task_previous_bundle.partial"
}
# Two builds in this folder would share the bundle, obj and the copy above: the first to finish drops the copy the other
# still needs. So only one runs here at a time. The lock is a link to the PID, made in one step. One left by a build that
# was killed is taken over, by one build at a time and after a second look, so a lock that is in use is never removed.
task_lock="$task_script_dir/../artifacts/mac-build/build.lock"
task_lock_is_ours() {
  [[ "$(readlink "$task_lock" 2>/dev/null)" == "$$" ]]
}
# A PID that now belongs to another program is not a build. A listing that fails counts as a build.
task_lock_is_left_over() {
  local pid command
  pid="$(readlink "$task_lock" 2>/dev/null)" || return 1
  [[ "$pid" =~ ^[0-9]+$ ]] || return 1
  kill -0 "$pid" 2>/dev/null || return 0
  command="$(/bin/ps -p "$pid" -o command= 2>/dev/null)" && [[ "$command" != *build.sh* ]]
}
task_lock_build() {
  local locked=false
  mkdir -p -- "$(dirname -- "$task_lock")"
  if ln -s "$$" "$task_lock" 2>/dev/null; then return 0; fi
  if task_lock_is_left_over && ln -s "$$" "$task_lock.takeover" 2>/dev/null; then
    if task_lock_is_left_over && rm -f -- "$task_lock" && ln -s "$$" "$task_lock" 2>/dev/null; then locked=true; fi
    rm -f -- "$task_lock.takeover"
    if [[ "$locked" == true ]]; then return 0; fi
  fi
  echo "이 폴더에서 다른 build.sh가 실행 중입니다(PID $(readlink "$task_lock" 2>/dev/null || echo '확인 불가')). 끝난 뒤 다시 실행하세요. 빌드를 시작하지 않았습니다." >&2
  echo "  실행 중인 빌드가 없는데도 나오면 이 파일들을 지우세요: $task_lock, $task_lock.takeover" >&2
  exit 2
}
# EXIT also fires on failures (set -e) and Ctrl-C; the original status is kept.
task_xcode_mismatch_used=false
task_on_exit() {
  local status=$?
  task_restore_bundle
  if task_lock_is_ours; then rm -f -- "$task_lock"; fi
  if [[ "$task_xcode_mismatch_used" == true ]]; then
    task_xcode_log_note "allow-xcode-mismatch build finished (exit ${status})"
    if [[ "$status" -eq 0 ]]; then
      echo "참고: 이 bundle은 --allow-xcode-mismatch로 만들었습니다. MACOS_PORT에 옵션 사용 사실과 Xcode·워크로드 버전을 기록하세요." >&2
    fi
  fi
}
trap task_on_exit EXIT
task_lock_build
task_ensure_app_not_running

if ! command -v dotnet >/dev/null 2>&1; then
  echo ".NET 10 SDK가 필요합니다. 이 스크립트는 소프트웨어를 설치하지 않습니다." >&2
  exit 2
fi
echo "Xcode 개발 도구 경로 확인 중..."
if ! /usr/bin/xcode-select -p; then
  echo "Xcode 27 개발 도구 경로를 먼저 확인하세요." >&2
  exit 2
fi
echo "Xcode 버전 확인 중..."
# Keep Apple's diagnostic on stderr; do not let set -e silently end an assignment.
if ! task_xcode_version="$(/usr/bin/xcodebuild -version)"; then
  printf '%s\n' "$task_xcode_version" >&2
  echo "Xcode 버전 확인 실패: 위 오류를 확인하세요. 앱 검사와 컴파일은 시작하지 않았습니다." >&2
  echo "읽기 전용 확인: /usr/bin/xcodebuild -version 및 /usr/bin/xcode-select -p" >&2
  exit 2
fi
task_xcode_not27=false
case "$(task_xcode_major_gate "$task_xcode_version" "$task_allow_xcode_mismatch")" in
  not27-blocked)
    echo "macOS 27 SDK를 제공하는 Xcode 27이 필요합니다. 현재: $task_xcode_version" >&2
    exit 2
    ;;
  not27-allowed)
    # Xcode may cross a major version before the workload catches up. The explicit option lets the
    # build try; the compiler/SDK checks that follow decide whether the combination really works.
    task_xcode_not27=true
    ;;
esac
echo "$task_xcode_version"
cd "$task_script_dir"
echo ".NET SDK 확인 중..."
if ! task_sdk_version="$(dotnet --version)"; then
  printf '%s\n' "$task_sdk_version" >&2
  echo ".NET SDK 확인에 실패했습니다. 위 오류와 dotnet 설치 경로를 확인하세요." >&2
  exit 2
fi
if [[ "$task_sdk_version" != 10.0.* || "$task_sdk_version" == *-* ]]; then
  echo "안정판 .NET 10 SDK가 필요합니다. 현재: $task_sdk_version" >&2
  exit 2
fi
echo ".NET SDK: $task_sdk_version"
echo ".NET macos workload 확인 중..."
if ! task_workloads="$(dotnet workload list)"; then
  printf '%s\n' "$task_workloads" >&2
  echo ".NET workload 조회에 실패했습니다. 설치나 설정은 변경하지 않았습니다." >&2
  exit 2
fi
if ! printf '%s\n' "$task_workloads" | awk '$1 == "macos" { found = 1 } END { exit !found }'; then
  echo ".NET macos workload가 필요합니다. 공식 설치 안내를 확인하세요(자동 설치하지 않음)." >&2
  exit 2
fi
# --- Optional: build despite an Xcode / .NET macOS workload mismatch (off by default) ---------------
# The macOS workload requires one Xcode major.minor (RecommendedXcodeVersion in its SDK pack) and stops
# with E0191 otherwise, e.g. when Xcode updates before the workload does. With --allow-xcode-mismatch
# only that version check is skipped (-p:ValidateXcodeVersion=false). Nothing else is relaxed, and it
# is never on unless the caller asks. Every use leaves a warning on the terminal and a line in
# artifacts/mac-build/xcode-mismatch.log (ignored by Git), including the final exit code.
task_build_extra=""
task_xcode_log_dir="$(cd -- "$task_script_dir/.." && pwd)/artifacts/mac-build"
task_xcode_log="$task_xcode_log_dir/xcode-mismatch.log"
task_xcode_log_note() {
  mkdir -p -- "$task_xcode_log_dir"
  printf '%s %s\n' "$(date '+%Y-%m-%dT%H:%M:%S%z')" "$*" >> "$task_xcode_log"
}
# Prints the Xcode major.minor the build will require, or nothing when it cannot be read. The value is the one the
# project itself evaluates (RecommendedXcodeVersion from the macOS SDK pack the workload actually selects), not the
# highest pack version found on disk: old packs can stay installed beside the selected one. -getProperty only
# evaluates (no restore, no build).
task_required_xcode_version() {
  local value
  value="$(dotnet msbuild "$task_script_dir/AiBurgerClock.Mac.csproj" -getProperty:RecommendedXcodeVersion -restore:false 2>/dev/null \
    | tr -d '[:space:]' || true)"
  [[ "$value" =~ ^[0-9]+(\.[0-9]+)*$ ]] || return 0
  # The property may carry more than major.minor (e.g. 27.0.1) but the workload validates only
  # major.minor, so compare the same way.
  printf '%s\n' "$value" | awk -F. 'NF { print $1 "." ($2 == "" ? 0 : $2) }'
}
# $1 installed Xcode major.minor, $2 required major.minor (may be empty). Echoes: bypass | unneeded | unknown.
task_xcode_mismatch_state() {
  if [[ -z "$2" ]]; then
    echo unknown
  elif [[ "$1" == "$2" ]]; then
    echo unneeded
  else
    echo bypass
  fi
}
if [[ "$task_allow_xcode_mismatch" == true ]]; then
  task_xcode_mm="$(printf '%s\n' "$task_xcode_version" | awk 'NR == 1 { split($2, v, "."); print v[1] "." v[2] }')"
  task_xcode_build="$(printf '%s\n' "$task_xcode_version" | awk '/^Build version/ { print $3 }')"
  task_workload_version="$(printf '%s\n' "$task_workloads" | awk '$1 == "macos" { print $2 }')"
  task_required_xcode="$(task_required_xcode_version)"
  task_git_head="$(git -C "$task_script_dir" rev-parse --short HEAD 2>/dev/null || echo unknown)"
  task_xcode_details="Xcode ${task_xcode_mm} (${task_xcode_build:-?}), macos workload ${task_workload_version:-?} requires Xcode ${task_required_xcode:-unknown}, .NET SDK ${task_sdk_version}, git ${task_git_head}"
  if [[ "$task_xcode_not27" == true ]]; then
    task_xcode_details="${task_xcode_details}, Xcode major is not 27 (the macOS 27 SDK may be missing; the build will fail if so)"
  fi
  case "$(task_xcode_mismatch_state "$task_xcode_mm" "$task_required_xcode")" in
    unneeded)
      echo "알림: --allow-xcode-mismatch가 켜졌지만 Xcode ${task_xcode_mm}가 워크로드 요구 버전과 같아 필요하지 않습니다. 버전 검사를 건너뛰지 않고 평소처럼 빌드합니다." >&2
      task_xcode_log_note "allow-xcode-mismatch requested but NOT needed (versions match): ${task_xcode_details}"
      ;;
    *)
      echo "경고: 지원되지 않는 Xcode 조합으로 빌드합니다. smoke와 실제 동작을 확인한 뒤 사용하세요." >&2
      echo "  ${task_xcode_details}" >&2
      echo "  이 빌드를 실제로 쓰게 되면 MACOS_PORT에 옵션 사용 사실과 위 버전을 기록하세요. 기록: ${task_xcode_log}" >&2
      task_xcode_log_note "allow-xcode-mismatch ON (version check skipped): ${task_xcode_details}"
      task_xcode_mismatch_used=true
      task_build_extra="-p:ValidateXcodeVersion=false"
      ;;
  esac
fi

# A sudo workload installation can leave the default user HTTP cache inaccessible.
# Use a build-local cache unless the caller explicitly supplies a different one.
# This changes neither NuGet audit nor the global package cache/settings.
task_http_cache="${NUGET_HTTP_CACHE_PATH:-$task_script_dir/../artifacts/mac-build/nuget-http-cache}"
mkdir -p -- "$task_http_cache"
if [[ ! -w "$task_http_cache" ]]; then
  echo "NuGet HTTP 캐시에 쓸 수 없습니다: $task_http_cache" >&2
  exit 2
fi
export NUGET_HTTP_CACHE_PATH="$task_http_cache"

echo "NuGet HTTP cache: $NUGET_HTTP_CACHE_PATH"
dotnet run --project ../Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release --property:TreatWarningsAsErrors=true
task_ensure_app_not_running
task_set_aside_bundle
dotnet build AiBurgerClock.Mac.csproj -c Release -warnaserror ${task_build_extra:+"$task_build_extra"}
if [[ ! -d "$task_app" ]]; then
  echo "빌드는 끝났으나 예상 .app가 없습니다. MSBuild 출력에서 실제 bundle 경로를 확인하세요." >&2
  exit 1
fi
/usr/bin/codesign --verify --deep --strict "$task_app"
task_sqlite_libraries="$(find "$task_app" -type f -name 'libe_sqlite3.dylib' -print)"
if [[ -z "$task_sqlite_libraries" ]]; then
  echo "SQLite 네이티브 라이브러리가 .app에 없습니다. bundle 출력을 확인하세요." >&2
  exit 1
fi
while IFS= read -r task_sqlite_library; do
  /usr/bin/file "$task_sqlite_library"
done <<< "$task_sqlite_libraries"
task_discard_previous_bundle
echo "Bundle: $task_app"
echo "앱을 실행하려면: open \"$task_app\""
echo "안전한 네이티브 검사: \"$task_app/Contents/MacOS/AI Burger Clock\" --smoke-test"
