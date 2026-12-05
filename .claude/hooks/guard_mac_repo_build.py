#!/usr/bin/env python3
"""Block `dotnet` builds of the Mac project in the main checkout (AGENTS.md "빌드").

Building Mac/AiBurgerClock.Mac.csproj in the main working tree overwrites the bundle of the
running app (2026-10-20). Builds in a temporary copy (`git worktree`, `rsync`) and
`bash Mac/build.sh` are allowed. The guard is best-effort: any parse error lets the command run.
"""
import json
import os
import re
import shlex
import subprocess
import sys

DOTNET = re.compile(r"^(build|publish|run|msbuild|pack|test|clean)$")
REASON = ("저장소 경로(메인 작업 트리)에서 Mac 프로젝트를 dotnet으로 직접 빌드하지 않습니다. "
          "실행 중인 앱의 번들이 덮어써집니다. 임시 사본(git worktree·rsync)에서 `bash Mac/build.sh`로 확인하고, "
          "실제로 쓸 앱만 사용자 허락 뒤 저장소 경로에서 `bash Mac/build.sh --quit-running`으로 빌드합니다. "
          "AGENTS.md \"빌드\" 절과 Mac/README \"실행 중인 앱이 있을 때\" 참고.")


def is_main_worktree(directory):
    try:
        out = subprocess.run(["git", "-C", directory, "rev-parse", "--absolute-git-dir", "--git-common-dir"],
                             capture_output=True, text=True, timeout=5, check=True).stdout.split("\n")
    except (OSError, subprocess.SubprocessError):
        return False
    git_dir, common = out[0].strip(), out[1].strip()
    if not os.path.isabs(common):
        common = os.path.join(directory, common)
    return os.path.realpath(git_dir) == os.path.realpath(common)


def targets(command, cwd):
    """Yield the directory of each Mac project a dotnet segment would build."""
    directory = cwd
    for segment in re.split(r"&&|\|\||;|\n|\|", command):
        try:
            words = shlex.split(segment)
        except ValueError:
            continue
        if not words:
            continue
        if words[0] == "cd" and len(words) > 1:
            directory = os.path.normpath(os.path.join(directory, os.path.expanduser(words[1])))
            continue
        if os.path.basename(words[0]) != "dotnet" or len(words) < 2 or not DOTNET.match(words[1]):
            continue
        paths = [w for w in words[2:] if not w.startswith("-")]
        for i, w in enumerate(words):
            if w in ("--project", "-p") and i + 1 < len(words) and not words[i + 1].startswith("-"):
                paths.append(words[i + 1])
        candidates = [os.path.normpath(os.path.join(directory, os.path.expanduser(p))) for p in paths] or [directory]
        for path in candidates:
            if path.endswith("AiBurgerClock.Mac.csproj"):
                yield os.path.dirname(path)
            elif os.path.isfile(os.path.join(path, "AiBurgerClock.Mac.csproj")):
                yield path


def main():
    try:
        data = json.load(sys.stdin)
        if data.get("tool_name") != "Bash":
            return 0
        command = data.get("tool_input", {}).get("command", "")
        cwd = data.get("cwd") or os.getcwd()
        for project_dir in targets(command, cwd):
            if is_main_worktree(project_dir):
                json.dump({"hookSpecificOutput": {"hookEventName": "PreToolUse",
                                                  "permissionDecision": "deny",
                                                  "permissionDecisionReason": REASON}}, sys.stdout, ensure_ascii=False)
                return 0
    except Exception:  # a broken guard must not block unrelated commands
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
