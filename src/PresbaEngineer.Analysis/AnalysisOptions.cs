namespace PresbaEngineer.Analysis;

public sealed class AnalysisOptions
{
    public int ColdPhaseMaxLap { get; init; } = 3;

    public int WornPhaseMinLap { get; init; } = 18;

    public double FrontLockupThreshold { get; init; } = 3.5;

    public double RearLockupThreshold { get; init; } = 2.5;

    public double ExitWheelspinThreshold { get; init; } = 4.0;

    public double AbsInterventionThreshold { get; init; } = 6.5;

    public double RearSlipRatioThreshold { get; init; } = 0.13;

    public double ColdFrontLockupThresholdMultiplier { get; init; } = 1.05;

    public double ColdRearLockupThresholdMultiplier { get; init; } = 1.05;

    public double ColdWheelspinThresholdMultiplier { get; init; } = 1.1;

    public double ColdAbsInterventionThresholdMultiplier { get; init; } = 1.1;

    public double ColdRearSlipThresholdMultiplier { get; init; } = 1.1;

    public double WornFrontLockupThresholdMultiplier { get; init; } = 0.9;

    public double WornRearLockupThresholdMultiplier { get; init; } = 0.9;

    public double WornWheelspinThresholdMultiplier { get; init; } = 0.85;

    public double WornAbsInterventionThresholdMultiplier { get; init; } = 0.85;

    public double WornRearSlipThresholdMultiplier { get; init; } = 0.85;

    public double BrakeBiasStepPerSignal { get; init; } = 0.3;

    public double ColdBrakeBiasRearOffset { get; init; } = -0.2;

    public double WornBrakeBiasRearOffset { get; init; } = 0.1;

    public int TractionControlStep { get; init; } = 1;

    public int ColdTractionControlOffset { get; init; } = 1;

    public int WornTractionControlOffset { get; init; } = 1;

    public double TractionControlSlipStep { get; init; } = 1.0;

    public double TractionControlPowerCutStep { get; init; } = 1.0;

    public int AbsStep { get; init; } = 1;

    public int ColdAbsOffset { get; init; } = 1;

    public int WornAbsOffset { get; init; } = 1;
}
