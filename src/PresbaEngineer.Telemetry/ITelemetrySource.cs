namespace PresbaEngineer.Telemetry;

public interface ITelemetrySource
{
    IAsyncEnumerable<LapSnapshot> ReadLapsAsync(CancellationToken cancellationToken = default);
}
