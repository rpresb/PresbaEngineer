namespace PresbaEngineer.Analysis;

public sealed class AnalysisOptions
{
    public double FrontLockupThreshold { get; init; } = 3.5;

    public double RearLockupThreshold { get; init; } = 2.5;

    public double ExitWheelspinThreshold { get; init; } = 4.0;

    public double AbsInterventionThreshold { get; init; } = 6.5;

    public double RearSlipRatioThreshold { get; init; } = 0.13;

    public double BrakeBiasStepPerSignal { get; init; } = 0.3;

    public int TractionControlStep { get; init; } = 1;

    public double TractionControlSlipStep { get; init; } = 1.0;

    public double TractionControlPowerCutStep { get; init; } = 1.0;

    public int AbsStep { get; init; } = 1;
}
