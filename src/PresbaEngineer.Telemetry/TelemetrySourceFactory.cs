using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using rF2SharedMemoryNet.RF2Data.Constants;

namespace PresbaEngineer.Telemetry;

public static class TelemetrySourceFactory
{
    public static ITelemetrySource CreateFromEnvironment()
    {
        var sharedMemoryEnabled = IsSharedMemoryEnabled();
        var mapAvailable = sharedMemoryEnabled && OperatingSystem.IsWindows() && IsSharedMemoryMapAvailable();
        if (mapAvailable)
        {
            PresbaLogger.Info("SourceFactory", "Selected LMU shared-memory source.");
#pragma warning disable CA1416
            return new LmuSharedMemoryTelemetrySource();
#pragma warning restore CA1416
        }

        if (LmuTelemetryPathResolver.TryResolveExistingTelemetryFolder(out var lmuFolder)
            && Directory.GetFiles(lmuFolder, "*.duckdb", SearchOption.TopDirectoryOnly).Length > 0)
        {
            PresbaLogger.Info("SourceFactory", $"Selected LMU DuckDB source: {lmuFolder}");
            return new LmuDuckDbTelemetrySource(lmuFolder);
        }

        var csvPath = Environment.GetEnvironmentVariable("PRESBA_TELEMETRY_CSV");

        if (!string.IsNullOrWhiteSpace(csvPath) && File.Exists(csvPath))
        {
            PresbaLogger.Info("SourceFactory", $"Selected CSV source: {csvPath}");
            return new CsvTelemetrySource(csvPath);
        }

        PresbaLogger.Warn("SourceFactory", "Falling back to mock telemetry source.");
        return new MockTelemetrySource();
    }

    public static string DescribeCurrentSource()
    {
        if (IsSharedMemoryEnabled() && OperatingSystem.IsWindows() && IsSharedMemoryMapAvailable())
        {
            return "LMU shared-memory telemetry";
        }

        if (LmuTelemetryPathResolver.TryResolveExistingTelemetryFolder(out var lmuFolder)
            && Directory.GetFiles(lmuFolder, "*.duckdb", SearchOption.TopDirectoryOnly).Length > 0)
        {
            return $"LMU DuckDB telemetry ({lmuFolder})";
        }

        var csvPath = Environment.GetEnvironmentVariable("PRESBA_TELEMETRY_CSV");

        if (!string.IsNullOrWhiteSpace(csvPath) && File.Exists(csvPath))
        {
            return $"CSV telemetry ({csvPath})";
        }

        return "Mock telemetry";
    }

    private static bool IsSharedMemoryEnabled()
    {
        var flag = Environment.GetEnvironmentVariable("PRESBA_SHARED_MEMORY_ENABLED");
        return !string.Equals(flag, "false", StringComparison.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows")]
    private static bool IsSharedMemoryMapAvailable()
    {
        try
        {
            using var _ = MemoryMappedFile.OpenExisting(RFactor2Constants.TELEMETRY_FILE_NAME);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
