using p5rpc.lib.interfaces;
using Reloaded.Memory.SigScan.ReloadedII.Interfaces;
using Reloaded.Mod.Interfaces;
using SharedScans.Interfaces;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace p5rpc.rpc;

public enum P5RTimeOfDay
{
    Unknown = -1,
    EarlyMorning = 0,
    Morning = 1,
    Lunchtime = 2,
    Afternoon = 3,
    AfterSchool = 4,
    Evening = 5,
    LateNight = 6
}

public enum P5RWeather
{
    Unknown = -1,
    Clear = 0,
    Rain = 1,
    Cloudy = 2,
    Snow = 3,
    RainySeason = 4,
    TyphoonWarning = 5,
    PollenWarning = 6,
    HeatWave = 7,
    TorrentialRain = 8,
    FluSeason = 9
}

// P5R Steam runtime sequence IDs (shifted by +1 relative to p5rpc.lib's enum: 4=Field, 5=Battle, 7=Event, 14=DungeonResult).
public enum P5RSequenceType
{
    None = -1,
    Title = 0,
    TitleRapid = 1,
    Load = 2,
    Boot = 3,
    Field = 4,
    Battle = 5,
    FieldViewer = 6,
    Event = 7,
    EventViewer = 8,
    Movie = 9,
    MovieViewer = 10,
    InitRead = 11,
    Calendar = 12,
    CalendarReset = 13,
    DungeonResult = 14
}

public enum P5RActivityKind
{
    Unknown,
    MainMenu,
    Loading,
    Overworld,
    VelvetRoom,
    SafeRoom,
    Palace,
    Mementos,
    Battle,
    Event
}

public sealed record P5RGameState
{
    public bool IsReady { get; init; }
    public bool IsLoading { get; init; }
    public P5RSequenceType Sequence { get; init; } = P5RSequenceType.None;
    public P5RActivityKind Activity { get; init; } = P5RActivityKind.MainMenu;
    public int Month { get; init; }
    public int Day { get; init; }
    public DateOnly? Date { get; init; }
    public DayOfWeek? DayOfWeek { get; init; }
    public P5RTimeOfDay TimeOfDay { get; init; } = P5RTimeOfDay.Unknown;
    public bool IsThirdSemester { get; init; }
    public P5RWeather Weather { get; init; } = P5RWeather.Unknown;
    public short FieldMajor { get; init; }
    public short FieldMinor { get; init; }
    public string LocationName { get; init; } = "Title Screen";
    public string PalaceName { get; init; } = string.Empty;
    public string FloorName { get; init; } = string.Empty;
    public int MementosFloor { get; init; }
    public bool IsVelvetRoom { get; init; }
    public bool IsSafeRoom { get; init; }
    public bool IsInPalace { get; init; }
    public bool IsInMementos { get; init; }
    public bool IsInBattle { get; init; }
    public bool IsStoryBoss { get; init; }
    public int EventMajor { get; init; }
    public int EventMinor { get; init; }
    public bool IsSpoilerArea { get; init; }
    public string LargeImageKey { get; init; } = "p5r_logo";
    public int PlayerLevel { get; init; }
    public int Yen { get; init; }

    public static P5RGameState MainMenuDefault { get; } = new()
    {
        IsReady = false,
        Sequence = P5RSequenceType.Title,
        Activity = P5RActivityKind.MainMenu,
        LocationName = "Title Screen",
        LargeImageKey = "p5r_logo"
    };
}

/// <summary>
/// Reads live Persona 5 Royal state via p5rpc.lib (Sequencer + FlowCaller), with a SharedScans/SigScan
/// fallback using Win32 ReadProcessMemory so invalid pointers cannot cause an uncatchable AccessViolationException.
/// </summary>
public sealed class P5RStateReader : IDisposable
{
    /// <summary>
    /// Fallback P5R Steam (x64) signatures and struct offsets used only when p5rpc.lib is unavailable.
    /// Null patterns are skipped safely until filled in with verified AOBs for your P5R.exe build.
    /// </summary>
    public static class Signatures
    {
        // Verified P5R Steam sequence manager pointer (mov rax, [rip + disp32] -> SequenceStruct**).
        public const string SequenceStructScanId = "P5R_SequenceStruct";
        public const string SequenceStructPattern = "48 8B 05 ?? ?? ?? ?? 66 44 89 4C 24 ??";
        public const int SequenceRipDispOffset = 3;
        public const int SequenceInstructionLength = 7;

        public const int SequenceStructToInfoPtrOffset = 0x48;
        public const int SequenceInfoCurrentOffset = 0x04;
        public const int SequenceInfoLastOffset = 0x08;
        public const int SequenceInfoEventPtrOffset = 0x18; // EventInfo* { int Major; int Minor; }

        // shortcut: raw memory patterns below are fallback placeholders; primary reads use p5rpc.lib FlowCaller.
        public const string CalendarStateScanId = "P5R_CalendarState";
        public const string? CalendarStatePattern = null;
        public const int CalendarRipDispOffset = 3;
        public const int CalendarInstructionLength = 7;
        public const int CalendarMonthOffset = 0x00;
        public const int CalendarDayOffset = 0x02;
        public const int CalendarTimeOfDayOffset = 0x04;
        public const int CalendarWeatherOffset = 0x06;

        public const string FieldStateScanId = "P5R_FieldState";
        public const string? FieldStatePattern = null;
        public const int FieldRipDispOffset = 3;
        public const int FieldInstructionLength = 7;
        public const int FieldMajorOffset = 0x00;
        public const int FieldMinorOffset = 0x02;
        public const int FieldSafeRoomFlagOffset = 0x08;
        public const int MementosFloorOffset = 0x0C;

        public const string PlayerDataScanId = "P5R_PlayerData";
        public const string? PlayerDataPattern = null;
        public const int PlayerRipDispOffset = 3;
        public const int PlayerInstructionLength = 7;
        public const int PlayerLevelOffset = 0x00;
        public const int PlayerYenOffset = 0x04;

        public const string BattleStateScanId = "P5R_BattleState";
        public const string? BattleStatePattern = null;
        public const int BattleRipDispOffset = 3;
        public const int BattleInstructionLength = 7;
        public const int BattleEncounterIdOffset = 0x00;
        public const int BattleBossFlagOffset = 0x04;
    }

    private readonly IP5RLib? _p5rLib;
    private readonly ILogger _logger;
    private readonly Func<bool> _isDebugEnabled;
    private readonly Func<bool> _shouldReadLevel;
    private readonly Func<bool> _shouldReadYen;
    private readonly nint _baseAddress;
    private readonly nint _processHandle;

    private nint _sequenceStructPtrAddr;
    private nint _calendarStateAddr;
    private nint _fieldStateAddr;
    private nint _playerDataAddr;
    private nint _battleStateAddr;

    private P5RGameState _lastStableState = P5RGameState.MainMenuDefault;
    private LastFieldContext _lastFieldContext = LastFieldContext.None;
    private bool _hasEnteredGame;
    private bool _disposed;

    internal enum LastFieldContext
    {
        None,
        Overworld,
        Leblanc,
        Palace,
        Mementos,
        VelvetRoom
    }

    public P5RStateReader(
        IP5RLib? p5rLib,
        IStartupScanner? startupScanner,
        ISharedScans? sharedScans,
        ILogger logger,
        Func<bool> isDebugEnabled,
        Func<bool>? shouldReadLevel = null,
        Func<bool>? shouldReadYen = null)
    {
        _p5rLib = p5rLib;
        _logger = logger;
        _isDebugEnabled = isDebugEnabled;
        _shouldReadLevel = shouldReadLevel ?? (() => true);
        _shouldReadYen = shouldReadYen ?? (() => false);

        using var process = Process.GetCurrentProcess();
        _baseAddress = process.MainModule?.BaseAddress ?? 0;
        _processHandle = GetCurrentProcess();

        if (_baseAddress == 0)
        {
            _logger.WriteLine("[p5rpc.rpc] Unable to resolve P5R.exe base address; memory reader disabled.", Color.Red);
            return;
        }

        if (_p5rLib != null)
        {
            LogDebug("Using p5rpc.lib (Sequencer + FlowCaller) for P5R state reading.");
            return;
        }

        _logger.WriteLine("[p5rpc.rpc] p5rpc.lib not loaded; falling back to SharedScans/SigScan.", Color.Orange);

        RegisterGlobalPointerScan(
            startupScanner, sharedScans,
            Signatures.SequenceStructScanId, Signatures.SequenceStructPattern,
            Signatures.SequenceRipDispOffset, Signatures.SequenceInstructionLength,
            addr => _sequenceStructPtrAddr = addr);

        RegisterGlobalPointerScan(
            startupScanner, sharedScans,
            Signatures.CalendarStateScanId, Signatures.CalendarStatePattern,
            Signatures.CalendarRipDispOffset, Signatures.CalendarInstructionLength,
            addr => _calendarStateAddr = addr);

        RegisterGlobalPointerScan(
            startupScanner, sharedScans,
            Signatures.FieldStateScanId, Signatures.FieldStatePattern,
            Signatures.FieldRipDispOffset, Signatures.FieldInstructionLength,
            addr => _fieldStateAddr = addr);

        RegisterGlobalPointerScan(
            startupScanner, sharedScans,
            Signatures.PlayerDataScanId, Signatures.PlayerDataPattern,
            Signatures.PlayerRipDispOffset, Signatures.PlayerInstructionLength,
            addr => _playerDataAddr = addr);

        RegisterGlobalPointerScan(
            startupScanner, sharedScans,
            Signatures.BattleStateScanId, Signatures.BattleStatePattern,
            Signatures.BattleRipDispOffset, Signatures.BattleInstructionLength,
            addr => _battleStateAddr = addr);
    }

    private void RegisterGlobalPointerScan(
        IStartupScanner? startupScanner,
        ISharedScans? sharedScans,
        string scanId,
        string? pattern,
        int ripDispOffset,
        int instructionLength,
        Action<nint> onResolved)
    {
        void HandleMatch(nint matchAddress)
        {
            if (matchAddress == 0)
                return;

            if (TryResolveRipRelative(matchAddress, ripDispOffset, instructionLength, out var globalAddr))
            {
                onResolved(globalAddr);
                LogDebug($"Resolved {scanId} -> 0x{globalAddr:X}");
            }
            else
            {
                _logger.WriteLine($"[p5rpc.rpc] Failed to resolve RIP-relative target for {scanId} at 0x{matchAddress:X}.", Color.Orange);
            }
        }

        // Register a SharedScans listener even for null patterns so peer mods can broadcast resolved addresses.
        if (sharedScans != null)
        {
            sharedScans.CreateListener(scanId, HandleMatch);
            if (!string.IsNullOrWhiteSpace(pattern))
            {
                sharedScans.AddScan(scanId, pattern);
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(pattern))
        {
            LogDebug($"Scan '{scanId}' is a placeholder (not yet configured) and was skipped safely.");
            return;
        }

        if (startupScanner == null)
        {
            _logger.WriteLine($"[p5rpc.rpc] Neither SharedScans nor IStartupScanner is available for {scanId}.", Color.Orange);
            return;
        }

        startupScanner.AddMainModuleScan(pattern, result =>
        {
            if (!result.Found)
            {
                _logger.WriteLine($"[p5rpc.rpc] Signature not found for {scanId}. Falling back gracefully.", Color.Orange);
                return;
            }

            HandleMatch(_baseAddress + result.Offset);
        });
    }

    public P5RGameState ReadState()
    {
        if (_disposed || _baseAddress == 0)
            return P5RGameState.MainMenuDefault;

        try
        {
            var (rawSeq, sequence, eventMajor, eventMinor) = ReadSequenceState();

            // Explicit title/boot sequences reset back to the Title Screen.
            if (sequence is P5RSequenceType.Title or P5RSequenceType.TitleRapid or P5RSequenceType.Boot)
            {
                _hasEnteredGame = false;
                _lastFieldContext = LastFieldContext.None;
                _lastStableState = P5RGameState.MainMenuDefault with { Sequence = sequence };
                return _lastStableState;
            }

            // Unmapped/transient sequence IDs must not flash Title Screen mid-game.
            if (sequence == P5RSequenceType.None)
            {
                LogDebug($"Transient/unmapped sequence rawSeq={rawSeq}; preserving last state.");
                return _hasEnteredGame
                    ? _lastStableState with { IsLoading = true }
                    : P5RGameState.MainMenuDefault;
            }

            // Never invoke native FlowCaller functions during load, init, calendar, or dungeon-result transitions
            // because save/field globals may be uninitialized and can crash P5R.exe.
            if (sequence is P5RSequenceType.Load or P5RSequenceType.InitRead or P5RSequenceType.Calendar or P5RSequenceType.CalendarReset or P5RSequenceType.DungeonResult)
            {
                if (!_hasEnteredGame)
                    return P5RGameState.MainMenuDefault with { Sequence = sequence, IsLoading = true };

                return _lastStableState with
                {
                    Sequence = sequence,
                    Activity = P5RActivityKind.Loading,
                    IsLoading = true,
                    IsInBattle = false,
                    LocationName = ResolveTransitionLabel(sequence, _lastFieldContext)
                };
            }

            if (sequence is P5RSequenceType.Movie or P5RSequenceType.MovieViewer)
            {
                return _hasEnteredGame
                    ? _lastStableState with { Sequence = sequence, Activity = P5RActivityKind.Event, IsInBattle = false, LocationName = "Watching an Anime Cutscene" }
                    : P5RGameState.MainMenuDefault with { Sequence = sequence };
            }

            bool canCallFlow = _p5rLib == null || _p5rLib.FlowCaller.Ready();
            bool canReadPlayerStats = canCallFlow && sequence is P5RSequenceType.Field or P5RSequenceType.Battle;

            var (month, day, date, dayOfWeek, timeOfDay, weather, isThirdSemester) = canCallFlow
                ? ReadCalendarAndWeather()
                : (0, 0, (DateOnly?)null, (DayOfWeek?)null, P5RTimeOfDay.Unknown, P5RWeather.Unknown, false);

            var (fieldMajor, fieldMinor, isSafeRoomFlag, mementosFloor) = canCallFlow
                ? ReadFieldState()
                : ((short)0, (short)0, false, 0);

            var (level, yen) = canReadPlayerStats
                ? ReadPlayerData()
                : (_lastStableState.PlayerLevel, _lastStableState.Yen);

            var isStoryBoss = ReadIsStoryBoss(sequence);

            LogDebug($"Raw state -> seq={rawSeq}({sequence}), field={fieldMajor}_{fieldMinor}, date={month}/{day}, time={timeOfDay}, weather={weather}, lv={level}, yen={yen}, safe={isSafeRoomFlag}, floor={mementosFloor}");

            // P5R sets field = -1_-1 BOTH on the Title Screen and during Events/cutscenes/day transitions.
            // Only treat -1_-1 as Title Screen when no save is loaded (before entering gameplay and month == 0).
            if (_p5rLib != null && fieldMajor < 0 && fieldMinor < 0)
            {
                if (!_hasEnteredGame && month == 0)
                {
                    _lastStableState = P5RGameState.MainMenuDefault with { Sequence = sequence };
                    return _lastStableState;
                }

                var effectiveTime = timeOfDay != P5RTimeOfDay.Unknown ? timeOfDay : _lastStableState.TimeOfDay;
                var effectiveDow = dayOfWeek ?? _lastStableState.DayOfWeek;
                var eventLabel = ResolveEventLabel(effectiveTime, effectiveDow, _lastFieldContext);

                var eventState = new P5RGameState
                {
                    IsReady = true,
                    IsLoading = false,
                    Sequence = sequence,
                    Activity = P5RActivityKind.Event,
                    Month = month > 0 ? month : _lastStableState.Month,
                    Day = day > 0 ? day : _lastStableState.Day,
                    Date = date ?? _lastStableState.Date,
                    DayOfWeek = effectiveDow,
                    TimeOfDay = effectiveTime,
                    IsThirdSemester = month > 0 ? isThirdSemester : _lastStableState.IsThirdSemester,
                    Weather = weather != P5RWeather.Unknown ? weather : _lastStableState.Weather,
                    FieldMajor = fieldMajor,
                    FieldMinor = fieldMinor,
                    LocationName = eventLabel,
                    EventMajor = eventMajor,
                    EventMinor = eventMinor,
                    IsSpoilerArea = month > 0 ? isThirdSemester : _lastStableState.IsThirdSemester,
                    LargeImageKey = "p5r_logo",
                    PlayerLevel = level,
                    Yen = yen
                };
                _lastStableState = eventState;
                return eventState;
            }

            if (fieldMajor > 0 || month > 0)
                _hasEnteredGame = true;

            var fieldInfo = ResolveFieldInfo(
                fieldMajor, fieldMinor, sequence, isSafeRoomFlag, mementosFloor, isStoryBoss, isThirdSemester, _lastFieldContext, timeOfDay, dayOfWeek);

            if (fieldMajor > 0)
            {
                _lastFieldContext = fieldInfo.Activity == P5RActivityKind.VelvetRoom
                    ? LastFieldContext.VelvetRoom
                    : fieldInfo.IsInPalace
                        ? LastFieldContext.Palace
                        : fieldInfo.IsInMementos
                            ? LastFieldContext.Mementos
                            : (fieldMajor == 3 && fieldMinor is 2 or 3 or 102)
                                ? LastFieldContext.Leblanc
                                : LastFieldContext.Overworld;
            }

            var snapshot = new P5RGameState
            {
                IsReady = _p5rLib != null || _sequenceStructPtrAddr != 0 || _fieldStateAddr != 0 || _calendarStateAddr != 0,
                IsLoading = false,
                Sequence = sequence,
                Activity = fieldInfo.Activity,
                Month = month,
                Day = day,
                Date = date,
                DayOfWeek = dayOfWeek,
                TimeOfDay = timeOfDay,
                IsThirdSemester = isThirdSemester,
                Weather = weather,
                FieldMajor = fieldMajor,
                FieldMinor = fieldMinor,
                LocationName = fieldInfo.LocationName,
                PalaceName = fieldInfo.PalaceName,
                FloorName = fieldInfo.FloorName,
                MementosFloor = mementosFloor,
                IsVelvetRoom = fieldInfo.Activity == P5RActivityKind.VelvetRoom,
                IsSafeRoom = fieldInfo.Activity == P5RActivityKind.SafeRoom,
                IsInPalace = fieldInfo.IsInPalace,
                IsInMementos = fieldInfo.IsInMementos,
                IsInBattle = sequence == P5RSequenceType.Battle,
                IsStoryBoss = isStoryBoss,
                EventMajor = eventMajor,
                EventMinor = eventMinor,
                IsSpoilerArea = fieldInfo.IsSpoiler,
                LargeImageKey = fieldInfo.LargeImageKey,
                PlayerLevel = level,
                Yen = yen
            };

            _lastStableState = snapshot;
            return snapshot;
        }
        catch (Exception ex)
        {
            LogDebug($"Recoverable error reading P5R state: {ex.Message}");
            return _lastStableState;
        }
    }

    private (int RawSeq, P5RSequenceType Sequence, int EventMajor, int EventMinor) ReadSequenceState()
    {
        if (_p5rLib != null)
        {
            if (!_p5rLib.FlowCaller.Ready())
                return (-1, P5RSequenceType.None, 0, 0);

            var seqInfo = _p5rLib.Sequencer.GetSequenceInfo();
            int rawSeqLib = (int)seqInfo.CurrentSequence;
            var seqLib = Enum.IsDefined(typeof(P5RSequenceType), rawSeqLib)
                ? (P5RSequenceType)rawSeqLib
                : P5RSequenceType.None;
            return (rawSeqLib, seqLib, seqInfo.EventInfo?.Major ?? 0, seqInfo.EventInfo?.Minor ?? 0);
        }

        if (_sequenceStructPtrAddr == 0)
            return (-1, P5RSequenceType.None, 0, 0);

        if (!TryRead<nint>(_sequenceStructPtrAddr, out var seqStructPtr) || !IsValidPointer(seqStructPtr))
            return (-1, P5RSequenceType.None, 0, 0);

        if (!TryRead<nint>(seqStructPtr + Signatures.SequenceStructToInfoPtrOffset, out var seqInfoPtr) ||
            !IsValidPointer(seqInfoPtr))
            return (-1, P5RSequenceType.None, 0, 0);

        if (!TryRead<int>(seqInfoPtr + Signatures.SequenceInfoCurrentOffset, out var rawSeq))
            return (-1, P5RSequenceType.None, 0, 0);

        var sequence = Enum.IsDefined(typeof(P5RSequenceType), rawSeq)
            ? (P5RSequenceType)rawSeq
            : P5RSequenceType.None;

        int eventMajor = 0;
        int eventMinor = 0;
        if (sequence is P5RSequenceType.Event or P5RSequenceType.EventViewer &&
            TryRead<nint>(seqInfoPtr + Signatures.SequenceInfoEventPtrOffset, out var eventPtr) &&
            IsValidPointer(eventPtr))
        {
            TryRead<int>(eventPtr, out eventMajor);
            TryRead<int>(eventPtr + sizeof(int), out eventMinor);
        }

        return (rawSeq, sequence, eventMajor, eventMinor);
    }

    private (int Month, int Day, DateOnly? Date, DayOfWeek? DayOfWeek, P5RTimeOfDay TimeOfDay, P5RWeather Weather, bool IsThirdSemester)
        ReadCalendarAndWeather()
    {
        short rawMonth = 0, rawDay = 0, rawTime = -1, rawWeather = -1;

        if (_p5rLib != null)
        {
            rawMonth = (short)SafeFlowCall(() => _p5rLib.FlowCaller.GET_MONTH(), 0);
            rawDay = (short)SafeFlowCall(() => _p5rLib.FlowCaller.GET_DAY(), 0);
            rawTime = (short)SafeFlowCall(() => _p5rLib.FlowCaller.GET_TIME(), -1);
            rawWeather = (short)SafeFlowCall(() => _p5rLib.FlowCaller.GET_WEATHER(), -1);
        }
        else if (_calendarStateAddr != 0)
        {
            TryRead<short>(_calendarStateAddr + Signatures.CalendarMonthOffset, out rawMonth);
            TryRead<short>(_calendarStateAddr + Signatures.CalendarDayOffset, out rawDay);
            TryRead<short>(_calendarStateAddr + Signatures.CalendarTimeOfDayOffset, out rawTime);
            TryRead<short>(_calendarStateAddr + Signatures.CalendarWeatherOffset, out rawWeather);
        }
        else
        {
            return (0, 0, null, null, P5RTimeOfDay.Unknown, P5RWeather.Unknown, false);
        }

        int month = rawMonth is >= 1 and <= 12 ? rawMonth : 0;
        int day = rawDay is >= 1 and <= 31 ? rawDay : 0;
        DateOnly? date = null;
        DayOfWeek? dow = null;
        bool isThirdSemester = false;

        if (month > 0 && day > 0)
        {
            // P5R's calendar spans April 2016 through March 2017; Jan-Mar is 3rd Semester.
            int year = month >= 4 ? 2016 : 2017;
            if (day <= DateTime.DaysInMonth(year, month))
            {
                date = new DateOnly(year, month, day);
                dow = date.Value.DayOfWeek;
                isThirdSemester = month is >= 1 and <= 3;
            }
        }

        var timeOfDay = Enum.IsDefined(typeof(P5RTimeOfDay), (int)rawTime)
            ? (P5RTimeOfDay)rawTime
            : P5RTimeOfDay.Unknown;

        var weather = Enum.IsDefined(typeof(P5RWeather), (int)rawWeather)
            ? (P5RWeather)rawWeather
            : P5RWeather.Unknown;

        return (month, day, date, dow, timeOfDay, weather, isThirdSemester);
    }

    private (short FieldMajor, short FieldMinor, bool IsSafeRoom, int MementosFloor) ReadFieldState()
    {
        short major = 0, minor = 0;
        byte safeRoomFlag = 0;
        int floor = 0;

        if (_p5rLib != null)
        {
            major = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_MAJOR(), -1);
            minor = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_MINOR(), -1);
            // Only query dungeon-specific Flowscript helpers when inside a Palace or Mementos block.
            if (major >= 150)
            {
                safeRoomFlag = (byte)(SafeFlowCall(() => _p5rLib.FlowCaller.FLD_CHECK_SAFE_ROOM(), 0) != 0 ? 1 : 0);
                if (major is >= 190 and <= 199)
                    floor = SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_DNG_LEVEL(), 0);
            }
            return (major, minor, safeRoomFlag != 0, floor is >= 1 and <= 30 ? floor : 0);
        }
        else if (_fieldStateAddr != 0)
        {
            TryRead<short>(_fieldStateAddr + Signatures.FieldMajorOffset, out major);
            TryRead<short>(_fieldStateAddr + Signatures.FieldMinorOffset, out minor);
            TryRead<byte>(_fieldStateAddr + Signatures.FieldSafeRoomFlagOffset, out safeRoomFlag);
            TryRead<int>(_fieldStateAddr + Signatures.MementosFloorOffset, out floor);
        }
        else
        {
            return (0, 0, false, 0);
        }

        if (major < 0 || minor < 0)
            return (0, 0, false, 0);

        return (major, minor, safeRoomFlag != 0, floor is >= 1 and <= 30 ? floor : 0);
    }

    private (int Level, int Yen) ReadPlayerData()
    {
        int rawLevel = 0, rawYen = 0;

        if (_p5rLib != null)
        {
            // Party member ID 1 is Joker; ADD_PC_MONEY(0) reads Yen without mutating it.
            // Gate both calls by config to minimize FlowCaller queue traffic on p5rpc.lib's MainLoop.
            if (_shouldReadLevel())
                rawLevel = SafeFlowCall(() => _p5rLib.FlowCaller.GET_PC_LEVEL(1), 0);
            if (_shouldReadYen())
                rawYen = SafeFlowCall(() => _p5rLib.FlowCaller.ADD_PC_MONEY(0), 0);
        }
        else if (_playerDataAddr != 0)
        {
            TryRead<short>(_playerDataAddr + Signatures.PlayerLevelOffset, out var lvlShort);
            TryRead<int>(_playerDataAddr + Signatures.PlayerYenOffset, out rawYen);
            rawLevel = lvlShort;
        }
        else
        {
            return (0, 0);
        }

        int level = rawLevel is >= 1 and <= 99 ? rawLevel : 0;
        int yen = rawYen is >= 0 and <= 9_999_999 ? rawYen : 0;
        return (level, yen);
    }

    private T SafeFlowCall<T>(Func<T> call, T fallback)
    {
        try
        {
            return call();
        }
        catch (Exception ex)
        {
            LogDebug($"FlowCaller call failed safely: {ex.Message}");
            return fallback;
        }
    }

    private bool ReadIsStoryBoss(P5RSequenceType sequence)
    {
        if (sequence != P5RSequenceType.Battle || _battleStateAddr == 0)
            return false;

        return TryRead<byte>(_battleStateAddr + Signatures.BattleBossFlagOffset, out var bossFlag) && bossFlag != 0;
    }

    internal readonly record struct ResolvedFieldInfo(
        P5RActivityKind Activity,
        string LocationName,
        string PalaceName,
        string FloorName,
        bool IsInPalace,
        bool IsInMementos,
        bool IsSpoiler,
        string LargeImageKey);

    internal static string ResolveTransitionLabel(P5RSequenceType sequence, LastFieldContext lastContext) => sequence switch
    {
        P5RSequenceType.DungeonResult => "Reviewing Infiltration Log",
        P5RSequenceType.Calendar or P5RSequenceType.CalendarReset => "Turning the Calendar",
        P5RSequenceType.Load or P5RSequenceType.InitRead => lastContext switch
        {
            LastFieldContext.Overworld or LastFieldContext.Leblanc => "Riding the Subway",
            LastFieldContext.Palace or LastFieldContext.Mementos => "Navigating the Metaverse",
            _ => "Take Your Time..."
        },
        _ => "Take Your Time..."
    };

    internal static string ResolveEventLabel(P5RTimeOfDay timeOfDay, DayOfWeek? dayOfWeek, LastFieldContext lastContext)
    {
        if (lastContext is LastFieldContext.Palace or LastFieldContext.Mementos)
            return "Leaving the Metaverse";

        if (lastContext == LastFieldContext.VelvetRoom)
            return "Consulting the Velvet Room";

        return timeOfDay switch
        {
            P5RTimeOfDay.EarlyMorning => "Commuting on the Train",
            P5RTimeOfDay.Morning => dayOfWeek == DayOfWeek.Sunday ? "Morning Conversation" : "Attending Class",
            P5RTimeOfDay.Lunchtime => "On Lunch Break",
            P5RTimeOfDay.LateNight => "Late-Night Group Chat",
            _ => lastContext == LastFieldContext.Leblanc ? "Catching Up at Leblanc" : "In a Story Scene"
        };
    }

    /// <summary>
    /// Maps P5R f{Major}_{Minor} field IDs to human-readable locations, Palace/Mementos info, and spoiler flags.
    /// </summary>
    internal static ResolvedFieldInfo ResolveFieldInfo(
        short major,
        short minor,
        P5RSequenceType sequence,
        bool isSafeRoomFlag,
        int mementosFloor,
        bool isStoryBoss,
        bool isThirdSemester,
        LastFieldContext lastContext = LastFieldContext.None,
        P5RTimeOfDay timeOfDay = P5RTimeOfDay.Unknown,
        DayOfWeek? dayOfWeek = null)
    {
        // Velvet Room: f010_003 (standard) and f010_130 (endgame).
        if (major == 10 && minor is 3 or 130)
        {
            bool endgameVelvet = minor == 130;
            return new ResolvedFieldInfo(
                P5RActivityKind.VelvetRoom,
                "Velvet Room",
                string.Empty,
                string.Empty,
                IsInPalace: false,
                IsInMementos: false,
                IsSpoiler: endgameVelvet || isThirdSemester,
                LargeImageKey: "velvet_room");
        }

        // Palace dungeons: f151-f162 major blocks; Palace Safe Rooms use minor IDs 51-59.
        if (TryGetPalaceInfo(major, out var palaceName, out var palaceImageKey, out var palaceIsSpoiler))
        {
            bool isSafeRoom = isSafeRoomFlag || minor is >= 51 and <= 59;
            var activity = sequence == P5RSequenceType.Battle
                ? P5RActivityKind.Battle
                : isSafeRoom ? P5RActivityKind.SafeRoom : P5RActivityKind.Palace;

            string floorName = isSafeRoom ? "Safe Room" : (minor > 0 ? $"Area {minor}" : "Entrance");
            return new ResolvedFieldInfo(
                activity,
                isSafeRoom ? $"{palaceName} (Safe Room)" : palaceName,
                palaceName,
                floorName,
                IsInPalace: true,
                IsInMementos: false,
                IsSpoiler: palaceIsSpoiler || isThirdSemester || isStoryBoss,
                LargeImageKey: sequence == P5RSequenceType.Battle ? "battle" : palaceImageKey);
        }

        // Mementos paths: f190-f199 major blocks (f199 Path of Da'at is 3rd Semester).
        if (major is >= 190 and <= 199)
        {
            var (pathName, pathIsSpoiler) = GetMementosPath(major);
            var activity = sequence == P5RSequenceType.Battle
                ? P5RActivityKind.Battle
                : isSafeRoomFlag ? P5RActivityKind.SafeRoom : P5RActivityKind.Mementos;

            string floorName = mementosFloor > 0
                ? $"Area {mementosFloor}"
                : (isSafeRoomFlag ? "Rest Area" : "Exploring");

            string locationName = string.Equals(pathName, "Mementos", StringComparison.OrdinalIgnoreCase)
                ? "Mementos"
                : $"Mementos: {pathName}";

            return new ResolvedFieldInfo(
                activity,
                locationName,
                pathName,
                floorName,
                IsInPalace: false,
                IsInMementos: true,
                IsSpoiler: pathIsSpoiler || isThirdSemester || isStoryBoss,
                LargeImageKey: sequence == P5RSequenceType.Battle ? "battle" : "mementos");
        }

        if (sequence == P5RSequenceType.Battle)
        {
            return new ResolvedFieldInfo(
                P5RActivityKind.Battle,
                isStoryBoss ? "Boss Battle" : "Metaverse Battle",
                string.Empty,
                string.Empty,
                IsInPalace: false,
                IsInMementos: false,
                IsSpoiler: isStoryBoss || isThirdSemester,
                LargeImageKey: "battle");
        }

        if (sequence is P5RSequenceType.Event or P5RSequenceType.EventViewer or P5RSequenceType.Movie)
        {
            return new ResolvedFieldInfo(
                P5RActivityKind.Event,
                sequence == P5RSequenceType.Movie
                    ? "Watching an Anime Cutscene"
                    : ResolveEventLabel(timeOfDay, dayOfWeek, lastContext),
                string.Empty,
                string.Empty,
                IsInPalace: false,
                IsInMementos: false,
                IsSpoiler: isThirdSemester,
                LargeImageKey: "p5r_logo");
        }

        var (overworldName, overworldKey) = GetOverworldLocation(major, minor);
        return new ResolvedFieldInfo(
            P5RActivityKind.Overworld,
            overworldName,
            string.Empty,
            string.Empty,
            IsInPalace: false,
            IsInMementos: false,
            IsSpoiler: isThirdSemester,
            LargeImageKey: overworldKey);
    }

    // Verified against P5R dataR.cpk/Field (Amicitia):
    // 151-152 Kamoshida, 153 Madarame, 154 Kaneshiro, 155 Futaba, 156 Okumura,
    // 157 Niijima, 158-159 Shido, 160 Qliphoth World, 161 Depths of Mementos, 162 Maruki.
    private static bool TryGetPalaceInfo(short major, out string name, out string imageKey, out bool isSpoiler)
    {
        switch (major)
        {
            case 151:
            case 152:
                name = "Kamoshida's Castle";
                imageKey = "palace_kamoshida";
                isSpoiler = false;
                return true;
            case 153:
                name = "Madarame's Museum";
                imageKey = "palace_madarame";
                isSpoiler = false;
                return true;
            case 154:
                name = "Kaneshiro's Bank";
                imageKey = "palace_kaneshiro";
                isSpoiler = false;
                return true;
            case 155:
                name = "Futaba's Pyramid";
                imageKey = "palace_futaba";
                isSpoiler = false;
                return true;
            case 156:
                name = "Okumura's Spaceport";
                imageKey = "palace_okumura";
                isSpoiler = false;
                return true;
            case 157:
                name = "Niijima's Casino";
                imageKey = "palace_niijima";
                isSpoiler = true;
                return true;
            case 158:
            case 159:
                name = "Shido's Cruiser";
                imageKey = "palace_shido";
                isSpoiler = true;
                return true;
            case 160:
                name = "Qliphoth World";
                imageKey = "palace_depths";
                isSpoiler = true;
                return true;
            case 161:
                name = "Depths of Mementos";
                imageKey = "palace_depths";
                isSpoiler = true;
                return true;
            case 162:
                name = "Maruki's Laboratory";
                imageKey = "palace_maruki";
                isSpoiler = true;
                return true;
            default:
                name = string.Empty;
                imageKey = "p5r_logo";
                isSpoiler = false;
                return false;
        }
    }

    private static (string PathName, bool IsSpoiler) GetMementosPath(short major) => major switch
    {
        191 => ("Path of Qimranut", false),
        192 => ("Path of Aiyatsbus", false),
        193 => ("Path of Chemdah", false),
        194 => ("Path of Kaitul", false),
        195 => ("Path of Akzeriyyuth", false),
        196 => ("Path of Adyeshach", false),
        197 => ("Path of Sheriruth", true),
        198 => ("Path of Iweleth", true),
        199 => ("Path of Da'at", true),
        _ => ("Mementos", false)
    };

    // Verified against P5R dataR.cpk/Field (Amicitia):
    // 1 Shibuya, 2 Shujin Academy, 3 Leblanc/Yongen, 5 Kichijoji, 6 Shinjuku,
    // 7 Akihabara, 9 Yongen-Jaya Backstreets, 10 Shops/Velvet Room, 11 Aoyama-Itchome.
    private static (string Name, string ImageKey) GetOverworldLocation(short major, short minor) => (major, minor) switch
    {
        (1, 1) => ("Shibuya - Station Square", "shibuya"),
        (1, 2) => ("Shibuya - Underground Walkway", "shibuya"),
        (1, 3) => ("Shibuya - Central Street", "shibuya"),
        (1, 4) => ("Shibuya - Underground Mall", "shibuya"),
        (1, _) => ("Shibuya", "shibuya"),

        (2, 1) => ("Shujin Academy - School Gate", "shujin"),
        (2, 2) => ("Shujin Academy - Classroom Building", "shujin"),
        (2, 3) => ("Shujin Academy - Practice Building", "shujin"),
        (2, 4) => ("Shujin Academy - Courtyard", "shujin"),
        (2, 5) => ("Shujin Academy - Rooftop", "shujin"),
        (2, 6) => ("Shujin Academy - Class 2-D", "shujin"),
        (2, 8) => ("Shujin Academy - Library", "shujin"),
        (2, _) => ("Shujin Academy", "shujin"),

        (3, 2) or (3, 102) => ("Cafe Leblanc", "leblanc"),
        (3, 3) => ("Leblanc Attic", "leblanc"),
        (3, 10) => ("Triple 7 Convenience Store", "shibuya"),
        (3, _) => ("Yongen-Jaya", "yongen_jaya"),

        (5, 2) => ("Kichijoji - Penguin Sniper", "kichijoji"),
        (5, 3) => ("Kichijoji - Jazz Jin", "kichijoji"),
        (5, 4) => ("Kichijoji - Temple", "kichijoji"),
        (5, _) => ("Kichijoji", "kichijoji"),

        (6, _) => ("Shinjuku", "shinjuku"),
        (7, _) => ("Akihabara", "akihabara"),

        (9, 3) => ("Yongen-Jaya - Batting Cages", "yongen_jaya"),
        (9, 4) => ("Yongen-Jaya - Bathhouse", "yongen_jaya"),
        (9, 5) => ("Yongen-Jaya - Theater", "yongen_jaya"),
        (9, _) => ("Yongen-Jaya", "yongen_jaya"),

        (10, 1) => ("Takemi Medical Clinic", "yongen_jaya"),
        (10, 2) => ("Untouchable Airsoft Shop", "shibuya"),

        (11, _) => ("Aoyama-Itchome", "tokyo"),

        (0, 0) => ("Tokyo", "p5r_logo"),
        _ => ("Tokyo", "tokyo")
    };

    public static string FormatTimeOfDay(P5RTimeOfDay time) => time switch
    {
        P5RTimeOfDay.EarlyMorning => "Early Morning",
        P5RTimeOfDay.Morning => "Morning",
        P5RTimeOfDay.Lunchtime => "Lunchtime",
        P5RTimeOfDay.Afternoon => "Afternoon",
        P5RTimeOfDay.AfterSchool => "After School",
        P5RTimeOfDay.Evening => "Evening",
        P5RTimeOfDay.LateNight => "Late Night",
        _ => string.Empty
    };

    public static string FormatWeather(P5RWeather weather) => weather switch
    {
        P5RWeather.Clear => "Clear",
        P5RWeather.Rain => "Rain",
        P5RWeather.Cloudy => "Cloudy",
        P5RWeather.Snow => "Snow",
        P5RWeather.RainySeason => "Rainy Season",
        P5RWeather.TyphoonWarning => "Typhoon Warning",
        P5RWeather.PollenWarning => "Pollen Warning",
        P5RWeather.HeatWave => "Heat Wave",
        P5RWeather.TorrentialRain => "Torrential Rain",
        P5RWeather.FluSeason => "Flu Season",
        _ => string.Empty
    };

    private static bool IsValidPointer(nint ptr) => (nuint)ptr > 0x10000;

    private bool TryResolveRipRelative(nint instructionAddress, int dispOffset, int instructionLength, out nint targetAddress)
    {
        targetAddress = 0;
        if (!TryRead<int>(instructionAddress + dispOffset, out var rel32))
            return false;

        nint candidate = instructionAddress + instructionLength + rel32;
        if (!IsValidPointer(candidate))
            return false;

        targetAddress = candidate;
        return true;
    }

    /// <summary>
    /// Reads process memory via Win32 ReadProcessMemory rather than raw pointer dereference so
    /// unmapped/transient addresses return false instead of throwing an uncatchable AccessViolationException.
    /// </summary>
    private unsafe bool TryRead<T>(nint address, out T value) where T : unmanaged
    {
        value = default;
        if (!IsValidPointer(address))
            return false;

        int size = Unsafe.SizeOf<T>();
        fixed (T* buffer = &value)
        {
            return ReadProcessMemory(_processHandle, address, buffer, (nuint)size, out var bytesRead)
                   && bytesRead == (nuint)size;
        }
    }

    private void LogDebug(string message)
    {
        if (_isDebugEnabled())
            _logger.WriteLine($"[p5rpc.rpc] {message}");
    }

    public void Dispose()
    {
        _disposed = true;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern unsafe bool ReadProcessMemory(
        nint hProcess,
        nint lpBaseAddress,
        void* lpBuffer,
        nuint nSize,
        out nuint lpNumberOfBytesRead);
}
