using System.Text.RegularExpressions;

namespace Plannr.Tests.Structure;

/// <summary>
/// Keeps each build guide's checklist and its TODOs in the code in step, the
/// way StructureManifestTests does for placeholders: a TODO with no entry in
/// its guide's checklist, or a ticked entry whose TODO is still in the code,
/// fails here. Each guide owns the TODOs with its letter.
/// </summary>
public sealed partial class GuideChecklistTests
{
    public static TheoryData<string, string> Guides => new()
    {
        { "docs/guides/hand-offs.md", "H" },
        { "docs/guides/server.md", "S" },
    };

    private static readonly Lazy<string> Root = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "docs", "guides")))
        {
            directory = directory.Parent
                ?? throw new InvalidOperationException($"docs/guides not found above {AppContext.BaseDirectory}.");
        }

        return directory.FullName;
    });

    /// <summary>Every TODO(Xn.n) id in backend/src with this guide's letter, with the file it's in.</summary>
    private static Dictionary<string, string> TodosInCode(string letter)
    {
        var found = new Dictionary<string, string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root.Value, "backend", "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            {
                continue;
            }

            foreach (Match match in Todo().Matches(File.ReadAllText(file)))
            {
                var id = match.Groups["id"].Value;
                if (id.StartsWith(letter, StringComparison.Ordinal))
                {
                    found.TryAdd(id, Path.GetRelativePath(Root.Value, file).Replace('\\', '/'));
                }
            }
        }

        return found;
    }

    /// <summary>Checklist lines with this guide's letter: "- [ ] **S1.2** ..." (to do) or "- [x] **S1.2** ..." (done).</summary>
    private static Dictionary<string, bool> Checklist(string guide, string letter) =>
        ChecklistLine().Matches(File.ReadAllText(Path.Combine(Root.Value, guide)))
            .Where(m => m.Groups["id"].Value.StartsWith(letter, StringComparison.Ordinal))
            .ToDictionary(m => m.Groups["id"].Value, m => m.Groups["done"].Value is "x" or "X");

    [Theory]
    [MemberData(nameof(Guides))]
    public void EveryTodoInTheCode_IsInTheChecklist(string guide, string letter)
    {
        var checklist = Checklist(guide, letter);

        var problems = TodosInCode(letter)
            .Where(todo => !checklist.ContainsKey(todo.Key))
            .Select(todo => $"{todo.Key} (in {todo.Value}) has no '- [ ] **{todo.Key}**' line in {guide}.")
            .ToList();

        Assert.True(problems.Count == 0, $"TODOs missing from {guide}:\n  - " + string.Join("\n  - ", problems));
    }

    [Theory]
    [MemberData(nameof(Guides))]
    public void TheChecklist_MatchesWhatsLeftInTheCode(string guide, string letter)
    {
        var todos = TodosInCode(letter);
        var problems = new List<string>();

        foreach (var (id, done) in Checklist(guide, letter))
        {
            if (done && todos.TryGetValue(id, out var file))
            {
                problems.Add($"{id} is ticked, but its TODO is still in {file}. Finish it, or untick it.");
            }
            else if (!done && !todos.ContainsKey(id))
            {
                problems.Add($"{id} is gone from the code: tick it ('- [x]').");
            }
        }

        Assert.True(problems.Count == 0, $"{guide} out of step with the code:\n  - " + string.Join("\n  - ", problems));
    }

    [GeneratedRegex(@"TODO\((?<id>[A-Z]\d+\.\d+)\)")]
    private static partial Regex Todo();

    [GeneratedRegex(@"^- \[(?<done>[ xX])\] \*\*(?<id>[A-Z]\d+\.\d+)\*\*", RegexOptions.Multiline)]
    private static partial Regex ChecklistLine();
}
