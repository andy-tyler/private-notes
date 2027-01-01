namespace PrivateNotes.Poc04.Tests;

internal static class FixturePaths
{
    public static IEnumerable<string> All()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "fixtures", "documents");
            if (Directory.Exists(candidate))
            {
                foreach (var f in Directory.GetFiles(candidate, "*.json").OrderBy(f => f))
                    yield return f;
                yield break;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("fixtures/documents not found above " + AppContext.BaseDirectory);
    }
}
