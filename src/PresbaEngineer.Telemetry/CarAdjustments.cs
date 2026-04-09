namespace PresbaEngineer.Telemetry;

public sealed record CarAdjustments(
    double BrakeBiasPercent,
    int TractionControlLevel,
    int AbsLevel,
    int EngineMap,
    double TractionControlSlipAngle,
    double TractionControlPowerCut);
