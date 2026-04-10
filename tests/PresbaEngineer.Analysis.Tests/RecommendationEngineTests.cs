using PresbaEngineer.Analysis;
using PresbaEngineer.Telemetry;
using Xunit;

namespace PresbaEngineer.Analysis.Tests;

public sealed class RecommendationEngineTests
{
    [Fact]
    public void Analyze_WhenFrontLockupsAndWheelspinAreHigh_ReturnsBrakeBiasAndTcSuggestions()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(4.3, 1.0, 5.1, 7.0, 0.14, 0.7),
            BuildLap(4.1, 1.1, 4.7, 6.9, 0.14, 0.8),
            BuildLap(4.6, 0.9, 5.0, 7.2, 0.15, 0.7)
        };

        var recommendations = engine.Analyze(laps);

        Assert.Contains(recommendations, item => item.Kind == AdjustmentKind.BrakeBias && item.Direction == AdjustmentDirection.Increase);
        Assert.Contains(recommendations, item => item.Kind == AdjustmentKind.TractionControl && item.Direction == AdjustmentDirection.Increase);
    }

    [Fact]
    public void Analyze_WhenFrontLockupsAreHigh_SuggestsIncreasingRearBrakeBias()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(frontLockups: 4.3, rearLockups: 1.0, wheelspinEvents: 2.0, absInterventions: 5.5, rearSlipRatio: 0.09, exitOversteer: 0.3),
            BuildLap(frontLockups: 4.1, rearLockups: 1.2, wheelspinEvents: 2.0, absInterventions: 5.7, rearSlipRatio: 0.09, exitOversteer: 0.3),
            BuildLap(frontLockups: 4.5, rearLockups: 1.1, wheelspinEvents: 2.1, absInterventions: 5.6, rearSlipRatio: 0.09, exitOversteer: 0.3)
        };

        var recommendations = engine.Analyze(laps);

        Assert.Contains(
            recommendations,
            item => item.Kind == AdjustmentKind.BrakeBias
                    && item.Direction == AdjustmentDirection.Increase
                    && item.SuggestedValue > item.CurrentValue);
    }

    [Fact]
    public void Analyze_WhenRearLockupsAreHigh_SuggestsDecreasingRearBrakeBias()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(frontLockups: 1.0, rearLockups: 3.4, wheelspinEvents: 2.0, absInterventions: 5.0, rearSlipRatio: 0.09, exitOversteer: 0.3),
            BuildLap(frontLockups: 1.1, rearLockups: 3.2, wheelspinEvents: 2.1, absInterventions: 5.1, rearSlipRatio: 0.09, exitOversteer: 0.3),
            BuildLap(frontLockups: 0.9, rearLockups: 3.3, wheelspinEvents: 2.0, absInterventions: 5.2, rearSlipRatio: 0.09, exitOversteer: 0.3)
        };

        var recommendations = engine.Analyze(laps);

        Assert.Contains(
            recommendations,
            item => item.Kind == AdjustmentKind.BrakeBias
                    && item.Direction == AdjustmentDirection.Decrease
                    && item.SuggestedValue < item.CurrentValue);
    }

    [Fact]
    public void Analyze_WhenSignalsAreStable_ReturnsHoldRecommendation()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(1.0, 1.0, 1.4, 2.0, 0.08, 0.2),
            BuildLap(1.1, 1.1, 1.2, 2.2, 0.08, 0.2),
            BuildLap(0.8, 0.9, 1.3, 1.8, 0.09, 0.1)
        };

        var recommendations = engine.Analyze(laps);

        Assert.Single(recommendations);
        Assert.Equal(AdjustmentDirection.Hold, recommendations[0].Direction);
    }

    [Fact]
    public void Analyze_WhenAbsWouldIncreasePastRange_ClampsSuggestionToNine()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(5.0, 1.0, 2.0, 2.0, 0.08, 0.2, absLevel: 9),
            BuildLap(4.8, 1.0, 2.0, 2.0, 0.08, 0.2, absLevel: 9),
            BuildLap(5.2, 1.0, 2.0, 2.0, 0.08, 0.2, absLevel: 9)
        };

        var recommendations = engine.Analyze(laps);

        Assert.DoesNotContain(recommendations, r => r.Kind == AdjustmentKind.Abs && r.Direction == AdjustmentDirection.Increase);
    }

    [Fact]
    public void Analyze_WhenTcControlsChange_UseIntegerLevelsWithinZeroToEleven()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(4.2, 1.0, 5.0, 6.5, 0.14, 0.7),
            BuildLap(4.1, 1.0, 5.2, 6.4, 0.14, 0.8),
            BuildLap(4.3, 1.0, 5.1, 6.8, 0.15, 0.8)
        };

        var recommendations = engine.Analyze(laps);

        var tcSlip = recommendations.FirstOrDefault(r => r.Kind == AdjustmentKind.TractionControlSlipAngle);
        var tcCut = recommendations.FirstOrDefault(r => r.Kind == AdjustmentKind.TractionControlPowerCut);

        if (tcSlip?.SuggestedValue is double slip)
        {
            Assert.InRange(slip, 0, 11);
            Assert.Equal(Math.Round(slip), slip);
        }

        if (tcCut?.SuggestedValue is double cut)
        {
            Assert.InRange(cut, 0, 11);
            Assert.Equal(Math.Round(cut), cut);
        }
    }

    [Fact]
    public void AnalyzeWithContext_WhenEarlyLaps_ClassifiesColdPhase()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(1.2, 1.0, 2.1, 4.0, 0.09, 0.2, lapNumber: 1),
            BuildLap(1.1, 1.1, 2.0, 4.1, 0.09, 0.2, lapNumber: 2),
            BuildLap(1.0, 1.0, 2.0, 4.2, 0.09, 0.2, lapNumber: 3)
        };

        var result = engine.AnalyzeWithContext(laps);

        Assert.Equal(TirePhase.Cold, result.Phase);
        Assert.Contains("cold", result.ContextLine, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnalyzeWithContext_WhenLateLaps_ClassifiesWornPhase()
    {
        var engine = new RecommendationEngine();
        var laps = new[]
        {
            BuildLap(2.0, 1.8, 3.8, 5.0, 0.11, 0.4, lapNumber: 18),
            BuildLap(2.1, 1.9, 3.9, 5.2, 0.11, 0.4, lapNumber: 19),
            BuildLap(2.2, 1.7, 4.0, 5.4, 0.12, 0.5, lapNumber: 20)
        };

        var result = engine.AnalyzeWithContext(laps);

        Assert.Equal(TirePhase.Worn, result.Phase);
        Assert.Contains("worn", result.ContextLine, StringComparison.OrdinalIgnoreCase);
    }

    private static LapSnapshot BuildLap(
        double frontLockups,
        double rearLockups,
        double wheelspinEvents,
        double absInterventions,
        double rearSlipRatio,
        double exitOversteer,
        int absLevel = 4,
        int lapNumber = 8)
    {
        return new LapSnapshot(
            lapNumber,
            TimeSpan.FromSeconds(118),
            frontLockups,
            rearLockups,
            wheelspinEvents,
            absInterventions,
            1.5,
            rearSlipRatio,
            new DriverFeedback(0.2, 0.3, exitOversteer, string.Empty),
            new CarAdjustments(54.5, 8, absLevel, 3, 9.0, 8.0));
    }
}