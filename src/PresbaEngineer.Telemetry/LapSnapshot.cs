namespace PresbaEngineer.Telemetry;

public sealed record LapSnapshot(
    int LapNumber,
    TimeSpan LapTime,
    double FrontLockups,
    double RearLockups,
    double ExitWheelspinEvents,
    double AbsInterventions,
    double TcInterventions,
    double AverageRearSlipRatio,
    DriverFeedback Feedback,
    CarAdjustments CurrentAdjustments);
