using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using DuckDB.NET.Data;
using PresbaEngineer.Analysis;
using PresbaEngineer.Telemetry;
using System.Windows;
using rF2SharedMemoryNet;
using rF2SharedMemoryNet.LMUData.Models;
using rF2SharedMemoryNet.RF2Data.Enums;
using rF2SharedMemoryNet.RF2Data.Structs;
using RF2Telemetry = rF2SharedMemoryNet.RF2Data.Structs.Telemetry;

namespace PresbaEngineer.Overlay;

public sealed class MainViewModel : INotifyPropertyChanged
{
    public ObservableCollection<RecommendationCard> Recommendations { get; } = new();
    public ObservableCollection<string> SessionPlayers { get; } = new();
    private string _sourceLabel = "Loading telemetry...";
    private bool _isSourceError;
    private bool _isLogVisible;
    private string _liveSpeed = "-- km/h";
    private string _liveRpm = "-- rpm";
    private string _liveGear = "--";
    private string _livePedals = "THR --% | BRK --%";
    private string _liveDriver = "Driver: --";
    private string _liveRaceObjective = "Expected: -- | Pass: --";
    private string _recommendationContext = "Context: waiting for completed laps to classify tire phase and stability trend.";
    private string _liveSetup = "Setup: --";
    private string _liveUpdated = "Waiting for live samples...";
    private string _engineerFuel = "Fuel: --";
    private string _engineerPit = "Pit: --";
    private string _engineerTire = "Tires: --";
    private string _engineerPace = "Pace: --";
    private string _engineerTraffic = "Traffic: --";
    private string _engineerPerformance = "Performance: --";
    private string _engineerStrategy = "Strategy: --";
    private bool _isSettingsVisible;
    private bool _showGeneralWidget = true;
    private bool _showElectronicsWidget = true;
    private bool _showPitWidget = true;
    private bool _showPaceWidget = true;
    private bool _showTrafficWidget = true;
    private bool _showPerformanceWidget = true;
    private bool _isClickThroughEnabled;
    private DateTime _lastSetupReadUtc = DateTime.MinValue;
    private DateTime _lastPlayerStateLogUtc = DateTime.MinValue;
    private DateTime _lastDuckDbFallbackLogUtc = DateTime.MinValue;
    private DateTime _lastDuckDbReadFailLogUtc = DateTime.MinValue;
    private DateTime _lastRecommendationRefreshUtc = DateTime.MinValue;
    private DateTime _lastSessionPlayersRefreshUtc = DateTime.MinValue;
    private DateTime _lastLmuStatusCheckUtc = DateTime.MinValue;
    private int _lastRecommendationLapCount = -1;
    private bool _isLmuRunningCached;
    private CarAdjustments? _latestCurrentAdjustments;
    private CarAdjustments? _latestDuckDbAdjustments;
    private double? _trackedLapStartFuel;
    private int _trackedFuelLapNumber = -1;
    private readonly Queue<double> _fuelBurnPerLap = new();
    private int _lastResolvedPlayerId;
    private readonly SetupDataMode _setupDataMode = GetSetupDataMode();
    private readonly List<LapSnapshot> _laps = [];
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<AdjustmentKind, int> _acknowledgedAtLap = new();
    private const int AcknowledgmentCooldownLaps = 2;
    private const int FuelBurnWindowSize = 5;

    public string SourceLabel
    {
        get => _sourceLabel;
        private set
        {
            if (_sourceLabel == value)
            {
                return;
            }

            _sourceLabel = value;
            OnPropertyChanged();
        }
    }

    public bool IsSourceError
    {
        get => _isSourceError;
        private set
        {
            if (_isSourceError == value)
            {
                return;
            }

            _isSourceError = value;
            OnPropertyChanged();
        }
    }

    public bool IsLogVisible
    {
        get => _isLogVisible;
        private set
        {
            if (_isLogVisible == value)
            {
                return;
            }

            _isLogVisible = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LogToggleText));
        }
    }

    public string LogToggleText => IsLogVisible ? "Hide Log" : "Show Log";

    public string LiveSpeed
    {
        get => _liveSpeed;
        private set
        {
            if (_liveSpeed == value)
            {
                return;
            }

            _liveSpeed = value;
            OnPropertyChanged();
        }
    }

    public string LiveRpm
    {
        get => _liveRpm;
        private set
        {
            if (_liveRpm == value)
            {
                return;
            }

            _liveRpm = value;
            OnPropertyChanged();
        }
    }

    public string LiveGear
    {
        get => _liveGear;
        private set
        {
            if (_liveGear == value)
            {
                return;
            }

            _liveGear = value;
            OnPropertyChanged();
        }
    }

    public string LivePedals
    {
        get => _livePedals;
        private set
        {
            if (_livePedals == value)
            {
                return;
            }

            _livePedals = value;
            OnPropertyChanged();
        }
    }

    public string LiveDriver
    {
        get => _liveDriver;
        private set
        {
            if (_liveDriver == value)
            {
                return;
            }

            _liveDriver = value;
            OnPropertyChanged();
        }
    }

    public string LiveRaceObjective
    {
        get => _liveRaceObjective;
        private set
        {
            if (_liveRaceObjective == value)
            {
                return;
            }

            _liveRaceObjective = value;
            OnPropertyChanged();
        }
    }

    public string RecommendationContext
    {
        get => _recommendationContext;
        private set
        {
            if (_recommendationContext == value)
            {
                return;
            }

            _recommendationContext = value;
            OnPropertyChanged();
        }
    }

    public string LiveSetup
    {
        get => _liveSetup;
        private set
        {
            if (_liveSetup == value)
            {
                return;
            }

            _liveSetup = value;
            OnPropertyChanged();
        }
    }

    public string LiveUpdated
    {
        get => _liveUpdated;
        private set
        {
            if (_liveUpdated == value)
            {
                return;
            }

            _liveUpdated = value;
            OnPropertyChanged();
        }
    }

    public string EngineerFuel
    {
        get => _engineerFuel;
        private set
        {
            if (_engineerFuel == value)
            {
                return;
            }

            _engineerFuel = value;
            OnPropertyChanged();
        }
    }

    public string EngineerPit
    {
        get => _engineerPit;
        private set
        {
            if (_engineerPit == value)
            {
                return;
            }

            _engineerPit = value;
            OnPropertyChanged();
        }
    }

    public string EngineerTire
    {
        get => _engineerTire;
        private set
        {
            if (_engineerTire == value)
            {
                return;
            }

            _engineerTire = value;
            OnPropertyChanged();
        }
    }

    public string EngineerPace
    {
        get => _engineerPace;
        private set
        {
            if (_engineerPace == value)
            {
                return;
            }

            _engineerPace = value;
            OnPropertyChanged();
        }
    }

    public string EngineerTraffic
    {
        get => _engineerTraffic;
        private set
        {
            if (_engineerTraffic == value)
            {
                return;
            }

            _engineerTraffic = value;
            OnPropertyChanged();
        }
    }

    public string EngineerPerformance
    {
        get => _engineerPerformance;
        private set
        {
            if (_engineerPerformance == value)
            {
                return;
            }

            _engineerPerformance = value;
            OnPropertyChanged();
        }
    }

    public string EngineerStrategy
    {
        get => _engineerStrategy;
        private set
        {
            if (_engineerStrategy == value)
            {
                return;
            }

            _engineerStrategy = value;
            OnPropertyChanged();
        }
    }

    public bool IsSettingsVisible
    {
        get => _isSettingsVisible;
        set
        {
            if (_isSettingsVisible == value)
            {
                return;
            }

            _isSettingsVisible = value;
            OnPropertyChanged();
        }
    }

    public bool ShowGeneralWidget
    {
        get => _showGeneralWidget;
        set
        {
            if (_showGeneralWidget == value)
            {
                return;
            }

            _showGeneralWidget = value;
            OnPropertyChanged();
        }
    }

    public bool ShowElectronicsWidget
    {
        get => _showElectronicsWidget;
        set
        {
            if (_showElectronicsWidget == value)
            {
                return;
            }

            _showElectronicsWidget = value;
            OnPropertyChanged();
        }
    }

    public bool ShowPitWidget
    {
        get => _showPitWidget;
        set
        {
            if (_showPitWidget == value)
            {
                return;
            }

            _showPitWidget = value;
            OnPropertyChanged();
        }
    }

    public bool ShowPaceWidget
    {
        get => _showPaceWidget;
        set
        {
            if (_showPaceWidget == value)
            {
                return;
            }

            _showPaceWidget = value;
            OnPropertyChanged();
        }
    }

    public bool ShowTrafficWidget
    {
        get => _showTrafficWidget;
        set
        {
            if (_showTrafficWidget == value)
            {
                return;
            }

            _showTrafficWidget = value;
            OnPropertyChanged();
        }
    }

    public bool ShowPerformanceWidget
    {
        get => _showPerformanceWidget;
        set
        {
            if (_showPerformanceWidget == value)
            {
                return;
            }

            _showPerformanceWidget = value;
            OnPropertyChanged();
        }
    }

    public bool IsClickThroughEnabled
    {
        get => _isClickThroughEnabled;
        set
        {
            if (_isClickThroughEnabled == value)
            {
                return;
            }

            _isClickThroughEnabled = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel()
    {
        _ = StreamLiveTelemetryAsync();
        _ = StreamRecommendationsAsync();
        _ = PollDuckDbElectronicsAsync();
    }

    private async Task StreamRecommendationsAsync()
    {
        if (!IsLmuRunningCached())
        {
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                IsSourceError = true;
                SourceLabel = "Le Mans Ultimate is not running.";
                Recommendations.Clear();
            });

            return;
        }

        var telemetrySource = TelemetrySourceFactory.CreateFromEnvironment();
        var sourceLabel = TelemetrySourceFactory.DescribeCurrentSource();

        try
        {
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                IsSourceError = false;
                SourceLabel = sourceLabel;
                Recommendations.Clear();
            });

            await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments ?? CreateFallbackAdjustments());

            await foreach (var lap in telemetrySource.ReadLapsAsync(_cts.Token).ConfigureAwait(false))
            {
                _laps.Add(lap);

                // Keep a bounded in-memory history to avoid unbounded growth.
                if (_laps.Count > 60)
                {
                    _laps.RemoveRange(0, _laps.Count - 60);
                }

                await PublishRecommendationsAsync(_laps).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                IsSourceError = true;
                SourceLabel = $"Telemetry unavailable: {ex.Message}";
            });

            await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments ?? CreateFallbackAdjustments());
        }
    }

    private async Task StreamLiveTelemetryAsync()
    {
        RF2MemoryReader? memoryReader = null;

        try
        {
            while (!_cts.IsCancellationRequested)
            {
                if (!IsLmuRunningCached())
                {
                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        LiveSpeed = "-- km/h";
                        LiveRpm = "-- rpm";
                        LiveGear = "--";
                        LivePedals = "THR --% | BRK --%";
                        LiveDriver = "Driver: --";
                        EngineerFuel = "Fuel: --";
                        EngineerPit = "Pit: --";
                        EngineerTire = "Tires: waiting for stint data";
                        EngineerPace = "Pace: --";
                        EngineerTraffic = "Traffic: --";
                        EngineerPerformance = "Performance: --";
                        EngineerStrategy = "Strategy: waiting for live data";
                        LiveSetup = "Setup: --";
                        LiveUpdated = "LMU not running";
                    });

                    await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments ?? CreateFallbackAdjustments());

                    await Task.Delay(500, _cts.Token).ConfigureAwait(false);
                    continue;
                }

                memoryReader ??= new RF2MemoryReader(enableDMA: true);

                var telemetry = await memoryReader.GetTelemetryAsync(_cts.Token).ConfigureAwait(false);
                var scoring = await memoryReader.GetScoringAsync(_cts.Token).ConfigureAwait(false);

                if (telemetry is null || scoring is null)
                {
                    await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments ?? CreateFallbackAdjustments());
                    await Task.Delay(200, _cts.Token).ConfigureAwait(false);
                    continue;
                }

                var (playerScoring, usedHeuristicFallback) = ResolvePlayerVehicle(scoring.Value, telemetry.Value, _lastResolvedPlayerId);
                var expectedPlayer = DecodeText(scoring.Value.ScoringInfo.PlayerName);
                if (IsLogVisible && DateTime.UtcNow - _lastSessionPlayersRefreshUtc > TimeSpan.FromMilliseconds(500))
                {
                    await UpdateSessionPlayersAsync(scoring.Value, telemetry.Value, playerScoring.ID, expectedPlayer).ConfigureAwait(false);
                    _lastSessionPlayersRefreshUtc = DateTime.UtcNow;
                }

                if (!IsScoringVehicleCandidate(playerScoring))
                {
                    var playerPresence = GetPlayerPresence(scoring.Value, expectedPlayer);

                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        LiveSpeed = "-- km/h";
                        LiveRpm = "-- rpm";
                        LiveGear = "--";
                        LivePedals = "THR --% | BRK --%";
                        LiveDriver = string.IsNullOrWhiteSpace(expectedPlayer)
                            ? "Driver: waiting for player car"
                            : $"Driver: waiting for {expectedPlayer}";
                        EngineerTraffic = "Traffic: waiting for player car mapping";
                        EngineerStrategy = "Strategy: hold current settings until player mapping stabilizes";
                        LiveUpdated = playerPresence switch
                        {
                            PlayerPresence.ListedInactive => "Player listed but inactive (garage/pits), waiting for active telemetry",
                            PlayerPresence.NotListed => "Player not present in current scoring list",
                            _ => "Waiting for player car telemetry mapping"
                        };
                    });

                    if (DateTime.UtcNow - _lastPlayerStateLogUtc > TimeSpan.FromSeconds(3))
                    {
                        PresbaLogger.Warn("Overlay", $"Player unresolved. Expected='{expectedPlayer}', presence={playerPresence}, scoringVehicles={scoring.Value.Vehicles.Length}");
                        _lastPlayerStateLogUtc = DateTime.UtcNow;
                    }

                    await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments ?? CreateFallbackAdjustments()).ConfigureAwait(false);

                    await Task.Delay(200, _cts.Token).ConfigureAwait(false);
                    continue;
                }

                if (!TryFindTelemetryVehicleById(telemetry.Value, playerScoring.ID, out var playerTelemetry))
                {
                    await Application.Current.Dispatcher.InvokeAsync(() => LiveUpdated = "Player car telemetry not ready");
                    await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments ?? CreateFallbackAdjustments()).ConfigureAwait(false);
                    await Task.Delay(200, _cts.Token).ConfigureAwait(false);
                    continue;
                }

                _lastResolvedPlayerId = playerScoring.ID;

                var speedKph = VectorMagnitude(playerTelemetry.LocalVelocity) * 3.6;
                var rpm = Math.Max(0, playerTelemetry.EngineRPM);
                var gear = playerTelemetry.Gear;
                var throttle = NormalizePedalPercent(playerTelemetry.FilteredThrottle);
                var brake = NormalizePedalPercent(playerTelemetry.FilteredBrake);
                var fuelLiters = Math.Max(0, playerTelemetry.Fuel);
                UpdateFuelModel(playerTelemetry.LapNumber, fuelLiters);
                var averageBurn = _fuelBurnPerLap.Count > 0 ? _fuelBurnPerLap.Average() : 0;
                var lapsRemaining = averageBurn > 0.05 ? fuelLiters / averageBurn : 0;
                var predictedPitLap = averageBurn > 0.05 ? playerTelemetry.LapNumber + (int)Math.Floor(lapsRemaining) : 0;
                var trafficSummary = BuildTrafficSummary(scoring.Value, playerScoring);
                var paceSummary = BuildPaceSummary(_laps);
                var performanceSummary = BuildPerformanceSummary(_laps);
                var phaseSummary = BuildPhaseSummary(_laps.Count);
                var strategySummary = BuildStrategySummary(lapsRemaining, _laps.Count);
                var sharedFallbackAdjustments = BuildAdjustmentsFromSharedMemory(playerTelemetry, SafeReadElectronics(memoryReader));

                // Push high-frequency live motion updates first so UI feels real-time.
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    LiveSpeed = $"{speedKph:0} km/h";
                    LiveRpm = $"{rpm:0} rpm";
                    LiveGear = gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString();
                    LivePedals = $"THR {throttle:0}% | BRK {brake:0}%";
                    LiveDriver = BuildDriverLabel(
                        DecodeText(playerScoring.DriverName),
                        playerScoring.ID,
                        DecodeText(playerScoring.VehicleName),
                        DecodeText(playerScoring.VehicleClass));
                    if (usedHeuristicFallback)
                    {
                        LiveDriver += " (activity match)";
                    }
                    EngineerFuel = averageBurn > 0.05
                        ? $"Fuel: {fuelLiters:0.0}L | burn {averageBurn:0.00}L/lap"
                        : $"Fuel: {fuelLiters:0.0}L | burn model learning";
                    EngineerPit = averageBurn > 0.05
                        ? $"Pit: around lap {predictedPitLap} ({lapsRemaining:0.0} laps left)"
                        : "Pit: need 2 clean laps to estimate window";
                    EngineerTire = $"Tires: {phaseSummary}";
                    EngineerPace = $"Pace: {paceSummary}";
                    EngineerTraffic = $"Traffic: {trafficSummary}";
                    EngineerPerformance = $"Performance: {performanceSummary}";
                    EngineerStrategy = $"Strategy: {strategySummary}";
                    LiveUpdated = $"Live sample: {DateTime.Now:HH:mm:ss}";
                });

                var previousAdjustments = _latestCurrentAdjustments;

                // BB always from shared memory (works). TC/ABS/EngineMap from DuckDB
                // poller when available, otherwise keep last valid cached value.
                var electronicsSource = _latestDuckDbAdjustments ?? previousAdjustments;
                var activeAdjustments = MergeSharedBbWithElectronics(sharedFallbackAdjustments, electronicsSource);
                var activeSource = _latestDuckDbAdjustments is not null ? "shared+duckdb" : "shared+cached";

                _latestCurrentAdjustments = activeAdjustments;
                var setupUpdated = previousAdjustments is null || !AreAdjustmentsEquivalent(previousAdjustments, activeAdjustments);

                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    LiveSetup = BuildSetupLabel(activeAdjustments) + $" ({activeSource})";
                });



                var shouldRefreshRecommendations =
                    setupUpdated
                    || _lastRecommendationLapCount != _laps.Count
                    || (DateTime.UtcNow - _lastRecommendationRefreshUtc > TimeSpan.FromMilliseconds(450));

                if (shouldRefreshRecommendations)
                {
                    await PublishRecommendationsAsync(_laps, _latestCurrentAdjustments).ConfigureAwait(false);
                    _lastRecommendationRefreshUtc = DateTime.UtcNow;
                    _lastRecommendationLapCount = _laps.Count;
                }

                await Task.Delay(40, _cts.Token).ConfigureAwait(false);
            }
        }
        catch
        {
            await Application.Current.Dispatcher.InvokeAsync(() => LiveUpdated = "Live telemetry temporarily unavailable");
        }
        finally
        {
            memoryReader?.Dispose();
        }
    }

    private async Task PollDuckDbElectronicsAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                if (!IsLmuRunningCached())
                {
                    await Task.Delay(1000, _cts.Token).ConfigureAwait(false);
                    continue;
                }

                if (TryReadLatestDuckDbAdjustments(out var duckDbAdjustments))
                {
                    var previousDuckDb = _latestDuckDbAdjustments;
                    _latestDuckDbAdjustments = duckDbAdjustments;
                    _lastSetupReadUtc = DateTime.UtcNow;

                    if (previousDuckDb is null || !AreAdjustmentsEquivalent(previousDuckDb, duckDbAdjustments))
                    {
                        PresbaLogger.Info("Overlay", $"DuckDB electronics updated: TC={duckDbAdjustments.TractionControlLevel} TCS={duckDbAdjustments.TractionControlSlipAngle:0} TCP={duckDbAdjustments.TractionControlPowerCut:0} ABS={duckDbAdjustments.AbsLevel} EM={duckDbAdjustments.EngineMap}");

                        // Merge with current BB from shared memory.
                        var currentBb = _latestCurrentAdjustments?.BrakeBiasPercent ?? 55.0;
                        var merged = new CarAdjustments(currentBb, duckDbAdjustments.TractionControlLevel, duckDbAdjustments.AbsLevel, duckDbAdjustments.EngineMap, duckDbAdjustments.TractionControlSlipAngle, duckDbAdjustments.TractionControlPowerCut);
                        _latestCurrentAdjustments = merged;
                        await PublishRecommendationsAsync(_laps, merged).ConfigureAwait(false);
                    }
                }

                // Poll every 500ms — fast enough for setup changes, light on I/O.
                await Task.Delay(500, _cts.Token).ConfigureAwait(false);
            }
        }
        catch
        {
            // Best effort electronics polling.
        }
    }

    private static string BuildDriverLabel(string driverName, int carId, string vehicleName, string vehicleClass)
    {
        var name = string.IsNullOrWhiteSpace(driverName) ? "Unknown" : driverName.Trim();
        var vehicle = string.IsNullOrWhiteSpace(vehicleName) ? "Unknown Car" : vehicleName.Trim();

        if (string.IsNullOrWhiteSpace(vehicleClass))
        {
            return $"Driver: {name} | Car ID {carId} | {vehicle}";
        }

        return $"Driver: {name} | Car ID {carId} | {vehicleClass.Trim()} {vehicle}";
    }

    private static string DecodeText(object rawText)
    {
        if (rawText is string text)
        {
            return text;
        }

        if (rawText is not byte[] rawBytes || rawBytes.Length == 0)
        {
            return string.Empty;
        }

        var nullIndex = Array.IndexOf(rawBytes, (byte)0);
        var length = nullIndex >= 0 ? nullIndex : rawBytes.Length;
        return Encoding.UTF8.GetString(rawBytes, 0, length).Trim();
    }

    private static (VehicleScoring Vehicle, bool UsedHeuristicFallback) ResolvePlayerVehicle(Scoring scoring, RF2Telemetry telemetry, int stickyPlayerId)
    {
        var vehicles = scoring.Vehicles
            .Where(IsScoringVehicleCandidate)
            .ToArray();

        if (stickyPlayerId >= 0)
        {
            var sticky = vehicles.FirstOrDefault(vehicle => vehicle.ID == stickyPlayerId);
            if (IsScoringVehicleCandidate(sticky) && TelemetryActivityScore(sticky.ID, telemetry) > 0.02)
            {
                return (sticky, false);
            }
        }

        var controlCandidates = vehicles
            .Where(vehicle => ((ControlEntity)vehicle.Control == ControlEntity.Player) || vehicle.IsPlayer != 0)
            .ToArray();
        var byControl = SelectMostActive(controlCandidates, telemetry);
        if (IsScoringVehicleCandidate(byControl))
        {
            return (byControl, false);
        }

        var playerName = DecodeText(scoring.ScoringInfo.PlayerName);
        if (!string.IsNullOrWhiteSpace(playerName))
        {
            var normalizedPlayerName = NormalizeName(playerName);

            var byExactName = SelectMostActive(
                vehicles.Where(vehicle =>
                    string.Equals(NormalizeName(DecodeText(vehicle.DriverName)), normalizedPlayerName, StringComparison.Ordinal)),
                telemetry);

            if (IsScoringVehicleCandidate(byExactName))
            {
                return (byExactName, false);
            }

            var containsMatches = vehicles
                .Where(vehicle =>
                {
                    var candidate = NormalizeName(DecodeText(vehicle.DriverName));
                    return candidate.Contains(normalizedPlayerName, StringComparison.Ordinal)
                        || normalizedPlayerName.Contains(candidate, StringComparison.Ordinal);
                })
                .Take(2)
                .ToArray();

            if (containsMatches.Length == 1)
            {
                return (containsMatches[0], false);
            }

            if (containsMatches.Length > 1)
            {
                var byContains = SelectMostActive(containsMatches, telemetry);
                if (IsScoringVehicleCandidate(byContains))
                {
                    return (byContains, false);
                }
            }
        }

        return (default, false);
    }

    public void ToggleLogView()
    {
        IsLogVisible = !IsLogVisible;
    }

    public void ToggleSettingsView()
    {
        IsSettingsVisible = !IsSettingsVisible;
    }

    private void UpdateFuelModel(int lapNumber, double fuelLiters)
    {
        if (_trackedFuelLapNumber < 0)
        {
            _trackedFuelLapNumber = lapNumber;
            _trackedLapStartFuel = fuelLiters;
            return;
        }

        if (lapNumber <= _trackedFuelLapNumber)
        {
            return;
        }

        if (_trackedLapStartFuel.HasValue)
        {
            var burn = _trackedLapStartFuel.Value - fuelLiters;
            if (burn > 0.05 && burn < 15)
            {
                _fuelBurnPerLap.Enqueue(burn);
                while (_fuelBurnPerLap.Count > FuelBurnWindowSize)
                {
                    _fuelBurnPerLap.Dequeue();
                }
            }
        }

        _trackedFuelLapNumber = lapNumber;
        _trackedLapStartFuel = fuelLiters;
    }

    private static string BuildPhaseSummary(int lapCount)
    {
        if (lapCount <= 3)
        {
            return "Cold phase, extra electronic support active";
        }

        if (lapCount >= 18)
        {
            return "Worn phase, stability and tire-life bias active";
        }

        return "Stable phase, pace-biased with controlled risk";
    }

    private static string BuildPaceSummary(IReadOnlyList<LapSnapshot> laps)
    {
        if (laps.Count == 0)
        {
            return "waiting for completed laps";
        }

        var best = laps.Min(l => l.LapTime);
        var last = laps[^1].LapTime;
        var rolling = TimeSpan.FromSeconds(laps.TakeLast(Math.Min(3, laps.Count)).Average(l => l.LapTime.TotalSeconds));
        var delta = last - best;
        return $"last {last:mm\\:ss\\.fff}, avg3 {rolling:mm\\:ss\\.fff}, +{delta.TotalSeconds:0.000}s to best";
    }

    private static string BuildPerformanceSummary(IReadOnlyList<LapSnapshot> laps)
    {
        if (laps.Count == 0)
        {
            return "waiting for lockup and traction samples";
        }

        var recent = laps.TakeLast(Math.Min(3, laps.Count)).ToArray();
        var front = recent.Average(l => l.FrontLockups);
        var rear = recent.Average(l => l.RearLockups);
        var spin = recent.Average(l => l.ExitWheelspinEvents);
        var abs = recent.Average(l => l.AbsInterventions);
        return $"F/R lock {front:0.0}/{rear:0.0}, wheelspin {spin:0.0}, ABS {abs:0.0}";
    }

    private static string BuildTrafficSummary(Scoring scoring, VehicleScoring player)
    {
        if (player.Place <= 0)
        {
            return "place unavailable";
        }

        var aheadGap = player.TimeBehindNext;
        var behind = scoring.Vehicles
            .Where(IsScoringVehicleCandidate)
            .FirstOrDefault(vehicle => vehicle.Place == player.Place + 1);
        var behindGap = IsScoringVehicleCandidate(behind) ? behind.TimeBehindNext : -1;

        if (behindGap >= 0)
        {
            return $"P{player.Place}, ahead {aheadGap:0.00}s, behind {behindGap:0.00}s";
        }

        return $"P{player.Place}, ahead {aheadGap:0.00}s";
    }

    private static string BuildStrategySummary(double lapsRemaining, int lapCount)
    {
        var phase = lapCount <= 3 ? "cold" : lapCount >= 18 ? "worn" : "stable";
        if (lapsRemaining <= 0)
        {
            return $"collecting fuel model, {phase} tire context active";
        }

        if (lapsRemaining < 3)
        {
            return $"pit soon, {phase} tire context active";
        }

        if (lapsRemaining < 8)
        {
            return $"prepare pit window, {phase} tire context active";
        }

        return $"stint can continue, {phase} tire context active";
    }

    private async Task UpdateSessionPlayersAsync(Scoring scoring, RF2Telemetry telemetry, int selectedId, string expectedPlayer)
    {
        var lines = BuildSessionPlayerLines(scoring, telemetry, selectedId, expectedPlayer);

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            SessionPlayers.Clear();
            foreach (var line in lines)
            {
                SessionPlayers.Add(line);
            }
        });
    }

    private static IReadOnlyList<string> BuildSessionPlayerLines(Scoring scoring, RF2Telemetry telemetry, int selectedId, string expectedPlayer)
    {
        var lines = new List<string>();
        var expected = string.IsNullOrWhiteSpace(expectedPlayer) ? "(none)" : expectedPlayer;
        lines.Add($"Expected player: {expected}");
        lines.Add($"Expected presence: {GetPlayerPresence(scoring, expectedPlayer)}");

        var scoringById = scoring.Vehicles
            .Where(IsScoringVehicleCandidate)
            .GroupBy(vehicle => vehicle.ID)
            .Select(group => group
                .OrderByDescending(vehicle => TelemetryActivityScore(vehicle.ID, telemetry))
                .ThenByDescending(vehicle => !string.IsNullOrWhiteSpace(DecodeText(vehicle.DriverName)))
                .ThenByDescending(vehicle => vehicle.IsPlayer != 0 || (ControlEntity)vehicle.Control == ControlEntity.Player)
                .First())
            .ToDictionary(vehicle => vehicle.ID);

        var telemetryById = telemetry.Vehicles
            .Where(IsTelemetryVehicleCandidate)
            .GroupBy(vehicle => vehicle.ID)
            .Select(group => group.OrderByDescending(TelemetryActivityScore).First())
            .ToDictionary(vehicle => vehicle.ID);

        var allIds = scoringById.Keys
            .Concat(telemetryById.Keys)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        lines.Add($"Cars: scoring={scoringById.Count} telemetry={telemetryById.Count} union={allIds.Length}");

        foreach (var id in allIds)
        {
            scoringById.TryGetValue(id, out var scoringVehicle);
            telemetryById.TryGetValue(id, out var telemetryVehicle);

            var speed = IsTelemetryVehicleCandidate(telemetryVehicle) ? VectorMagnitude(telemetryVehicle.LocalVelocity) * 3.6 : 0;
            var throttle = IsTelemetryVehicleCandidate(telemetryVehicle) ? NormalizePedalPercent(telemetryVehicle.FilteredThrottle) : 0;
            var brake = IsTelemetryVehicleCandidate(telemetryVehicle) ? NormalizePedalPercent(telemetryVehicle.FilteredBrake) : 0;

            var marker = id == selectedId ? ">" : " ";
            var hasScoring = IsScoringVehicleCandidate(scoringVehicle);
            var hasTelemetry = IsTelemetryVehicleCandidate(telemetryVehicle);
            var name = hasScoring ? DecodeText(scoringVehicle.DriverName) : "(telemetry only)";
            var control = hasScoring ? ((ControlEntity)scoringVehicle.Control).ToString() : "n/a";
            var isPlayer = hasScoring ? scoringVehicle.IsPlayer.ToString() : "n/a";
            var src = hasScoring && hasTelemetry
                ? "S+T"
                : hasScoring
                    ? "S"
                    : "T";

            lines.Add($"{marker} ID {id,3} [{src}] | {name,-18} | Ctrl:{control,-6} IsP:{isPlayer} | v {speed,4:0} | t {throttle,3:0}% b {brake,3:0}%");
        }

        return lines;
    }

    private static PlayerPresence GetPlayerPresence(Scoring scoring, string expectedPlayer)
    {
        if (string.IsNullOrWhiteSpace(expectedPlayer))
        {
            return PlayerPresence.NotListed;
        }

        var normalized = NormalizeName(expectedPlayer);
        var vehicles = scoring.Vehicles;

        var activeMatch = vehicles.FirstOrDefault(vehicle =>
            IsScoringVehicleCandidate(vehicle) && string.Equals(NormalizeName(DecodeText(vehicle.DriverName)), normalized, StringComparison.Ordinal));
        if (IsScoringVehicleCandidate(activeMatch))
        {
            return PlayerPresence.Active;
        }

        var listedInactive = vehicles.Any(vehicle =>
            vehicle.ID <= 0 && string.Equals(NormalizeName(DecodeText(vehicle.DriverName)), normalized, StringComparison.Ordinal));

        return listedInactive ? PlayerPresence.ListedInactive : PlayerPresence.NotListed;
    }

    private static string NormalizeName(string input)
    {
        return new string(input
            .ToUpperInvariant()
            .Where(char.IsLetterOrDigit)
            .ToArray());
    }

    private static double VectorMagnitude(dynamic vector)
    {
        try
        {
            var x = ReadVectorComponent(vector, "x");
            var y = ReadVectorComponent(vector, "y");
            var z = ReadVectorComponent(vector, "z");
            return Math.Sqrt((x * x) + (y * y) + (z * z));
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsScoringVehicleCandidate(VehicleScoring vehicle)
    {
        if (vehicle.ID > 0)
        {
            return true;
        }

        return vehicle.ID == 0
            && (!string.IsNullOrWhiteSpace(DecodeText(vehicle.DriverName))
                || vehicle.IsPlayer != 0
                || (ControlEntity)vehicle.Control == ControlEntity.Player);
    }

    private static bool IsTelemetryVehicleCandidate(VehicleTelemetry vehicle)
    {
        return vehicle.ID >= 0;
    }

    private static bool TryFindTelemetryVehicleById(RF2Telemetry telemetry, int id, out VehicleTelemetry vehicle)
    {
        var matches = telemetry.Vehicles
            .Where(candidate => candidate.ID == id)
            .OrderByDescending(TelemetryActivityScore)
            .ToArray();

        if (matches.Length == 0)
        {
            vehicle = default;
            return false;
        }

        vehicle = matches[0];
        return true;
    }

    private static double TelemetryActivityScore(VehicleTelemetry vehicle)
    {
        var speed = VectorMagnitude(vehicle.LocalVelocity);
        return speed + Math.Abs(vehicle.FilteredThrottle) + Math.Abs(vehicle.FilteredBrake) + Math.Abs(vehicle.EngineRPM * 0.0001);
    }

    private static double TelemetryActivityScore(int vehicleId, RF2Telemetry telemetry)
    {
        return telemetry.Vehicles
            .Where(vehicle => vehicle.ID == vehicleId)
            .Select(TelemetryActivityScore)
            .DefaultIfEmpty(0)
            .Max();
    }

    private static VehicleScoring SelectMostActive(IEnumerable<VehicleScoring> candidates, RF2Telemetry telemetry)
    {
        return candidates
            .OrderByDescending(candidate => TelemetryActivityScore(candidate.ID, telemetry))
            .ThenByDescending(candidate => candidate.ID > 0)
            .FirstOrDefault();
    }

    private static double ReadVectorComponent(object vector, string name)
    {
        var type = vector.GetType();
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (field is not null)
        {
            return Convert.ToDouble(field.GetValue(vector));
        }

        var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
        if (property is not null)
        {
            return Convert.ToDouble(property.GetValue(vector));
        }

        return 0;
    }

    private static double NormalizePedalPercent(double raw)
    {
        var normalized = raw <= 1.2 ? raw * 100.0 : raw;
        return Math.Clamp(normalized, 0, 100);
    }

    private static bool IsLmuRunning()
    {
        try
        {
            return Process.GetProcesses()
                .Any(process => process.ProcessName.Contains("Le Mans Ultimate", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    private bool IsLmuRunningCached()
    {
        if (DateTime.UtcNow - _lastLmuStatusCheckUtc < TimeSpan.FromSeconds(1))
        {
            return _isLmuRunningCached;
        }

        _isLmuRunningCached = IsLmuRunning();
        _lastLmuStatusCheckUtc = DateTime.UtcNow;
        return _isLmuRunningCached;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private async Task PublishRecommendationsAsync(IReadOnlyList<LapSnapshot> laps)
    {
        await PublishRecommendationsAsync(laps, _latestCurrentAdjustments).ConfigureAwait(false);
    }

    private async Task PublishRecommendationsAsync(IReadOnlyList<LapSnapshot> laps, CarAdjustments? currentAdjustmentsOverride)
    {
        var currentAdjustments = currentAdjustmentsOverride;
        if (currentAdjustments is null && laps.Count > 0)
        {
            currentAdjustments = laps[^1].CurrentAdjustments;
        }

        if (currentAdjustments is null)
        {
            return;
        }

        var lapsForAnalysis = laps.ToList();
        if (currentAdjustmentsOverride is not null && lapsForAnalysis.Count > 0)
        {
            var last = lapsForAnalysis[^1];
            lapsForAnalysis[^1] = last with { CurrentAdjustments = currentAdjustmentsOverride };
        }

        var currentLapCount = lapsForAnalysis.Count;
        var actionableByKind = new Dictionary<AdjustmentKind, AdjustmentRecommendation>();
        var contextLine = "Context: waiting for completed laps to classify tire phase and stability trend.";
        if (lapsForAnalysis.Count > 0)
        {
            var engine = new RecommendationEngine();
            var analyzedResult = engine.AnalyzeWithContext(lapsForAnalysis);
            contextLine = analyzedResult.ContextLine;
            var actionable = analyzedResult.Recommendations
                .Where(recommendation => recommendation.Direction != AdjustmentDirection.Hold)
                .OrderByDescending(recommendation => recommendation.Confidence)
                .ThenByDescending(recommendation => recommendation.Step);

            foreach (var recommendation in actionable)
            {
                if (IsRecommendationSatisfied(recommendation, currentAdjustments))
                {
                    // Record acknowledgment when user applies the suggestion.
                    _acknowledgedAtLap.TryAdd(recommendation.Kind, currentLapCount);
                    continue;
                }

                // If this kind was recently acknowledged, suppress for cooldown laps.
                if (_acknowledgedAtLap.TryGetValue(recommendation.Kind, out var ackedLap)
                    && currentLapCount - ackedLap < AcknowledgmentCooldownLaps)
                {
                    continue;
                }

                // Cooldown expired or never acknowledged — clear and show.
                _acknowledgedAtLap.Remove(recommendation.Kind);
                actionableByKind[recommendation.Kind] = recommendation;
            }
        }

        var cards = BuildElectronicsRows(currentAdjustments, actionableByKind, lapsForAnalysis.Count == 0);

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            RecommendationContext = contextLine;
            Recommendations.Clear();
            foreach (var card in cards)
            {
                Recommendations.Add(card);
            }
        });
    }

    private static RecommendationCard[] BuildElectronicsRows(
        CarAdjustments current,
        IReadOnlyDictionary<AdjustmentKind, AdjustmentRecommendation> actionableByKind,
        bool waitingForLap)
    {
        var rows = new List<RecommendationCard>
        {
            BuildElectronicsRow(AdjustmentKind.TractionControl, current, actionableByKind, waitingForLap),
            BuildElectronicsRow(AdjustmentKind.TractionControlPowerCut, current, actionableByKind, waitingForLap),
            BuildElectronicsRow(AdjustmentKind.TractionControlSlipAngle, current, actionableByKind, waitingForLap),
            BuildElectronicsRow(AdjustmentKind.BrakeBias, current, actionableByKind, waitingForLap),
            BuildElectronicsRow(AdjustmentKind.Abs, current, actionableByKind, waitingForLap),
            new RecommendationCard(
                "Motor map",
                $"{current.EngineMap:0}",
                "--",
                "--",
                false,
                false,
                0,
                "Engine map suggestions are not yet available.")
        };

        return rows.ToArray();
    }

    private static RecommendationCard BuildElectronicsRow(
        AdjustmentKind kind,
        CarAdjustments current,
        IReadOnlyDictionary<AdjustmentKind, AdjustmentRecommendation> actionableByKind,
        bool waitingForLap)
    {
        var currentText = FormatCurrentValue(current, kind);

        if (actionableByKind.TryGetValue(kind, out var recommendation))
        {
            var deltaText = "--";
            var isGain = false;
            var isLoss = false;

            if (recommendation.SuggestedValue.HasValue)
            {
                var currentNumeric = kind switch
                {
                    AdjustmentKind.BrakeBias => current.BrakeBiasPercent,
                    AdjustmentKind.TractionControl => current.TractionControlLevel,
                    AdjustmentKind.TractionControlSlipAngle => current.TractionControlSlipAngle,
                    AdjustmentKind.TractionControlPowerCut => current.TractionControlPowerCut,
                    AdjustmentKind.Abs => current.AbsLevel,
                    _ => 0
                };

                var delta = recommendation.SuggestedValue.Value - currentNumeric;
                deltaText = kind == AdjustmentKind.BrakeBias
                    ? $"{delta:+0.0;-0.0;0.0}"
                    : $"{delta:+0;-0;0}";
                isGain = delta > 0.001;
                isLoss = delta < -0.001;
            }

            return new RecommendationCard(
                GetSettingLabel(kind),
                currentText,
                FormatRecommendationValue(recommendation, recommendation.SuggestedValue),
                deltaText,
                isGain,
                isLoss,
                recommendation.Confidence,
                recommendation.Reason);
        }

        return new RecommendationCard(
            GetSettingLabel(kind),
            currentText,
            "--",
            "--",
            false,
            false,
            0,
            waitingForLap ? "Complete one lap to generate suggestions." : "No change suggested right now.");
    }

    private static string BuildSetupLabel(CarAdjustments adjustments)
    {
        return $"Setup: BB {adjustments.BrakeBiasPercent:0.0} | TC {adjustments.TractionControlLevel:0} | TCS {adjustments.TractionControlSlipAngle:0} | TCP {adjustments.TractionControlPowerCut:0} | ABS {adjustments.AbsLevel:0}";
    }

    private static bool IsRecommendationSatisfied(AdjustmentRecommendation recommendation, CarAdjustments current)
    {
        if (!recommendation.SuggestedValue.HasValue)
        {
            return false;
        }

        var target = recommendation.SuggestedValue.Value;

        return recommendation.Kind switch
        {
            AdjustmentKind.BrakeBias => Math.Abs(current.BrakeBiasPercent - target) <= 0.26,
            AdjustmentKind.TractionControl => Math.Abs(current.TractionControlLevel - target) < 0.5,
            AdjustmentKind.TractionControlSlipAngle => Math.Abs(current.TractionControlSlipAngle - target) < 0.5,
            AdjustmentKind.TractionControlPowerCut => Math.Abs(current.TractionControlPowerCut - target) < 0.5,
            AdjustmentKind.Abs => Math.Abs(current.AbsLevel - target) < 0.5,
            _ => false
        };
    }

    private bool TryReadLatestDuckDbAdjustments(out CarAdjustments adjustments)
    {
        adjustments = default!;

        foreach (var duckDbFile in LmuTelemetryPathResolver.GetDuckDbFilesOrdered())
        {
            try
            {
                using var connection = new DuckDBConnection($"Data Source={duckDbFile};access_mode=read_only;");
                connection.Open();

                var brakeBias = NormalizeBrakeBias(ReadLatestNumeric(connection, "Brake Bias Rear") ?? 55.0);
                var tcLevel = NormalizeLevel(ReadLatestNumeric(connection, "TCLevel") ?? 8, 11);
                var tcSlip = NormalizeLevel(ReadLatestNumericAny(connection, "TCSlipAngle", "TCSlip", "TC2Level") ?? 8, 11);
                var tcPowerCut = NormalizeLevel(ReadLatestNumericAny(connection, "TCCut", "TCPowerCut", "TC2Level") ?? 8, 11);
                var absLevel = NormalizeLevel(ReadLatestNumeric(connection, "ABSLevel") ?? 4, 9);
                var engineMap = NormalizeLevel(ReadLatestNumeric(connection, "FuelMixtureMap") ?? 3, 12);

                adjustments = new CarAdjustments(brakeBias, tcLevel, absLevel, engineMap, tcSlip, tcPowerCut);
                return true;
            }
            catch (Exception ex)
            {
                // Try older telemetry files when newest session file is still locked.
                if (DateTime.UtcNow - _lastDuckDbReadFailLogUtc > TimeSpan.FromSeconds(5))
                {
                    PresbaLogger.Warn("Overlay", $"DuckDB setup read failed for '{Path.GetFileName(duckDbFile)}': {ex.Message}");
                    _lastDuckDbReadFailLogUtc = DateTime.UtcNow;
                }
            }
        }

        return false;
    }

    private static CarAdjustments BuildAdjustmentsFromSharedMemory(VehicleTelemetry playerTelemetry, Electronics electronics)
    {
        var rearBrakeBias = NormalizeBrakeBias(Convert.ToDouble(playerTelemetry.RearBrakeBias));
        var tcLevel = NormalizeLevel(ToDouble(electronics.TractionControl), 11);
        var tcSlip = NormalizeLevel(ToDouble(electronics.TractionControlSlip), 11);
        var tcPowerCut = NormalizeLevel(ToDouble(electronics.TractionControlCut), 11);
        var absLevel = NormalizeLevel(ToDouble(electronics.AntiLockBrakes), 9);
        var engineMap = NormalizeLevel(ToDouble(electronics.EngineMap), 12);
        return new CarAdjustments(rearBrakeBias, tcLevel, absLevel, engineMap, tcSlip, tcPowerCut);
    }

    private static CarAdjustments CreateFallbackAdjustments()
    {
        return new CarAdjustments(55.0, 8, 9, 3, 8, 8);
    }

    private static bool IsLikelyUninitializedElectronics(CarAdjustments adjustments)
    {
        return adjustments.TractionControlLevel == 0
            && adjustments.TractionControlSlipAngle == 0
            && adjustments.TractionControlPowerCut == 0
            && adjustments.AbsLevel == 0
            && adjustments.EngineMap == 0
            && adjustments.BrakeBiasPercent > 40;
    }

    /// <summary>
    /// BB always from shared memory (playerTelemetry.RearBrakeBias works).
    /// TC/ABS/EngineMap from the electronics source (DuckDB poller or last cached).
    /// Shared memory electronics are always 0 in LMU so we never use them for TC fields.
    /// </summary>
    private static CarAdjustments MergeSharedBbWithElectronics(CarAdjustments shared, CarAdjustments? electronics)
    {
        var fallback = electronics ?? CreateFallbackAdjustments();

        return new CarAdjustments(
            shared.BrakeBiasPercent,  // BB always from shared memory
            fallback.TractionControlLevel,
            fallback.AbsLevel,
            fallback.EngineMap,
            fallback.TractionControlSlipAngle,
            fallback.TractionControlPowerCut);
    }

    private static bool AreAdjustmentsEquivalent(CarAdjustments left, CarAdjustments right)
    {
        return Math.Abs(left.BrakeBiasPercent - right.BrakeBiasPercent) < 0.05
            && left.TractionControlLevel == right.TractionControlLevel
            && left.AbsLevel == right.AbsLevel
            && left.EngineMap == right.EngineMap
            && Math.Abs(left.TractionControlSlipAngle - right.TractionControlSlipAngle) < 0.05
            && Math.Abs(left.TractionControlPowerCut - right.TractionControlPowerCut) < 0.05;
    }

    private static SetupDataMode GetSetupDataMode()
    {
        var raw = Environment.GetEnvironmentVariable("PRESBA_SETUP_SOURCE");
        if (string.Equals(raw, "duckdb", StringComparison.OrdinalIgnoreCase))
        {
            return SetupDataMode.DuckDb;
        }

        if (string.Equals(raw, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return SetupDataMode.Auto;
        }

        // Default to shared memory for lowest latency.
        return SetupDataMode.SharedMemory;
    }

    private static Electronics SafeReadElectronics(RF2MemoryReader memoryReader)
    {
        try
        {
            return memoryReader.GetLMUElectronics();
        }
        catch
        {
            return new Electronics();
        }
    }

    private static double? ReadLatestNumericAny(DuckDBConnection connection, params string[] tableNames)
    {
        foreach (var tableName in tableNames)
        {
            var value = ReadLatestNumeric(connection, tableName);
            if (value.HasValue)
            {
                return value;
            }
        }

        return null;
    }

    private static double? ReadLatestNumeric(DuckDBConnection connection, string tableName)
    {
        if (!TableExists(connection, tableName))
        {
            return null;
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT value FROM {QuoteIdentifier(tableName)} ORDER BY ts DESC LIMIT 1";
        var result = command.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToDouble(result);
    }

    private static bool TableExists(DuckDBConnection connection, string tableName)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT COUNT(*)
            FROM information_schema.tables
            WHERE table_schema = 'main' AND table_name = $tableName;";
        command.Parameters.Add(new DuckDBParameter("tableName", tableName));
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    private static string QuoteIdentifier(string tableName)
    {
        return $"\"{tableName.Replace("\"", "\"\"")}\"";
    }

    private static int NormalizeLevel(double raw, int max)
    {
        if (!double.IsFinite(raw) || raw < 0)
        {
            return 0;
        }

        if (raw <= 1.0)
        {
            raw *= max;
        }

        if (raw > 1000)
        {
            return 0;
        }

        return (int)Math.Clamp(Math.Round(raw), 0, max);
    }

    private static double ToDouble(object? value)
    {
        if (value is null)
        {
            return 0;
        }

        return Convert.ToDouble(value);
    }

    private static double NormalizeBrakeBias(double raw)
    {
        if (!double.IsFinite(raw) || raw < 0)
        {
            return 55.0;
        }

        if (raw <= 1.0)
        {
            raw *= 100.0;
        }

        return Math.Clamp(raw, 45.0, 60.0);
    }

    private static RecommendationCard BuildRecommendationCard(AdjustmentRecommendation recommendation)
    {
        var label = GetSettingLabel(recommendation.Kind);
        var currentText = FormatRecommendationValue(recommendation, recommendation.CurrentValue);
        var suggestedText = FormatRecommendationValue(recommendation, recommendation.SuggestedValue);
        var deltaText = "--";
        var isGain = false;
        var isLoss = false;

        if (recommendation.CurrentValue.HasValue && recommendation.SuggestedValue.HasValue)
        {
            var delta = recommendation.SuggestedValue.Value - recommendation.CurrentValue.Value;
            var isBrakeBias = recommendation.Kind == AdjustmentKind.BrakeBias;

            deltaText = isBrakeBias
                ? $"{delta:+0.0;-0.0;0.0}"
                : $"{delta:+0;-0;0}";

            isGain = delta > 0.001;
            isLoss = delta < -0.001;
        }

        return new RecommendationCard(
            label,
            currentText,
            suggestedText,
            deltaText,
            isGain,
            isLoss,
            recommendation.Confidence,
            recommendation.Reason);
    }

    private static string GetSettingLabel(AdjustmentKind kind)
    {
        return kind switch
        {
            AdjustmentKind.BrakeBias => "Brake bias (Rear)",
            AdjustmentKind.TractionControl => "Traction control",
            AdjustmentKind.TractionControlSlipAngle => "TC slip",
            AdjustmentKind.TractionControlPowerCut => "TC power cut",
            AdjustmentKind.Abs => "ABS",
            _ => kind.ToString()
        };
    }

    private static string FormatCurrentValue(CarAdjustments current, AdjustmentKind kind)
    {
        return kind switch
        {
            AdjustmentKind.BrakeBias => $"{current.BrakeBiasPercent:0.0}",
            AdjustmentKind.TractionControl => $"{current.TractionControlLevel:0}",
            AdjustmentKind.TractionControlSlipAngle => $"{current.TractionControlSlipAngle:0}",
            AdjustmentKind.TractionControlPowerCut => $"{current.TractionControlPowerCut:0}",
            AdjustmentKind.Abs => $"{current.AbsLevel:0}",
            _ => "--"
        };
    }

    private static string FormatRecommendationValue(AdjustmentRecommendation recommendation, double? value)
    {
        if (!value.HasValue)
        {
            return "--";
        }

        var numeric = value.Value;
        return recommendation.Kind switch
        {
            AdjustmentKind.BrakeBias => $"{numeric:0.0}",
            AdjustmentKind.TractionControl => $"{numeric:0}",
            AdjustmentKind.TractionControlSlipAngle => $"{numeric:0}",
            AdjustmentKind.TractionControlPowerCut => $"{numeric:0}",
            AdjustmentKind.Abs => $"{numeric:0}",
            _ => recommendation.Unit is { Length: > 0 }
                ? $"{numeric:0.##} {recommendation.Unit}"
                : $"{numeric:0.##}"
        };
    }
}

public sealed record RecommendationCard(
    string Setting,
    string Current,
    string Suggested,
    string Delta,
    bool IsGain,
    bool IsLoss,
    double Confidence,
    string Reason);

public enum PlayerPresence
{
    Active,
    ListedInactive,
    NotListed
}

public enum SetupDataMode
{
    SharedMemory,
    DuckDb,
    Auto
}
