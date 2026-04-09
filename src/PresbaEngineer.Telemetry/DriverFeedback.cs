namespace PresbaEngineer.Telemetry;

public sealed record DriverFeedback(
    double EntryOversteer,
    double MidCornerUndersteer,
    double ExitOversteer,
    string Notes);
