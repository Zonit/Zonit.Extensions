using System.Diagnostics;

namespace Zonit.Extensions.Tests;

/// <summary>
/// The instruction installer (buildTransitive) run by MSBuild against a throw-away workspace: a nested
/// solution does not move the root, and guides that a newer package no longer ships are removed.
/// </summary>
public sealed class InstructionInstallerTests : IDisposable
{
    private static readonly string Installer = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Source", "buildTransitive", "Zonit.Extensions.Instructions.targets"));

    private readonly string _workspace = Directory.CreateTempSubdirectory("zonit-installer-").FullName;

    public void Dispose() => Directory.Delete(_workspace, recursive: true);

    private string Docs(params string[] guides)
    {
        var docs = Path.Combine(_workspace, "package-docs");
        if (Directory.Exists(docs))
            Directory.Delete(docs, recursive: true);
        Directory.CreateDirectory(docs);
        foreach (var guide in guides)
        {
            File.WriteAllText(Path.Combine(docs, guide + ".md"), $"""
                ---
                summary: "{guide} guide"
                globs: "**/*.cs"
                ---
                # {guide}
                """);
        }
        return docs;
    }

    private void Install(string projectDir, string docs)
    {
        Directory.CreateDirectory(projectDir);
        var project = Path.Combine(projectDir, "probe.proj");
        File.WriteAllText(project, $"""
            <Project>
              <ItemGroup>
                <ZonitExtDocRoot Include="{docs}"><Area>core</Area></ZonitExtDocRoot>
              </ItemGroup>
              <Import Project="{Installer}" />
              <Target Name="Build" />
            </Project>
            """);

        var start = new ProcessStartInfo("dotnet", ["msbuild", project, "-t:Build;ZonitExtInstallInstructions", "-nologo", "-v:q"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // CI variables would switch the installer off; this test is about what it does when it runs.
        foreach (var name in new[] { "CI", "GITHUB_ACTIONS", "TF_BUILD", "ContinuousIntegrationBuild" })
            start.Environment.Remove(name);

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output);
    }

    [Fact]
    public void A_nested_solution_does_not_move_the_root_and_removed_guides_are_cleaned_up()
    {
        Directory.CreateDirectory(Path.Combine(_workspace, ".git"));
        Directory.CreateDirectory(Path.Combine(_workspace, ".cursor"));
        var nested = Path.Combine(_workspace, "src", "plugin");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(_workspace, "src", "Plugin.sln"), "");

        Install(nested, Docs("alpha", "beta"));

        var tree = Path.Combine(_workspace, ".zonit", "extensions", "core");
        var rules = Path.Combine(_workspace, ".cursor", "rules");
        Assert.True(File.Exists(Path.Combine(tree, "alpha.md")));
        Assert.True(File.Exists(Path.Combine(tree, "beta.md")));
        Assert.True(File.Exists(Path.Combine(rules, "zonit-ext-core-beta.mdc")));
        Assert.False(Directory.Exists(Path.Combine(_workspace, "src", ".zonit")));

        // The next package version renames beta to gamma.
        Install(nested, Docs("alpha", "gamma"));

        Assert.True(File.Exists(Path.Combine(tree, "gamma.md")));
        Assert.False(File.Exists(Path.Combine(tree, "beta.md")));
        Assert.True(File.Exists(Path.Combine(rules, "zonit-ext-core-gamma.mdc")));
        Assert.False(File.Exists(Path.Combine(rules, "zonit-ext-core-beta.mdc")));
    }

    [Fact]
    public void The_assistant_files_name_the_installed_version_and_where_its_news_are()
    {
        Directory.CreateDirectory(Path.Combine(_workspace, ".git"));
        Directory.CreateDirectory(Path.Combine(_workspace, ".claude"));
        var docs = Docs("alpha");
        var changelog = Path.Combine(docs, "changelog.md");

        File.WriteAllText(changelog, "---\ndescription: \"News\"\n---\n\n# What is new\n\n## 11.0.1 — 2027-01-02 — 3 changes\n\n- one\n\n## 11.0.0 — 2026-12-30 — 1 change\n");
        Install(_workspace, docs);

        foreach (var file in new[] { "CLAUDE.md", ".zonit/index.md", ".claude/skills/zonit-extensions/SKILL.md" })
        {
            var text = File.ReadAllText(Path.Combine(_workspace, file));
            Assert.Contains("**11.0.1 — 2027-01-02 — 3 changes**", text);
            Assert.Contains("`.zonit/extensions/core/changelog.md`", text);
            Assert.DoesNotContain("11.0.0", text);
        }
    }
}
