#!/usr/bin/env python3
"""Regression tests for .claude/hooks/guard_mac_repo_build.py.

Creates an isolated temporary git repository (main worktree), a linked git worktree,
and a non-git copy so tests never touch the real workspace or LaunchServices.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_HOOK = os.path.join(REPO_ROOT, ".claude", "hooks", "guard_mac_repo_build.py")


def git(cwd, *args):
    subprocess.run(
        ["git", *args],
        cwd=cwd,
        check=True,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )


def populate_fixture(root):
    os.makedirs(os.path.join(root, "Mac"), exist_ok=True)
    os.makedirs(os.path.join(root, "Shared.Tests"), exist_ok=True)
    for rel in (
        "AiBurgerClock.csproj",
        os.path.join("Mac", "AiBurgerClock.Mac.csproj"),
        os.path.join("Shared.Tests", "AiBurgerClock.Shared.Tests.csproj"),
    ):
        with open(os.path.join(root, rel), "w", encoding="utf-8") as handle:
            handle.write("<Project />\n")


def run_hook(hook_path, command, cwd, tool_name="Bash", home=None):
    payload = json.dumps({"tool_name": tool_name, "tool_input": {"command": command}, "cwd": cwd})
    env = dict(os.environ)
    if home is not None:
        env["HOME"] = home
    completed = subprocess.run(
        [sys.executable, hook_path],
        input=payload,
        capture_output=True,
        text=True,
        timeout=10,
        env=env,
    )
    if completed.returncode != 0:
        raise AssertionError(
            f"Hook exited with {completed.returncode} for {command!r} (stderr: {completed.stderr.strip()!r})"
        )
    stdout = completed.stdout.strip()
    if not stdout:
        return "allow", None
    parsed = json.loads(stdout)
    decision = parsed.get("hookSpecificOutput", {}).get("permissionDecision")
    reason = parsed.get("hookSpecificOutput", {}).get("permissionDecisionReason")
    return decision or "unknown", reason


def main():
    parser = argparse.ArgumentParser(description="Run regression tests for guard_mac_repo_build.py")
    parser.add_argument("--hook", default=DEFAULT_HOOK, help="Path to guard_mac_repo_build.py to test")
    args = parser.parse_args()

    hook_path = os.path.abspath(args.hook)
    if not os.path.isfile(hook_path):
        print(f"FAIL: hook not found at {hook_path}", file=sys.stderr)
        return 1

    temp_root = tempfile.mkdtemp(prefix="guard-mac-build-test-")
    try:
        main_repo = os.path.join(temp_root, "main-repo")
        worktree_repo = os.path.join(temp_root, "linked-worktree")
        rsync_copy = os.path.join(temp_root, "rsync-copy")

        os.makedirs(main_repo)
        populate_fixture(main_repo)
        git(main_repo, "init")
        git(main_repo, "config", "user.email", "test@example.invalid")
        git(main_repo, "config", "user.name", "Synthetic Test")
        git(main_repo, "add", ".")
        git(main_repo, "commit", "-m", "synthetic fixture")
        git(main_repo, "worktree", "add", "-b", "temp-check", worktree_repo)
        shutil.copytree(main_repo, rsync_copy, ignore=shutil.ignore_patterns(".git"))

        main_mac = os.path.join(main_repo, "Mac")
        wt_mac = os.path.join(worktree_repo, "Mac")
        copy_mac = os.path.join(rsync_copy, "Mac")

        cases = [
            # Direct Mac builds in main worktree must be denied.
            ("deny", main_repo, "dotnet build Mac/AiBurgerClock.Mac.csproj", "direct Mac csproj path"),
            ("deny", main_repo, "dotnet build Mac", "Mac project directory"),
            ("deny", main_repo, "dotnet build Mac/ -c Release", "Mac directory with trailing slash and -c"),
            ("deny", main_repo, "dotnet publish Mac/AiBurgerClock.Mac.csproj -c Release -r osx-arm64", "publish Mac csproj"),
            ("deny", main_repo, "dotnet clean Mac", "clean Mac directory"),
            ("deny", main_repo, "dotnet msbuild Mac/AiBurgerClock.Mac.csproj -t:Build", "msbuild Mac csproj"),
            ("deny", main_repo, "dotnet run --project Mac/AiBurgerClock.Mac.csproj", "dotnet run --project Mac"),
            ("deny", main_repo, "dotnet run -p Mac/AiBurgerClock.Mac.csproj", "dotnet run -p Mac"),
            ("deny", main_repo, "dotnet run --project=Mac/AiBurgerClock.Mac.csproj", "dotnet run --project=Mac"),
            # PR #257 P1 bypasses: option values after cd Mac or cwd=Mac must not hide implicit Mac target.
            ("deny", main_repo, "cd Mac && dotnet build -c Release", "PR #257 P1: cd Mac + -c Release"),
            ("deny", main_repo, "cd Mac && dotnet build --configuration Release", "cd Mac + --configuration Release"),
            ("deny", main_repo, "cd Mac && dotnet publish -c Release -r osx-arm64 -f net10.0-macos27.3 -o /tmp/out", "cd Mac + multiple option-value flags"),
            ("deny", main_repo, "cd Mac && dotnet build -v minimal --artifacts-path /tmp/art", "cd Mac + -v and --artifacts-path"),
            ("deny", main_repo, "cd Mac && dotnet build -p WarningLevel=4", "cd Mac + -p MSBuild property"),
            ("deny", main_repo, "cd Mac && dotnet build 2>&1", "cd Mac + stderr redirection"),
            ("deny", main_repo, "cd Mac && dotnet build > /tmp/mac-build.log", "cd Mac + stdout file redirection"),
            ("deny", main_mac, "dotnet build -c Release", "cwd=Mac + -c Release"),
            ("deny", main_mac, "dotnet run -- --smoke-test", "cwd=Mac + dotnet run args after --"),
            # Shell grouping, directory stack, comments, and environment wrappers.
            ("deny", main_repo, "(cd Mac && dotnet build -c Release)", "subshell cd Mac"),
            ("deny", main_repo, "{ cd Mac; dotnet build -c Release; }", "brace group cd Mac"),
            ("deny", main_repo, "pushd Mac && dotnet build -c Release", "pushd Mac"),
            ("deny", main_repo, "cd -- Mac && dotnet build", "cd -- Mac"),
            ("deny", main_repo, "DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet build Mac/AiBurgerClock.Mac.csproj", "leading env assignment"),
            ("deny", main_repo, "env FOO=1 dotnet build Mac/AiBurgerClock.Mac.csproj", "env wrapper"),
            ("deny", main_repo, "command dotnet build Mac/AiBurgerClock.Mac.csproj", "command wrapper"),
            ("deny", main_repo, "cd Mac # comment\ndotnet build -c Release", "multiline with shell comment"),
            # A line break next to another operator, blank lines and line continuations.
            ("deny", main_repo, "cd Mac &&\ndotnet build -c Release", "line break after &&"),
            ("deny", main_repo, "cd Mac;\ndotnet build -c Release", "line break after ;"),
            ("deny", main_repo, "cd Mac\n\ndotnet build -c Release", "blank line before dotnet"),
            ("deny", main_repo, "(cd Mac;\n\ndotnet build)\nls", "blank line inside a subshell"),
            ("deny", main_repo, "dotnet \\\n  build Mac/AiBurgerClock.Mac.csproj", "backslash line continuation"),
            # Paths written with shell variables resolve the way the shell would expand them.
            ("deny", main_repo, 'dotnet build "$PWD/Mac/AiBurgerClock.Mac.csproj"', "$PWD in project path"),
            ("deny", main_repo, "dotnet build ${PWD}/Mac -c Release", "${PWD} in project directory"),
            ("deny", main_repo, 'cd "$PWD/Mac" && dotnet build -c Release', "cd to $PWD/Mac"),
            ("deny", main_repo, "cd Mac && dotnet build $PWD", "$PWD follows the tracked cd"),
            ("deny", temp_root, "dotnet build $HOME/main-repo/Mac/AiBurgerClock.Mac.csproj", "$HOME in project path"),
            ("deny", temp_root, "cd ~/main-repo/Mac && dotnet build", "~ in cd path"),
            # Legitimate commands in main worktree must be allowed.
            ("allow", main_repo, "bash Mac/build.sh", "Mac/build.sh wrapper"),
            ("allow", main_repo, "bash Mac/build.sh --quit-running", "Mac/build.sh --quit-running"),
            ("allow", main_repo, "dotnet build -c Release -warnaserror -p:EnableWindowsTargeting=true", "Windows compile check at root"),
            ("allow", main_repo, "dotnet run --project Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release", "Shared.Tests from root"),
            ("allow", main_mac, "dotnet run --project ../Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release", "Shared.Tests via --project from Mac"),
            ("allow", main_mac, "dotnet run -p ../Shared.Tests/AiBurgerClock.Shared.Tests.csproj -c Release", "Shared.Tests via -p from Mac"),
            ("allow", main_mac, "dotnet build ../AiBurgerClock.csproj -c Release", "explicit Windows csproj from Mac"),
            ("allow", main_repo, "pushd Mac && popd && dotnet build -c Release", "popd back to root before build"),
            ("allow", main_repo, "(cd Mac && echo hi) && dotnet build -c Release", "subshell cd Mac does not leak to parent"),
            ("allow", main_repo, "(cd Mac;\necho hi)\n\ndotnet build -c Release", "multiline subshell cd Mac does not leak to parent"),
            ("allow", main_repo, "command -v dotnet", "command -v lookup does not execute dotnet"),
            ("allow", main_repo, 'echo "cd Mac && dotnet build Mac/AiBurgerClock.Mac.csproj"', "quoted text inside echo"),
            ("allow", main_mac, "dotnet --version", "non-build dotnet query in Mac"),
            # Temporary copies (linked git worktree and rsync copy) must be allowed.
            ("allow", worktree_repo, "dotnet build Mac/AiBurgerClock.Mac.csproj", "linked worktree direct build"),
            ("allow", worktree_repo, 'dotnet build "$PWD/Mac/AiBurgerClock.Mac.csproj"', "linked worktree $PWD build"),
            ("allow", temp_root, "dotnet build $HOME/linked-worktree/Mac", "linked worktree $HOME build"),
            ("allow", worktree_repo, "cd Mac && dotnet build -c Release", "linked worktree cd Mac build"),
            ("allow", wt_mac, "dotnet build -c Release", "linked worktree cwd=Mac build"),
            ("allow", rsync_copy, "dotnet build Mac/AiBurgerClock.Mac.csproj", "rsync copy direct build"),
            ("allow", copy_mac, "dotnet build -c Release", "rsync copy cwd=Mac build"),
        ]

        failures = []
        passed = 0
        for expected, cwd, command, label in cases:
            actual, _ = run_hook(hook_path, command, cwd, home=temp_root)
            if actual != expected:
                failures.append(f"FAIL [{label}]: expected {expected}, got {actual} for command: {command!r}")
            else:
                passed += 1

        # Non-Bash tools must always be ignored.
        actual, _ = run_hook(hook_path, "dotnet build Mac/AiBurgerClock.Mac.csproj", main_repo, tool_name="Read")
        if actual != "allow":
            failures.append(f"FAIL [non-Bash tool]: expected allow, got {actual}")
        else:
            passed += 1

        if failures:
            for line in failures:
                print(line, file=sys.stderr)
            print(
                f"\n{len(failures)} of {passed + len(failures)} cases failed. "
                "Fix .claude/hooks/guard_mac_repo_build.py so option values, redirections, "
                "and shell wrappers cannot bypass the Mac build guard.",
                file=sys.stderr,
            )
            return 1

        print(f"PASS guard_mac_repo_build tests: {passed}/{passed}")
        return 0
    finally:
        shutil.rmtree(temp_root, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
