#!/usr/bin/env bash
# Synthetic checks of Mac/build.sh: no build, no app, no sudo, no real dotnet evaluation. Run from anywhere:
#   bash Mac/tools/check-build-script.sh [path/to/build.sh]
# Each check copies the function under test out of the script and runs it against stand-ins in a temporary folder.
set -uo pipefail

script="${1:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)/build.sh}"
work="$(mktemp -d)"
trap 'rm -rf "$work"; [[ -n "${fake_pid:-}" ]] && kill "$fake_pid" 2>/dev/null' EXIT
failures=0
pass() { echo "PASS $1"; }
fail() { echo "FAIL $1"; failures=$((failures + 1)); }

# Source of one top-level function of the script.
function_source() { sed -n "/^$1() {/,/^}/p" "$script"; }

# --- BUILD-04: the required Xcode is what the project evaluates, not the highest pack on disk -----------
# A DOTNET_ROOT with two macOS SDK packs on disk; the highest one asks for 27.5. The stand-in dotnet answers
# the way the project's evaluation would (the workload selected the older pack: 27.1).
root="$work/dotnet-root/packs/Microsoft.macOS.Sdk.net10.0_27.3"
for pack in "27.0.10000:27.1" "27.0.99999:27.5"; do
  mkdir -p "$root/${pack%%:*}/targets"
  printf '<Project><PropertyGroup><RecommendedXcodeVersion>%s</RecommendedXcodeVersion></PropertyGroup></Project>\n' \
    "${pack##*:}" > "$root/${pack%%:*}/targets/Microsoft.macOS.Sdk.Versions.props"
done
mkdir -p "$work/bin"
cat > "$work/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
if [[ "$1" == msbuild && "$*" == *-getProperty:RecommendedXcodeVersion* ]]; then
  [[ "${STUB_FAIL:-}" == 1 ]] && exit 1
  printf '%s\n' "${STUB_XCODE:-27.1.2}"
  exit 0
fi
exit 99
STUB
chmod +x "$work/bin/dotnet"
required_source="$(function_source task_required_xcode_version)"
required() { ( PATH="$work/bin:$PATH" DOTNET_ROOT="$work/dotnet-root" task_script_dir="$work" bash -c "$required_source"$'\n''task_required_xcode_version' ); }
got="$(required)"
if [[ "$got" == "27.1" ]]; then pass "required Xcode comes from the project's evaluation (27.1), not the highest pack on disk (27.5)"
else fail "required Xcode was '$got'; the evaluated selection is 27.1 (the highest pack on disk says 27.5)"; fi
got="$(STUB_FAIL=1 required)"
if [[ -z "$got" ]]; then pass "an evaluation failure gives no value (the caller treats it as unknown)"
else fail "an evaluation failure gave '$got'"; fi
got="$(STUB_XCODE=garbage required)"
if [[ -z "$got" ]]; then pass "a malformed value gives no value"
else fail "a malformed value gave '$got'"; fi

# --- BUILD-03: the running-app check is repeated right before the compile -------------------------------
shared_line="$(grep -n 'dotnet run --project ../Shared.Tests' "$script" | head -1 | cut -d: -f1)"
build_line="$(grep -n '^dotnet build AiBurgerClock.Mac.csproj' "$script" | head -1 | cut -d: -f1)"
guard_lines="$(grep -n '^task_ensure_app_not_running$' "$script" | cut -d: -f1 | tr '\n' ' ')"
between=false
for line in $guard_lines; do
  if [[ -n "$shared_line" && -n "$build_line" && "$line" -gt "$shared_line" && "$line" -lt "$build_line" ]]; then between=true; fi
done
if [[ "$between" == true ]]; then pass "the running-app check runs again between Shared.Tests and the compile"
else fail "no running-app check between Shared.Tests (line ${shared_line:-?}) and the compile (line ${build_line:-?}); an app started meanwhile would be overwritten"; fi

# The check itself: an app started from the bundle path makes it stop (exit 2) instead of building over it.
app_dir="$work/bundle/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app/Contents/MacOS"
mkdir -p "$app_dir"
cp /bin/sleep "$app_dir/AI Burger Clock"
# A copied system binary is killed on launch unless it is signed again (ad hoc, temporary folder only).
/usr/bin/codesign --force --sign - "$app_dir/AI Burger Clock" >/dev/null 2>&1
"$app_dir/AI Burger Clock" 60 &
fake_pid=$!
sleep 0.3
guard_source="$(function_source task_running_pids)"$'\n'"$(function_source task_ensure_app_not_running)"
if [[ -z "$(function_source task_ensure_app_not_running)" ]]; then
  fail "task_ensure_app_not_running is not a function in the script"
else
  output="$( ( task_script_dir="$work/bundle" task_quit_running=false
      task_app="$task_script_dir/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"
      task_executables=("$task_app/Contents/MacOS/AI Burger Clock" "$task_app/Contents/MacOS/AI Burger Clock")
      eval "$guard_source"
      task_ensure_app_not_running ) </dev/null 2>&1 )"
  status=$?
  if [[ "$status" -eq 2 && "$output" == *"사용 중입니다"* ]]; then pass "a running app from the bundle stops the build with exit 2 when it may not be quit"
  else fail "a running app did not stop the build (exit $status): $output"; fi
fi
kill "$fake_pid" 2>/dev/null; wait "$fake_pid" 2>/dev/null; fake_pid=""
status=0
( task_script_dir="$work/bundle" task_quit_running=false
  task_app="$task_script_dir/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"
  task_executables=("$task_app/Contents/MacOS/AI Burger Clock" "$task_app/Contents/MacOS/AI Burger Clock")
  eval "$guard_source"
  task_ensure_app_not_running ) </dev/null >/dev/null 2>&1 || status=$?
if [[ "$status" -eq 0 ]]; then pass "with no app running the check lets the build continue"
else fail "with no app running the check stopped the build (exit $status)"; fi

# --- H-05: a failed process listing counts as "maybe running", never as "not running" ---------------------
cat > "$work/bin/ps-fails" <<'STUB'
#!/usr/bin/env bash
exit 1
STUB
chmod +x "$work/bin/ps-fails"
failing_source="${guard_source//\/bin\/ps /$work/bin/ps-fails }"
if [[ "$failing_source" == "$guard_source" ]]; then
  fail "task_running_pids no longer calls /bin/ps; update this check"
else
  status=0
  ( eval "$failing_source"; task_running_pids ) >/dev/null 2>&1 || status=$?
  if [[ "$status" -ne 0 ]]; then pass "task_running_pids fails when the process listing fails"
  else fail "task_running_pids reported no running app when the process listing failed"; fi
  status=0
  output="$( ( task_script_dir="$work/bundle" task_quit_running=true
      task_app="$task_script_dir/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"
      task_executables=("$task_app/Contents/MacOS/AI Burger Clock" "$task_app/Contents/MacOS/AI Burger Clock")
      eval "$failing_source"
      task_ensure_app_not_running ) </dev/null 2>&1 )" || status=$?
  if [[ "$status" -eq 2 && "$output" == *"프로세스 목록"* ]]; then pass "a failed process listing stops the build with exit 2"
  else fail "a failed process listing let the build continue (exit $status): $output"; fi
fi

# --- A quit request that was accepted is not a quit: only an app that is gone lets the build continue ------
# The listing, the quit request and the wait are stand-ins: no process is asked to quit. PS_AFTER is what the listing
# does after the quit request: the app still runs, the listing fails, or the app is gone.
cat > "$work/bin/ps-quit" <<'STUB'
#!/usr/bin/env bash
if [[ -e "$QUIT_MARK" ]]; then
  case "$PS_AFTER" in fails) exit 1 ;; gone) exit 0 ;; esac
fi
printf '%s %s\n' 99999999 "$PS_APP"
STUB
cat > "$work/bin/osascript-accepts" <<'STUB'
#!/usr/bin/env bash
cat >/dev/null
: > "$QUIT_MARK"
STUB
chmod +x "$work/bin/ps-quit" "$work/bin/osascript-accepts"
quit_source="${guard_source//\/bin\/ps /$work/bin/ps-quit }"
quit_source="${quit_source//\/usr\/bin\/osascript /$work/bin/osascript-accepts }"
quit_source="${quit_source//sleep 0.5/:}"
if [[ "$quit_source" == */bin/ps\ * || "$quit_source" == */usr/bin/osascript* || "$quit_source" == *"sleep "* ||
      "$quit_source" != *ps-quit* || "$quit_source" != *osascript-accepts* ]]; then
  fail "the listing, quit request or wait of task_ensure_app_not_running changed; update this check"
else
  quit_app="$work/bundle/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"
  for after in runs fails gone; do
    rm -f "$work/quit-mark"
    status=0
    output="$( ( export QUIT_MARK="$work/quit-mark" PS_AFTER="$after" PS_APP="$quit_app/Contents/MacOS/AI Burger Clock"
        task_script_dir="$work/bundle" task_quit_running=true task_app="$quit_app"
        task_executables=("$PS_APP" "$PS_APP")
        eval "$quit_source"
        task_ensure_app_not_running
        echo "build continues" ) </dev/null 2>&1 )" || status=$?
    if [[ ! -e "$work/quit-mark" ]]; then
      fail "the quit request was not made ($after): $output"
    elif [[ "$after" == gone ]]; then
      if [[ "$status" -eq 0 && "$output" == *"build continues"* ]]; then pass "an app that is gone after the quit request lets the build continue"
      else fail "an app that is gone after the quit request stopped the build (exit $status): $output"; fi
    elif [[ "$status" -eq 2 && "$output" != *"build continues"* ]]; then pass "a quit request alone does not start the build (listing afterwards: $after)"
    else fail "the build went on without a confirmed quit (listing afterwards: $after, exit $status): $output"; fi
  done
fi

# --- Files the new version no longer has must not stay in the bundle; a failed build gives the old one back ----
set_aside_line="$(grep -n '^task_set_aside_bundle$' "$script" | head -1 | cut -d: -f1)"
discard_line="$(grep -n '^task_discard_previous_bundle$' "$script" | head -1 | cut -d: -f1)"
verify_line="$(grep -n '^/usr/bin/codesign --verify' "$script" | head -1 | cut -d: -f1)"
last_guard_line="${guard_lines% }"; last_guard_line="${last_guard_line##* }"
if [[ -n "$set_aside_line" && -n "$discard_line" && -n "$verify_line" && "$set_aside_line" -gt "${last_guard_line:-999999}" &&
      "$set_aside_line" -lt "${build_line:-0}" && "$discard_line" -gt "$verify_line" ]]; then
  pass "the old bundle is removed after the last running-app check and its copy is dropped only after the bundle checks"
else
  fail "the old bundle is not removed between the last running-app check and the compile, or its copy is dropped too early"
fi
bundle_source="$(for name in task_set_aside_bundle task_restore_bundle task_discard_previous_bundle task_lock_is_ours task_on_exit; do function_source "$name"; done)"
# "killed": an earlier build was killed, so only its copy (and an incomplete newer one) is there, and this build fails too.
for outcome in success failure killed; do
  case_dir="$work/stale-$outcome/Mac"
  case_app="$case_dir/bin/Release/net10.0-macos27.3/osx-arm64/AI Burger Clock.app"
  mkdir -p "$case_app/Contents/MonoBundle" "$case_dir/obj/Release"
  echo old > "$case_app/Contents/app.dll"
  echo old > "$case_app/Contents/MonoBundle/removed.dll"
  ln -s app.dll "$case_app/Contents/link"
  echo stamp > "$case_dir/obj/Release/stamp"
  echo assets > "$case_dir/obj/project.assets.json"
  if [[ "$outcome" == killed ]]; then
    mkdir -p "$case_dir/../artifacts/mac-build/previous-bundle.partial"
    mv "$case_app" "$case_dir/../artifacts/mac-build/previous-bundle"
    mkdir -p "$case_app/Contents"
    echo unfinished > "$case_app/Contents/app.dll"
  fi
  status=0
  ( set -euo pipefail
    task_script_dir="$case_dir" task_app="$case_app" task_xcode_mismatch_used=false task_bundle_set_aside=false
    task_previous_bundle="$task_script_dir/../artifacts/mac-build/previous-bundle"
    task_lock="$task_script_dir/../artifacts/mac-build/build.lock"
    eval "$bundle_source"
    trap task_on_exit EXIT
    task_set_aside_bundle
    [[ ! -e "$task_app" && ! -e "$task_script_dir/obj/Release" && -e "$task_script_dir/obj/project.assets.json" ]] || exit 9
    mkdir -p "$task_app/Contents"
    echo new > "$task_app/Contents/app.dll"
    [[ "$outcome" == success ]] || exit 7
    task_discard_previous_bundle ) >/dev/null 2>&1 || status=$?
  content="$(cat "$case_app/Contents/app.dll" 2>/dev/null)"
  if [[ -n "$(ls -A "$case_dir/../artifacts/mac-build" 2>/dev/null)" ]]; then
    fail "the copy of the old bundle was left behind ($outcome)"
  elif [[ "$outcome" == success ]]; then
    if [[ "$status" -eq 0 && "$content" == new && ! -e "$case_app/Contents/MonoBundle/removed.dll" ]]; then
      pass "a finished build leaves no file of the old bundle"
    else fail "a finished build kept files of the old bundle (exit $status, content '$content')"; fi
  elif [[ "$status" -eq 7 && "$content" == old && -e "$case_app/Contents/MonoBundle/removed.dll" && -L "$case_app/Contents/link" ]]; then
    pass "a build that does not finish puts the old bundle back and keeps its exit code ($outcome)"
  else fail "a build that did not finish lost the old bundle ($outcome, exit $status, content '$content')"; fi
done

# --- One build at a time in a folder: a second one must not touch the bundle, the copy or the running app -----
lock_line="$(grep -n '^task_lock_build$' "$script" | head -1 | cut -d: -f1)"
first_guard_line="${guard_lines%% *}"
if [[ -n "$lock_line" && "$lock_line" -lt "${first_guard_line:-0}" ]]; then pass "the build lock is taken before the app may be quit"
else fail "the build lock is not taken before the app may be quit"; fi
# The lock part of the script as its own build.sh. It says "locked" and holds the lock until its standard input ends.
mkdir -p "$work/lock/Mac" "$work/lock/artifacts/mac-build"
{ echo 'set -euo pipefail'
  echo "task_script_dir='$work/lock/Mac'"
  grep '^task_lock=' "$script"
  for name in task_lock_is_ours task_lock_is_left_over task_lock_build task_restore_bundle task_on_exit; do
    function_source "$name"
  done
  echo 'task_bundle_set_aside=false task_xcode_mismatch_used=false'
  echo 'trap task_on_exit EXIT'
  echo 'task_lock_build; echo locked; read -r || true'
} > "$work/lock/build.sh"
lock="$work/lock/artifacts/mac-build/build.lock"
mkfifo "$work/lock/hold"
bash "$work/lock/build.sh" < "$work/lock/hold" > "$work/lock/first" 2>&1 &
fake_pid=$!
exec 8> "$work/lock/hold"
for _ in $(seq 1 50); do [[ -s "$work/lock/first" ]] && break; sleep 0.1; done
status=0
output="$(bash "$work/lock/build.sh" </dev/null 2>&1 8>&-)" || status=$?
if [[ "$(cat "$work/lock/first")" == locked && "$status" -eq 2 && "$output" == *"다른 build.sh"* && "$(readlink "$lock")" == "$fake_pid" ]]; then
  pass "a second build in the folder stops with exit 2 and leaves the lock of the first"
else fail "a second build in the folder was not stopped (exit $status): $output"; fi
exec 8>&-
wait "$fake_pid" 2>/dev/null; fake_pid=""
if [[ ! -L "$lock" ]]; then pass "a build that ends gives the lock back"
else fail "a build that ended left the lock"; fi
# Left by a killed build: the PID is gone, or belongs to another program by now.
( exit 0 ) & gone_pid=$!; wait "$gone_pid" 2>/dev/null
sleep 60 & fake_pid=$!
for left in "$gone_pid" "$fake_pid"; do
  rm -f "$lock"; ln -s "$left" "$lock"
  status=0
  output="$(bash "$work/lock/build.sh" </dev/null 2>&1)" || status=$?
  if [[ "$status" -eq 0 && "$output" == locked && ! -L "$lock" ]]; then pass "a lock left by a killed build is taken over ($([[ "$left" == "$fake_pid" ]] && echo "PID used by another program" || echo "PID gone"))"
  else fail "a lock left by a killed build stopped the next one (exit $status): $output"; fi
done
kill "$fake_pid" 2>/dev/null; wait "$fake_pid" 2>/dev/null; fake_pid=""
# Two builds find the same left-over lock. The stand-in ln lets the other one take it between this one's first look and
# its turn to take over: the lock in use by then must stay.
mkdir -p "$work/lock/other" "$work/lock/bin"
echo 'read -r || true' > "$work/lock/other/build.sh"
cat > "$work/lock/bin/ln" <<'STUB'
#!/usr/bin/env bash
if [[ "$3" == *.takeover ]]; then rm -f "$LOCK"; /bin/ln -s "$OTHER_PID" "$LOCK"; fi
exec /bin/ln "$@"
STUB
chmod +x "$work/lock/bin/ln"
bash "$work/lock/other/build.sh" < "$work/lock/hold" &
fake_pid=$!
exec 8> "$work/lock/hold"
rm -f "$lock"; ln -s "$gone_pid" "$lock"
status=0
output="$(PATH="$work/lock/bin:$PATH" LOCK="$lock" OTHER_PID="$fake_pid" bash "$work/lock/build.sh" </dev/null 2>&1 8>&-)" || status=$?
if [[ "$status" -eq 2 && "$output" == *"다른 build.sh"* && "$(readlink "$lock")" == "$fake_pid" && ! -L "$lock.takeover" ]]; then
  pass "a left-over lock that another build took first is not removed"
else fail "a left-over lock that another build took first was removed (exit $status): $output"; fi
exec 8>&-
wait "$fake_pid" 2>/dev/null; fake_pid=""

echo
if [[ "$failures" -eq 0 ]]; then echo "ALL PASS"; else echo "$failures FAILED"; exit 1; fi
