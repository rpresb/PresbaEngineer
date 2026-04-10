using PresbaEngineer.Telemetry;

namespace PresbaEngineer.Analysis;

public sealed record RecommendationAnalysisResult(
    IReadOnlyList<AdjustmentRecommendation> Recommendations,
    TirePhase Phase,
    string ContextLine);
