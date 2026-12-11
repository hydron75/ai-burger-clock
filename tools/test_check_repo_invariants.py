#!/usr/bin/env python3
"""Unit tests for tools/check_repo_invariants.py using isolated temporary fixtures."""
import os
import shutil
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_repo_invariants as checker  # noqa: E402


def write_file(root, rel, content):
    full = os.path.join(root, rel)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    with open(full, "w", encoding="utf-8") as handle:
        handle.write(content)


def build_valid_repo(root):
    write_file(
        root,
        "Shared/SharedSources.props",
        '<Project><ItemGroup>\n'
        '  <Compile Include="$(MSBuildThisFileDirectory)../CoreLogic.cs" Link="Shared/CoreLogic.cs" />\n'
        '</ItemGroup></Project>\n',
    )
    write_file(root, "CoreLogic.cs", "namespace AiBurgerClock;\ninternal static class CoreLogic {}\n")
    write_file(
        root,
        "CoreLogicTests.cs",
        "namespace AiBurgerClock;\ninternal static class CoreLogicTests { public static int Run() => 1; }\n",
    )
    write_file(
        root,
        "SubStorageTests.cs",
        "namespace AiBurgerClock;\ninternal static class SubStorageTests { public static int Run() => 1; }\n",
    )
    write_file(
        root,
        "ParentStorageTests.cs",
        "namespace AiBurgerClock;\ninternal static class ParentStorageTests { public static int Run() => SubStorageTests.Run(); }\n",
    )
    write_file(
        root,
        "WindowsOnlyTests.cs",
        "namespace AiBurgerClock;\ninternal static class WindowsOnlyTests { public static int Run() => 1; }\n",
    )
    write_file(
        root,
        "SharedTestSuite.cs",
        "namespace AiBurgerClock;\n"
        "internal static class SharedTestSuite {\n"
        "  internal static Task<int> RunAllAsync() => Task.FromResult(CoreLogicTests.Run() + ParentStorageTests.Run());\n"
        "}\n",
    )
    write_file(
        root,
        "SelfTest.cs",
        "namespace AiBurgerClock;\n"
        "internal static class SelfTest {\n"
        "  static async Task<int> RunAsync() => await SharedTestSuite.RunAllAsync() + WindowsOnlyTests.Run();\n"
        "}\n",
    )
    write_file(
        root,
        "Shared.Tests/Program.cs",
        "using AiBurgerClock;\nawait SharedTestSuite.RunAllAsync();\n",
    )
    write_file(
        root,
        "Shared.Tests/AiBurgerClock.Shared.Tests.csproj",
        '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>\n'
        '  <PackageReference Include="Microsoft.Data.Sqlite" Version="10.0.14" />\n'
        '  <Compile Include="../*Tests.cs" Exclude="../WindowsOnlyTests.cs" />\n'
        '</ItemGroup></Project>\n',
    )
    write_file(
        root,
        "AiBurgerClock.csproj",
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>\n'
        '  <Version>2.16.2</Version><AssemblyVersion>2.16.2.0</AssemblyVersion><FileVersion>2.16.2.0</FileVersion>\n'
        '</PropertyGroup><ItemGroup>\n'
        '  <PackageReference Include="Microsoft.Data.Sqlite" Version="10.0.14" />\n'
        '</ItemGroup></Project>\n',
    )
    write_file(
        root,
        "Mac/AiBurgerClock.Mac.csproj",
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>\n'
        '  <Version>0.15.1</Version><AssemblyVersion>0.15.1.0</AssemblyVersion><FileVersion>0.15.1.0</FileVersion>\n'
        '  <ApplicationDisplayVersion>$(Version)</ApplicationDisplayVersion><ApplicationVersion>46</ApplicationVersion>\n'
        '</PropertyGroup><ItemGroup>\n'
        '  <PackageReference Include="Microsoft.Data.Sqlite" Version="10.0.14" />\n'
        '</ItemGroup></Project>\n',
    )
    write_file(
        root,
        "Mac/Info.plist",
        '<?xml version="1.0" encoding="UTF-8"?>\n<plist><dict><key>CFBundleIdentifier</key><string>com.example.app</string></dict></plist>\n',
    )
    write_file(root, "AGENTS.md", "# Guide\nSee [README](README.md).\n")
    write_file(root, "CLAUDE.md", "@AGENTS.md\n")
    write_file(root, "README.md", "# App\n")
    write_file(root, "VERSION_RECORDS.md", "# Versions\n")
    write_file(root, "Mac/README.md", "# Mac\nSee [README](../README.md).\n")


def run_case(name, mutate, expected_substring):
    tmp = tempfile.mkdtemp(prefix="repo-inv-test-")
    try:
        build_valid_repo(tmp)
        mutate(tmp)
        errors = checker.check_repository(tmp)
        if expected_substring is None:
            if errors:
                raise AssertionError(f"[{name}] expected pass, got errors: {errors}")
        else:
            if not any(expected_substring in e for e in errors):
                raise AssertionError(
                    f"[{name}] expected error containing {expected_substring!r}, got: {errors}"
                )
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def main():
    cases = [
        ("valid baseline", lambda r: None, None),
        (
            "missing shared source",
            lambda r: os.remove(os.path.join(r, "CoreLogic.cs")),
            "missing file 'CoreLogic.cs'",
        ),
        (
            "duplicate shared source",
            lambda r: write_file(
                r,
                "Shared/SharedSources.props",
                '<Project><ItemGroup>'
                '<Compile Include="$(MSBuildThisFileDirectory)../CoreLogic.cs" />'
                '<Compile Include="$(MSBuildThisFileDirectory)../CoreLogic.cs" />'
                '</ItemGroup></Project>',
            ),
            "more than once",
        ),
        (
            "SharedTestSuite in SharedSources.props",
            lambda r: write_file(
                r,
                "Shared/SharedSources.props",
                '<Project><ItemGroup>'
                '<Compile Include="$(MSBuildThisFileDirectory)../CoreLogic.cs" />'
                '<Compile Include="$(MSBuildThisFileDirectory)../SharedTestSuite.cs" />'
                '</ItemGroup></Project>',
            ),
            "must not include SharedTestSuite.cs",
        ),
        (
            "platform namespace in shared source",
            lambda r: write_file(r, "CoreLogic.cs", "using System.Windows.Forms;\nnamespace AiBurgerClock;\n"),
            "platform-specific namespace 'System.Windows.Forms'",
        ),
        (
            "reflection JsonSerializer in shared source",
            lambda r: write_file(
                r,
                "CoreLogic.cs",
                "using System.Text.Json;\nnamespace AiBurgerClock;\n"
                "internal static class CoreLogic { static object? X(string s) => JsonSerializer.Deserialize<int>(s); }\n",
            ),
            "reflection JsonSerializer",
        ),
        (
            "orphaned portable test",
            lambda r: write_file(
                r,
                "ForgottenTests.cs",
                "namespace AiBurgerClock;\ninternal static class ForgottenTests { public static int Run() => 1; }\n",
            ),
            "ForgottenTests.cs defines portable test runner",
        ),
        (
            "duplicate direct portable call in SelfTest",
            lambda r: write_file(
                r,
                "SelfTest.cs",
                "namespace AiBurgerClock;\ninternal static class SelfTest {\n"
                "  static async Task<int> RunAsync() => await SharedTestSuite.RunAllAsync() + CoreLogicTests.Run();\n}\n",
            ),
            "SelfTest.cs invokes portable test 'CoreLogicTests' directly",
        ),
        (
            "csproj AssemblyVersion mismatch",
            lambda r: write_file(
                r,
                "AiBurgerClock.csproj",
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<Version>2.16.3</Version><AssemblyVersion>2.16.2.0</AssemblyVersion><FileVersion>2.16.3.0</FileVersion>'
                '</PropertyGroup><ItemGroup><PackageReference Include="Microsoft.Data.Sqlite" Version="10.0.14" /></ItemGroup></Project>',
            ),
            "Keep Version, AssemblyVersion (2.16.3.0)",
        ),
        (
            "PackageReference version drift",
            lambda r: write_file(
                r,
                "Mac/AiBurgerClock.Mac.csproj",
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<Version>0.15.1</Version><AssemblyVersion>0.15.1.0</AssemblyVersion><FileVersion>0.15.1.0</FileVersion>'
                '<ApplicationDisplayVersion>$(Version)</ApplicationDisplayVersion><ApplicationVersion>46</ApplicationVersion>'
                '</PropertyGroup><ItemGroup><PackageReference Include="Microsoft.Data.Sqlite" Version="10.0.13" /></ItemGroup></Project>',
            ),
            "PackageReference 'Microsoft.Data.Sqlite' version mismatch",
        ),
        (
            "Mac/Info.plist version key",
            lambda r: write_file(
                r,
                "Mac/Info.plist",
                '<plist><dict><key>CFBundleShortVersionString</key><string>0.15.1</string></dict></plist>',
            ),
            "Mac/Info.plist must not define <key>CFBundleShortVersionString</key>",
        ),
        (
            "broken relative doc link",
            lambda r: write_file(r, "Mac/README.md", "See [broken](NONEXISTENT.md#sec).\n"),
            "Mac/README.md:1 has broken relative link",
        ),
        (
            "broken link in non-core doc",
            lambda r: write_file(r, "docs/archive/OLD.md", "See [gone](../MISSING.md).\n"),
            "docs/archive/OLD.md:1 has broken relative link '(../MISSING.md)'",
        ),
        (
            "missing anchor in other doc",
            lambda r: write_file(
                r, "docs/GUIDE.md", "# Guide\n\n## 3단계: 실제 연결 — 확인 완료\n\nSee [app](../README.md#no-such-heading).\n"
            ),
            "docs/GUIDE.md:5 links to missing anchor '#no-such-heading' in 'README.md'",
        ),
        (
            "missing same-file anchor",
            lambda r: write_file(r, "docs/GUIDE.md", "# Guide\n\nJump to [top](#guide) or [gone](#nowhere).\n"),
            "docs/GUIDE.md:3 links to missing anchor '#nowhere' in 'docs/GUIDE.md'",
        ),
        (
            "valid anchors (Korean, punctuation, duplicates, html, code fence and inline code ignored)",
            lambda r: (
                write_file(
                    r,
                    "docs/GUIDE.md",
                    "# Guide\n\n## 3단계: 실제 연결 절차 — 아이폰 표시 사용자 확인 완료\n\n"
                    "### 4.7 Antigravity CLI 조회원 (P5)\n\n## Notes\n\n## Notes\n\n"
                    "## `--self-test` 옵션\n\n<a id=\"custom-anchor\"></a>\n\n"
                    "~~~markdown\n[fenced](MISSING.md)\n## Fenced heading\n~~~\n\n"
                    "Inline `[code](MISSING.md)` is ignored.\n",
                ),
                write_file(
                    r,
                    "README.md",
                    "# App\n"
                    "[a](docs/GUIDE.md#3단계-실제-연결-절차--아이폰-표시-사용자-확인-완료) "
                    "[b](docs/GUIDE.md#47-antigravity-cli-조회원-p5) "
                    "[c](docs/GUIDE.md#notes-1) [d](docs/GUIDE.md#--self-test-옵션) "
                    "[e](docs/GUIDE.md#custom-anchor) [f](#app) [g](https://example.com/x#y)\n",
                ),
            ),
            None,
        ),
        (
            "heading inside code fence is not an anchor",
            lambda r: (
                write_file(r, "docs/GUIDE.md", "# Guide\n\n```\n## Fenced heading\n```\n"),
                write_file(r, "README.md", "# App\n[x](docs/GUIDE.md#fenced-heading)\n"),
            ),
            "README.md:2 links to missing anchor '#fenced-heading'",
        ),
        (
            "CLAUDE.md missing @AGENTS.md",
            lambda r: write_file(r, "CLAUDE.md", "# Separate rules\n"),
            "CLAUDE.md must reference @AGENTS.md",
        ),
    ]

    for name, mutate, expected in cases:
        run_case(name, mutate, expected)

    print(f"PASS check_repo_invariants tests: {len(cases)}/{len(cases)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
