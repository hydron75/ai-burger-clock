#!/usr/bin/env python3
"""Verify cross-platform repository invariants for AI Burger Clock.

Runs identically on Windows, macOS, and Linux with Python 3 standard library only.
Each violation reports the exact file, rule, and required fix.
"""
import argparse
import glob
import os
import re
import subprocess
import sys
import unicodedata
from urllib.parse import unquote
import xml.etree.ElementTree as ET

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

FORBIDDEN_SHARED_USINGS = (
    "System.Windows.Forms",
    "AppKit",
    "Foundation",
    "CoreGraphics",
    "ObjCRuntime",
    "Microsoft.Win32",
    "Microsoft.Web.WebView2",
)

FORBIDDEN_PLIST_KEYS = (
    "CFBundleShortVersionString",
    "CFBundleVersion",
)

DOC_WALK_SKIP_DIRS = {".git", "bin", "obj", "dist", "artifacts", "node_modules"}

REFLECTION_JSON_RE = re.compile(
    r"\bJsonSerializer\.(?:Serialize|Deserialize|SerializeToUtf8Bytes|DeserializeAsync|SerializeAsync)\s*<"
)
TEST_ENTRYPOINT_RE = re.compile(r"\bstatic\b[^{;]*\bRun(?:Async)?\s*\(")
CLASS_DECL_RE = re.compile(r"\bclass\s+(\w+)")
SHARED_INCLUDE_RE = re.compile(r'Include="\$\(MSBuildThisFileDirectory\)\.\./([^"]+)"')
USING_RE = re.compile(r"^\s*using\s+(?:static\s+)?([A-Za-z0-9_.]+)\s*;", re.MULTILINE)
MD_LINK_RE = re.compile(r"!?\[[^\]]*\]\(([^)]+)\)")
FENCE_RE = re.compile(r"^ {0,3}(`{3,}|~{3,})")
INLINE_CODE_RE = re.compile(r"(`+)(.+?)\1")
HEADING_RE = re.compile(r"^ {0,3}(#{1,6})\s+(.*?)\s*#*\s*$")
HTML_ANCHOR_RE = re.compile(r"<a\s+[^>]*?\b(?:id|name)\s*=\s*[\"']([^\"']+)[\"']", re.IGNORECASE)


def read_text(path):
    with open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_xml_ns(tag):
    return tag.split("}", 1)[-1]


def parse_csproj_properties_and_packages(path):
    tree = ET.parse(path)
    root = tree.getroot()
    props = {}
    packages = {}
    for elem in root.iter():
        tag = strip_xml_ns(elem.tag)
        if tag in ("Version", "AssemblyVersion", "FileVersion", "ApplicationDisplayVersion", "ApplicationVersion"):
            if elem.text is not None and tag not in props:
                props[tag] = elem.text.strip()
        elif tag == "PackageReference":
            name = elem.attrib.get("Include")
            version = elem.attrib.get("Version")
            if name and version:
                packages[name] = version.strip()
    return props, packages


def check_shared_sources(root, errors):
    props_path = os.path.join(root, "Shared", "SharedSources.props")
    if not os.path.isfile(props_path):
        errors.append("Shared/SharedSources.props is missing.")
        return

    text = read_text(props_path)
    includes = SHARED_INCLUDE_RE.findall(text)
    if not includes:
        errors.append("Shared/SharedSources.props lists no shared Compile Include entries.")
        return

    seen = set()
    for rel in includes:
        norm = rel.replace("\\", "/")
        if norm in seen:
            errors.append(
                f"Shared/SharedSources.props lists '{norm}' more than once. "
                "Remove the duplicate <Compile Include> entry."
            )
            continue
        seen.add(norm)

        if os.path.basename(norm) == "SharedTestSuite.cs":
            errors.append(
                "Shared/SharedSources.props must not include SharedTestSuite.cs (test-only source). "
                "Remove it from Shared/SharedSources.props."
            )

        full = os.path.join(root, norm)
        if not os.path.isfile(full):
            errors.append(
                f"Shared/SharedSources.props references missing file '{norm}'. "
                "Restore the file or remove the stale <Compile Include> entry."
            )
            continue

        src = read_text(full)
        for match in USING_RE.finditer(src):
            ns = match.group(1)
            for forbidden in FORBIDDEN_SHARED_USINGS:
                if ns == forbidden or ns.startswith(forbidden + "."):
                    errors.append(
                        f"{norm} imports platform-specific namespace '{ns}' while listed in Shared/SharedSources.props. "
                        "Move OS-specific code out of shared sources into Windows-only or Mac-only files."
                    )

        for lineno, line in enumerate(src.splitlines(), 1):
            code = line.split("//", 1)[0]
            if REFLECTION_JSON_RE.search(code):
                errors.append(
                    f"{norm}:{lineno} uses generic reflection JsonSerializer (`{code.strip()}`), "
                    "which breaks Mac trimming (IL2026). Use a source-generated JsonSerializerContext "
                    "(e.g. QuotaJsonContext.Default.*)."
                )


def check_shared_test_wiring(root, errors):
    suite_path = os.path.join(root, "SharedTestSuite.cs")
    shared_tests_csproj = os.path.join(root, "Shared.Tests", "AiBurgerClock.Shared.Tests.csproj")
    self_test_path = os.path.join(root, "SelfTest.cs")
    shared_program_path = os.path.join(root, "Shared.Tests", "Program.cs")

    if not os.path.isfile(suite_path):
        errors.append("SharedTestSuite.cs is missing; portable tests must have a single canonical execution list.")
        return
    if not os.path.isfile(shared_tests_csproj):
        errors.append("Shared.Tests/AiBurgerClock.Shared.Tests.csproj is missing.")
        return

    csproj_text = read_text(shared_tests_csproj)
    excl_match = re.search(r'Exclude="([^"]+)"', csproj_text)
    excluded = {os.path.basename(p.strip().replace("\\", "/")) for p in excl_match.group(1).split(";")} if excl_match else set()

    suite_text = read_text(suite_path)
    portable_files = [
        os.path.basename(p)
        for p in sorted(glob.glob(os.path.join(root, "*Tests.cs")))
        if os.path.basename(p) not in excluded
    ]

    # Map each portable test file that declares a Run/RunAsync entrypoint to its primary test class.
    class_to_file = {}
    file_texts = {}
    for fname in portable_files:
        text = read_text(os.path.join(root, fname))
        file_texts[fname] = text
        if not TEST_ENTRYPOINT_RE.search(text):
            continue
        classes = CLASS_DECL_RE.findall(text)
        if not classes:
            continue
        stem = os.path.splitext(fname)[0]
        primary = stem if stem in classes else next((c for c in classes if c.endswith("Tests")), classes[0])
        class_to_file[primary] = fname

    # Build reachability graph starting from SharedTestSuite.cs.
    directly_registered = set()
    for cls in class_to_file:
        if re.search(rf"\b{re.escape(cls)}\s*\.\s*Run(?:Async)?\s*\(", suite_text):
            directly_registered.add(cls)

    reachable = set(directly_registered)
    queue = list(directly_registered)
    while queue:
        current = queue.pop()
        text = file_texts[class_to_file[current]]
        for cls in class_to_file:
            if cls in reachable:
                continue
            if re.search(rf"\b{re.escape(cls)}\s*\.\s*Run(?:Async)?\s*\(", text):
                reachable.add(cls)
                queue.append(cls)

    for cls, fname in sorted(class_to_file.items(), key=lambda item: item[1]):
        if cls not in reachable:
            errors.append(
                f"{fname} defines portable test runner '{cls}.Run/RunAsync' but is not reachable from SharedTestSuite.cs. "
                "Register it in SharedTestSuite.cs, or if it is Windows-only, exclude it in "
                "Shared.Tests/AiBurgerClock.Shared.Tests.csproj and call it from SelfTest.cs."
            )

    for host_path, label in ((self_test_path, "SelfTest.cs"), (shared_program_path, "Shared.Tests/Program.cs")):
        if not os.path.isfile(host_path):
            errors.append(f"{label} is missing.")
            continue
        host_text = read_text(host_path)
        calls = len(re.findall(r"\bSharedTestSuite\.RunAllAsync\s*\(", host_text))
        if calls != 1:
            errors.append(
                f"{label} must invoke SharedTestSuite.RunAllAsync() exactly once (found {calls})."
            )
        for cls in sorted(directly_registered):
            if re.search(rf"\b{re.escape(cls)}\s*\.\s*Run(?:Async)?\s*\(", host_text):
                errors.append(
                    f"{label} invokes portable test '{cls}' directly even though it is already in SharedTestSuite.cs. "
                    "Remove the duplicate direct call and rely on SharedTestSuite.RunAllAsync()."
                )


def check_versions_and_packages(root, errors):
    win_csproj = os.path.join(root, "AiBurgerClock.csproj")
    mac_csproj = os.path.join(root, "Mac", "AiBurgerClock.Mac.csproj")
    shared_csproj = os.path.join(root, "Shared.Tests", "AiBurgerClock.Shared.Tests.csproj")

    all_packages = {}
    for rel, path, is_app in (
        ("AiBurgerClock.csproj", win_csproj, True),
        ("Mac/AiBurgerClock.Mac.csproj", mac_csproj, True),
        ("Shared.Tests/AiBurgerClock.Shared.Tests.csproj", shared_csproj, False),
    ):
        if not os.path.isfile(path):
            errors.append(f"{rel} is missing.")
            continue
        props, packages = parse_csproj_properties_and_packages(path)
        for pkg, ver in packages.items():
            all_packages.setdefault(pkg, []).append((rel, ver))

        if not is_app:
            continue

        version = props.get("Version")
        asm_version = props.get("AssemblyVersion")
        file_version = props.get("FileVersion")
        if not version:
            errors.append(f"{rel} is missing <Version>.")
        else:
            expected_four = f"{version}.0" if version.count(".") == 2 else version
            if asm_version != expected_four:
                errors.append(
                    f"{rel} has <Version>{version}</Version> but <AssemblyVersion>{asm_version}</AssemblyVersion>. "
                    f"Keep Version, AssemblyVersion ({expected_four}), and FileVersion ({expected_four}) in sync."
                )
            if file_version != expected_four:
                errors.append(
                    f"{rel} has <Version>{version}</Version> but <FileVersion>{file_version}</FileVersion>. "
                    f"Keep Version, AssemblyVersion ({expected_four}), and FileVersion ({expected_four}) in sync."
                )

        if rel == "Mac/AiBurgerClock.Mac.csproj":
            disp = props.get("ApplicationDisplayVersion")
            if disp not in ("$(Version)", version):
                errors.append(
                    f"{rel} has <ApplicationDisplayVersion>{disp}</ApplicationDisplayVersion>. "
                    "Set <ApplicationDisplayVersion>$(Version)</ApplicationDisplayVersion>."
                )
            app_ver = props.get("ApplicationVersion")
            if not app_ver or not app_ver.isdigit() or int(app_ver) <= 0:
                errors.append(
                    f"{rel} must define a positive integer <ApplicationVersion> (found {app_ver!r})."
                )

    for pkg, entries in sorted(all_packages.items()):
        versions = {ver for _, ver in entries}
        if len(versions) > 1:
            detail = ", ".join(f"{rel}={ver}" for rel, ver in entries)
            errors.append(
                f"PackageReference '{pkg}' version mismatch across projects: {detail}. "
                "Align all projects to the same package version."
            )

    plist_path = os.path.join(root, "Mac", "Info.plist")
    if os.path.isfile(plist_path):
        plist_text = read_text(plist_path)
        for key in FORBIDDEN_PLIST_KEYS:
            if f"<key>{key}</key>" in plist_text:
                errors.append(
                    f"Mac/Info.plist must not define <key>{key}</key>. "
                    "Mac bundle versions belong exclusively in Mac/AiBurgerClock.Mac.csproj "
                    "(AGENTS.md / MACOS_PORT #24)."
                )


def list_markdown_files(root):
    """Tracked Markdown files (`git ls-files '*.md'`), or a directory walk outside a git work tree."""
    try:
        result = subprocess.run(
            ["git", "-C", root, "ls-files", "-z", "--", "*.md"],
            capture_output=True,
            check=False,
        )
    except OSError:
        result = None
    if result is not None and result.returncode == 0:
        rels = [p for p in result.stdout.decode("utf-8").split("\0") if p]
        return sorted(rel for rel in rels if os.path.isfile(os.path.join(root, rel)))

    rels = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in DOC_WALK_SKIP_DIRS]
        for name in filenames:
            if name.endswith(".md"):
                rels.append(os.path.relpath(os.path.join(dirpath, name), root).replace(os.sep, "/"))
    return sorted(rels)


def iter_markdown_lines(text, strip_inline_code=True):
    """Yield (lineno, line) for lines outside fenced code blocks; optionally drop inline code spans."""
    fence = None
    for lineno, line in enumerate(text.splitlines(), 1):
        match = FENCE_RE.match(line)
        if fence is None:
            if match:
                fence = match.group(1)
                continue
            yield lineno, INLINE_CODE_RE.sub("", line) if strip_inline_code else line
        elif match and match.group(1)[0] == fence[0] and len(match.group(1)) >= len(fence) \
                and not line.strip()[len(match.group(1)):].strip():
            fence = None


def github_heading_slug(text):
    """Approximate GitHub's heading anchor: rendered text, lowercased, punctuation dropped, spaces to '-'."""
    text = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"(`+)(.+?)\1", r"\2", text)
    text = re.sub(r"<[^>]+>", "", text)
    text = text.lower()
    kept = []
    for ch in text:
        cat = unicodedata.category(ch)
        if ch in (" ", "-", "_") or cat[0] in ("L", "M", "N"):
            kept.append(ch)
    return "".join(kept).replace(" ", "-")


def markdown_anchors(text):
    anchors = set()
    counts = {}
    for _, line in iter_markdown_lines(text, strip_inline_code=False):
        heading = HEADING_RE.match(line)
        if heading:
            slug = github_heading_slug(heading.group(2))
            n = counts.get(slug, 0)
            counts[slug] = n + 1
            anchors.add(slug if n == 0 else f"{slug}-{n}")
        for match in HTML_ANCHOR_RE.finditer(line):
            anchors.add(match.group(1))
    return anchors


def check_core_docs(root, errors):
    claude_path = os.path.join(root, "CLAUDE.md")
    if os.path.isfile(claude_path):
        if "@AGENTS.md" not in read_text(claude_path):
            errors.append(
                "CLAUDE.md must reference @AGENTS.md so Claude and Codex read the same workspace rules."
            )

    anchor_cache = {}

    def anchors_for(path):
        if path not in anchor_cache:
            anchor_cache[path] = markdown_anchors(read_text(path))
        return anchor_cache[path]

    for rel in list_markdown_files(root):
        full = os.path.join(root, rel)
        base_dir = os.path.dirname(full)
        for lineno, line in iter_markdown_lines(read_text(full)):
            for match in MD_LINK_RE.finditer(line):
                target = match.group(1).strip()
                if target.startswith("<") and ">" in target:
                    target = target[1:target.index(">")]
                else:
                    target = target.split()[0] if target else target
                if not target or re.match(r"^[A-Za-z][A-Za-z0-9+.-]*:", target):
                    continue
                path_part, _, fragment = target.partition("#")
                path_part = unquote(path_part.strip())
                fragment = unquote(fragment.strip())
                resolved = os.path.normpath(os.path.join(base_dir, path_part)) if path_part else full
                shown = f"{rel}:{lineno}"
                if not os.path.exists(resolved):
                    errors.append(
                        f"{shown} has broken relative link '({target})' "
                        f"(resolved to '{os.path.relpath(resolved, root).replace(os.sep, '/')}'). "
                        "Fix the relative path or remove the stale link."
                    )
                    continue
                if fragment and os.path.isfile(resolved) and resolved.endswith(".md"):
                    if fragment.lower() not in {a.lower() for a in anchors_for(resolved)}:
                        errors.append(
                            f"{shown} links to missing anchor '#{fragment}' in "
                            f"'{os.path.relpath(resolved, root).replace(os.sep, '/')}'. "
                            "Update the anchor to match the current heading or remove it."
                        )


def check_repository(root):
    errors = []
    check_shared_sources(root, errors)
    check_shared_test_wiring(root, errors)
    check_versions_and_packages(root, errors)
    check_core_docs(root, errors)
    return errors


def main():
    parser = argparse.ArgumentParser(description="Check cross-platform repository invariants.")
    parser.add_argument("--root", default=REPO_ROOT, help="Repository root directory to inspect")
    args = parser.parse_args()

    errors = check_repository(os.path.abspath(args.root))
    if errors:
        for err in errors:
            print(f"FAIL: {err}", file=sys.stderr)
        print(f"\nFound {len(errors)} repository invariant violation(s).", file=sys.stderr)
        return 1

    print("PASS repository invariants: shared sources, test wiring, versions/plist/packages, and Markdown links/anchors")
    return 0


if __name__ == "__main__":
    sys.exit(main())
