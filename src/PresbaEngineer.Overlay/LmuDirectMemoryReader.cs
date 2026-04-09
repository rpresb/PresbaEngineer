using System.IO.MemoryMappedFiles;

namespace PresbaEngineer.Overlay;

/// <summary>
/// Reads electronics (TC, ABS, MotorMap) directly from LMU's built-in shared memory.
/// The rF2SharedMemoryNet Electronics class returns garbage due to wrong struct offsets.
/// This class reads the correct uint8 fields from the "LMU_Data" memory-mapped file
/// using offsets derived from the official SharedMemoryInterface header (S397) and
/// pyLMUSharedMemory (MIT, TinyPedal developers).
/// Struct layout: _pack_ = 4, LMU API 1.3 spec.
/// </summary>
internal sealed class LmuDirectMemoryReader : IDisposable
{
    private const string MmapName = "LMU_Data";

    // Offset to LMUTelemetryData within LMUObjectOut:
    //   sizeof(LMUGeneric)      = 332
    //   sizeof(LMUPathData)     = 1300  (5 * MAX_PATH_LENGTH=260)
    //   sizeof(LMUScoringData)  = 126832
    //   Total = 128464
    private const int TelemetryOffset = 128464;

    // LMUTelemetryData header: activeVehicles(u8) + playerVehicleIdx(u8) + playerHasVehicle(bool) + 1 pad = 4
    private const int TelemHeaderSize = 4;

    // sizeof(LMUVehicleTelemetry) = 1888  (pack=4)
    private const int VehicleSize = 1888;

    // Field offsets within LMUVehicleTelemetry (for validation and data reading)
    private const int OffsetId = 0;            // c_int
    private const int OffsetGear = 352;        // c_int
    private const int OffsetEngineRpm = 356;   // c_double
    private const int OffsetBrakeBias = 664;   // c_double  (mRearBrakeBias)
    private const int OffsetTC = 750;          // c_uint8
    private const int OffsetTCMax = 751;       // c_uint8
    private const int OffsetTCSlip = 752;      // c_uint8
    private const int OffsetTCSlipMax = 753;   // c_uint8
    private const int OffsetTCCut = 754;       // c_uint8
    private const int OffsetTCCutMax = 755;    // c_uint8
    private const int OffsetABS = 756;         // c_uint8
    private const int OffsetABSMax = 757;      // c_uint8
    private const int OffsetMotorMap = 758;    // c_uint8
    private const int OffsetMotorMapMax = 759; // c_uint8

    private const int MaxVehicles = 104;

    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _accessor;

    public bool TryOpen()
    {
        if (_accessor is not null)
            return true;

        try
        {
            _mmf = MemoryMappedFile.OpenExisting(MmapName);
            _accessor = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return true;
        }
        catch
        {
            _mmf?.Dispose();
            _mmf = null;
            return false;
        }
    }

    public LmuElectronicsData? ReadPlayerElectronics()
    {
        if (_accessor is null)
            return null;

        try
        {
            byte playerIdx = _accessor.ReadByte(TelemetryOffset + 1);
            bool hasVehicle = _accessor.ReadBoolean(TelemetryOffset + 2);

            if (!hasVehicle || playerIdx >= MaxVehicles)
                return null;

            long vBase = TelemetryOffset + TelemHeaderSize + ((long)playerIdx * VehicleSize);

            return new LmuElectronicsData(
                VehicleId: _accessor.ReadInt32(vBase + OffsetId),
                Gear: _accessor.ReadInt32(vBase + OffsetGear),
                EngineRpm: _accessor.ReadDouble(vBase + OffsetEngineRpm),
                RearBrakeBias: _accessor.ReadDouble(vBase + OffsetBrakeBias),
                TC: _accessor.ReadByte(vBase + OffsetTC),
                TCMax: _accessor.ReadByte(vBase + OffsetTCMax),
                TCSlip: _accessor.ReadByte(vBase + OffsetTCSlip),
                TCSlipMax: _accessor.ReadByte(vBase + OffsetTCSlipMax),
                TCCut: _accessor.ReadByte(vBase + OffsetTCCut),
                TCCutMax: _accessor.ReadByte(vBase + OffsetTCCutMax),
                ABS: _accessor.ReadByte(vBase + OffsetABS),
                ABSMax: _accessor.ReadByte(vBase + OffsetABSMax),
                MotorMap: _accessor.ReadByte(vBase + OffsetMotorMap),
                MotorMapMax: _accessor.ReadByte(vBase + OffsetMotorMapMax));
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        _accessor?.Dispose();
        _mmf?.Dispose();
        _accessor = null;
        _mmf = null;
    }
}

internal sealed record LmuElectronicsData(
    int VehicleId,
    int Gear,
    double EngineRpm,
    double RearBrakeBias,
    byte TC, byte TCMax,
    byte TCSlip, byte TCSlipMax,
    byte TCCut, byte TCCutMax,
    byte ABS, byte ABSMax,
    byte MotorMap, byte MotorMapMax);
