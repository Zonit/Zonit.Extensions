using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Zonit.Extensions.Tests;

/// <summary>
/// The AI-assistant docs in Instruction/extensions/ ship in the packages and are compiled into the consumer's
/// editor files by buildTransitive/Zonit.Extensions.Instructions.targets. The installer reads each doc's
/// frontmatter for its summary and globs, and only the areas it lists, so a malformed header or an unlisted
/// area would drop docs from the maps without any error there.
/// </summary>
public class InstructionDocsTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string Installer = File.ReadAllText(
        Path.Combine(Root, "Source", "buildTransitive", "Zonit.Extensions.Instructions.targets"));

    public static TheoryData<string> Docs()
    {
        var data = new TheoryData<string> { "CHANGELOG.md" };
        foreach (var file in Directory.GetFiles(Path.Combine(Root, "Instruction", "extensions"), "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            data.Add(Path.GetRelativePath(Root, file).Replace('\\', '/'));
        return data;
    }

    [Theory]
    [MemberData(nameof(Docs))]
    public void Doc_HasFrontmatterTheInstallerReads(string relativePath)
    {
        var lines = File.ReadAllText(Path.Combine(Root, relativePath)).Replace("\r\n", "\n").Split('\n');

        Assert.Equal("---", lines[0]);
        var close = Array.IndexOf(lines, "---", 1);
        Assert.True(close > 1, "The frontmatter has no closing '---' line.");

        var fields = lines[1..close].Select(line => line.Split(": ", 2)).ToDictionary(pair => pair[0], pair => pair[1]);
        Assert.Subset(new HashSet<string> { "description", "globs" }, fields.Keys.ToHashSet());

        // Quoted: a description holds ': ' and a glob starts with '*', both invalid as plain YAML scalars.
        Assert.Matches("^\"[^\"]{20,300}\"$", fields["description"]);
        if (fields.TryGetValue("globs", out var globs))
            Assert.Matches("^\"\\*\\*/[^\",]+(,\\*\\*/[^\",]+)*\"$", globs);

        Assert.Equal("", lines[close + 1]);
        Assert.StartsWith("# ", lines[close + 2]);
    }

    [Fact]
    public void Areas_AreTheInstallersAreasAndEachHasAStub()
    {
        var folders = Directory.GetDirectories(Path.Combine(Root, "Instruction", "extensions"))
            .Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal).ToList();

        var listed = Regex.Match(Installer, @"string\[\] areas = \{(?<list>[^}]*)\}").Groups["list"].Value;
        Assert.Equal(folders, Regex.Matches(listed, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal));

        // Each package maps to one area and its stub copies exactly that folder.
        var buildTargets = File.ReadAllText(Path.Combine(Root, "Source", "Directory.Build.targets"));
        var mapped = Regex.Matches(buildTargets, @"'\$\(MSBuildProjectName\)' == '(?<project>[^']+)'"">(?<area>[^<]+)</ZonitInstructionArea>");
        Assert.Equal(folders, mapped.Select(m => m.Groups["area"].Value).Order(StringComparer.Ordinal));
        foreach (Match map in mapped)
        {
            var stub = XDocument.Load(Path.Combine(Root, "Source", "buildTransitive", map.Groups["project"].Value + ".targets"));
            var docRoot = stub.Root!.Elements("ItemGroup").Elements("ZonitExtDocRoot").Single();
            Assert.Equal(@"$(MSBuildThisFileDirectory)..\Instruction\extensions\" + map.Groups["area"].Value, docRoot.Attribute("Include")!.Value);
            Assert.Equal(map.Groups["area"].Value, docRoot.Element("Area")!.Value);

            var import = stub.Root.Elements("Import").Single();
            Assert.Equal("$(MSBuildThisFileDirectory)Zonit.Extensions.Instructions.targets", import.Attribute("Project")!.Value);
            Assert.Contains("_ZonitExtInstallerSeen", import.Attribute("Condition")!.Value);
        }
    }

    [Fact]
    public void DocNames_AreKnownToTheInstallersReadingOrder()
    {
        var listed = Regex.Match(Installer, @"string\[\] order = \{(?<list>[^}]*)\}").Groups["list"].Value;
        var order = Regex.Matches(listed, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet();

        Assert.Contains("changelog", order);
        foreach (var file in Directory.GetFiles(Path.Combine(Root, "Instruction", "extensions"), "*.md", SearchOption.AllDirectories))
            Assert.Contains(Path.GetFileNameWithoutExtension(file), order);
    }

    /// <summary>The installer copies this heading into the consumers' assistant files, so it has to be true.</summary>
    [Fact]
    public void Changelog_StartsWithThisVersionAndCountsItsChanges()
    {
        var version = XDocument.Load(Path.Combine(Root, "Source", "Directory.Packages.props")).Descendants("Version").Single().Value;
        var changelog = File.ReadAllText(Path.Combine(Root, "CHANGELOG.md")).Replace("\r\n", "\n");

        var entry = Regex.Match(changelog, @"^## (?<heading>.+)\n(?<body>(?:.*\n)*?)(?=## |\z)", RegexOptions.Multiline);
        var heading = Regex.Match(entry.Groups["heading"].Value, @"^(?<version>\S+) — \d{4}-\d{2}-\d{2} — (?<count>\d+) changes?$");

        Assert.True(heading.Success, $"'{entry.Groups["heading"].Value}' is not 'version — date — N changes'.");
        Assert.Equal(version, heading.Groups["version"].Value);
        Assert.Equal(int.Parse(heading.Groups["count"].Value), Regex.Count(entry.Groups["body"].Value, "^- ", RegexOptions.Multiline));
    }

    [Fact]
    public void Installer_IsWellFormed()
    {
        var installer = XDocument.Parse(Installer);
        Assert.Equal("ZonitExtInstallInstructions", installer.Root!.Elements("Target").Single().Attribute("Name")!.Value);
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Zonit.Extensions.sln")))
                return directory.FullName;
        }

        throw new InvalidOperationException("Zonit.Extensions.sln not found above " + AppContext.BaseDirectory);
    }
}
