namespace PresbaEngineer.Telemetry;

public sealed record AdjustmentRecommendation(
    AdjustmentKind Kind,
    AdjustmentDirection Direction,
    double Step,
    string Reason,
    double Confidence,
    double? CurrentValue = null,
    double? SuggestedValue = null,
    string? Unit = null);
