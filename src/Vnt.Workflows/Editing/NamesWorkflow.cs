using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Workflows.Editing;

/// <summary>The speaker names to translate.</summary>
/// <param name="Exists">translation/names.json exists; export writes it for games whose lines name their speakers.</param>
public sealed record NamesData(IReadOnlyList<NameEntry> Names, bool Exists);

/// <param name="Saved">Names whose English was written.</param>
/// <param name="Skipped">Names no longer in names.json, which export wrote again meanwhile.</param>
public sealed record NamesSaveResult(int Saved, IReadOnlyList<NameEntry> Skipped);

/// <summary>The speaker names editor: <c>translation/names.json</c>, which import copies into the patch.</summary>
public static class NamesWorkflow
{
    public static string PathOf(Project project) => Path.Combine(project.TranslationDirectory, NamesFile.FileName);

    public static async Task<NamesData> LoadAsync(Project project, CancellationToken cancellationToken)
    {
        NamesFile? file = await StatusReporter.ReadOptionalAsync(PathOf(project), VntJson.Context.NamesFile, cancellationToken);
        return new NamesData(file?.Names ?? [], file is not null);
    }

    /// <summary>What the game can't show in a name's English, checked as it's typed.</summary>
    public static Func<string, IReadOnlyList<string>> Rules(VntServices services, Project project)
    {
        IEngine engine = services.Engines.Get(project.Config.Engine);
        return translation => translation.Length == 0 ? [] : Validator.CheckName(engine, translation);
    }

    /// <summary>
    /// Every problem validate finds in these names, by the name as the game shows it: characters the game can't show,
    /// and names too long for the tables the game also looks speakers up by.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> CheckAsync(
        VntServices services, Project project, IReadOnlyList<NameEntry> names, CancellationToken cancellationToken)
    {
        IEngine engine = services.Engines.Get(project.Config.Engine);
        List<(string Source, string Translation, string Problem)> problems = await Validator.CheckNamesAsync(engine, project, names, cancellationToken);
        return problems
            .GroupBy(p => p.Source, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(p => p.Problem).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Writes the names' English into names.json. The file is read again first, so names translated meanwhile, by the
    /// AI step for example, are kept, and its order and line counts stay as export wrote them.
    /// </summary>
    public static async Task<NamesSaveResult> SaveAsync(Project project, IReadOnlyList<NameEntry> edited, CancellationToken cancellationToken)
    {
        string path = PathOf(project);
        NamesFile file = await StatusReporter.ReadOptionalAsync(path, VntJson.Context.NamesFile, cancellationToken) ?? new NamesFile();
        var wanted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (NameEntry name in edited)
        {
            wanted[name.Source] = name.Translation.Trim();
        }

        var applied = new HashSet<string>(StringComparer.Ordinal);
        var names = new List<NameEntry>(file.Names.Count);
        foreach (NameEntry name in file.Names)
        {
            if (wanted.TryGetValue(name.Source, out string? translation) && applied.Add(name.Source))
            {
                names.Add(name with { Translation = translation });
            }
            else
            {
                names.Add(name);
            }
        }

        if (applied.Count > 0)
        {
            await JsonFiles.WriteAsync(path, file with { Names = names }, VntJson.Context.NamesFile, cancellationToken);
        }

        List<NameEntry> skipped = edited.Where(n => !applied.Contains(n.Source)).ToList();
        return new NamesSaveResult(applied.Count, skipped);
    }
}
