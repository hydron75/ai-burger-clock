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
ENV_ASSIGN = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*=")
SEGMENT_BREAKS = frozenset(("&&", "||", ";", "|", "&", "\n", "(", ")", "{", "}"))
REDIRECTIONS = frozenset((">", ">>", "<", "<<", "<<<", ">&", "<&", "<>", "&>", "&>>", ">|"))
# shlex joins adjacent punctuation ("&&\n", ";\n", "\n\n"); split it back into shell operators, longest first.
OPERATORS = re.compile("|".join(re.escape(op) for op in sorted(SEGMENT_BREAKS | REDIRECTIONS, key=len, reverse=True)))
PUNCTUATION_RUN = re.compile(r"^[;&|()<>\n]+$")
# dotnet build/publish/run/test/pack/clean/msbuild options that consume the next argument.
VALUE_OPTIONS = frozenset((
    "-a", "--arch",
    "--artifacts-path",
    "-bl", "--binaryLogger",
    "--blame-crash-dump-type", "--blame-hang-timeout",
    "-c", "--configuration",
    "-clp", "--consoleLoggerParameters",
    "--collect", "--configfile", "--diag",
    "-e", "--environment",
    "-f", "--framework", "--framework-version",
    "--filter", "-flp", "--fileLoggerParameters",
    "-l", "--logger", "--launch-profile",
    "-m", "--maxcpucount",
    "-o", "--output", "--output-directory", "--os",
    "-p", "--property", "--packages",
    "-r", "--runtime", "--runtime-identifier", "--results-directory",
    "-s", "--source", "--settings",
    "-t", "--target", "--test-adapter-path", "-tl", "--tl",
    "-v", "--verbosity", "--version-suffix", "--working-directory",
))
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


def split_operators(tokens):
    for tok in tokens:
        if PUNCTUATION_RUN.match(tok):
            yield from OPERATORS.findall(tok)
        else:
            yield tok


def split_commands(command):
    """Yield (token_list, boundary_op) pairs while respecting shell quotes and comments."""
    command = command.replace("\\\n", "")  # The shell drops a backslash line continuation.
    lex = shlex.shlex(command, posix=True, punctuation_chars=";&|()<>\n")
    lex.whitespace_split = True
    lex.whitespace = " \t\r"
    lex.commenters = ""
    segment = []
    in_comment = False
    for tok in split_operators(lex):
        if in_comment:
            if tok == "\n":
                in_comment = False
                if segment:
                    yield segment, "\n"
                    segment = []
            continue
        if tok.startswith("#") and not any(tok.startswith(op) for op in SEGMENT_BREAKS):
            in_comment = True
            continue
        if tok in SEGMENT_BREAKS:
            if segment:
                yield segment, tok
                segment = []
            elif tok in ("(", ")"):
                yield [], tok
        else:
            segment.append(tok)
    if segment:
        yield segment, ""


def strip_redirections(words):
    cleaned = []
    i = 0
    while i < len(words):
        tok = words[i]
        if tok in REDIRECTIONS:
            if cleaned and cleaned[-1].isdigit():
                cleaned.pop()
            i += 2  # skip operator and its target
            continue
        cleaned.append(tok)
        i += 1
    return cleaned


def unwrap_command(words):
    """Strip leading env assignments and env/command wrappers; return None for non-executing wrappers."""
    i = 0
    while i < len(words):
        w = words[i]
        if ENV_ASSIGN.match(w):
            i += 1
            continue
        if w == "env":
            i += 1
            while i < len(words):
                if words[i] == "--":
                    i += 1
                    break
                if words[i] in ("-u", "-C", "--chdir", "--unset"):
                    i += 2
                    continue
                if words[i].startswith("-") or ENV_ASSIGN.match(words[i]):
                    i += 1
                    continue
                break
            continue
        if w == "command":
            i += 1
            while i < len(words) and words[i].startswith("-"):
                if words[i] in ("-v", "-V"):
                    return None
                flag = words[i]
                i += 1
                if flag == "--":
                    break
            continue
        if w in ("builtin", "exec"):
            i += 1
            continue
        break
    return words[i:]


def extract_dotnet_paths(verb, args):
    """Extract explicit project/solution/directory paths for a dotnet build-like subcommand."""
    paths = []
    i = 0
    while i < len(args):
        w = args[i]
        if w == "--":
            break
        if w == "--project" or (verb == "run" and w == "-p"):
            if i + 1 < len(args) and not args[i + 1].startswith("-"):
                paths.append(args[i + 1])
                i += 2
                continue
        if w.startswith("--project="):
            value = w.split("=", 1)[1]
            if value:
                paths.append(value)
            i += 1
            continue
        if verb == "run" and w.startswith("-p="):
            value = w.split("=", 1)[1]
            if value:
                paths.append(value)
            i += 1
            continue
        if w in VALUE_OPTIONS:
            i += 2
            continue
        if w.startswith("-"):
            i += 1
            continue
        paths.append(w)
        i += 1
    return paths


def expand_path(path, directory, previous_dir):
    """Expand ~ and shell variables the way the shell would; $PWD/$OLDPWD follow the tracked cd."""
    env = dict(os.environ, PWD=directory, OLDPWD=previous_dir)
    expanded = re.sub(r"\$(?:\{([A-Za-z_][A-Za-z0-9_]*)\}|([A-Za-z_][A-Za-z0-9_]*))",
                      lambda m: env.get(m.group(1) or m.group(2), m.group(0)), path)
    return os.path.normpath(os.path.join(directory, os.path.expanduser(expanded)))


def resolve_cd(args, directory, previous_dir):
    target = None
    i = 0
    while i < len(args):
        w = args[i]
        if w == "--":
            if i + 1 < len(args):
                target = args[i + 1]
            break
        if w in ("-L", "-P", "-e", "-@"):
            i += 1
            continue
        target = w
        break
    if target is None:
        return os.path.expanduser("~")
    if target == "-":
        return previous_dir
    return expand_path(target, directory, previous_dir)


def targets(command, cwd):
    """Yield the directory of each Mac project a dotnet segment would build."""
    directory = cwd
    previous_dir = cwd
    dir_stack = []
    subshell_stack = []
    try:
        segments = list(split_commands(command))
    except ValueError:
        return

    for raw_words, boundary in segments:
        words = unwrap_command(strip_redirections(raw_words)) if raw_words else []
        if words:
            cmd = words[0]
            if cmd == "cd":
                next_dir = resolve_cd(words[1:], directory, previous_dir)
                previous_dir, directory = directory, next_dir
            elif cmd == "pushd":
                next_dir = resolve_cd(words[1:], directory, previous_dir)
                dir_stack.append(directory)
                previous_dir, directory = directory, next_dir
            elif cmd == "popd":
                if dir_stack:
                    previous_dir, directory = directory, dir_stack.pop()
            elif os.path.basename(cmd) in ("dotnet", "dotnet.exe") and len(words) >= 2 and DOTNET.match(words[1]):
                paths = extract_dotnet_paths(words[1], words[2:])
                candidates = [expand_path(p, directory, previous_dir) for p in paths] or [directory]
                for path in candidates:
                    if os.path.basename(path) == "AiBurgerClock.Mac.csproj":
                        yield os.path.dirname(path)
                    elif os.path.isfile(os.path.join(path, "AiBurgerClock.Mac.csproj")):
                        yield path

        if boundary == "(":
            subshell_stack.append((directory, previous_dir, list(dir_stack)))
        elif boundary == ")" and subshell_stack:
            directory, previous_dir, dir_stack = subshell_stack.pop()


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
