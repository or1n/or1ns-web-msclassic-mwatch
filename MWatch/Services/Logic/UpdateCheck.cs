namespace MWatch.Services;

/// <summary>Whether a release tag ("v0.0.40") is newer than the installed version (major.minor.patch).</summary>
public static class UpdateCheck
{
    public static bool Newer(Version? installed, string? tag) =>
        installed is not null && Version.TryParse(tag?.Trim().TrimStart('v'), out var latest) && latest.Build >= 0
        && latest > new Version(installed.Major, installed.Minor, Math.Max(0, installed.Build));
}
