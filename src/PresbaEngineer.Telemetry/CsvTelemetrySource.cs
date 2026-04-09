using System.Globalization;
using System.Runtime.CompilerServices;

namespace PresbaEngineer.Telemetry;

public sealed class CsvTelemetrySource : ITelemetrySource
{
    private readonly string _csvPath;

    public CsvTelemetrySource(string csvPath)
    {
        _csvPath = csvPath;
    }

    public async IAsyncEnumerable<LapSnapshot> ReadLapsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_csvPath))
        {
            throw new FileNotFoundException("Telemetry CSV file was not found.", _csvPath);
        }

        using var stream = File.OpenRead(_csvPath);
        using var reader = new StreamReader(stream);

        var headerLine = await reader.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            yield break;
        }

        var headerIndex = BuildHeaderIndex(headerLine);

        while (!reader.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var cells = line.Split(',');
            yield return ParseLapSnapshot(cells, headerIndex);
        }
    }

    private static Dictionary<string, int> BuildHeaderIndex(string headerLine)
    {
        var headers = headerLine.Split(',');
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < headers.Length; i++)
        {
            var key = headers[i].Trim();
            if (!string.IsNullOrWhiteSpace(key))
            {
                index[key] = i;
            }
        }

        return index;
    }

    private static LapSnapshot ParseLapSnapshot(string[] cells, IReadOnlyDictionary<string, int> headerIndex)
    {
        return new LapSnapshot(
            ReadInt(cells, headerIndex, "LapNumber"),
            ReadLapTime(cells, headerIndex),
            ReadDouble(cells, headerIndex, "FrontLockups"),
            ReadDouble(cells, headerIndex, "RearLockups"),
            ReadDouble(cells, headerIndex, "ExitWheelspinEvents"),
            ReadDouble(cells, headerIndex, "AbsInterventions"),
            ReadDouble(cells, headerIndex, "TcInterventions"),
            ReadDouble(cells, headerIndex, "AverageRearSlipRatio"),
            new DriverFeedback(
                ReadDouble(cells, headerIndex, "EntryOversteer"),
                ReadDouble(cells, headerIndex, "MidCornerUndersteer"),
                ReadDouble(cells, headerIndex, "ExitOversteer"),
                ReadString(cells, headerIndex, "Notes")),
            new CarAdjustments(
                ReadDouble(cells, headerIndex, "BrakeBiasPercent"),
                ReadInt(cells, headerIndex, "TractionControlLevel"),
                ReadInt(cells, headerIndex, "AbsLevel"),
                ReadInt(cells, headerIndex, "EngineMap"),
                ReadDouble(cells, headerIndex, "TractionControlSlipAngle"),
                ReadDouble(cells, headerIndex, "TractionControlPowerCut")));
    }

    private static TimeSpan ReadLapTime(string[] cells, IReadOnlyDictionary<string, int> headerIndex)
    {
        var lapTimeRaw = ReadString(cells, headerIndex, "LapTime", optional: true);
        if (!string.IsNullOrWhiteSpace(lapTimeRaw) && TimeSpan.TryParse(lapTimeRaw, CultureInfo.InvariantCulture, out var lapTime))
        {
            return lapTime;
        }

        var lapTimeSeconds = ReadDouble(cells, headerIndex, "LapTimeSeconds");
        return TimeSpan.FromSeconds(lapTimeSeconds);
    }

    private static int ReadInt(string[] cells, IReadOnlyDictionary<string, int> headerIndex, string key)
    {
        var text = ReadString(cells, headerIndex, key);
        return int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    private static double ReadDouble(string[] cells, IReadOnlyDictionary<string, int> headerIndex, string key)
    {
        var text = ReadString(cells, headerIndex, key);
        return double.Parse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
    }

    private static string ReadString(string[] cells, IReadOnlyDictionary<string, int> headerIndex, string key, bool optional = false)
    {
        if (!headerIndex.TryGetValue(key, out var index))
        {
            if (optional)
            {
                return string.Empty;
            }

            throw new InvalidDataException($"Required telemetry column '{key}' is missing.");
        }

        if (index < 0 || index >= cells.Length)
        {
            if (optional)
            {
                return string.Empty;
            }

            throw new InvalidDataException($"Telemetry value for '{key}' is missing.");
        }

        return cells[index].Trim();
    }
}
