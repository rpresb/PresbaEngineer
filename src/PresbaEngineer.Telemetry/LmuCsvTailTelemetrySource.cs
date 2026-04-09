using System.Runtime.CompilerServices;

namespace PresbaEngineer.Telemetry;

public sealed class LmuCsvTailTelemetrySource : ITelemetrySource
{
    private readonly string _csvPath;
    private readonly TimeSpan _pollInterval;

    public LmuCsvTailTelemetrySource(string csvPath, TimeSpan? pollInterval = null)
    {
        _csvPath = csvPath;
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(350);
    }

    public async IAsyncEnumerable<LapSnapshot> ReadLapsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var highestLapNumber = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (!File.Exists(_csvPath))
            {
                await Task.Delay(_pollInterval, cancellationToken);
                continue;
            }

            var source = new CsvTelemetrySource(_csvPath);
            var pending = new List<LapSnapshot>();

            await foreach (var lap in source.ReadLapsAsync(cancellationToken))
            {
                if (lap.LapNumber > highestLapNumber)
                {
                    pending.Add(lap);
                }
            }

            foreach (var lap in pending.OrderBy(lap => lap.LapNumber))
            {
                highestLapNumber = Math.Max(highestLapNumber, lap.LapNumber);
                yield return lap;
            }

            await Task.Delay(_pollInterval, cancellationToken);
        }
    }
}
