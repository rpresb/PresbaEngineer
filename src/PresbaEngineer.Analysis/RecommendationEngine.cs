using PresbaEngineer.Telemetry;

namespace PresbaEngineer.Analysis;

public sealed class RecommendationEngine
{
    private readonly AnalysisOptions _options;

    public RecommendationEngine(AnalysisOptions? options = null)
    {
        _options = options ?? new AnalysisOptions();
    }

    public IReadOnlyList<AdjustmentRecommendation> Analyze(IReadOnlyList<LapSnapshot> laps)
    {
        if (laps.Count == 0)
        {
            return [];
        }

        var recentLaps = laps.TakeLast(Math.Min(3, laps.Count)).ToArray();
        var recommendations = new List<AdjustmentRecommendation>();

        var averageFrontLockups = recentLaps.Average(lap => lap.FrontLockups);
        var averageRearLockups = recentLaps.Average(lap => lap.RearLockups);
        var averageWheelspin = recentLaps.Average(lap => lap.ExitWheelspinEvents);
        var averageAbsInterventions = recentLaps.Average(lap => lap.AbsInterventions);
        var averageRearSlip = recentLaps.Average(lap => lap.AverageRearSlipRatio);
        var averageExitOversteer = recentLaps.Average(lap => lap.Feedback.ExitOversteer);
        var current = recentLaps[^1].CurrentAdjustments;

        var brakeBiasTarget = current.BrakeBiasPercent;
        if (averageFrontLockups >= _options.FrontLockupThreshold)
        {
            brakeBiasTarget += _options.BrakeBiasStepPerSignal;
        }

        if (averageRearLockups >= _options.RearLockupThreshold)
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

        var tcTarget = current.TractionControlLevel;
        if (averageWheelspin >= _options.ExitWheelspinThreshold || averageExitOversteer >= 0.65)
        {
            tcTarget += _options.TractionControlStep;
        }
        else if (averageWheelspin < (_options.ExitWheelspinThreshold * 0.45) && averageRearSlip < (_options.RearSlipRatioThreshold * 0.6))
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
        if (averageWheelspin >= _options.ExitWheelspinThreshold || averageRearSlip >= _options.RearSlipRatioThreshold)
        {
            tcSlipTarget -= _options.TractionControlSlipStep;
        }
        else if (averageWheelspin < (_options.ExitWheelspinThreshold * 0.2) && averageRearSlip < (_options.RearSlipRatioThreshold * 0.4))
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
        if (averageWheelspin >= _options.ExitWheelspinThreshold)
        {
            tcPowerCutTarget += _options.TractionControlPowerCutStep;
        }
        else if (averageWheelspin < (_options.ExitWheelspinThreshold * 0.2) && averageRearSlip < (_options.RearSlipRatioThreshold * 0.4))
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

        var absTarget = current.AbsLevel;
        if (averageFrontLockups >= _options.FrontLockupThreshold)
        {
            absTarget += _options.AbsStep;
        }
        else if (averageAbsInterventions >= _options.AbsInterventionThreshold && averageFrontLockups < (_options.FrontLockupThreshold * 0.6))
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

        return recommendations;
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
