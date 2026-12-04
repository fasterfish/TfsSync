namespace TfsSync.Cli;

/// <summary>
/// Defines the deterministic process exit codes used by the CLI.
/// </summary>
internal static class ExitCodes
{
    /// <summary>The command completed successfully.</summary>
    public const int Success = 0;

    /// <summary>The command failed at runtime, for example because TFS returned an error.</summary>
    public const int RuntimeError = 1;

    /// <summary>The input, manifest, or configuration is invalid.</summary>
    public const int InvalidInput = 2;
}
