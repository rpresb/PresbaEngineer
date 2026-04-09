using System.Runtime.CompilerServices;

namespace PresbaEngineer.Telemetry;

public sealed class MockTelemetrySource : ITelemetrySource
{
    public async IAsyncEnumerable<LapSnapshot> ReadLapsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var laps = new[]
        {
            new LapSnapshot(
                11,
                TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(57.842),
                4.2,
                0.4,
                5.0,
                7.1,
                2.0,
                0.14,
                new DriverFeedback(0.2, 0.3, 0.7, "Rear snaps on traction."),
                new CarAdjustments(54.8, 2, 4, 3, 8.0, 22.0)),
            new LapSnapshot(
                12,
                TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(58.104),
                4.8,
                0.2,
                5.4,
                7.6,
                2.1,
                0.15,
                new DriverFeedback(0.1, 0.4, 0.8, "Still unstable on exit."),
                new CarAdjustments(54.8, 2, 4, 3, 8.0, 22.0)),
            new LapSnapshot(
                13,
                TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(57.620),
                4.6,
                0.3,
                4.9,
                7.0,
                2.0,
                0.14,
                new DriverFeedback(0.1, 0.3, 0.6, "Front still locks into slow turns."),
                new CarAdjustments(54.8, 2, 4, 3, 8.0, 22.0))
        };

        foreach (var lap in laps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(50, cancellationToken);
            yield return lap;
        }
    }
}
