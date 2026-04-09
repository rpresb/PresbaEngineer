using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Reflection;
using System.Text;
using DuckDB.NET.Data;
using rF2SharedMemoryNet;
using rF2SharedMemoryNet.LMUData.Models;
using rF2SharedMemoryNet.RF2Data.Enums;
using rF2SharedMemoryNet.RF2Data.Structs;

namespace PresbaEngineer.Telemetry;

[SupportedOSPlatform("windows")]
public sealed class LmuSharedMemoryTelemetrySource : ITelemetrySource
{
    private readonly TimeSpan _pollInterval;
    private readonly TimeSpan _startupTimeout;
    private CarAdjustments? _lastKnownAdjustments;
    private DateTime _lastPlayerMissingLogUtc = DateTime.MinValue;
    private DateTime _lastDuckDbFailLogUtc = DateTime.MinValue;
    private int _lastLoggedPlayerId;

    public LmuSharedMemoryTelemetrySource(TimeSpan? pollInterval = null, TimeSpan? startupTimeout = null)
    {
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(200);
        _startupTimeout = startupTimeout ?? TimeSpan.FromSeconds(6);
    }

    public async IAsyncEnumerable<LapSnapshot> ReadLapsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var memoryReader = new RF2MemoryReader(enableDMA: true);

        var startedAt = DateTime.UtcNow;
        var lastSeenLapNumber = 0;
        var lastEmittedLapNumber = 0;
        var lastResolvedPlayerId = 0;
        var absSamples = 0;
        var tcCutSamples = 0;
        var slipSamples = new List<double>();

        while (!cancellationToken.IsCancellationRequested)
        {
            var telemetry = await memoryReader.GetTelemetryAsync(cancellationToken).ConfigureAwait(false);
            var scoring = await memoryReader.GetScoringAsync(cancellationToken).ConfigureAwait(false);

            if (telemetry is null || scoring is null)
            {
                if (DateTime.UtcNow - startedAt > _startupTimeout)
                {
                    throw new InvalidOperationException("LMU shared-memory plugin is not available. Enable rFactor2SharedMemoryMapPlugin64.dll in LMU.");
                }

                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var playerScoring = ResolvePlayerVehicle(scoring.Value, telemetry.Value, lastResolvedPlayerId);

            if (!IsScoringVehicleCandidate(playerScoring))
            {
                if (DateTime.UtcNow - _lastPlayerMissingLogUtc > TimeSpan.FromSeconds(3))
                {
                    var expected = DecodeText(scoring.Value.ScoringInfo.PlayerName);
                    var listedInactive = IsExpectedPlayerListedInactive(scoring.Value, expected);
                    PresbaLogger.Warn("SharedMemory", $"Player vehicle unresolved. Expected='{expected}', listedInactive={listedInactive}, activeVehicles={scoring.Value.Vehicles.Count(IsScoringVehicleCandidate)}");
                    _lastPlayerMissingLogUtc = DateTime.UtcNow;
                }
                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
                continue;
            }

            lastResolvedPlayerId = playerScoring.ID;
            if (lastResolvedPlayerId != _lastLoggedPlayerId)
            {
                var resolvedName = DecodeText(playerScoring.DriverName);
                PresbaLogger.Info("SharedMemory", $"Resolved player mapping: ID={lastResolvedPlayerId}, Name='{resolvedName}'");
                _lastLoggedPlayerId = lastResolvedPlayerId;
            }

            if (!TryFindTelemetryVehicleById(telemetry.Value, playerScoring.ID, out var playerTelemetry))
            {
                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var currentLap = Math.Max(0, playerTelemetry.LapNumber);
            var electronics = SafeReadElectronics(memoryReader);

            if (ToBool(electronics.AntiLockBrakes))
            {
                absSamples++;
            }

            if (ToDouble(electronics.TractionControlCut) > 0)
            {
                tcCutSamples++;
            }

            slipSamples.Add(Math.Clamp(ToDouble(electronics.TractionControlSlip) / 100.0, 0, 1));

            if (currentLap > lastSeenLapNumber)
            {
                var completedLap = currentLap - 1;
                if (completedLap > 0 && completedLap > lastEmittedLapNumber)
                {
                    var snapshot = BuildLapSnapshot(playerScoring, playerTelemetry, electronics, completedLap, absSamples, tcCutSamples, slipSamples);
                    yield return snapshot;
                    lastEmittedLapNumber = completedLap;
                }

                absSamples = 0;
                tcCutSamples = 0;
                slipSamples.Clear();
                lastSeenLapNumber = currentLap;
            }

            await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private LapSnapshot BuildLapSnapshot(VehicleScoring playerScoring, VehicleTelemetry playerTelemetry, Electronics electronics, int completedLap, int absSamples, int tcCutSamples, List<double> slipSamples)
    {
        var lapTime = TimeSpan.FromSeconds(Math.Max(0, ToDouble(playerScoring.LastLapTime)));
        var rearBrakeBias = NormalizeRearBrakeBiasPercent(ToDouble(playerTelemetry.RearBrakeBias));
        var tcLevel = NormalizeLevel(ToDouble(electronics.TractionControl), 11);
        var absLevel = NormalizeLevel(ToDouble(electronics.AntiLockBrakes), 9);
        var engineMap = NormalizeLevel(ToDouble(electronics.EngineMap), 12);
        var tcSlipAngle = NormalizeLevel(ToDouble(electronics.TractionControlSlip), 11);
        var tcPowerCut = NormalizeLevel(ToDouble(electronics.TractionControlCut), 11);

        if (tcLevel == 0 && tcSlipAngle == 0 && tcPowerCut == 0)
        {
            // Shared memory occasionally reports zeroed electronics; keep last known valid setup.
            if (_lastKnownAdjustments is not null)
            {
                rearBrakeBias = _lastKnownAdjustments.BrakeBiasPercent;
                tcLevel = _lastKnownAdjustments.TractionControlLevel;
                absLevel = _lastKnownAdjustments.AbsLevel;
                engineMap = _lastKnownAdjustments.EngineMap;
                tcSlipAngle = NormalizeLevel(_lastKnownAdjustments.TractionControlSlipAngle, 11);
                tcPowerCut = NormalizeLevel(_lastKnownAdjustments.TractionControlPowerCut, 11);
            }
            else
            {
                tcLevel = 8;
                tcSlipAngle = 8;
                tcPowerCut = 8;
            }
        }
        else
        {
            _lastKnownAdjustments = new CarAdjustments(rearBrakeBias, tcLevel, absLevel, engineMap, tcSlipAngle, tcPowerCut);
        }

        var avgRearSlip = slipSamples.Count == 0 ? 0 : slipSamples.Average();

        return new LapSnapshot(
            completedLap,
            lapTime,
            absSamples,
            0,
            tcCutSamples,
            absSamples,
            tcCutSamples,
            avgRearSlip,
            new DriverFeedback(0, 0, avgRearSlip, "Derived from LMU shared-memory telemetry."),
                new CarAdjustments(rearBrakeBias, tcLevel, absLevel, engineMap, tcSlipAngle, tcPowerCut));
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

                var brakeBias = NormalizeRearBrakeBiasPercent(ReadLatestNumeric(connection, "Brake Bias Rear") ?? 55.0);
                var tcLevel = NormalizeLevel(ReadLatestNumeric(connection, "TCLevel") ?? 8, 11);
                var absLevel = NormalizeLevel(ReadLatestNumeric(connection, "ABSLevel") ?? 4, 9);
                var engineMap = NormalizeLevel(ReadLatestNumeric(connection, "FuelMixtureMap") ?? 3, 12);
                var tcSlip = NormalizeLevel(ReadLatestNumericAny(connection, "TCSlipAngle", "TCSlip", "TC2Level") ?? 8, 11);
                var tcCut = NormalizeLevel(ReadLatestNumericAny(connection, "TCCut", "TCPowerCut", "TC2Level") ?? 8, 11);

                adjustments = new CarAdjustments(brakeBias, tcLevel, absLevel, engineMap, tcSlip, tcCut);
                PresbaLogger.Info("SharedMemory", $"Read setup from DuckDB: {Path.GetFileName(duckDbFile)}");
                return true;
            }
            catch (Exception ex)
            {
                // Try older telemetry files when newest session file is still locked.
                if (DateTime.UtcNow - _lastDuckDbFailLogUtc > TimeSpan.FromSeconds(5))
                {
                    PresbaLogger.Warn("SharedMemory", $"DuckDB read failed for '{Path.GetFileName(duckDbFile)}': {ex.Message}");
                    _lastDuckDbFailLogUtc = DateTime.UtcNow;
                }
            }
        }

        return false;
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

    private static double? ReadLatestNumericAny(DuckDBConnection connection, params string[] tableNames)
    {
        foreach (var tableName in tableNames)
        {
            var value = ReadLatestNumeric(connection, tableName);
            if (value.HasValue)
            {
                return value.Value;
            }
        }

        return null;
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

    private static double NormalizeRearBrakeBiasPercent(double raw)
    {
        if (!double.IsFinite(raw) || raw < 0)
        {
            return 55.0;
        }

        if (raw <= 1.0)
        {
            raw *= 100.0;
        }

        // Keep setup values in the practical GT range for rear bias display/recommendations.
        return Math.Clamp(raw, 45.0, 60.0);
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

        // Guard against corrupt shared-memory values.
        if (raw > 1000)
        {
            return 0;
        }

        return (int)Math.Clamp(Math.Round(raw), 0, max);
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

    private static double ToDouble(object? value)
    {
        if (value is null)
        {
            return 0;
        }

        return Convert.ToDouble(value);
    }

    private static bool ToBool(object? value)
    {
        if (value is null)
        {
            return false;
        }

        return Convert.ToBoolean(value);
    }

    private static VehicleScoring ResolvePlayerVehicle(Scoring scoring, global::rF2SharedMemoryNet.RF2Data.Structs.Telemetry telemetry, int stickyPlayerId)
    {
        var vehicles = scoring.Vehicles.Where(IsScoringVehicleCandidate).ToArray();
        if (vehicles.Length == 0)
        {
            return default;
        }

        if (stickyPlayerId >= 0)
        {
            var sticky = vehicles.FirstOrDefault(vehicle => vehicle.ID == stickyPlayerId);
            if (IsScoringVehicleCandidate(sticky) && TelemetryActivityScore(sticky.ID, telemetry) > 0.02)
            {
                return sticky;
            }
        }

        var byControl = SelectMostActive(
            vehicles.Where(vehicle => (ControlEntity)vehicle.Control == ControlEntity.Player || vehicle.IsPlayer != 0),
            telemetry);

        if (IsScoringVehicleCandidate(byControl))
        {
            return byControl;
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
                return byExactName;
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
                return containsMatches[0];
            }

            if (containsMatches.Length > 1)
            {
                var byContains = SelectMostActive(containsMatches, telemetry);
                if (IsScoringVehicleCandidate(byContains))
                {
                    return byContains;
                }
            }
        }

        return default;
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

    private static bool TryFindTelemetryVehicleById(global::rF2SharedMemoryNet.RF2Data.Structs.Telemetry telemetry, int id, out VehicleTelemetry vehicle)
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

    private static double TelemetryActivityScore(int vehicleId, global::rF2SharedMemoryNet.RF2Data.Structs.Telemetry telemetry)
    {
        return telemetry.Vehicles
            .Where(vehicle => vehicle.ID == vehicleId)
            .Select(TelemetryActivityScore)
            .DefaultIfEmpty(0)
            .Max();
    }

    private static VehicleScoring SelectMostActive(IEnumerable<VehicleScoring> candidates, global::rF2SharedMemoryNet.RF2Data.Structs.Telemetry telemetry)
    {
        return candidates
            .OrderByDescending(candidate => TelemetryActivityScore(candidate.ID, telemetry))
            .ThenByDescending(candidate => candidate.ID > 0)
            .FirstOrDefault();
    }

    private static bool IsExpectedPlayerListedInactive(Scoring scoring, string expectedPlayer)
    {
        if (string.IsNullOrWhiteSpace(expectedPlayer))
        {
            return false;
        }

        var normalized = NormalizeName(expectedPlayer);
        return scoring.Vehicles.Any(vehicle =>
            vehicle.ID < 0
            && string.Equals(NormalizeName(DecodeText(vehicle.DriverName)), normalized, StringComparison.Ordinal));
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

    private static string NormalizeName(string input)
    {
        return new string(input
            .ToUpperInvariant()
            .Where(char.IsLetterOrDigit)
            .ToArray());
    }

    private static double VectorMagnitude(object vector)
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
}
