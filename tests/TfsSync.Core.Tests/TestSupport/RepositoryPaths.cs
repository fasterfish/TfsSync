namespace TfsSync.Core.Tests.TestSupport;

internal static class RepositoryPaths
{
    public static string Root { get; } = FindRoot();

    public static string ExampleManifest => Path.Combine(Root, "examples", "03-presets-and-defaults", "manifest.yaml");

    private static string FindRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TfsSync.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository root (TfsSync.slnx).");
    }
}
