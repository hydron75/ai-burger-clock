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
    write_file(root, "MACOS_PORT.md", "# Port\n" + "".join(f"## {n}. 절\n본문\n" for n in range(1, 25)))
    for n in range(12):
        write_file(root, f"MAINTENANCE_2_{n}_0.md", f"# 2.{n}.0\n")


def fill(size):
    return "가" * (size // 3 + 1)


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
            "commented-out portable test",
            lambda r: write_file(
                r,
                "SharedTestSuite.cs",
                "namespace AiBurgerClock;\ninternal static class SharedTestSuite {\n"
                "  internal static Task<int> RunAllAsync() => Task.FromResult(\n"
                "    // CoreLogicTests.Run() +\n    ParentStorageTests.Run());\n}\n",
            ),
            "defines portable test runner 'CoreLogicTests.Run/RunAsync'",
        ),
        (
            "block-commented suite call in SelfTest",
            lambda r: write_file(
                r,
                "SelfTest.cs",
                "namespace AiBurgerClock;\ninternal static class SelfTest {\n"
                "  static async Task<int> RunAsync() => /* await SharedTestSuite.RunAllAsync() + */ WindowsOnlyTests.Run();\n}\n",
            ),
            "SelfTest.cs must invoke SharedTestSuite.RunAllAsync() exactly once (found 0)",
        ),
        (
            "comment markers inside a string are not comments",
            lambda r: write_file(
                r,
                "SharedTestSuite.cs",
                "namespace AiBurgerClock;\ninternal static class SharedTestSuite {\n"
                '  const string Url = "https://example.test/*"; internal static Task<int> RunAllAsync() =>'
                " Task.FromResult(CoreLogicTests.Run() + ParentStorageTests.Run());\n}\n",
            ),
            None,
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
            "broken file link in non-core markdown",
            lambda r: write_file(r, "docs/notes/old.md", "# Old\nSee [gone](../../Mac/Missing.cs).\n"),
            "docs/notes/old.md:2 has broken relative link",
        ),
        (
            "missing anchor in another markdown file",
            lambda r: write_file(r, "AGENTS.md", "# Guide\nSee [README](README.md#no-such-section).\n"),
            "AGENTS.md:2 links to missing anchor '#no-such-section'",
        ),
        (
            "missing same-file anchor",
            lambda r: write_file(r, "docs/a.md", "# A\n## 1. 시작\nSee [x](#2-끝).\n"),
            "docs/a.md:3 links to missing anchor '#2-끝'",
        ),
        (
            "valid anchors: Korean punctuation, duplicates, encoded, same file",
            lambda r: (
                write_file(
                    r,
                    "docs/target.md",
                    "# T\n## 3단계: 실제 연결 — 아이폰 확인 완료\n### 4.7 Antigravity CLI 조회원 (P5)\n"
                    "## `--check` 옵션과 **강조**\n## 반복\n## 반복\n",
                ),
                write_file(
                    r,
                    "docs/source.md",
                    "# S\n"
                    "[a](target.md#3단계-실제-연결--아이폰-확인-완료) "
                    "[b](target.md#47-antigravity-cli-조회원-p5) "
                    "[c](target.md#--check-옵션과-강조) "
                    "[d](target.md#반복-1) "
                    "[e](target.md#%EB%B0%98%EB%B3%B5) "
                    "[f](#s)\n",
                ),
            ),
            None,
        ),
        (
            "links in code blocks and inline code are ignored",
            lambda r: write_file(
                r,
                "docs/code.md",
                "# C\n~~~markdown\n[x](missing.md)\n~~~\n```\n[y](#nope)\n```\n"
                "Inline `[z](missing.md#nope)` stays text.\n",
            ),
            None,
        ),
        (
            "heading inside code block is not an anchor",
            lambda r: write_file(r, "docs/fake.md", "# F\n```\n## Hidden\n```\n[x](#hidden)\n"),
            "docs/fake.md:5 links to missing anchor '#hidden'",
        ),
        (
            "MACOS_PORT.md over section limit",
            lambda r: write_file(r, "MACOS_PORT.md", "# Port\n" + "".join(f"## {n}. 절\n" for n in range(1, 26))),
            "MACOS_PORT.md has 25 sections",
        ),
        (
            "MACOS_PORT.md over byte limit",
            lambda r: write_file(r, "MACOS_PORT.md", "# Port\n## 1. 절\n" + fill(110_000)),
            "docs/archive로 옮기세요",
        ),
        (
            "MACOS_PORT.md headings in code blocks are not sections",
            lambda r: write_file(
                r, "MACOS_PORT.md", "# Port\n## 1. 절\n```\n" + "".join(f"## {n}. x\n" for n in range(2, 30)) + "```\n"
            ),
            None,
        ),
        (
            "too many root MAINTENANCE files",
            lambda r: write_file(r, "MAINTENANCE_2_99_0.md", "# 2.99.0\n"),
            "Root MAINTENANCE_*.md has 13 files",
        ),
        (
            "root MAINTENANCE over byte limit",
            lambda r: write_file(r, "MAINTENANCE_2_0_0.md", "# 2.0.0\n" + fill(90_000)),
            "docs/archive로 옮기세요",
        ),
        (
            "archived MAINTENANCE files are not counted",
            lambda r: [write_file(r, f"docs/archive/MAINTENANCE_1_{n}_0.md", fill(10_000)) for n in range(20)],
            None,
        ),
        (
            "AGENTS.md PR number",
            lambda r: write_file(r, "AGENTS.md", "# Guide\n- PR #12로 옮겼습니다.\n"),
            "AGENTS.md:2 contains history wording '#12'",
        ),
        (
            "AGENTS.md merge history (Korean)",
            lambda r: write_file(r, "AGENTS.md", "# Guide\n- main에 병합됐습니다.\n- 이미 병합되었습니다.\n"),
            "AGENTS.md:3 contains history wording '병합되었'",
        ),
        (
            "AGENTS.md merge history (English)",
            lambda r: write_file(r, "AGENTS.md", "# Guide\n- Merged in October.\n"),
            "contains history wording 'Merged in'",
        ),
        (
            "AGENTS.md allowed: link targets, backticks, date labels, headings",
            lambda r: (
                write_file(r, "README.md", "# App\n## 13. 검사\n"),
                write_file(
                    r,
                    "AGENTS.md",
                    "# Guide\n## 규칙\n- **이력 보관(2026-12-06):** [README](README.md#13-검사) 참고.\n"
                    "- 금지어는 `#숫자`, `병합됐`, `merged in`입니다.\n"
                    "~~~\nmerged in #12\n~~~\n",
                ),
            ),
            None,
        ),
        (
            "API credit host repeats sign-in path list (Mac)",
            lambda r: write_file(
                r, "Mac/MacApiCreditWeb.cs",
                'namespace AiBurgerClock;\nstatic class X { static string[] P = ["login", "check-email", "enter-code"]; }\n',
            ),
            "Mac/MacApiCreditWeb.cs:2 repeats the API credit sign-in path list",
        ),
        (
            "API credit host repeats sign-in path list (Windows)",
            lambda r: write_file(r, "WindowsClaudeCreditWeb.cs", 'namespace AiBurgerClock;\n// "oauth"\n'),
            "WindowsClaudeCreditWeb.cs:2 repeats the API credit sign-in path list",
        ),
        (
            "API credit hosts call the shared return-page rule",
            lambda r: (
                write_file(r, "WindowsClaudeCreditWeb.cs", "namespace AiBurgerClock;\n// ApiCreditPages.IsReturnPage\n"),
                write_file(r, "Mac/MacApiCreditWeb.cs", "namespace AiBurgerClock;\n// ApiCreditPages.IsReturnPage\n"),
            ),
            None,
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
