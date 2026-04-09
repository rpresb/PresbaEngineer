using System.Text.RegularExpressions;

namespace PresbaEngineer.Telemetry;

public static class LmuTelemetryPathResolver
{
    private const string DefaultInstallTelemetryFolder = @"C:\Program Files (x86)\Steam\steamapps\common\Le Mans Ultimate\UserData\Telemetry";

    public static bool TryResolveExistingTelemetryFolder(out string telemetryFolder)
    {
        foreach (var candidate in GetCandidateFolders())
        {
            if (Directory.Exists(candidate))
            {
                telemetryFolder = candidate;
                return true;
            }
        }

        telemetryFolder = string.Empty;
        return false;
    }

    public static bool TryGetLatestDuckDbFile(out string duckDbFilePath)
    {
        var latestFile = GetDuckDbFilesOrdered().FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(latestFile))
        {
            duckDbFilePath = latestFile;
            return true;
        }

        duckDbFilePath = string.Empty;
        return false;
    }

    public static IReadOnlyList<string> GetDuckDbFilesOrdered()
    {
        var files = new List<(string Path, DateTime LastWriteUtc)>();

        foreach (var candidate in GetCandidateFolders())
        {
            if (!Directory.Exists(candidate))
            {
                continue;
            }

            try
            {
                foreach (var file in Directory.GetFiles(candidate, "*.duckdb", SearchOption.TopDirectoryOnly))
                {
                    files.Add((file, File.GetLastWriteTimeUtc(file)));
                }
            }
            catch
            {
                // Continue trying other candidate folders.
            }
        }

        return files
            .OrderByDescending(item => item.LastWriteUtc)
            .Select(item => item.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<string> GetCandidateFolders()
    {
        var folders = new List<string>();

        var envPath = Environment.GetEnvironmentVariable("PRESBA_LMU_TELEMETRY_FOLDER");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            folders.Add(envPath);
        }

        folders.Add(DefaultInstallTelemetryFolder);

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            folders.Add(Path.Combine(userProfile, "Documents", "My Games", "Le Mans Ultimate", "UserData", "Telemetry"));
            folders.Add(Path.Combine(userProfile, "Documents", "My Games", "LeMansUltimate", "UserData", "Telemetry"));
        }

        foreach (var steamLibrary in EnumerateSteamLibraries())
        {
            folders.Add(Path.Combine(steamLibrary, "steamapps", "common", "Le Mans Ultimate", "UserData", "Telemetry"));
        }

        return folders
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IEnumerable<string> EnumerateSteamLibraries()
    {
        foreach (var vdfPath in GetSteamLibraryVdfCandidates())
        {
            if (!File.Exists(vdfPath))
            {
                continue;
            }

            string content;
            try
            {
                content = File.ReadAllText(vdfPath);
            }
            catch
            {
                continue;
            }

            var matches = Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                if (match.Groups.Count < 2)
                {
                    continue;
                }

                var libraryPath = match.Groups[1].Value.Replace("\\\\", "\\").Trim();
                if (!string.IsNullOrWhiteSpace(libraryPath))
                {
                    yield return libraryPath;
                }
            }
        }
    }

    private static IEnumerable<string> GetSteamLibraryVdfCandidates()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFilesX86))
        {
            yield return Path.Combine(programFilesX86, "Steam", "steamapps", "libraryfolders.vdf");
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return Path.Combine(programFiles, "Steam", "steamapps", "libraryfolders.vdf");
        }
    }
}