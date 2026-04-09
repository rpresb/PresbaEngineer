using DuckDB.NET.Data;
using System.Runtime.CompilerServices;

namespace PresbaEngineer.Telemetry;

public sealed class LmuDuckDbTelemetrySource : ITelemetrySource
{
    private readonly string _telemetryFolder;
    private readonly TimeSpan _pollInterval;

    public LmuDuckDbTelemetrySource(string telemetryFolder, TimeSpan? pollInterval = null)
    {
        _telemetryFolder = telemetryFolder;
        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);
    }

    public async IAsyncEnumerable<LapSnapshot> ReadLapsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var emittedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (!cancellationToken.IsCancellationRequested)
        {
            var candidateFiles = Directory.Exists(_telemetryFolder)
                ? Directory.GetFiles(_telemetryFolder, "*.duckdb", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .ToArray()
                : Array.Empty<string>();

            foreach (var file in candidateFiles)
            {
                if (!TryReadLaps(file, out var laps))
                {
                    continue;
                }

                foreach (var lap in laps)
                {
                    var key = $"{file}|{lap.LapNumber}";
                    if (emittedKeys.Add(key))
                    {
                        yield return lap;
                    }
                }

                break;
            }

            await Task.Delay(_pollInterval, cancellationToken);
        }
    }

    private static bool TryReadLaps(string file, out IReadOnlyList<LapSnapshot> laps)
    {
        try
        {
            laps = ReadLaps(file);
            return true;
        }
        catch
        {
            // LMU may keep the latest file open while a session is active.
            laps = [];
            return false;
        }
    }

    private static IReadOnlyList<LapSnapshot> ReadLaps(string file)
    {
        using var connection = new DuckDBConnection($"Data Source={file};access_mode=read_only;");
        connection.Open();

        var lapEvents = ReadNumericSeries(connection, "Lap");
        if (lapEvents.Count == 0)
        {
            return [];
        }

        var lapTimes = ReadNumericSeries(connection, "Lap Time");
        var absEvents = ReadBoolSeries(connection, "ABS");
        var tcCutEvents = ReadNumericSeries(connection, "TCCut");
        var tcSlipEvents = ReadNumericSeries(connection, "TCSlipAngle");

        var brakeBiasEvents = ReadNumericSeries(connection, "Brake Bias Rear");
        var tcLevelEvents = ReadNumericSeries(connection, "TCLevel");
        var absLevelEvents = ReadNumericSeries(connection, "ABSLevel");
        var engineMapEvents = ReadNumericSeries(connection, "FuelMixtureMap");

        var snapshots = new List<LapSnapshot>();

        for (var i = 0; i < lapEvents.Count; i++)
        {
            var lapNumber = (int)Math.Round(lapEvents[i].Value);
            if (lapNumber <= 0)
            {
                continue;
            }

            var startTs = lapEvents[i].Ts;
            var endTs = i + 1 < lapEvents.Count ? lapEvents[i + 1].Ts : double.MaxValue;

            var lapTimeSeconds = LastValueInRange(lapTimes, startTs, endTs) ?? 0;
            var absCount = CountTrueInRange(absEvents, startTs, endTs);
            var tcCutCount = CountGreaterThanInRange(tcCutEvents, startTs, endTs, 0);
            var avgSlipRatio = AverageInRange(tcSlipEvents, startTs, endTs) / 100.0;

            var brakeBias = LastValueBefore(brakeBiasEvents, endTs) ?? 54.0;
            var tcLevel = (int)Math.Round(LastValueBefore(tcLevelEvents, endTs) ?? 2);
            var absLevel = (int)Math.Round(LastValueBefore(absLevelEvents, endTs) ?? 4);
            var engineMap = (int)Math.Round(LastValueBefore(engineMapEvents, endTs) ?? 3);

            snapshots.Add(new LapSnapshot(
                lapNumber,
                TimeSpan.FromSeconds(Math.Max(0, lapTimeSeconds)),
                absCount,
                0,
                tcCutCount,
                absCount,
                tcCutCount,
                Math.Clamp(avgSlipRatio, 0, 1),
                new DriverFeedback(0, 0, Math.Clamp(avgSlipRatio, 0, 1), "Derived from LMU DuckDB telemetry."),
                new CarAdjustments(brakeBias, tcLevel, absLevel, engineMap, LastValueBefore(tcSlipEvents, endTs) ?? 8.0, LastValueBefore(tcCutEvents, endTs) ?? 20.0)));
        }

        return snapshots;
    }

    private static List<NumericSample> ReadNumericSeries(DuckDBConnection connection, string tableName)
    {
        if (!TableExists(connection, tableName))
        {
            return [];
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT ts, value FROM {QuoteIdentifier(tableName)} ORDER BY ts";

        using var reader = command.ExecuteReader();
        var rows = new List<NumericSample>();

        while (reader.Read())
        {
            rows.Add(new NumericSample(reader.GetDouble(0), Convert.ToDouble(reader.GetValue(1))));
        }

        return rows;
    }

    private static List<BoolSample> ReadBoolSeries(DuckDBConnection connection, string tableName)
    {
        if (!TableExists(connection, tableName))
        {
            return [];
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT ts, value FROM {QuoteIdentifier(tableName)} ORDER BY ts";

        using var reader = command.ExecuteReader();
        var rows = new List<BoolSample>();

        while (reader.Read())
        {
            rows.Add(new BoolSample(reader.GetDouble(0), Convert.ToBoolean(reader.GetValue(1))));
        }

        return rows;
    }

    private static bool TableExists(DuckDBConnection connection, string tableName)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT COUNT(*)
            FROM information_schema.tables
            WHERE table_schema = 'main' AND table_name = $tableName;";
        command.Parameters.Add(new DuckDBParameter("tableName", tableName));

        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    private static string QuoteIdentifier(string tableName)
    {
        return $"\"{tableName.Replace("\"", "\"\"")}\"";
    }

    private static double? LastValueInRange(List<NumericSample> source, double start, double end)
    {
        return source
            .Where(item => item.Ts >= start && item.Ts < end)
            .Select(item => (double?)item.Value)
            .LastOrDefault();
    }

    private static double? LastValueBefore(List<NumericSample> source, double end)
    {
        return source
            .Where(item => item.Ts < end)
            .Select(item => (double?)item.Value)
            .LastOrDefault();
    }

    private static double CountTrueInRange(List<BoolSample> source, double start, double end)
    {
        return source.Count(item => item.Ts >= start && item.Ts < end && item.Value);
    }

    private static double CountGreaterThanInRange(List<NumericSample> source, double start, double end, double threshold)
    {
        return source.Count(item => item.Ts >= start && item.Ts < end && item.Value > threshold);
    }

    private static double AverageInRange(List<NumericSample> source, double start, double end)
    {
        var values = source
            .Where(item => item.Ts >= start && item.Ts < end)
            .Select(item => item.Value)
            .ToArray();

        return values.Length == 0 ? 0 : values.Average();
    }

    private sealed record NumericSample(double Ts, double Value);
    private sealed record BoolSample(double Ts, bool Value);
}
