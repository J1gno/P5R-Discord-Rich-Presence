using p5rpc.lib.interfaces;
using Reloaded.Memory.SigScan.ReloadedII.Interfaces;
using Reloaded.Mod.Interfaces;
using SharedScans.Interfaces;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using static p5rpc.lib.interfaces.Sequence;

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
    public bool IsMetaverseContext { get; init; }
    public bool HasPlayerStats { get; init; }
    public int BattleId { get; init; }
    public int EventMajor { get; init; }
    public int EventMinor { get; init; }
    public bool IsSpoilerArea { get; init; }
    public string LargeImageKey { get; init; } = "p5r_logo";
    public int PlayerLevel { get; init; }
    public int Yen { get; init; }
    public string ProtagonistName { get; init; } = string.Empty;
    public string ProtagonistFirstName { get; init; } = string.Empty;
    public string ProtagonistLastName { get; init; } = string.Empty;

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

        // Verified P5R Steam FindTaskByName("battle") routine — unique match in P5R.exe.
        // Used alongside p5rpc.lib to detect seamless Palace FIELDBATTLE fights where Sequence stays 4(Field).
        public const string TaskListScanId = "P5R_TaskList";
        public const string TaskListPattern = "48 8B 1D ?? ?? ?? ?? 48 8B F9 48 85 DB 74 2A 0F 1F 80 00 00 00 00 48 83 7B 18 00 74 10 48 8D 4B 10 48 8B D7";
        public const int TaskList1RipDispOffset = 3;
        public const int TaskList2MatchOffset = 0x39;
        public const int TaskList2RipDispOffset = 3;
        public const int TaskListInstructionLength = 7;
        public const int TaskNodeNamePtrOffset = 0x18;
        public const int TaskNodeList1NextOffset = 0x80;
        public const int TaskNodeList2NextOffset = 0x70;

        public const string ProtagonistNameScanId = "P5R_ProtagonistName";
        public const string ProtagonistNamePattern = "48 83 EC 28 BA 28 00 00 00 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 83 F8 02 48 8D 05 ?? ?? ?? ?? 72 07 48 8D 05 ?? ?? ?? ?? 48 83 C4 28 C3";
        public const int ProtagonistNameLeaOffset = 9;
        public const int ProtagonistNameRipDispOffset = 3;
        public const int ProtagonistNameInstructionLength = 7;
        public const int ProtagonistLastNameRelativeOffset = -0x28;
        public const int ProtagonistFirstNameLength = 20;
        public const int ProtagonistLastNameLength = 20;
        public const int ProtagonistFullNameLength = 40;
    }

    [StructLayout(LayoutKind.Sequential, Size = 80)]
    private unsafe struct ProtagonistNameBuffer80
    {
        public fixed byte Bytes[80];
    }

    [StructLayout(LayoutKind.Sequential, Size = 7)]
    private struct TaskNamePrefix7
    {
        public byte B0, B1, B2, B3, B4, B5, B6;

        public readonly bool IsBattleTaskName =>
            B0 == (byte)'b' && B1 == (byte)'a' && B2 == (byte)'t' &&
            B3 == (byte)'t' && B4 == (byte)'l' && B5 == (byte)'e' && B6 == 0;
    }

    internal readonly record struct DungeonSnapshot(
        short FieldMajor,
        short FieldMinor,
        string LocationName,
        string PalaceName,
        string FloorName,
        int MementosFloor,
        bool IsInPalace,
        bool IsInMementos,
        bool IsSafeRoom,
        bool IsSpoilerArea);

    internal enum LastFieldContext
    {
        None,
        Overworld,
        Leblanc,
        Palace,
        Mementos,
        VelvetRoom
    }

    private static readonly TimeSpan SlowRefreshInterval = TimeSpan.FromSeconds(30);

    private readonly IP5RLib? _p5rLib;
    private readonly ILogger _logger;
    private readonly Func<bool> _isDebugEnabled;
    private readonly Func<bool> _shouldReadWeather;
    private readonly Func<bool> _shouldReadLevel;
    private readonly Func<bool> _shouldReadYen;
    private readonly Func<bool>? _isBattleTaskActiveOverride;
    private readonly Func<(string FullName, string FirstName, string LastName)>? _protagonistNameOverride;
    private readonly nint _baseAddress;
    private readonly nint _processHandle;

    private nint _sequenceStructPtrAddr;
    private nint _calendarStateAddr;
    private nint _fieldStateAddr;
    private nint _playerDataAddr;
    private nint _battleStateAddr;
    private nint _taskList1PtrAddr;
    private nint _taskList2PtrAddr;
    private nint _protagonistFullNameAddr;

    private P5RGameState _lastStableState = P5RGameState.MainMenuDefault;
    private LastFieldContext _lastFieldContext = LastFieldContext.None;
    private DungeonSnapshot? _lastDungeonSnapshot;
    private P5RSequenceType _lastPolledSequence = P5RSequenceType.None;
    private short _lastFieldMajor = short.MinValue;
    private short _lastFieldMinor = short.MinValue;
    private bool _lastSafeRoomFlag;
    private int _lastMementosFloor;
    private bool _lastBattleIsBoss;
    private (int Month, int Day, DateOnly? Date, DayOfWeek? DayOfWeek, P5RTimeOfDay TimeOfDay, P5RWeather Weather, bool IsThirdSemester) _cachedCalendar;
    private bool _hasCalendarCache;
    private bool _hasPlayerStatsCache;
    private int _cachedLevel;
    private int _cachedYen;
    private DateTime _lastCalendarRefreshUtc = DateTime.MinValue;
    private DateTime _lastLevelRefreshUtc = DateTime.MinValue;

    private static readonly TimeSpan CalendarPersistenceThreshold = TimeSpan.FromMilliseconds(1500);
    private readonly object _hookLock = new();
    private readonly Func<DateTime> _utcNow;
    private Timer? _calendarDebounceTimer;
    private int _lastHookRawSeq = int.MinValue;
    private P5RSequenceType _lastStableHookSeq = P5RSequenceType.None;
    private DateTime? _calendarStartedUtc;
    private int _sequenceEpoch;
    private int _lastPolledEpoch = -1;
    private int _pendingSaveReset;
    private int _pendingExitMetaverse;
    private int _battleCounter;
    private int _activeBattleId;
    private bool _lastSaveDataLoadFlag;
    private bool _heldSaveFadeFrame;
    private volatile bool _cacheInvalidated = true;
    private bool _hasEnteredGame;
    private volatile bool _disposed;

    public event Action<P5RSequenceType>? SequenceTransitionDetected;

    public P5RStateReader(
        IP5RLib? p5rLib,
        IStartupScanner? startupScanner,
        ISharedScans? sharedScans,
        ILogger logger,
        Func<bool> isDebugEnabled,
        Func<bool>? shouldReadWeather = null,
        Func<bool>? shouldReadLevel = null,
        Func<bool>? shouldReadYen = null,
        nint? baseAddressOverride = null,
        Func<bool>? isBattleTaskActiveOverride = null,
        Func<DateTime>? utcNowOverride = null,
        Func<(string FullName, string FirstName, string LastName)>? protagonistNameOverride = null)
    {
        _p5rLib = p5rLib;
        _logger = logger;
        _isDebugEnabled = isDebugEnabled;
        _shouldReadWeather = shouldReadWeather ?? (() => true);
        _shouldReadLevel = shouldReadLevel ?? (() => true);
        _shouldReadYen = shouldReadYen ?? (() => false);
        _isBattleTaskActiveOverride = isBattleTaskActiveOverride;
        _protagonistNameOverride = protagonistNameOverride;
        _utcNow = utcNowOverride ?? (() => DateTime.UtcNow);

        if (baseAddressOverride.HasValue)
        {
            _baseAddress = baseAddressOverride.Value;
        }
        else
        {
            using var process = Process.GetCurrentProcess();
            _baseAddress = process.MainModule?.BaseAddress ?? 0;
        }
        _processHandle = GetCurrentProcess();

        if (_baseAddress == 0)
        {
            _logger.WriteLine("[p5rpc.rpc] Unable to resolve P5R.exe base address; memory reader disabled.", Color.Red);
            return;
        }

        RegisterTaskListScan(startupScanner, sharedScans);
        RegisterProtagonistNameScan(startupScanner, sharedScans);

        if (_p5rLib != null)
        {
            _p5rLib.Sequencer.SequenceChanged += OnSequenceChanged;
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

    private void OnSequenceChanged(SequenceInfo info)
    {
        if (_disposed)
            return;

        int raw = (int)info.CurrentSequence;
        if (!Enum.IsDefined(typeof(P5RSequenceType), raw))
            return;

        var seq = (P5RSequenceType)raw;
        bool shouldInvoke = false;

        lock (_hookLock)
        {
            if (raw == _lastHookRawSeq)
                return;

            _lastHookRawSeq = raw;

            if (seq == P5RSequenceType.None)
                return;

            if (seq == P5RSequenceType.Calendar)
            {
                if (!_calendarStartedUtc.HasValue)
                    _calendarStartedUtc = _utcNow();
                ScheduleCalendarCheckLocked();
                return;
            }

            CancelCalendarCheckLocked();

            if (seq == _lastStableHookSeq)
                return;

            _lastStableHookSeq = seq;
            Interlocked.Increment(ref _sequenceEpoch);
            LogDebug($"SequenceChanged -> raw={raw}({seq})");

            if (seq is P5RSequenceType.Load or P5RSequenceType.InitRead or P5RSequenceType.Title or P5RSequenceType.TitleRapid or P5RSequenceType.Boot)
                Interlocked.Exchange(ref _pendingSaveReset, 1);
            else if (seq is P5RSequenceType.DungeonResult or P5RSequenceType.CalendarReset)
                Interlocked.Exchange(ref _pendingExitMetaverse, 1);
            else if (seq == P5RSequenceType.Battle)
                Interlocked.Increment(ref _battleCounter);

            shouldInvoke = seq is P5RSequenceType.Battle or P5RSequenceType.Field or P5RSequenceType.Event
                or P5RSequenceType.EventViewer or P5RSequenceType.Movie or P5RSequenceType.MovieViewer
                or P5RSequenceType.FieldViewer or P5RSequenceType.DungeonResult or P5RSequenceType.Title
                or P5RSequenceType.TitleRapid or P5RSequenceType.CalendarReset;
        }

        if (shouldInvoke && !_disposed)
            SequenceTransitionDetected?.Invoke(seq);
    }

    private void ScheduleCalendarCheckLocked()
    {
        if (_disposed)
            return;

        if (_calendarDebounceTimer == null)
            _calendarDebounceTimer = new Timer(OnCalendarDebounceElapsed, null, CalendarPersistenceThreshold, Timeout.InfiniteTimeSpan);
        else
            _calendarDebounceTimer.Change(CalendarPersistenceThreshold, Timeout.InfiniteTimeSpan);
    }

    private void CancelCalendarCheckLocked()
    {
        _calendarStartedUtc = null;
        _calendarDebounceTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private void OnCalendarDebounceElapsed(object? state)
    {
        bool shouldInvoke = false;
        lock (_hookLock)
        {
            if (_disposed || !_calendarStartedUtc.HasValue || _lastHookRawSeq != (int)P5RSequenceType.Calendar)
                return;

            if ((_utcNow() - _calendarStartedUtc.Value) < CalendarPersistenceThreshold)
                return;

            if (_lastStableHookSeq == P5RSequenceType.Calendar)
                return;

            _lastStableHookSeq = P5RSequenceType.Calendar;
            Interlocked.Increment(ref _sequenceEpoch);
            Interlocked.Exchange(ref _pendingExitMetaverse, 1);
            LogDebug($"SequenceChanged -> raw={(int)P5RSequenceType.Calendar}({P5RSequenceType.Calendar})");
            shouldInvoke = true;
        }

        if (shouldInvoke && !_disposed)
            SequenceTransitionDetected?.Invoke(P5RSequenceType.Calendar);
    }

    public void InvalidateCache() => _cacheInvalidated = true;

    private void RegisterTaskListScan(IStartupScanner? startupScanner, ISharedScans? sharedScans)
    {
        void HandleMatch(nint matchAddress)
        {
            if (matchAddress == 0)
                return;

            if (TryResolveRipRelative(matchAddress, Signatures.TaskList1RipDispOffset, Signatures.TaskListInstructionLength, out var list1Addr))
                _taskList1PtrAddr = list1Addr;

            if (TryResolveRipRelative(matchAddress + Signatures.TaskList2MatchOffset, Signatures.TaskList2RipDispOffset, Signatures.TaskListInstructionLength, out var list2Addr))
                _taskList2PtrAddr = list2Addr;

            LogDebug($"Resolved {Signatures.TaskListScanId} -> list1=0x{_taskList1PtrAddr:X}, list2=0x{_taskList2PtrAddr:X}");
        }

        if (sharedScans != null)
        {
            sharedScans.CreateListener(Signatures.TaskListScanId, HandleMatch);
            sharedScans.AddScan(Signatures.TaskListScanId, Signatures.TaskListPattern);
            return;
        }

        startupScanner?.AddMainModuleScan(Signatures.TaskListPattern, result =>
        {
            if (result.Found)
                HandleMatch(_baseAddress + result.Offset);
        });
    }

    private void RegisterProtagonistNameScan(IStartupScanner? startupScanner, ISharedScans? sharedScans)
    {
        void HandleMatch(nint matchAddress)
        {
            if (matchAddress == 0)
                return;

            if (TryResolveRipRelative(
                matchAddress + Signatures.ProtagonistNameLeaOffset,
                Signatures.ProtagonistNameRipDispOffset,
                Signatures.ProtagonistNameInstructionLength,
                out var fullNameAddr))
            {
                _protagonistFullNameAddr = fullNameAddr;
                LogDebug($"Resolved {Signatures.ProtagonistNameScanId} -> fullName=0x{_protagonistFullNameAddr:X}");
            }
        }

        if (sharedScans != null)
        {
            sharedScans.CreateListener(Signatures.ProtagonistNameScanId, HandleMatch);
            sharedScans.AddScan(Signatures.ProtagonistNameScanId, Signatures.ProtagonistNamePattern);
            return;
        }

        startupScanner?.AddMainModuleScan(Signatures.ProtagonistNamePattern, result =>
        {
            if (result.Found)
                HandleMatch(_baseAddress + result.Offset);
        });
    }

    private unsafe (string FullName, string FirstName, string LastName) ReadProtagonistName()
    {
        if (_protagonistNameOverride != null)
        {
            var ov = _protagonistNameOverride();
            string first = ov.FirstName?.Trim() ?? string.Empty;
            string last = ov.LastName?.Trim() ?? string.Empty;
            string full = string.IsNullOrWhiteSpace(ov.FullName)
                ? $"{first} {last}".Trim()
                : ov.FullName.Trim();
            return ValidateProtagonistName(full, first, last);
        }

        nint fullAddr = _protagonistFullNameAddr;
        if (fullAddr == 0 || !TryRead<ProtagonistNameBuffer80>(fullAddr + Signatures.ProtagonistLastNameRelativeOffset, out var buf))
            return (string.Empty, string.Empty, string.Empty);

        var span = MemoryMarshal.CreateReadOnlySpan(ref buf.Bytes[0], 80);
        return ParseProtagonistNameBlock(span);
    }

    internal static (string FullName, string FirstName, string LastName) ParseProtagonistNameBlock(ReadOnlySpan<byte> block80)
    {
        if (block80.Length < 80)
            return (string.Empty, string.Empty, string.Empty);

        string lastName = DecodeP5RName(block80[..Signatures.ProtagonistLastNameLength]);
        string firstName = DecodeP5RName(block80.Slice(Signatures.ProtagonistLastNameLength, Signatures.ProtagonistFirstNameLength));
        string fullName = DecodeP5RName(block80.Slice(Signatures.ProtagonistLastNameLength + Signatures.ProtagonistFirstNameLength, Signatures.ProtagonistFullNameLength));

        if (string.IsNullOrWhiteSpace(fullName) && !string.IsNullOrEmpty(firstName) && !string.IsNullOrEmpty(lastName))
            fullName = $"{firstName} {lastName}".Trim();

        return ValidateProtagonistName(fullName, firstName, lastName);
    }

    private static (string FullName, string FirstName, string LastName) ValidateProtagonistName(string fullName, string firstName, string lastName)
    {
        if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName) || fullName.Length < 2)
            return (string.Empty, string.Empty, string.Empty);

        if (string.Equals(fullName, "AAA", StringComparison.Ordinal) ||
            string.Equals(lastName, "BBB", StringComparison.Ordinal) ||
            string.Equals(firstName, "CCC", StringComparison.Ordinal))
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        return (fullName, firstName, lastName);
    }

    private const string AtlusEfigsBlock83 = "‚ƒ„†‡‰Š‹ŒŽ•–—˜™š›œžŸ\u00A0¡¢£¤¥¦§©ª«¬\u00AD®¯²³µ¶·¸¹º»¼½¾¿ÀÁÂÃÄÅÆÇÈÉ";
    private const string AtlusEfigsBlock84 = "ÊËÌÍÎÏÐÑÒÓÔÕÖØÙÚÛÜÝÞßàáâãäåæçèéêëìíîïðñòóôõöøùúûüýþÿ";

    internal static string DecodeP5RName(ReadOnlySpan<byte> raw)
    {
        int nullIdx = raw.IndexOf((byte)0);
        if (nullIdx >= 0)
            raw = raw[..nullIdx];

        if (raw.IsEmpty)
            return string.Empty;

        var sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            byte b = raw[i];
            if (b is >= 0x20 and <= 0x7E)
            {
                sb.Append((char)b);
                continue;
            }

            if (b == 0x80 && i + 1 < raw.Length && raw[i + 1] is >= 0x81 and <= 0xDE)
            {
                sb.Append((char)(raw[i + 1] - 0x60));
                i++;
                continue;
            }

            if (b is 0x83 or 0x84 && i + 1 < raw.Length)
            {
                ushort code = (ushort)((b << 8) | raw[i + 1]);
                if (code is >= 0x83C6 and <= 0x83FF)
                {
                    sb.Append(AtlusEfigsBlock83[code - 0x83C6]);
                    i++;
                    continue;
                }
                if (code is >= 0x8480 and <= 0x84B3)
                {
                    sb.Append(AtlusEfigsBlock84[code - 0x8480]);
                    i++;
                    continue;
                }
            }

            if (b >= 0xC2 && Rune.DecodeFromUtf8(raw[i..], out var rune, out int consumed) == System.Buffers.OperationStatus.Done && consumed > 1)
            {
                sb.Append(rune);
                i += consumed - 1;
                continue;
            }

            return string.Empty;
        }

        return sb.ToString().Trim();
    }

    private bool IsBattleTaskActive()
    {
        if (_isBattleTaskActiveOverride != null)
            return _isBattleTaskActiveOverride();

        return ContainsBattleTask(_taskList1PtrAddr, Signatures.TaskNodeList1NextOffset) ||
               ContainsBattleTask(_taskList2PtrAddr, Signatures.TaskNodeList2NextOffset);
    }

    private bool ContainsBattleTask(nint listHeadPtrAddr, int nextOffset)
    {
        if (listHeadPtrAddr == 0 || !TryRead<nint>(listHeadPtrAddr, out var node))
            return false;

        // Cap traversal to guard against transient concurrent linked-list edits on P5R's main thread.
        for (int i = 0; i < 256 && IsValidPointer(node); i++)
        {
            if (TryRead<nint>(node + Signatures.TaskNodeNamePtrOffset, out var namePtr) &&
                IsValidPointer(namePtr) &&
                TryRead<TaskNamePrefix7>(namePtr, out var prefix) &&
                prefix.IsBattleTaskName)
            {
                return true;
            }

            if (!TryRead<nint>(node + nextOffset, out node))
                break;
        }

        return false;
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

            if (sequence is P5RSequenceType.Title or P5RSequenceType.TitleRapid or P5RSequenceType.Boot)
            {
                ResetSessionCaches(sequence);
                _lastStableState = P5RGameState.MainMenuDefault with { Sequence = sequence };
                return _lastStableState;
            }

            if (sequence == P5RSequenceType.None)
            {
                return _hasEnteredGame
                    ? _lastStableState with { IsLoading = true }
                    : P5RGameState.MainMenuDefault;
            }

            if (sequence == P5RSequenceType.Calendar)
            {
                DateTime now = _utcNow();
                bool persisted;
                lock (_hookLock)
                {
                    _calendarStartedUtc ??= now;
                    persisted = (now - _calendarStartedUtc.Value) >= CalendarPersistenceThreshold;
                }

                if (!persisted)
                    return _hasEnteredGame ? _lastStableState : P5RGameState.MainMenuDefault;
            }
            else
            {
                lock (_hookLock)
                {
                    if (_calendarStartedUtc.HasValue)
                        CancelCalendarCheckLocked();
                }
            }

            // Never invoke native FlowCaller functions during load, init, calendar, or dungeon-result transitions
            // because save/field globals may be uninitialized and can crash P5R.exe.
            if (sequence is P5RSequenceType.Load or P5RSequenceType.InitRead or P5RSequenceType.Calendar or P5RSequenceType.CalendarReset or P5RSequenceType.DungeonResult)
            {
                string transitionLabel = ResolveTransitionLabel(sequence, _lastFieldContext);
                bool metaTransition = sequence == P5RSequenceType.DungeonResult
                    || (sequence is P5RSequenceType.Load or P5RSequenceType.InitRead &&
                        _lastFieldContext is LastFieldContext.Palace or LastFieldContext.Mementos or LastFieldContext.VelvetRoom);

                if (sequence is P5RSequenceType.Load or P5RSequenceType.InitRead)
                {
                    ClearSaveDependentCaches();
                }
                else
                {
                    _hasCalendarCache = false;
                    _lastDungeonSnapshot = null;
                    if (_lastFieldContext is LastFieldContext.Palace or LastFieldContext.Mementos)
                        _lastFieldContext = LastFieldContext.Overworld;
                }

                _lastPolledSequence = sequence;

                if (!_hasEnteredGame)
                    return P5RGameState.MainMenuDefault with { Sequence = sequence, IsLoading = true };

                return _lastStableState with
                {
                    Sequence = sequence,
                    Activity = P5RActivityKind.Loading,
                    IsLoading = true,
                    IsInPalace = false,
                    IsInMementos = false,
                    IsSafeRoom = false,
                    IsVelvetRoom = false,
                    IsInBattle = false,
                    IsStoryBoss = false,
                    IsMetaverseContext = metaTransition,
                    PalaceName = string.Empty,
                    FloorName = string.Empty,
                    LocationName = transitionLabel
                };
            }

            if (sequence is P5RSequenceType.Movie or P5RSequenceType.MovieViewer)
            {
                _lastPolledSequence = sequence;
                _hasCalendarCache = false;

                return _hasEnteredGame
                    ? _lastStableState with
                    {
                        Sequence = sequence,
                        Activity = P5RActivityKind.Event,
                        IsInPalace = false,
                        IsInMementos = false,
                        IsSafeRoom = false,
                        IsVelvetRoom = false,
                        IsInBattle = false,
                        IsStoryBoss = false,
                        IsMetaverseContext = _lastDungeonSnapshot.HasValue,
                        PalaceName = string.Empty,
                        FloorName = string.Empty,
                        LocationName = "Watching an Anime Cutscene"
                    }
                    : P5RGameState.MainMenuDefault with { Sequence = sequence };
            }

            if (sequence == P5RSequenceType.FieldViewer)
            {
                _lastPolledSequence = sequence;
                return _hasEnteredGame
                    ? _lastStableState with
                    {
                        Sequence = sequence,
                        Activity = P5RActivityKind.Overworld,
                        IsInPalace = false,
                        IsInMementos = false,
                        IsSafeRoom = false,
                        IsVelvetRoom = false,
                        IsInBattle = false,
                        IsStoryBoss = false,
                        IsMetaverseContext = false,
                        PalaceName = string.Empty,
                        FloorName = string.Empty,
                        LocationName = "Thieves Den - Gallery"
                    }
                    : P5RGameState.MainMenuDefault with { Sequence = sequence };
            }

            if (_p5rLib != null && !_p5rLib.FlowCaller.Ready())
                return _hasEnteredGame ? _lastStableState : P5RGameState.MainMenuDefault;

            if (Interlocked.Exchange(ref _pendingSaveReset, 0) != 0)
                ClearSaveDependentCaches();

            if (Interlocked.Exchange(ref _pendingExitMetaverse, 0) != 0)
            {
                _lastDungeonSnapshot = null;
                _hasCalendarCache = false;
                if (_lastFieldContext is LastFieldContext.Palace or LastFieldContext.Mementos)
                    _lastFieldContext = LastFieldContext.Overworld;
            }

            bool forceRefresh = _cacheInvalidated;
            _cacheInvalidated = false;

            int currentEpoch = Volatile.Read(ref _sequenceEpoch);
            bool epochChanged = currentEpoch != _lastPolledEpoch;

            bool mayHaveFieldBattle = sequence == P5RSequenceType.Field &&
                (_lastFieldContext is LastFieldContext.Palace or LastFieldContext.Mementos or LastFieldContext.None
                 || _lastStableState.IsInBattle
                 || forceRefresh
                 || epochChanged
                 || sequence != _lastPolledSequence);
            bool inBattle = sequence == P5RSequenceType.Battle || (mayHaveFieldBattle && IsBattleTaskActive());
            if (inBattle)
            {
                sequence = P5RSequenceType.Battle;
                rawSeq = (int)P5RSequenceType.Battle;
            }

            bool seqChanged = forceRefresh || epochChanged || sequence != _lastPolledSequence;
            DateTime nowUtc = DateTime.UtcNow;

            if (sequence == P5RSequenceType.Battle && seqChanged)
            {
                int observedCount = Volatile.Read(ref _battleCounter);
                if (_lastPolledSequence != P5RSequenceType.Battle || observedCount > _activeBattleId)
                    _activeBattleId = observedCount > _activeBattleId ? observedCount : (_activeBattleId + 1);
            }

            // While staying inside the exact same Battle with no config/epoch change, state never changes — 0 FlowCaller calls.
            if (_p5rLib != null && sequence == P5RSequenceType.Battle && !seqChanged && _lastStableState.IsInBattle &&
                (!_shouldReadLevel() || _cachedLevel > 0) &&
                (!_shouldReadYen() || _hasPlayerStatsCache))
            {
                return _lastStableState;
            }

            // FLD_CHECK_SAVE_DATA_LOAD() returns 1 for the entire stay in a room entered by loading a save file
            // (until the player walks to another area). Detect only the 0 -> 1 rising edge to force a fresh read.
            bool saveLoadEdge = false;
            if (_p5rLib != null && sequence == P5RSequenceType.Field)
            {
                bool saveDataLoaded = SafeFlowCall(() => _p5rLib.FlowCaller.FLD_CHECK_SAVE_DATA_LOAD(), 0) != 0;
                if (saveDataLoaded && !_lastSaveDataLoadFlag)
                {
                    saveLoadEdge = true;
                    ClearSaveDependentCaches();
                }
                _lastSaveDataLoadFlag = saveDataLoaded;
            }
            else if (sequence != P5RSequenceType.Field)
            {
                _lastSaveDataLoadFlag = false;
            }

            if (saveLoadEdge)
                seqChanged = true;

            bool inEvent = sequence is P5RSequenceType.Event or P5RSequenceType.EventViewer;
            var (fieldMajor, fieldMinor, isSafeRoomFlag, mementosFloor) = (_p5rLib != null && inEvent && _hasEnteredGame && !seqChanged)
                ? ((short)-1, (short)-1, false, 0)
                : ReadFieldState(sequence, seqChanged);

            // P5R clears FLD_GET_MAJOR/MINOR to -1_-1 during Battle; when dungeon room context is missing or still points to a
            // Safe Room (entered hallway <5s before combat), consult FLD_GET_PREV_MAJOR/MINOR once on Battle entry.
            if (_p5rLib != null && sequence == P5RSequenceType.Battle && fieldMajor < 0 && fieldMinor < 0 && seqChanged)
            {
                if (!_lastDungeonSnapshot.HasValue || _lastDungeonSnapshot.Value.IsSafeRoom)
                {
                    short prevMajor = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_PREV_MAJOR(), -1);
                    short prevMinor = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_PREV_MINOR(), -1);
                    if (prevMajor is (>= 50 and <= 62) or (>= 150 and <= 195) && !(prevMajor == 160 && prevMinor == 10))
                    {
                        var prevResolved = ResolveFieldInfo(
                            prevMajor, prevMinor, P5RSequenceType.Field,
                            isSafeRoomFlag: false, mementosFloor: _lastDungeonSnapshot?.MementosFloor ?? 0,
                            isStoryBoss: false, isThirdSemester: _lastStableState.IsThirdSemester,
                            month: _lastStableState.Month, day: _lastStableState.Day);

                        if (prevResolved.Activity != P5RActivityKind.SafeRoom)
                        {
                            int inheritedFloor = (_lastDungeonSnapshot.HasValue &&
                                string.Equals(prevResolved.PalaceName, _lastDungeonSnapshot.Value.PalaceName, StringComparison.Ordinal))
                                ? _lastDungeonSnapshot.Value.MementosFloor
                                : 0;
                            if (inheritedFloor == 0 && prevResolved.IsInMementos)
                            {
                                prevResolved = ResolveFieldInfo(
                                    prevMajor, prevMinor, P5RSequenceType.Field,
                                    isSafeRoomFlag: false, mementosFloor: 0,
                                    isStoryBoss: false, isThirdSemester: _lastStableState.IsThirdSemester,
                                    month: _lastStableState.Month, day: _lastStableState.Day);
                            }
                            UpdateDungeonSnapshotFromResolved(prevMajor, prevMinor, prevResolved, inheritedFloor);
                        }
                    }
                }

                // Combat never happens inside a Safe Room; clear IsSafeRoom so neither Battle nor a 1-frame post-battle unload shows it.
                if (_lastDungeonSnapshot is { IsSafeRoom: true } stillSafe)
                    _lastDungeonSnapshot = stillSafe with { IsSafeRoom = false, FloorName = string.Empty };
            }

            if (_p5rLib != null && inEvent && fieldMajor < 0 && fieldMinor < 0 && seqChanged && _lastFieldContext == LastFieldContext.None)
            {
                short prevMajor = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_PREV_MAJOR(), -1);
                short prevMinor = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_PREV_MINOR(), -1);
                if (prevMajor > 0)
                {
                    var prevInfo = ResolveFieldInfo(prevMajor, prevMinor, P5RSequenceType.Field, false, 0, false, _lastStableState.IsThirdSemester, month: _lastStableState.Month, day: _lastStableState.Day);
                    _lastFieldContext = prevInfo.Activity == P5RActivityKind.VelvetRoom
                        ? LastFieldContext.VelvetRoom
                        : prevInfo.IsInPalace
                            ? LastFieldContext.Palace
                            : prevInfo.IsInMementos
                                ? LastFieldContext.Mementos
                                : (prevMajor == 3 && prevMinor is 2 or 3 or 102)
                                    ? LastFieldContext.Leblanc
                                    : LastFieldContext.Overworld;
                    UpdateDungeonSnapshotFromResolved(prevMajor, prevMinor, prevInfo, 0);
                }
            }

            var (protagonistName, protagonistFirst, protagonistLast) = fieldMajor is 50 or 150 or 250
                ? (string.Empty, string.Empty, string.Empty)
                : ReadProtagonistName();
            bool protagonistChanged = _hasEnteredGame &&
                                      !string.IsNullOrEmpty(protagonistName) &&
                                      !string.IsNullOrEmpty(_lastStableState.ProtagonistName) &&
                                      !string.Equals(protagonistName, _lastStableState.ProtagonistName, StringComparison.Ordinal);

            bool fieldChanged = fieldMajor >= 0
                ? (fieldMajor != _lastFieldMajor || fieldMinor != _lastFieldMinor)
                : (_lastStableState.FieldMajor >= 0);

            var (level, yen, statsJumped) = ReadPlayerDataCached(sequence, seqChanged || protagonistChanged, fieldChanged, nowUtc);

            bool eventTimeChanged = false;
            if (_p5rLib != null && inEvent && !seqChanged && _hasCalendarCache)
            {
                int rawEventTime = SafeFlowCall(() => _p5rLib.FlowCaller.GET_TIME(), (int)_cachedCalendar.TimeOfDay);
                if (Enum.IsDefined(typeof(P5RTimeOfDay), rawEventTime) && (P5RTimeOfDay)rawEventTime != _cachedCalendar.TimeOfDay)
                {
                    _cachedCalendar.TimeOfDay = (P5RTimeOfDay)rawEventTime;
                    eventTimeChanged = true;
                }
            }

            bool needCalendarRefresh = !_hasCalendarCache || seqChanged || fieldChanged || statsJumped || protagonistChanged || eventTimeChanged ||
                                       (nowUtc - _lastCalendarRefreshUtc) >= SlowRefreshInterval;
            var calendar = (needCalendarRefresh && sequence != P5RSequenceType.Battle)
                ? ReadCalendarAndWeather()
                : (_hasCalendarCache ? _cachedCalendar : ReadCalendarAndWeather());

            if (calendar.Month > 0)
            {
                _cachedCalendar = calendar;
                _hasCalendarCache = true;
                _lastCalendarRefreshUtc = nowUtc;
            }
            else if (_hasCalendarCache)
            {
                calendar = _cachedCalendar;
            }

            var (month, day, date, dayOfWeek, timeOfDay, weather, isThirdSemester) = calendar;

            bool dateJumped = _hasEnteredGame && _lastStableState.Month > 0 && month > 0 &&
                              (month != _lastStableState.Month || day != _lastStableState.Day);
            if (_p5rLib != null && sequence == P5RSequenceType.Field && !fieldChanged && !saveLoadEdge && (statsJumped || protagonistChanged) && dateJumped)
            {
                if (!_heldSaveFadeFrame)
                {
                    _heldSaveFadeFrame = true;
                    _hasCalendarCache = false;
                    LogDebug($"Detected mid-save-load fade on field={fieldMajor}_{fieldMinor} (date {_lastStableState.Month}/{_lastStableState.Day} -> {month}/{day}); waiting for new field.");
                    return _lastStableState;
                }
            }
            _heldSaveFadeFrame = false;

            var isStoryBoss = ReadIsStoryBoss(sequence, seqChanged, !_lastDungeonSnapshot.HasValue);

            var previousState = _lastStableState;
            bool isLiveField = fieldMajor > 0 && fieldMajor < 200;

            _lastPolledSequence = sequence;
            _lastPolledEpoch = currentEpoch;
            if (fieldMajor >= 0 && (sequence != P5RSequenceType.Battle || isLiveField))
            {
                _lastFieldMajor = fieldMajor;
                _lastFieldMinor = fieldMinor;
            }

            P5RGameState currentState;

            if (!_hasEnteredGame && fieldMajor <= 0 && fieldMinor <= 0 && month == 0)
            {
                currentState = P5RGameState.MainMenuDefault with { Sequence = sequence };
            }
            else if (_p5rLib != null && fieldMajor < 0 && fieldMinor < 0 && sequence != P5RSequenceType.Battle)
            {
                var effectiveTime = timeOfDay != P5RTimeOfDay.Unknown ? timeOfDay : _lastStableState.TimeOfDay;
                var effectiveDow = dayOfWeek ?? _lastStableState.DayOfWeek;
                bool leftMetaverseToEvening = _lastFieldContext is LastFieldContext.Palace or LastFieldContext.Mementos
                    && effectiveTime is P5RTimeOfDay.Evening or P5RTimeOfDay.LateNight
                    && _lastStableState.TimeOfDay != P5RTimeOfDay.Evening;
                if (dateJumped || effectiveTime is P5RTimeOfDay.EarlyMorning or P5RTimeOfDay.Morning or P5RTimeOfDay.Lunchtime || leftMetaverseToEvening)
                {
                    _lastFieldContext = LastFieldContext.Overworld;
                    _lastDungeonSnapshot = null;
                }

                var eventLabel = ResolveEventLabel(effectiveTime, effectiveDow, _lastFieldContext);
                bool effectiveThirdSem = month > 0 ? isThirdSemester : _lastStableState.IsThirdSemester;
                bool inMetaEvent = _lastFieldContext is LastFieldContext.Palace or LastFieldContext.Mementos or LastFieldContext.VelvetRoom;

                currentState = new P5RGameState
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
                    IsThirdSemester = effectiveThirdSem,
                    Weather = weather != P5RWeather.Unknown ? weather : _lastStableState.Weather,
                    FieldMajor = fieldMajor,
                    FieldMinor = fieldMinor,
                    LocationName = eventLabel,
                    IsMetaverseContext = inMetaEvent,
                    HasPlayerStats = _hasPlayerStatsCache,
                    IsSpoilerArea = effectiveThirdSem || (_lastDungeonSnapshot?.IsSpoilerArea ?? false),
                    LargeImageKey = "p5r_logo",
                    PlayerLevel = level,
                    Yen = yen,
                    ProtagonistName = protagonistName,
                    ProtagonistFirstName = protagonistFirst,
                    ProtagonistLastName = protagonistLast
                };
            }
            else
            {
                if (fieldMajor > 0 || month > 0)
                    _hasEnteredGame = true;

                if (sequence == P5RSequenceType.Battle && (fieldMajor < 0 || (fieldMajor == 0 && fieldMinor == 100)))
                {
                    currentState = BuildInheritedBattleState(
                        _lastStableState, sequence, month, day, date, dayOfWeek, timeOfDay, weather,
                        isThirdSemester, isStoryBoss, level, yen, _lastDungeonSnapshot, _lastFieldContext, _activeBattleId, _hasPlayerStatsCache,
                        protagonistName, protagonistFirst, protagonistLast);
                }
                else
                {
                    var fieldInfo = ResolveFieldInfo(
                        fieldMajor, fieldMinor, sequence, isSafeRoomFlag, mementosFloor, isStoryBoss, isThirdSemester, _lastFieldContext, timeOfDay, dayOfWeek, month, day);

                    if (sequence == P5RSequenceType.Battle && fieldMajor >= 250 && _lastDungeonSnapshot.HasValue &&
                        ((fieldInfo.IsInPalace && _lastDungeonSnapshot.Value.IsInPalace) ||
                         (fieldInfo.IsInMementos && _lastDungeonSnapshot.Value.IsInMementos)))
                    {
                        var snap = _lastDungeonSnapshot.Value;
                        string keptFloor = snap.IsSafeRoom ? string.Empty : snap.FloorName;
                        string keptPalace = !string.IsNullOrWhiteSpace(snap.PalaceName) ? snap.PalaceName : fieldInfo.PalaceName;
                        string keptLoc = snap.IsInMementos ? snap.LocationName : keptPalace;
                        fieldInfo = fieldInfo with
                        {
                            LocationName = keptLoc,
                            PalaceName = keptPalace,
                            FloorName = string.IsNullOrWhiteSpace(keptFloor) ? fieldInfo.FloorName : keptFloor,
                            IsSpoiler = fieldInfo.IsSpoiler || snap.IsSpoilerArea
                        };
                    }

                    if (fieldMajor > 0 && (sequence != P5RSequenceType.Battle || isLiveField))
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

                        UpdateDungeonSnapshotFromResolved(fieldMajor, fieldMinor, fieldInfo, mementosFloor);
                    }

                    bool isMeta = fieldInfo.IsInPalace || fieldInfo.IsInMementos ||
                                  fieldInfo.Activity is P5RActivityKind.VelvetRoom or P5RActivityKind.Battle;

                    currentState = new P5RGameState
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
                        IsMetaverseContext = isMeta,
                        HasPlayerStats = _hasPlayerStatsCache,
                        BattleId = sequence == P5RSequenceType.Battle ? _activeBattleId : 0,
                        IsSpoilerArea = fieldInfo.IsSpoiler,
                        LargeImageKey = fieldInfo.LargeImageKey,
                        PlayerLevel = level,
                        Yen = yen,
                        ProtagonistName = protagonistName,
                        ProtagonistFirstName = protagonistFirst,
                        ProtagonistLastName = protagonistLast
                    };
                }
            }

            if (currentState != previousState)
            {
                LogDebug($"Raw state -> seq={rawSeq}({sequence}), field={fieldMajor}_{fieldMinor}, date={month}/{day}, time={timeOfDay}, weather={weather}, lv={level}, yen={yen}, safe={isSafeRoomFlag}, floor={mementosFloor}");
            }

            _lastStableState = currentState;
            return currentState;
        }
        catch (Exception ex)
        {
            LogDebug($"Recoverable error reading P5R state: {ex.Message}");
            return _lastStableState;
        }
    }

    private void UpdateDungeonSnapshotFromResolved(short major, short minor, ResolvedFieldInfo info, int mementosFloor)
    {
        if (info.IsInPalace || info.IsInMementos)
        {
            bool isSafe = info.Activity == P5RActivityKind.SafeRoom;
            string cleanBattleLoc = info.IsInPalace ? info.PalaceName : info.LocationName;
            _lastDungeonSnapshot = new DungeonSnapshot(
                major,
                minor,
                cleanBattleLoc,
                info.PalaceName,
                info.FloorName,
                mementosFloor,
                info.IsInPalace,
                info.IsInMementos,
                isSafe,
                info.IsSpoiler);
        }
        else if (info.Activity != P5RActivityKind.VelvetRoom)
        {
            // Entering real-world Tokyo clears dungeon context; stepping into a Palace/Mementos Velvet Room door keeps it.
            _lastDungeonSnapshot = null;
        }
    }

    private void ClearSaveDependentCaches()
    {
        _lastFieldMajor = short.MinValue;
        _lastFieldMinor = short.MinValue;
        _lastFieldContext = LastFieldContext.None;
        _lastSafeRoomFlag = false;
        _lastMementosFloor = 0;
        _lastDungeonSnapshot = null;
        _hasCalendarCache = false;
        _hasPlayerStatsCache = false;
        _cachedLevel = 0;
        _cachedYen = 0;
        _lastCalendarRefreshUtc = DateTime.MinValue;
        _lastLevelRefreshUtc = DateTime.MinValue;
        _heldSaveFadeFrame = false;
    }

    private void ResetSessionCaches(P5RSequenceType sequence)
    {
        _hasEnteredGame = false;
        _lastFieldContext = LastFieldContext.None;
        _lastPolledSequence = sequence;
        _lastBattleIsBoss = false;
        _activeBattleId = 0;
        _lastSaveDataLoadFlag = false;
        ClearSaveDependentCaches();
    }

    internal static P5RGameState BuildInheritedBattleState(
        P5RGameState prior,
        P5RSequenceType sequence,
        int month,
        int day,
        DateOnly? date,
        DayOfWeek? dayOfWeek,
        P5RTimeOfDay timeOfDay,
        P5RWeather weather,
        bool isThirdSemester,
        bool isStoryBoss,
        int level,
        int yen,
        DungeonSnapshot? dungeonSnapshot = null,
        LastFieldContext lastContext = LastFieldContext.None,
        int battleId = 0,
        bool hasPlayerStats = false,
        string? protagonistName = null,
        string? protagonistFirstName = null,
        string? protagonistLastName = null)
    {
        string resolvedProtagonist = !string.IsNullOrWhiteSpace(protagonistName) ? protagonistName : prior.ProtagonistName;
        string resolvedFirst = !string.IsNullOrWhiteSpace(protagonistFirstName) ? protagonistFirstName : prior.ProtagonistFirstName;
        string resolvedLast = !string.IsNullOrWhiteSpace(protagonistLastName) ? protagonistLastName : prior.ProtagonistLastName;

        if (dungeonSnapshot.HasValue)
        {
            var d = dungeonSnapshot.Value;
            string battleFloor = d.IsSafeRoom ? string.Empty : d.FloorName;
            bool spoiler = d.IsSpoilerArea || isThirdSemester;

            return new P5RGameState
            {
                IsReady = true,
                IsLoading = false,
                Sequence = sequence,
                Activity = P5RActivityKind.Battle,
                Month = month > 0 ? month : prior.Month,
                Day = day > 0 ? day : prior.Day,
                Date = date ?? prior.Date,
                DayOfWeek = dayOfWeek ?? prior.DayOfWeek,
                TimeOfDay = timeOfDay != P5RTimeOfDay.Unknown ? timeOfDay : prior.TimeOfDay,
                IsThirdSemester = month > 0 ? isThirdSemester : prior.IsThirdSemester,
                Weather = weather != P5RWeather.Unknown ? weather : prior.Weather,
                FieldMajor = d.FieldMajor,
                FieldMinor = d.FieldMinor,
                LocationName = d.LocationName,
                PalaceName = d.PalaceName,
                FloorName = battleFloor,
                MementosFloor = d.MementosFloor,
                IsInPalace = d.IsInPalace,
                IsInMementos = d.IsInMementos,
                IsInBattle = true,
                IsStoryBoss = isStoryBoss,
                IsMetaverseContext = true,
                HasPlayerStats = hasPlayerStats || prior.HasPlayerStats,
                BattleId = battleId,
                IsSpoilerArea = spoiler,
                LargeImageKey = "battle",
                PlayerLevel = level > 0 ? level : prior.PlayerLevel,
                Yen = hasPlayerStats ? yen : (yen > 0 ? yen : prior.Yen),
                ProtagonistName = resolvedProtagonist,
                ProtagonistFirstName = resolvedFirst,
                ProtagonistLastName = resolvedLast
            };
        }

        bool hasPalace = prior.IsInPalace && !string.IsNullOrWhiteSpace(prior.PalaceName);
        bool hasMementos = prior.IsInMementos && !string.IsNullOrWhiteSpace(prior.LocationName);
        bool inVelvet = prior.IsVelvetRoom || lastContext == LastFieldContext.VelvetRoom;

        string locationName = hasPalace
            ? prior.PalaceName
            : hasMementos
                ? prior.LocationName
                : inVelvet
                    ? "Velvet Room"
                    : (isStoryBoss ? "Boss Fight" : "Metaverse");

        string priorFloor = prior.IsSafeRoom ? string.Empty : prior.FloorName;
        bool fallbackSpoiler = prior.IsSpoilerArea || isThirdSemester || (!hasPalace && !hasMementos && isStoryBoss);

        return new P5RGameState
        {
            IsReady = true,
            IsLoading = false,
            Sequence = sequence,
            Activity = P5RActivityKind.Battle,
            Month = month > 0 ? month : prior.Month,
            Day = day > 0 ? day : prior.Day,
            Date = date ?? prior.Date,
            DayOfWeek = dayOfWeek ?? prior.DayOfWeek,
            TimeOfDay = timeOfDay != P5RTimeOfDay.Unknown ? timeOfDay : prior.TimeOfDay,
            IsThirdSemester = month > 0 ? isThirdSemester : prior.IsThirdSemester,
            Weather = weather != P5RWeather.Unknown ? weather : prior.Weather,
            FieldMajor = prior.FieldMajor,
            FieldMinor = prior.FieldMinor,
            LocationName = locationName,
            PalaceName = hasPalace || hasMementos ? prior.PalaceName : string.Empty,
            FloorName = hasPalace || hasMementos ? priorFloor : string.Empty,
            MementosFloor = hasMementos ? prior.MementosFloor : 0,
            IsInPalace = hasPalace,
            IsInMementos = hasMementos,
            IsInBattle = true,
            IsStoryBoss = isStoryBoss,
            IsMetaverseContext = true,
            HasPlayerStats = hasPlayerStats || prior.HasPlayerStats,
            BattleId = battleId,
            IsSpoilerArea = fallbackSpoiler,
            LargeImageKey = "battle",
            PlayerLevel = level > 0 ? level : prior.PlayerLevel,
            Yen = hasPlayerStats ? yen : (yen > 0 ? yen : prior.Yen),
            ProtagonistName = resolvedProtagonist,
            ProtagonistFirstName = resolvedFirst,
            ProtagonistLastName = resolvedLast
        };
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
            if (_shouldReadWeather())
                rawWeather = (short)SafeFlowCall(() => _p5rLib.FlowCaller.GET_WEATHER(), -1);
        }
        else if (_calendarStateAddr != 0)
        {
            TryRead<short>(_calendarStateAddr + Signatures.CalendarMonthOffset, out rawMonth);
            TryRead<short>(_calendarStateAddr + Signatures.CalendarDayOffset, out rawDay);
            TryRead<short>(_calendarStateAddr + Signatures.CalendarTimeOfDayOffset, out rawTime);
            if (_shouldReadWeather())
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

    private (short FieldMajor, short FieldMinor, bool IsSafeRoom, int MementosFloor) ReadFieldState(P5RSequenceType sequence, bool seqChanged)
    {
        short major = 0, minor = 0;
        byte safeRoomFlag = 0;
        int floor = 0;

        if (_p5rLib != null)
        {
            major = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_MAJOR(), -1);
            minor = (short)SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_MINOR(), -1);

            if (major < 0)
                return (major, minor, _lastSafeRoomFlag, _lastMementosFloor);

            bool fieldChanged = major != _lastFieldMajor || minor != _lastFieldMinor;

            if (major >= 150 && major <= 195)
            {
                bool isBattle = sequence == P5RSequenceType.Battle;
                if (major is >= 190 and <= 195)
                {
                    int rawFloor = SafeFlowCall(() => _p5rLib.FlowCaller.FLD_GET_DNG_LEVEL(), 0);
                    floor = NormalizeMementosFloor(major, minor, rawFloor);
                    bool floorChanged = floor != _lastMementosFloor;
                    bool knownRest = minor is 15 or 65;
                    bool isSafe = !isBattle && (knownRest || ((fieldChanged || seqChanged || floorChanged)
                        ? SafeFlowCall(() => _p5rLib.FlowCaller.FLD_CHECK_SAFE_ROOM(), 0) != 0
                        : _lastSafeRoomFlag));
                    _lastSafeRoomFlag = isSafe;
                    _lastMementosFloor = floor;
                    return (major, minor, isSafe, floor);
                }

                bool knownPalaceSafeRoom = major is >= 151 and <= 162 && minor is >= 51 and <= 59;
                bool palaceSafe = !isBattle && (knownPalaceSafeRoom || ((fieldChanged || seqChanged)
                    ? SafeFlowCall(() => _p5rLib.FlowCaller.FLD_CHECK_SAFE_ROOM(), 0) != 0
                    : _lastSafeRoomFlag));
                _lastSafeRoomFlag = palaceSafe;
                _lastMementosFloor = 0;
                return (major, minor, palaceSafe, 0);
            }

            if (major is > 0 and < 150 and (< 50 or > 62))
            {
                _lastSafeRoomFlag = false;
                _lastMementosFloor = 0;
            }
            return (major, minor, false, 0);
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

        int normalizedFloor = major is >= 190 and <= 195 ? NormalizeMementosFloor(major, minor, floor) : 0;
        return (major, minor, safeRoomFlag != 0, normalizedFloor);
    }

    private (int Level, int Yen, bool StatsJumped) ReadPlayerDataCached(P5RSequenceType sequence, bool seqChanged, bool fieldChanged, DateTime nowUtc)
    {
        if (_p5rLib != null)
        {
            bool readLevel = _shouldReadLevel();
            bool readYen = _shouldReadYen();
            int prevLevel = _cachedLevel;
            int prevYen = _cachedYen;
            bool hadStats = _hasPlayerStatsCache;

            if (!readLevel)
                _cachedLevel = 0;
            if (!readYen)
                _cachedYen = 0;

            bool statsJumped = false;

            if (sequence == P5RSequenceType.Field)
            {
                bool yenChanged = false;
                if (readYen)
                {
                    int rawYen = SafeFlowCall(() => _p5rLib.FlowCaller.ADD_PC_MONEY(0), _cachedYen);
                    if (rawYen is >= 0 and <= 9_999_999)
                    {
                        yenChanged = hadStats && rawYen != prevYen;
                        _cachedYen = rawYen;
                        _hasPlayerStatsCache = true;
                    }
                }

                if (readLevel && (seqChanged || fieldChanged || yenChanged || _cachedLevel == 0 ||
                                  (nowUtc - _lastLevelRefreshUtc) >= SlowRefreshInterval))
                {
                    int rawLevel = SafeFlowCall(() => _p5rLib.FlowCaller.GET_PC_LEVEL(1), _cachedLevel);
                    if (rawLevel is >= 1 and <= 99)
                    {
                        if (prevLevel > 0 && Math.Abs(rawLevel - prevLevel) >= 2)
                            statsJumped = true;
                        _cachedLevel = rawLevel;
                    }
                    _lastLevelRefreshUtc = nowUtc;
                }

                if (yenChanged && Math.Abs(_cachedYen - prevYen) >= 100_000)
                    statsJumped = true;
            }
            else if (sequence == P5RSequenceType.Battle)
            {
                if (readLevel && (_cachedLevel == 0 || seqChanged))
                {
                    int rawLevel = SafeFlowCall(() => _p5rLib.FlowCaller.GET_PC_LEVEL(1), _cachedLevel);
                    if (rawLevel is >= 1 and <= 99)
                        _cachedLevel = rawLevel;
                    _lastLevelRefreshUtc = nowUtc;
                }
                if (readYen && (!_hasPlayerStatsCache || seqChanged))
                {
                    int rawYen = SafeFlowCall(() => _p5rLib.FlowCaller.ADD_PC_MONEY(0), _cachedYen);
                    if (rawYen is >= 0 and <= 9_999_999)
                    {
                        _cachedYen = rawYen;
                        _hasPlayerStatsCache = true;
                    }
                }
            }

            return (_cachedLevel, _cachedYen, statsJumped);
        }

        if (_playerDataAddr != 0)
        {
            TryRead<short>(_playerDataAddr + Signatures.PlayerLevelOffset, out var lvlShort);
            TryRead<int>(_playerDataAddr + Signatures.PlayerYenOffset, out var rawYen);
            int level = lvlShort is >= 1 and <= 99 ? lvlShort : 0;
            int yen = rawYen is >= 0 and <= 9_999_999 ? rawYen : 0;
            _hasPlayerStatsCache = true;
            return (level, yen, false);
        }

        return (0, 0, false);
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

    private bool ReadIsStoryBoss(P5RSequenceType sequence, bool seqChanged, bool needsBossFallback)
    {
        if (sequence != P5RSequenceType.Battle)
        {
            _lastBattleIsBoss = false;
            return false;
        }

        if (_p5rLib != null)
        {
            if (seqChanged && needsBossFallback)
                _lastBattleIsBoss = SafeFlowCall(() => _p5rLib.FlowCaller.FLD_CHECK_BOSS(), 0) != 0;
            else if (seqChanged)
                _lastBattleIsBoss = false;
            return _lastBattleIsBoss;
        }

        if (_battleStateAddr == 0)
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
        if (lastContext == LastFieldContext.Palace)
            return "In a Palace Scene";

        if (lastContext == LastFieldContext.Mementos)
            return "In a Mementos Scene";

        if (lastContext == LastFieldContext.VelvetRoom)
            return "Consulting the Velvet Room";

        return timeOfDay switch
        {
            P5RTimeOfDay.EarlyMorning => "Commuting on the Train",
            P5RTimeOfDay.Morning => dayOfWeek == DayOfWeek.Sunday ? "Morning Conversation" : "Attending Class",
            P5RTimeOfDay.Lunchtime => "On Lunch Break",
            P5RTimeOfDay.LateNight => "Late-Night Group Chat",
            _ => lastContext == LastFieldContext.Leblanc ? "Catching Up at Café Leblanc" : "In a Story Scene"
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
        DayOfWeek? dayOfWeek = null,
        int month = 0,
        int day = 0)
    {
        if ((major == 10 && minor is 3 or 103 or 130) ||
            (major == 160 && minor == 10) ||
            (major == 200 && minor == 10) ||
            (major == 260 && minor is 13 or 14))
        {
            bool endgameVelvet = major is 160 or 260 || minor is 103 or 130;
            bool velvetBattle = sequence == P5RSequenceType.Battle || major is 200 or 260;
            return new ResolvedFieldInfo(
                velvetBattle ? P5RActivityKind.Battle : P5RActivityKind.VelvetRoom,
                "Velvet Room",
                string.Empty,
                string.Empty,
                IsInPalace: false,
                IsInMementos: false,
                IsSpoiler: endgameVelvet || isThirdSemester,
                LargeImageKey: velvetBattle ? "battle" : "velvet_room");
        }

        bool isMarukiRevealed = isThirdSemester && !(month == 1 && day is > 0 and <= 2);
        if (TryGetPalaceInfo(major, isMarukiRevealed, out var palaceName, out var palaceImageKey, out var palaceIsSpoiler, out var isSetpieceOrBattlefield))
        {
            bool isSafeRoom = sequence != P5RSequenceType.Battle && !isSetpieceOrBattlefield && (isSafeRoomFlag || minor is >= 51 and <= 59);
            var activity = sequence == P5RSequenceType.Battle || major >= 250
                ? P5RActivityKind.Battle
                : isSafeRoom ? P5RActivityKind.SafeRoom : P5RActivityKind.Palace;

            string floorName = isSafeRoom
                ? "Safe Room"
                : isSetpieceOrBattlefield
                    ? (major >= 250 ? GetBattlefieldAreaName(major, minor) : "Story Area")
                    : GetPalaceAreaName(major, minor);

            string locationName = (isSafeRoom && activity != P5RActivityKind.Battle)
                ? $"{palaceName} (Safe Room)"
                : palaceName;

            return new ResolvedFieldInfo(
                activity,
                locationName,
                palaceName,
                floorName,
                IsInPalace: true,
                IsInMementos: false,
                IsSpoiler: palaceIsSpoiler || isThirdSemester,
                LargeImageKey: activity == P5RActivityKind.Battle ? "battle" : palaceImageKey);
        }

        // Mementos paths (f190-f195) and Mementos battlefields (f291-f295).
        if (major is (>= 190 and <= 195) or (>= 291 and <= 295))
        {
            var (pathName, pathIsSpoiler) = GetMementosPath(major, minor);
            bool isBattlefield = major >= 291;
            bool isRestArea = sequence != P5RSequenceType.Battle && !isBattlefield && (isSafeRoomFlag || minor is 15 or 65);
            var activity = sequence == P5RSequenceType.Battle || isBattlefield
                ? P5RActivityKind.Battle
                : isRestArea ? P5RActivityKind.SafeRoom : P5RActivityKind.Mementos;

            string floorName = isBattlefield
                ? (major == 295 && minor == 10 ? "Cognitive Control Room" : (mementosFloor > 0 ? $"Area {mementosFloor}" : string.Empty))
                : ResolveMementosFloorName(major, minor, mementosFloor, isRestArea);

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
                IsSpoiler: pathIsSpoiler || isThirdSemester,
                LargeImageKey: activity == P5RActivityKind.Battle ? "battle" : "mementos");
        }

        if (sequence == P5RSequenceType.Battle)
        {
            return new ResolvedFieldInfo(
                P5RActivityKind.Battle,
                isStoryBoss ? "Boss Fight" : "Metaverse",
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

        var (overworldName, overworldKey, overworldIsSpoiler) = GetOverworldLocation(major, minor);
        return new ResolvedFieldInfo(
            P5RActivityKind.Overworld,
            overworldName,
            string.Empty,
            string.Empty,
            IsInPalace: false,
            IsInMementos: false,
            IsSpoiler: overworldIsSpoiler,
            LargeImageKey: overworldKey);
    }

    internal static int NormalizeMementosFloor(short major, short minor, int rawFloor)
    {
        if (rawFloor <= 0)
            return 0;

        if (major == 195)
        {
            if (rawFloor is >= 1 and <= 16)
                return rawFloor;
            if (rawFloor is >= 67 and <= 82)
                return rawFloor - 66;
            return 0;
        }

        var (countdownTop, maxFloor) = (major, minor) switch
        {
            (191, < 50) => (66, 2),
            (191, >= 51) => (64, 7),
            (193, < 51) => (57, 8),
            (193, >= 51) => (49, 10),
            (194, < 51) => (39, 12),
            (194, >= 51) => (27, 13),
            (192, < 51) => (14, 14),
            _ => (0, 0)
        };

        if (maxFloor == 0)
            return 0;

        int countdownBottom = countdownTop - maxFloor + 1;
        if (rawFloor >= countdownBottom && rawFloor <= countdownTop)
            return countdownTop - rawFloor + 1;

        if (rawFloor >= 1 && rawFloor <= maxFloor)
            return rawFloor;

        return 0;
    }

    private static int GetMementosMaxFloor(short major, short minor) => (major, minor) switch
    {
        (191, < 50) => 2,
        (191, >= 51) => 7,
        (193, < 51) => 8,
        (193, >= 51) => 10,
        (194, < 51) => 12,
        (194, >= 51) => 13,
        (192, < 51) => 14,
        (195, _) => 16,
        _ => 0
    };

    private static string ResolveMementosFloorName(short major, short minor, int mementosFloor, bool isRestArea)
    {
        int validFloor = mementosFloor > 0 && mementosFloor <= GetMementosMaxFloor(major, minor) ? mementosFloor : 0;
        if (major == 190 && validFloor == 0)
            return "Entrance";
        if (major == 192 && minor >= 62)
            return "Final Area";
        if ((major == 195 && minor == 11) || (major == 295 && minor == 10))
            return "Cognitive Control Room";
        if (isRestArea)
            return validFloor > 0 ? $"Area {validFloor} (Rest Area)" : "Rest Area";
        if (validFloor > 0)
            return $"Area {validFloor}";
        if (minor is 11 or 61)
            return "Path End";
        if (minor is 21 or 25 or 71 or 73)
            return "Target Area";
        return string.Empty;
    }

    // Verified against P5R dataR.cpk/Field (Amicitia):
    // 150 Prologue Casino, 151-152 Kamoshida, 153 Madarame, 154 Kaneshiro, 155 Futaba, 156 Okumura,
    // 157 Niijima, 158-159 Shido, 160 Qliphoth World, 161 Depths of Mementos, 162 Maruki (+ 50-62 setpieces, 250-262 battlefields).
    private static bool TryGetPalaceInfo(short major, bool isMarukiRevealed, out string name, out string imageKey, out bool isSpoiler, out bool isSetpieceOrBattlefield)
    {
        isSetpieceOrBattlefield = major is (>= 50 and <= 62) or (>= 250 and <= 262);
        int normalized = major switch
        {
            >= 50 and <= 62 => major + 100,
            >= 250 and <= 262 => major - 100,
            _ => major
        };

        switch (normalized)
        {
            case 150:
                name = "Casino";
                imageKey = "p5r_logo";
                isSpoiler = false;
                return true;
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
                name = isMarukiRevealed ? "Maruki's Laboratory" : "???'s Palace";
                imageKey = isMarukiRevealed ? "palace_maruki" : "p5r_logo";
                isSpoiler = true;
                return true;
            default:
                name = string.Empty;
                imageKey = "p5r_logo";
                isSpoiler = false;
                isSetpieceOrBattlefield = false;
                return false;
        }
    }

    private static string GetPalaceAreaName(short major, short minor) => (major, minor) switch
    {
        (150, 2) => "Escape Route",
        (150, 3) => "Staff Passageway",

        (151, 1) => "Castle Gate",
        (151, 2) or (151, 16) => "Central Hall",
        (151, 3) => "West Building 2F",
        (151, 4) => "East Building 3F",
        (151, 5) => "East Building Annex",
        (151, 6) => "Castle Roof",
        (151, 7) => "Central Tower",
        (151, 9) => "Central Tower 2F",
        (151, 10) => "Central Tower Top",
        (151, 11) => "Throne Room",
        (151, 12) => "Treasure Room",
        (151, 13) => "Hidden Chamber",
        (151, 14) => "West Building 1F",
        (151, 15) => "East Building 2F",

        (152, 1) => "Underground Prison B2F",
        (152, 2) => "Underground Prison B1F",
        (152, 4) => "Underground Passage",
        (152, 5) => "Waterfall Chamber",
        (152, 6) => "Chamber of Torture",

        (153, 1) => "Museum Entrance",
        (153, 2) => "Exhibition Room",
        (153, 3) => "2nd Exhibition Room",
        (153, 5) => "Central Garden",
        (153, 6) => "Treasure Hall Lounge",
        (153, 7) => "Treasure Hall Gallery",
        (153, 8) or (153, 11) => "Mysterious Labyrinth",
        (153, 9) => "Main Treasure Hall",
        (153, 12) => "1st Exhibition Room",

        (154, 1) => "Bank Entrance",
        (154, 2) => "Front Hall",
        (154, 3) => "Basement",
        (154, 5) => "Underground Vault",
        (154, 7) => "Vault 1F",
        (154, 8) => "Vault 2F",
        (154, 9) => "Vault 3F",
        (154, 10) => "Center Vault",
        (154, 11) or (154, 14) => "Laundering Office",
        (154, 15) or (154, 16) => "Metaverse Shibuya",

        (155, 1) => "Pyramid Entrance",
        (155, 2) => "Great Corridor",
        (155, 3) => "Chamber of Guilt",
        (155, 4) or (155, 6) => "Chamber of Sanctuary",
        (155, 5) => "Underground Cavern",
        (155, 7) => "Chamber of Rejection",
        (155, 8) => "Chamber of Sarcophagi",
        (155, 9) or (155, 10) => "Chamber of Atonement",
        (155, 11) => "Underground Passage",
        (155, 13) => "Desert Town",

        (156, 1) => "Spaceport Entrance",
        (156, 2) or (156, 3) => "Facility Passageway",
        (156, 4) => "Facility Surroundings",
        (156, 5) => "Transfer Line",
        (156, 6) => "Transfer Line 2F",
        (156, 7) => "Export Line",
        (156, 8) => "Production Line",
        (156, 9) => "Disposal Line",
        (156, 10) => "Weapon Production",
        (156, 11) => "Maintenance Area",
        (156, 12) => "Central Factory",
        (156, 13) => "Barracks",

        (157, 1) => "Casino Entrance",
        (157, 4) => "Main Floor",
        (157, 5) or (157, 8) => "Staff Passageway",
        (157, 6) => "Members Lobby",
        (157, 7) => "Dice Game Area",
        (157, 9) or (157, 10) => "Slot Room",
        (157, 11) => "High Limit Floor",
        (157, 12) or (157, 13) => "House of Darkness",
        (157, 15) => "Battle Arena",
        (157, 16) => "Manager's Floor",
        (157, 18) => "Roulette Room",

        (159, 1) => "Front Deck",
        (159, 2) => "Entrance Hall",
        (159, 3) => "Central Hall",
        (159, 4) => "Central Passage",
        (159, 6) => "Entertainment Hall",
        (159, 7) => "Back Deck",
        (159, 8) => "Royal Cabin",
        (159, 9) => "Restaurant",
        (159, 10) => "Pool Deck",
        (159, 11) => "Side Deck",
        (159, 12) => "Assembly Hall",
        (159, 13) => "Engine Room",
        (159, 20) or (159, 25) => "Starboard Hallway",
        (159, 30) or (159, 35) => "Lower Port Hallway",

        (160, 1) => "Merged Shibuya",
        (160, 2) => "Path to the Grail 1F",
        (160, 3) => "Path to the Grail 2F",
        (160, 4) => "Path to the Grail 3F",
        (160, 5) => "Path to the Grail 4F",
        (160, 6) => "Temple Portal",

        (161, 1) => "Entrance",
        (161, 4) or (161, 7) => "Cavernous Void",
        (161, 11) => "Depths Core",
        (161, >= 2 and <= 10) => "Prison Passageway",

        (162, 1) => "Entrance",
        (162, 2) => "Entrance Hall",
        (162, 3) => "Passageway",
        (162, 4) => "Test Track",
        (162, 5) => "Garden of Eden",
        (162, 7) => "Auditorium",
        (162, 9) => "Exam Room",
        (162, 10) => "Eden Stairway",
        (162, 11) => "Twilight Corridor",
        (162, 12) => "Monitoring Room",
        (162, 14) => "Warehouse",
        (162, 15) => "Counseling Room",
        (162, 16) => "Research Ward",

        _ => minor > 0 ? $"Area {minor}" : "Entrance"
    };

    private static string GetBattlefieldAreaName(short major, short minor) => (major, minor) switch
    {
        (251, 10) => "Throne Room",
        (253, 10) => "Central Garden",
        (254, 10) => "Center Vault",
        (255, 3) => "Desert Town",
        (255, 10) => "Pyramid Top",
        (256, 10) => "Launch Site",
        (257, 4) or (257, 5) or (257, 6) => "Battle Arena",
        (257, 10) => "Manager's Floor",
        (259, 10) => "Assembly Hall",
        (259, 11) => "Engine Room",
        (262, 1) => "Entrance Hall",
        (262, 2) => "Monitoring Room",
        (262, 3) or (262, 7) or (262, 10) => "Garden of Eden",
        (262, 5) => "Auditorium",
        (262, 8) => "Warehouse",
        (262, 9) => "Research Ward",
        (262, 11) or (262, 13) => "Laboratory Rooftop",
        _ => string.Empty
    };

    // Verified against P5R dataR.cpk/Field (Amicitia):
    // 191 (<50 Qimranut, >=51 Aiyatsbus), 192 (<51 Sheriruth, 61 Iweleth, 62 Hall of the Grail),
    // 193 (<51 Chemdah, >=51 Kaitul), 194 (<51 Akzeriyyuth, >=51 Adyeshach), 195 Da'at (+ 291-295 battlefields).
    private static (string PathName, bool IsSpoiler) GetMementosPath(short major, short minor) => (major, minor) switch
    {
        (191, < 50) => ("Path of Qimranut", false),
        (191, 50) => ("Mementos", false),
        (191, >= 51) => ("Path of Aiyatsbus", false),

        (192, < 51) => ("Path of Sheriruth", true),
        (192, 61) => ("Path of Iweleth", true),
        (192, >= 62) => ("Hall of the Grail", true),

        (193, < 51) => ("Path of Chemdah", false),
        (193, >= 51) => ("Path of Kaitul", false),

        (194, < 51) => ("Path of Akzeriyyuth", false),
        (194, >= 51) => ("Path of Adyeshach", false),

        (195, _) or (295, _) => ("Path of Da'at", true),
        (292, _) => ("Path of Sheriruth", true),
        _ => ("Mementos", false)
    };

    private static (string Name, string ImageKey, bool IsSpoiler) GetOverworldLocation(short major, short minor) => (major, minor) switch
    {
        (1, 1) => ("Shibuya - Station Square", "shibuya", false),
        (1, 2) => ("Shibuya - Underground Walkway", "shibuya", false),
        (1, 3) => ("Shibuya - Central Street", "shibuya", false),
        (1, 4) => ("Shibuya - Underground Mall", "shibuya", false),
        (1, 5) => ("Shibuya - Ginza Line Gate", "shibuya", false),
        (1, 6) => ("Shibuya - Accessway (Hideout)", "shibuya", false),
        (1, _) => ("Shibuya", "shibuya", false),

        (2, 1) => ("Shujin Academy - School Gate", "shujin", false),
        (2, 2) => ("Shujin Academy - Classroom Building", "shujin", false),
        (2, 3) => ("Shujin Academy - Practice Building", "shujin", false),
        (2, 4) => ("Shujin Academy - Courtyard", "shujin", false),
        (2, 5) => ("Shujin Academy - Rooftop", "shujin", false),
        (2, 6) => ("Shujin Academy - Class 2-D", "shujin", false),
        (2, 7) => ("Shujin Academy - PE Faculty Office", "shujin", false),
        (2, 8) => ("Shujin Academy - Library", "shujin", false),
        (2, 9) => ("Shujin Academy - Gymnasium", "shujin", false),
        (2, 10) or (2, 15) => ("Shujin Academy - Faculty Office", "shujin", false),
        (2, 11) => ("Shujin Academy - Student Council Room", "shujin", false),
        (2, 12) => ("Shujin Academy - Cafeteria", "shujin", false),
        (2, 14) => ("Shujin Academy - Cultural Festival", "shujin", false),
        (2, 16) => ("Shujin Academy - Counseling Room", "shujin", false),
        (2, _) => ("Shujin Academy", "shujin", false),

        (3, 2) or (3, 102) => ("Café Leblanc", "leblanc", false),
        (3, 3) => ("Leblanc Attic", "leblanc", false),
        (3, 10) => ("Triple 7 Convenience Store", "shibuya", false),
        (3, _) => ("Yongen-Jaya", "yongen_jaya", false),

        (4, _) => ("Museum Exhibition", "tokyo", false),

        (5, 2) => ("Kichijoji - Penguin Sniper", "kichijoji", false),
        (5, 3) => ("Kichijoji - Jazz Jin", "kichijoji", false),
        (5, 4) => ("Kichijoji - Temple", "kichijoji", false),
        (5, _) => ("Kichijoji", "kichijoji", false),

        (6, _) => ("Shinjuku", "shinjuku", false),
        (7, _) => ("Akihabara", "akihabara", false),

        (8, 2) => ("Ginza - Sushi Shop", "tokyo", false),
        (8, _) => ("Tokyo", "tokyo", false),

        (9, 3) => ("Yongen-Jaya - Batting Cages", "yongen_jaya", false),
        (9, 4) => ("Yongen-Jaya - Bathhouse", "yongen_jaya", false),
        (9, 5) => ("Yongen-Jaya - Theater", "yongen_jaya", false),
        (9, _) => ("Yongen-Jaya", "yongen_jaya", false),

        (10, 1) => ("Takemi Medical Clinic", "yongen_jaya", false),
        (10, 2) => ("Untouchable Airsoft Shop", "shibuya", false),
        (10, 4) => ("Kanda - Church", "tokyo", false),
        (10, 5) => ("Shibuya - Gym", "shibuya", false),
        (10, 6) => ("Shibuya - Beef Bowl Shop", "shibuya", false),
        (10, 8) => ("Shibuya - Diner", "shibuya", false),
        (10, 9) => ("Shibuya - Karaoke", "shibuya", false),
        (10, 10) => ("Ogikubo - Ramen Shop", "tokyo", false),
        (10, 11) => ("Akihabara - Arcade", "akihabara", false),
        (10, 12) => ("Shinjuku - Crossroads", "shinjuku", false),
        (10, 13) => ("Ichigaya - Fishing Pond", "tokyo", false),
        (10, 15) => ("Shibuya - Buffet", "shibuya", false),
        (10, 16) => ("Inokashira Park", "tokyo", false),
        (10, 17) => ("Ikebukuro - Planetarium", "tokyo", false),
        (10, 18) => ("Shibuya - Arcade", "shibuya", false),
        (10, 19) => ("Shibuya - Big Bang Burger", "shibuya", false),
        (10, 20) => ("Shibuya - Theater", "shibuya", false),
        (10, 21) => ("Shinjuku - Theater", "shinjuku", false),

        (11, 3) => ("Subway Train", "tokyo", false),
        (11, 6) => ("Yongen-Jaya Station", "yongen_jaya", false),
        (11, _) => ("Aoyama-Itchome", "tokyo", false),

        (12, 1) or (12, 9) => ("TV Studio", "tokyo", false),
        (12, 2) or (12, 3) or (12, 103) => ("Interrogation Room", "tokyo", false),
        (12, 5) => ("Hotel Suite", "tokyo", true),
        (12, 6) or (12, 7) or (12, 8) => ("Madarame's Shack", "tokyo", false),
        (12, 11) => ("Shibuya - VIP Club", "shibuya", false),
        (12, 12) => ("Hotel Buffet", "tokyo", false),
        (12, 13) => ("Niijima's Apartment", "tokyo", false),
        (12, 14) => ("Sakura Residence", "yongen_jaya", false),
        (12, 15) => ("Okumura Residence", "tokyo", false),
        (12, 17) => ("Prosecutor's Office", "tokyo", false),
        (12, 18) => ("Courtroom", "tokyo", false),
        (12, 20) => ("Futaba's Room", "yongen_jaya", false),
        (12, 21) => ("Detention Center", "tokyo", false),
        (12, 22) => ("Miura Beach", "tokyo", false),
        (12, 26) => ("Hawaii - Waikiki Beach", "tokyo", false),
        (12, 27) or (12, 28) or (12, 29) => ("Odaiba - Construction Site", "tokyo", true),
        (12, 30) => ("Hospital Room", "tokyo", true),
        (12, 42) => ("Ann's Room", "tokyo", false),
        (12, 43) => ("Makoto's Room", "tokyo", false),
        (12, 44) => ("Haru's Room", "tokyo", false),
        (12, 45) => ("Ryuji's Room", "tokyo", false),
        (12, 46) => ("Yusuke's Room", "tokyo", false),
        (12, 47) => ("Yoshizawa's Room", "tokyo", false),
        (12, 49) => ("Gymnasium", "tokyo", false),

        (13, 1) => ("Shujin Academy - Principal's Office", "shujin", false),
        (13, 2) => ("Kaneshiro's Hideout", "shibuya", false),
        (13, 4) => ("Roppongi", "tokyo", false),
        (13, 6) => ("Exam Hall", "tokyo", false),
        (13, 8) => ("SIU Director's Office", "tokyo", false),
        (13, 9) => ("Courthouse", "tokyo", false),
        (13, 11) or (13, 12) or (13, 13) => ("Nagatacho - Diet Building", "tokyo", true),
        (13, 14) => ("Airport", "tokyo", false),
        (13, 15) => ("Hawaii - Hotel", "tokyo", false),
        (13, 16) => ("Hawaii - Seaside", "tokyo", false),
        (13, 20) => ("Shibuya", "shibuya", true),
        (13, 23) => ("Meiji Shrine", "tokyo", false),
        (13, 24) => ("Odaiba", "tokyo", false),
        (13, 25) => ("Hawaii - Gift Shop", "tokyo", false),

        (20, 1) => ("Tsukishima - Monjayaki", "tokyo", false),
        (20, 2) => ("Harajuku - Takeshita Street", "tokyo", false),
        (20, 3) => ("Jinbocho - Bookstore", "tokyo", false),
        (20, 4) => ("Akihabara - Electronics Store", "akihabara", false),
        (20, 5) => ("Odaiba - Seaside Park", "tokyo", false),
        (20, 6) => ("Suidobashi - Ferris Wheel", "tokyo", false),
        (20, 7) => ("Asakusa - Tokyo Skytree", "tokyo", false),
        (20, 8) => ("Asakusa - Nakamise Street", "tokyo", false),
        (20, 9) => ("Tsukiji", "tokyo", false),
        (20, 10) => ("Suidobashi - Dome Town", "tokyo", false),
        (20, 11) => ("Ueno - Art Museum", "tokyo", false),
        (20, 12) => ("Meiji Shrine", "tokyo", false),
        (20, 13) => ("Maihama - Destinyland", "tokyo", false),
        (20, 14) => ("Yokohama - Chinatown", "tokyo", false),
        (20, 20) => ("Kanda River", "tokyo", false),
        (20, 21) => ("Akihabara - Maid Café", "akihabara", false),
        (20, 23) => ("Shinagawa - Aquarium", "tokyo", false),
        (20, 24) => ("Nakano Broadway", "tokyo", false),

        (21, _) => ("Hometown", "tokyo", false),
        (22, _) => ("Thieves Den", "p5r_logo", false),

        (0, 0) => ("Tokyo", "p5r_logo", false),
        _ => ("Tokyo", "tokyo", false)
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
        if (_disposed)
            return;

        _disposed = true;
        lock (_hookLock)
        {
            _calendarDebounceTimer?.Dispose();
            _calendarDebounceTimer = null;
        }
        if (_p5rLib != null)
            _p5rLib.Sequencer.SequenceChanged -= OnSequenceChanged;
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
