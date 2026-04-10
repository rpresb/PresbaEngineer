using PresbaEngineer.Telemetry;

namespace PresbaEngineer.Analysis;

public sealed class RecommendationEngine
{
    private sealed record PhaseProfile(
        double FrontLockupThreshold,
        double RearLockupThreshold,
        double ExitWheelspinThreshold,
        double AbsInterventionThreshold,
        double RearSlipThreshold,
        double BrakeBiasRearOffset,
        int TcOffset,
        int AbsOffset,
        string ContextHeadline);

    private readonly AnalysisOptions _options;

    public RecommendationEngine(AnalysisOptions? options = null)
    {
        _options = options ?? new AnalysisOptions();
    }

    public IReadOnlyList<AdjustmentRecommendation> Analyze(IReadOnlyList<LapSnapshot> laps)
    {
        return AnalyzeWithContext(laps).Recommendations;
    }

    public RecommendationAnalysisResult AnalyzeWithContext(IReadOnlyList<LapSnapshot> laps)
    {
        if (laps.Count == 0)
        {
            return new RecommendationAnalysisResult(
                [],
                TirePhase.Stable,
                "Context: waiting for completed laps to classify tire phase and stability trend.");
        }

        var recentLaps = laps.TakeLast(Math.Min(3, laps.Count)).ToArray();
        var recommendations = new List<AdjustmentRecommendation>();
        var latestLapNumber = Math.Max(1, recentLaps[^1].LapNumber);
        var phase = ClassifyPhase(latestLapNumber);
        var profile = BuildPhaseProfile(phase);

        var averageFrontLockups = recentLaps.Average(lap => lap.FrontLockups);
        var averageRearLockups = recentLaps.Average(lap => lap.RearLockups);
        var averageWheelspin = recentLaps.Average(lap => lap.ExitWheelspinEvents);
        var averageAbsInterventions = recentLaps.Average(lap => lap.AbsInterventions);
        var averageRearSlip = recentLaps.Average(lap => lap.AverageRearSlipRatio);
        var averageExitOversteer = recentLaps.Average(lap => lap.Feedback.ExitOversteer);
        var current = recentLaps[^1].CurrentAdjustments;

        var brakeBiasTarget = current.BrakeBiasPercent + profile.BrakeBiasRearOffset;
        if (averageFrontLockups >= profile.FrontLockupThreshold)
        {
            brakeBiasTarget += _options.BrakeBiasStepPerSignal;
        }

        if (averageRearLockups >= profile.RearLockupThreshold)
        {
            brakeBiasTarget -= _options.BrakeBiasStepPerSignal;
        }

        brakeBiasTarget = Quantize(Clamp(brakeBiasTarget, 45.0, 60.0), 0.5);
        AddRecommendationIfChanged(
            recommendations,
            AdjustmentKind.BrakeBias,
            current.BrakeBiasPercent,
            brakeBiasTarget,
            "Rear %",
            "Brake bias tuned from lockup balance over recent laps.",
            0.84,
            0.2);

        var tcTarget = current.TractionControlLevel + profile.TcOffset;
        if (averageWheelspin >= profile.ExitWheelspinThreshold || averageExitOversteer >= 0.65)
        {
            tcTarget += _options.TractionControlStep;
        }
        else if (averageWheelspin < (profile.ExitWheelspinThreshold * 0.45) && averageRearSlip < (profile.RearSlipThreshold * 0.6))
        {
            tcTarget -= _options.TractionControlStep;
        }

        tcTarget = (int)Clamp(tcTarget, 0, 11);
        AddRecommendationIfChanged(
            recommendations,
            AdjustmentKind.TractionControl,
            current.TractionControlLevel,
            tcTarget,
            "lvl",
            "TC level optimized for exit traction behavior.",
            0.8,
            1.0);

        var tcSlipTarget = Math.Round(current.TractionControlSlipAngle);
        if (averageWheelspin >= profile.ExitWheelspinThreshold || averageRearSlip >= profile.RearSlipThreshold)
        {
            tcSlipTarget -= _options.TractionControlSlipStep;
        }
        else if (averageWheelspin < (profile.ExitWheelspinThreshold * 0.2) && averageRearSlip < (profile.RearSlipThreshold * 0.4))
        {
            tcSlipTarget += _options.TractionControlSlipStep;
        }

        tcSlipTarget = Clamp(tcSlipTarget, 0.0, 11.0);
        AddRecommendationIfChanged(
            recommendations,
            AdjustmentKind.TractionControlSlipAngle,
            current.TractionControlSlipAngle,
            tcSlipTarget,
            "lvl",
            "TC slip level refined to balance intervention timing.",
            0.76,
            1.0);

        var tcPowerCutTarget = Math.Round(current.TractionControlPowerCut);
        if (averageWheelspin >= profile.ExitWheelspinThreshold)
        {
            tcPowerCutTarget += _options.TractionControlPowerCutStep;
        }
        else if (averageWheelspin < (profile.ExitWheelspinThreshold * 0.2) && averageRearSlip < (profile.RearSlipThreshold * 0.4))
        {
            tcPowerCutTarget -= _options.TractionControlPowerCutStep;
        }

        tcPowerCutTarget = Clamp(tcPowerCutTarget, 0.0, 11.0);
        AddRecommendationIfChanged(
            recommendations,
            AdjustmentKind.TractionControlPowerCut,
            current.TractionControlPowerCut,
            tcPowerCutTarget,
            "lvl",
            "TC power cut level adjusted to match wheelspin demand.",
            0.74,
            1.0);

        var absTarget = current.AbsLevel + profile.AbsOffset;
        if (averageFrontLockups >= profile.FrontLockupThreshold)
        {
            absTarget += _options.AbsStep;
        }
        else if (averageAbsInterventions >= profile.AbsInterventionThreshold && averageFrontLockups < (profile.FrontLockupThreshold * 0.6))
        {
            absTarget -= _options.AbsStep;
        }

        // LMU ABS range is integer levels 0..9.
        absTarget = (int)Clamp(absTarget, 0, 9);
        AddRecommendationIfChanged(
            recommendations,
            AdjustmentKind.Abs,
            current.AbsLevel,
            absTarget,
            "lvl",
            "ABS level aligned to lockup/intervention trend.",
            0.7,
            1.0);

        if (recommendations.Count == 0)
        {
            recommendations.Add(new AdjustmentRecommendation(
                AdjustmentKind.BrakeBias,
                AdjustmentDirection.Hold,
                0,
                "No clear electronic adjustment signal detected from recent laps.",
                0.55,
                current.BrakeBiasPercent,
                current.BrakeBiasPercent,
                "Rear %"));
        }

        var contextLine = BuildContextLine(
            latestLapNumber,
            phase,
            profile.ContextHeadline,
            averageFrontLockups,
            averageRearLockups,
            averageWheelspin,
            averageRearSlip,
            averageAbsInterventions);

        return new RecommendationAnalysisResult(recommendations, phase, contextLine);
    }

    private TirePhase ClassifyPhase(int lapNumber)
    {
        if (lapNumber <= _options.ColdPhaseMaxLap)
        {
            return TirePhase.Cold;
        }

        if (lapNumber >= _options.WornPhaseMinLap)
        {
            return TirePhase.Worn;
        }

        return TirePhase.Stable;
    }

    private PhaseProfile BuildPhaseProfile(TirePhase phase)
    {
        return phase switch
        {
            TirePhase.Cold => new PhaseProfile(
                _options.FrontLockupThreshold * _options.ColdFrontLockupThresholdMultiplier,
                _options.RearLockupThreshold * _options.ColdRearLockupThresholdMultiplier,
                _options.ExitWheelspinThreshold * _options.ColdWheelspinThresholdMultiplier,
                _options.AbsInterventionThreshold * _options.ColdAbsInterventionThresholdMultiplier,
                _options.RearSlipRatioThreshold * _options.ColdRearSlipThresholdMultiplier,
                _options.ColdBrakeBiasRearOffset,
                _options.ColdTractionControlOffset,
                _options.ColdAbsOffset,
                "Tires are cold: baseline support is raised while lockup/wheelspin balance still drives fine-tuning."),

            TirePhase.Worn => new PhaseProfile(
                _options.FrontLockupThreshold * _options.WornFrontLockupThresholdMultiplier,
                _options.RearLockupThreshold * _options.WornRearLockupThresholdMultiplier,
                _options.ExitWheelspinThreshold * _options.WornWheelspinThresholdMultiplier,
                _options.AbsInterventionThreshold * _options.WornAbsInterventionThresholdMultiplier,
                _options.RearSlipRatioThreshold * _options.WornRearSlipThresholdMultiplier,
                _options.WornBrakeBiasRearOffset,
                _options.WornTractionControlOffset,
                _options.WornAbsOffset,
                "Tires likely worn: preserving traction/braking stability and tire life with higher sensitivity to slip trends."),

            _ => new PhaseProfile(
                _options.FrontLockupThreshold,
                _options.RearLockupThreshold,
                _options.ExitWheelspinThreshold,
                _options.AbsInterventionThreshold,
                _options.RearSlipRatioThreshold,
                0,
                0,
                0,
                "Tires in stable window: recommendations bias toward pace while keeping lockup/spin risk under control.")
        };
    }

    private static string BuildContextLine(
        int lapNumber,
        TirePhase phase,
        string headline,
        double averageFrontLockups,
        double averageRearLockups,
        double averageWheelspin,
        double averageRearSlip,
        double averageAbsInterventions)
    {
        return $"Context: {headline} Phase={phase} (lap {lapNumber}). Signals used: F/R lock {averageFrontLockups:0.0}/{averageRearLockups:0.0}, wheelspin {averageWheelspin:0.0}, rear slip {averageRearSlip:0.000}, ABS {averageAbsInterventions:0.0}.";
    }

    private static void AddRecommendationIfChanged(
        List<AdjustmentRecommendation> recommendations,
        AdjustmentKind kind,
        double current,
        double suggested,
        string unit,
        string reason,
        double confidence,
        double minStep)
    {
        var roundedCurrent = Math.Round(current, 2);
        var roundedSuggested = Math.Round(suggested, 2);
        var delta = roundedSuggested - roundedCurrent;

        if (Math.Abs(delta) < minStep)
        {
            return;
        }

        recommendations.Add(new AdjustmentRecommendation(
            kind,
            delta > 0 ? AdjustmentDirection.Increase : AdjustmentDirection.Decrease,
            Math.Abs(delta),
            reason,
            confidence,
            roundedCurrent,
            roundedSuggested,
            unit));
    }

    private static double Clamp(double value, double min, double max)
    {
        return Math.Min(max, Math.Max(min, value));
    }

    private static double Quantize(double value, double step)
    {
        if (step <= 0)
        {
            return value;
        }

        return Math.Round(value / step) * step;
    }
}
