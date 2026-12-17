using DiscordRPC;
using DiscordRPC.Logging;
using p5rpc.lib.interfaces;
using p5rpc.rpc.Configuration;
using p5rpc.rpc.Template;
using Reloaded.Memory.SigScan.ReloadedII.Interfaces;
using Reloaded.Mod.Interfaces;
using SharedScans.Interfaces;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ILogger = Reloaded.Mod.Interfaces.ILogger;

namespace p5rpc.rpc;

public sealed class Mod : ModBase
{
    private const int MinIntervalSeconds = 1;
    private const int MaxIntervalSeconds = 60;
    private const int ReconnectDelaySeconds = 30;
    private const int PresenceCooldownSeconds = 15;
    private const int DiscordMaxUtf8Bytes = 128;

    private const string HiddenLocationText = "Exploring Tokyo";
    private const string HiddenPalaceText = "Infiltrating a Palace";
    private const string HiddenMementosText = "Exploring Mementos";
    private const string HiddenBattleText = "In a Battle";
    private const string HiddenEventText = "In a Story Scene";

    private readonly IModLoader _modLoader;
    private readonly ILogger _logger;
    private readonly IModConfig _modConfig;
    private readonly P5RStateReader _stateReader;

    private readonly object _syncLock = new();
    private Config _configuration;
    private DiscordRpcClient? _discordClient;
    private string _activeAppId = string.Empty;
    private Timer? _pollTimer;
    private DateTime _sessionStartUtc = DateTime.UtcNow;
    private DateTime? _battleStartUtc;
    private int _lastBattleId;
    private int _pollInFlight;
    private int _immediatePollRequested;
    private int _awaitingFieldLoadRetries;
    private int _pendingHookDelayMs;
    private int _hookDispatchQueued;
    private readonly PresenceRateLimiter _rateLimiter = new(TimeSpan.FromSeconds(PresenceCooldownSeconds));
    private DateTime _nextReconnectAttemptUtc = DateTime.MinValue;
    private string _lastPresenceFingerprint = string.Empty;
    private P5RGameState? _lastRenderedState;
    private Config? _lastRenderedConfig;
    private bool _isSuspended;
    private bool _isDisposed;

    public Mod(ModContext context)
    {
        _modLoader = context.ModLoader;
        _logger = context.Logger;
        _modConfig = context.ModConfig;
        _configuration = context.Configuration;

        IStartupScanner? startupScanner = null;
        ISharedScans? sharedScans = null;
        IP5RLib? p5rLib = null;
        _modLoader.GetController<IStartupScanner>()?.TryGetTarget(out startupScanner);
        _modLoader.GetController<ISharedScans>()?.TryGetTarget(out sharedScans);
        _modLoader.GetController<IP5RLib>()?.TryGetTarget(out p5rLib);

        _stateReader = new P5RStateReader(
            p5rLib,
            startupScanner,
            sharedScans,
            _logger,
            () => _configuration.DebugLogging,
            () => _configuration.DisplayStyle != PresenceDisplayStyle.Minimal && _configuration.ShowWeather,
            () => _configuration.DisplayStyle != PresenceDisplayStyle.Minimal && _configuration.ShowPlayerLevel,
            () => _configuration.DisplayStyle != PresenceDisplayStyle.Minimal && _configuration.ShowYen);

        _stateReader.SequenceTransitionDetected += OnSequenceTransitionDetected;

        lock (_syncLock)
        {
            if (_configuration.EnableRpc)
                EnsureDiscordClientLocked(forceRecreate: true);

            // Delay the first tick so p5rpc.lib and SharedScans finish startup scans before polling begins.
            int intervalMs = GetPollingIntervalMs(_configuration);
            _pollTimer = new Timer(OnPollTick, null, intervalMs, intervalMs);
        }

        _logger.WriteLine($"[{_modConfig.ModId}] Initialized Persona 5 Royal Rich Presence.");
    }

    private void OnSequenceTransitionDetected(P5RSequenceType sequence)
    {
        Interlocked.Exchange(ref _immediatePollRequested, 1);
        Interlocked.Exchange(ref _awaitingFieldLoadRetries, sequence == P5RSequenceType.Field ? 3 : 0);
        Interlocked.Exchange(ref _pendingHookDelayMs, sequence == P5RSequenceType.Field ? 400 : 0);
        if (Interlocked.CompareExchange(ref _hookDispatchQueued, 1, 0) == 0)
            ThreadPool.UnsafeQueueUserWorkItem(static s => ((Mod)s!).DispatchHookPoll(), this);
    }

    private void DispatchHookPoll()
    {
        Interlocked.Exchange(ref _hookDispatchQueued, 0);
        int delayMs = Volatile.Read(ref _pendingHookDelayMs);
        lock (_syncLock)
        {
            if (_isDisposed || _isSuspended || !_configuration.EnableRpc)
                return;

            _pollTimer?.Change(delayMs, GetPollingIntervalMs(_configuration));
        }
    }

    public override void ConfigurationUpdated(Config configuration)
    {
        lock (_syncLock)
        {
            if (_isDisposed)
                return;

            var previous = _configuration;
            _configuration = configuration;
            _logger.WriteLine($"[{_modConfig.ModId}] Configuration updated — applying live.");

            if (!_configuration.EnableRpc)
            {
                TeardownDiscordClientLocked();
                _lastPresenceFingerprint = string.Empty;
                return;
            }

            bool appIdChanged = !string.Equals(
                _activeAppId,
                _configuration.DiscordApplicationId?.Trim(),
                StringComparison.Ordinal);

            if (_discordClient == null || appIdChanged)
            {
                _nextReconnectAttemptUtc = DateTime.MinValue;
                EnsureDiscordClientLocked(forceRecreate: true);
            }

            int newIntervalMs = GetPollingIntervalMs(_configuration);
            bool reEnabled = !previous.EnableRpc && _configuration.EnableRpc;
            if ((reEnabled || GetPollingIntervalMs(previous) != newIntervalMs) && !_isSuspended)
                _pollTimer?.Change(newIntervalMs, newIntervalMs);

            _lastPresenceFingerprint = string.Empty;
            var cachedState = _lastRenderedState;
            _lastRenderedState = null;
            _lastRenderedConfig = null;
            _stateReader.InvalidateCache();

            if (!_isSuspended && cachedState != null)
                ApplyPresenceLocked(cachedState, forceImmediate: true);
            else if (!_isSuspended)
                _pollTimer?.Change(0, newIntervalMs);
        }
    }

    private void OnPollTick(object? state)
    {
        if (Interlocked.CompareExchange(ref _pollInFlight, 1, 0) != 0)
            return;

        try
        {
            bool forceImmediate = Interlocked.Exchange(ref _immediatePollRequested, 0) != 0;

            lock (_syncLock)
            {
                if (_isDisposed || _isSuspended || !_configuration.EnableRpc)
                    return;

                if (_discordClient == null || _discordClient.IsDisposed)
                {
                    if (DateTime.UtcNow < _nextReconnectAttemptUtc)
                        return;

                    if (!EnsureDiscordClientLocked(forceRecreate: false))
                        return;
                }
            }

            var gameState = _stateReader.ReadState();

            lock (_syncLock)
            {
                if (_isDisposed || _isSuspended || !_configuration.EnableRpc)
                    return;

                int pendingRetries = Volatile.Read(ref _awaitingFieldLoadRetries);
                if (gameState.Sequence == P5RSequenceType.Field && gameState.FieldMajor < 0 && pendingRetries > 0)
                {
                    Interlocked.Decrement(ref _awaitingFieldLoadRetries);
                    _pollTimer?.Change(1000, GetPollingIntervalMs(_configuration));
                    return;
                }

                if (gameState.Sequence == P5RSequenceType.Field && gameState.FieldMajor > 0 && pendingRetries > 0)
                {
                    Interlocked.Exchange(ref _awaitingFieldLoadRetries, 0);
                    forceImmediate = true;
                }
                else if (gameState.Sequence != P5RSequenceType.Field)
                {
                    Interlocked.Exchange(ref _awaitingFieldLoadRetries, 0);
                }

                ApplyPresenceLocked(gameState, forceImmediate);
            }
        }
        catch (Exception ex)
        {
            LogDebug($"Error during RPC poll tick: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _pollInFlight, 0);
            if (Volatile.Read(ref _immediatePollRequested) != 0)
            {
                lock (_syncLock)
                {
                    if (!_isDisposed && !_isSuspended && _configuration.EnableRpc)
                        _pollTimer?.Change(0, GetPollingIntervalMs(_configuration));
                }
            }
        }
    }

    private bool EnsureDiscordClientLocked(bool forceRecreate)
    {
        if (forceRecreate)
            TeardownDiscordClientLocked();

        if (_discordClient != null && !_discordClient.IsDisposed)
            return true;

        var appId = _configuration.DiscordApplicationId?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(appId))
        {
            _logger.WriteLine($"[{_modConfig.ModId}] Discord Application ID is empty. Configure one in Reloaded-II.", Color.Orange);
            _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(ReconnectDelaySeconds);
            return false;
        }

        try
        {
            var client = new DiscordRpcClient(appId)
            {
                Logger = new ReloadedDiscordLogger(_logger, _modConfig.ModId, () => _configuration.DebugLogging)
            };

            client.OnReady += (_, args) =>
            {
                _logger.WriteLine($"[{_modConfig.ModId}] Connected to Discord as {args.User.Username}.");
                lock (_syncLock)
                {
                    if (_isDisposed || _isSuspended || !_configuration.EnableRpc || !ReferenceEquals(_discordClient, client))
                        return;

                    _lastPresenceFingerprint = string.Empty;
                    _rateLimiter.Reset();
                    if (_lastRenderedState != null)
                        ApplyPresenceLocked(_lastRenderedState, forceImmediate: true);
                    else
                        _pollTimer?.Change(0, GetPollingIntervalMs(_configuration));
                }
            };
            client.OnConnectionFailed += (_, args) =>
                LogDebug($"Discord IPC pipe {args.FailedPipe} unavailable; will keep retrying.");
            client.OnError += (_, args) =>
                _logger.WriteLine($"[{_modConfig.ModId}] Discord RPC error ({args.Code}): {args.Message}", Color.Orange);

            if (!client.Initialize())
            {
                client.Dispose();
                _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(ReconnectDelaySeconds);
                return false;
            }

            _discordClient = client;
            _activeAppId = appId;
            _lastPresenceFingerprint = string.Empty;
            _lastRenderedState = null;
            _lastRenderedConfig = null;
            _rateLimiter.Reset();
            return true;
        }
        catch (Exception ex)
        {
            _logger.WriteLine($"[{_modConfig.ModId}] Failed to initialize Discord IPC: {ex.Message}", Color.Red);
            _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(ReconnectDelaySeconds);
            return false;
        }
    }

    private void TeardownDiscordClientLocked()
    {
        if (_discordClient == null)
            return;

        try
        {
            if (!_discordClient.IsDisposed)
            {
                _discordClient.ClearPresence();
                _discordClient.Dispose();
            }
        }
        catch (Exception ex)
        {
            LogDebug($"Error disposing Discord IPC client: {ex.Message}");
        }
        finally
        {
            _discordClient = null;
            _activeAppId = string.Empty;
        }
    }

    private void ApplyPresenceLocked(P5RGameState gameState, bool forceImmediate = false)
    {
        if (_discordClient == null || _discordClient.IsDisposed)
            return;

        if (gameState.IsInBattle && _configuration.ShowBattleStatus)
        {
            if (_battleStartUtc == null || (gameState.BattleId != 0 && gameState.BattleId != _lastBattleId))
            {
                _battleStartUtc = DateTime.UtcNow;
                _lastBattleId = gameState.BattleId;
            }
        }
        else
        {
            _battleStartUtc = null;
            _lastBattleId = 0;
        }

        if (!string.IsNullOrEmpty(_lastPresenceFingerprint) &&
            ReferenceEquals(_configuration, _lastRenderedConfig) &&
            gameState == _lastRenderedState &&
            !_rateLimiter.HasPendingUpdate)
        {
            return;
        }

        bool protagonistChanged = _lastRenderedState != null &&
            !string.Equals(gameState.ProtagonistName, _lastRenderedState.ProtagonistName, StringComparison.Ordinal);
        if (protagonistChanged)
            forceImmediate = true;

        var presence = BuildPresence(gameState, _configuration, _sessionStartUtc, _battleStartUtc);
        var fingerprint = ComputeFingerprint(presence);

        _lastRenderedState = gameState;
        _lastRenderedConfig = _configuration;

        if (fingerprint == _lastPresenceFingerprint)
        {
            _rateLimiter.ClearPending();
            return;
        }

        if (!_rateLimiter.TryConsumePush(DateTime.UtcNow, forceImmediate))
            return;

        _discordClient.SetPresence(presence);
        _lastPresenceFingerprint = fingerprint;
        LogDebug($"Updated presence -> Details='{presence.Details}', State='{presence.State}', Large='{presence.Assets?.LargeImageKey}'");
    }

    internal sealed class PresenceRateLimiter
    {
        private readonly TimeSpan _cooldown;
        private DateTime _lastPushUtc = DateTime.MinValue;
        private bool _hasPending;

        public PresenceRateLimiter(TimeSpan cooldown) => _cooldown = cooldown;

        public bool HasPendingUpdate => _hasPending;

        public bool TryConsumePush(DateTime nowUtc, bool forceImmediate)
        {
            if (!forceImmediate && _lastPushUtc != DateTime.MinValue && (nowUtc - _lastPushUtc) < _cooldown)
            {
                _hasPending = true;
                return false;
            }

            _lastPushUtc = nowUtc;
            _hasPending = false;
            return true;
        }

        public void ClearPending() => _hasPending = false;

        public void Reset()
        {
            _lastPushUtc = DateTime.MinValue;
            _hasPending = false;
        }
    }

    internal static RichPresence BuildPresence(
        P5RGameState state,
        Config config,
        DateTime sessionStartUtc,
        DateTime? battleStartUtc)
    {
        bool maskSpoilers = config.HideSpoilers &&
            (state.IsSpoilerArea || state.IsThirdSemester || (state.IsStoryBoss && !state.IsInPalace && !state.IsInMementos));
        bool showBattle = config.ShowBattleStatus && state.IsInBattle;
        bool minimal = config.DisplayStyle == PresenceDisplayStyle.Minimal;

        string dateText = ResolveDateText(state, config, maskSpoilers);
        string dayOfWeekText = ResolveDayOfWeekText(state, config, maskSpoilers);
        string timeText = ResolveTimeText(state, config, maskSpoilers);
        string weatherText = !minimal && config.ShowWeather && !maskSpoilers
            ? P5RStateReader.FormatWeather(state.Weather)
            : string.Empty;

        string palaceText = ResolvePalaceText(state, config, maskSpoilers);
        string floorText = minimal ? string.Empty : ResolveFloorText(state, config, maskSpoilers);
        string locationText = ResolveLocationText(state, config, maskSpoilers, showBattle);
        string levelText = !minimal && config.ShowPlayerLevel && state.PlayerLevel > 0
            ? state.PlayerLevel.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        bool showYenValue = state.HasPlayerStats ? state.Yen >= 0 : state.Yen > 0;
        string yenText = !minimal && config.ShowYen && showYenValue
            ? $"¥{state.Yen:N0}"
            : string.Empty;
        string protagonistText = !minimal && config.ShowProtagonistName && !string.IsNullOrWhiteSpace(state.ProtagonistName)
            ? state.ProtagonistName
            : string.Empty;
        string firstNameText = !minimal && config.ShowProtagonistName && !string.IsNullOrWhiteSpace(state.ProtagonistFirstName)
            ? state.ProtagonistFirstName
            : string.Empty;
        string lastNameText = !minimal && config.ShowProtagonistName && !string.IsNullOrWhiteSpace(state.ProtagonistLastName)
            ? state.ProtagonistLastName
            : string.Empty;
        string activityText = ResolveActivityText(state, maskSpoilers, showBattle);

        var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Date"] = dateText,
            ["DayOfWeek"] = dayOfWeekText,
            ["TimeOfDay"] = timeText,
            ["Weather"] = weatherText,
            ["Location"] = locationText,
            ["Palace"] = palaceText,
            ["Floor"] = floorText,
            ["Level"] = levelText,
            ["Yen"] = yenText,
            ["Protagonist"] = protagonistText,
            ["FirstName"] = firstNameText,
            ["LastName"] = lastNameText,
            ["Activity"] = activityText
        };

        var (detailsTemplate, stateTemplate) = SelectTemplates(state, config, maskSpoilers, showBattle);

        string? details = SanitizeDiscordText(ApplyTemplate(detailsTemplate, tokens));
        string? bottomState = SanitizeDiscordText(ApplyTemplate(stateTemplate, tokens));

        Assets? assets = null;
        if (config.ShowLargeImage)
        {
            assets = new Assets
            {
                LargeImageKey = string.IsNullOrWhiteSpace(config.LargeImageAssetKey)
                    ? "p5r_logo"
                    : config.LargeImageAssetKey.Trim(),
                LargeImageText = SanitizeDiscordText(ApplyTemplate(config.LargeImageTextFormat, tokens))
            };
        }

        Timestamps? timestamps = null;
        if (config.ShowElapsedTimestamp)
        {
            DateTime startUtc = (showBattle && config.ShowBattleElapsedTimestamp && battleStartUtc.HasValue)
                ? battleStartUtc.Value
                : sessionStartUtc;
            timestamps = new Timestamps(startUtc);
        }

        return new RichPresence
        {
            Details = details,
            State = bottomState,
            Assets = assets,
            Timestamps = timestamps
        };
    }

    private static (string DetailsTemplate, string StateTemplate) SelectTemplates(
        P5RGameState state,
        Config config,
        bool maskSpoilers,
        bool showBattle)
    {
        if (state.Activity == P5RActivityKind.MainMenu)
            return ("On the Title Screen", string.Empty);

        if (config.DisplayStyle == PresenceDisplayStyle.Custom)
        {
            if (showBattle)
            {
                string d = maskSpoilers
                    ? HiddenBattleText
                    : (string.IsNullOrWhiteSpace(config.CustomBattleDetailsFormat) ? config.CustomDetailsFormat : config.CustomBattleDetailsFormat);
                string s = string.IsNullOrWhiteSpace(config.CustomBattleStateFormat) ? config.CustomStateFormat : config.CustomBattleStateFormat;
                return (d, s);
            }

            if (state.Activity == P5RActivityKind.Event && maskSpoilers)
                return (HiddenEventText, config.CustomStateFormat);

            if ((state.IsInPalace || state.IsInMementos) && !string.IsNullOrWhiteSpace(config.CustomPalaceDetailsFormat))
                return (config.CustomPalaceDetailsFormat, config.CustomStateFormat);

            return (config.CustomDetailsFormat, config.CustomStateFormat);
        }

        if (showBattle)
        {
            string details = maskSpoilers ? HiddenBattleText : "In Battle - {Location}";
            string bottom = config.DisplayStyle switch
            {
                PresenceDisplayStyle.Minimal => "{Date} - {TimeOfDay}",
                PresenceDisplayStyle.Detailed => "{Date} - {TimeOfDay} | {Protagonist} | Lv. {Level} | {Floor} | {Yen}",
                _ => "{Protagonist} | Lv. {Level} | {Floor} | {Yen}"
            };
            return (details, bottom);
        }

        if (state.Activity is P5RActivityKind.Event or P5RActivityKind.Loading)
        {
            string bottom = config.DisplayStyle switch
            {
                PresenceDisplayStyle.Minimal => "{Date} - {TimeOfDay}",
                PresenceDisplayStyle.Detailed => "{Date} - {TimeOfDay} | {Weather} | {Protagonist} | Lv. {Level} | {Yen}",
                _ => state.IsMetaverseContext
                    ? "{Date} - {TimeOfDay} | {Protagonist} | Lv. {Level} | {Yen}"
                    : "{Date} - {TimeOfDay} | {Weather} | {Protagonist} | Lv. {Level} | {Yen}"
            };
            return ("{Location}", bottom);
        }

        if (state.IsInPalace || state.IsInMementos)
        {
            string details = "{Palace} - {Floor}";
            string bottom = config.DisplayStyle switch
            {
                PresenceDisplayStyle.Minimal => "{Date} - {TimeOfDay}",
                PresenceDisplayStyle.Detailed => "{Date} - {TimeOfDay} | {Weather} | {Protagonist} | Lv. {Level} | {Yen}",
                _ => "{Date} - {TimeOfDay} | {Protagonist} | Lv. {Level} | {Yen}"
            };
            return (details, bottom);
        }

        if (state.Activity == P5RActivityKind.VelvetRoom)
        {
            string bottom = config.DisplayStyle switch
            {
                PresenceDisplayStyle.Minimal => "{Date} - {TimeOfDay}",
                PresenceDisplayStyle.Detailed => "{Date} - {TimeOfDay} | {Weather} | {Protagonist} | Lv. {Level} | {Yen}",
                _ => "{Date} - {TimeOfDay} | {Protagonist} | Lv. {Level} | {Yen}"
            };
            return ("{Location}", bottom);
        }

        string overworldBottom = config.DisplayStyle == PresenceDisplayStyle.Minimal
            ? "{Date} - {TimeOfDay}"
            : "{Date} - {TimeOfDay} | {Weather} | {Protagonist} | Lv. {Level} | {Yen}";

        return ("{Location}", overworldBottom);
    }

    private static string ResolveDateText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (!config.ShowDateAndTime || (maskSpoilers && state.IsThirdSemester) || !state.Date.HasValue)
            return string.Empty;

        string format = config.DateStyle switch
        {
            DateDisplayStyle.DayMonthWithWeekday => "dd/MM (ddd)",
            DateDisplayStyle.MonthNameWithWeekday => "MMM d (ddd)",
            DateDisplayStyle.MonthDayOnly => "MM/dd",
            _ => "MM/dd (ddd)"
        };

        return state.Date.Value.ToString(format, CultureInfo.InvariantCulture);
    }

    private static string ResolveDayOfWeekText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (!config.ShowDateAndTime || (maskSpoilers && state.IsThirdSemester) || !state.DayOfWeek.HasValue)
            return string.Empty;

        return state.DayOfWeek.Value.ToString();
    }

    private static string ResolveTimeText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (!config.ShowDateAndTime || (maskSpoilers && state.IsThirdSemester))
            return string.Empty;

        return P5RStateReader.FormatTimeOfDay(state.TimeOfDay);
    }

    private static string ResolvePalaceText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (state.IsInPalace)
            return (maskSpoilers || !config.ShowPalaceAndMementosFloor) ? HiddenPalaceText : state.PalaceName;

        if (state.IsInMementos)
        {
            if (maskSpoilers || !config.ShowPalaceAndMementosFloor)
                return HiddenMementosText;
            return string.Equals(state.PalaceName, "Mementos", StringComparison.OrdinalIgnoreCase)
                ? "Mementos"
                : $"Mementos: {state.PalaceName}";
        }

        return string.Empty;
    }

    private static string ResolveFloorText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (!state.IsInPalace && !state.IsInMementos)
            return string.Empty;

        return (maskSpoilers || !config.ShowPalaceAndMementosFloor) ? string.Empty : state.FloorName;
    }

    private static string ResolveLocationText(P5RGameState state, Config config, bool maskSpoilers, bool showBattle)
    {
        if (state.Activity == P5RActivityKind.MainMenu)
            return "Title Screen";

        if (state.Activity == P5RActivityKind.Loading)
            return string.IsNullOrWhiteSpace(state.LocationName) ? "Take Your Time..." : state.LocationName;

        if (state.Activity == P5RActivityKind.Event)
        {
            if (maskSpoilers)
                return HiddenEventText;
            return string.IsNullOrWhiteSpace(state.LocationName) ? HiddenEventText : state.LocationName;
        }

        if (state.IsInPalace)
        {
            if (maskSpoilers || !config.ShowPalaceAndMementosFloor)
                return showBattle ? string.Empty : HiddenPalaceText;
            return state.LocationName;
        }

        if (state.IsInMementos)
        {
            if (maskSpoilers || !config.ShowPalaceAndMementosFloor)
                return showBattle ? string.Empty : HiddenMementosText;
            return state.LocationName;
        }

        if (state.Activity == P5RActivityKind.VelvetRoom)
            return "Velvet Room";

        if (state.Activity == P5RActivityKind.Battle)
        {
            if (!showBattle)
                return config.ShowOverworldLocation ? "Metaverse" : HiddenLocationText;
            return maskSpoilers ? HiddenBattleText : state.LocationName;
        }

        if (!config.ShowOverworldLocation || (config.HideSpoilers && state.IsSpoilerArea))
            return HiddenLocationText;

        return state.LocationName;
    }

    private static string ResolveActivityText(P5RGameState state, bool maskSpoilers, bool showBattle)
    {
        if (showBattle)
            return maskSpoilers ? HiddenBattleText : "In Battle";

        return state.Activity switch
        {
            P5RActivityKind.MainMenu => "Main Menu",
            P5RActivityKind.VelvetRoom => "Velvet Room",
            P5RActivityKind.SafeRoom => "Safe Room",
            P5RActivityKind.Palace => maskSpoilers ? HiddenPalaceText : "Palace Infiltration",
            P5RActivityKind.Mementos => maskSpoilers ? HiddenMementosText : "Mementos",
            P5RActivityKind.Event => HiddenEventText,
            P5RActivityKind.Overworld => "Daily Life",
            _ => "Playing Persona 5 Royal"
        };
    }

    private static readonly Regex TokenRegex = new(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);
    private static readonly Regex EmptyLevelTokenRegex = new(@"\bLv\.?\s*\{Level\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex EmptyParensRegex = new(@"\(\s*\)", RegexOptions.Compiled);
    private static readonly Regex EmptyLevelRegex = new(@"\bLv\.\s*(?=$|[|\-•)])", RegexOptions.Compiled);
    private static readonly Regex DuplicateSeparatorRegex = new(@"(?:\s*[|\-•]\s*){2,}", RegexOptions.Compiled);
    private static readonly Regex EdgeSeparatorRegex = new(@"^\s*[|\-•:]+\s*|\s*[|\-•:]+\s*$", RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);

    internal static string ApplyTemplate(string? template, IReadOnlyDictionary<string, string> tokens)
    {
        if (string.IsNullOrWhiteSpace(template))
            return string.Empty;

        string working = (!tokens.TryGetValue("Level", out var lv) || string.IsNullOrWhiteSpace(lv))
            ? EmptyLevelTokenRegex.Replace(template, string.Empty)
            : template;

        string replaced = TokenRegex.Replace(working, match =>
            tokens.TryGetValue(match.Groups[1].Value, out var value) ? value ?? string.Empty : string.Empty);

        // Strip empty wrappers and dangling separators when toggles hide individual tokens.
        replaced = EmptyParensRegex.Replace(replaced, string.Empty);
        replaced = EmptyLevelRegex.Replace(replaced, string.Empty);
        replaced = DuplicateSeparatorRegex.Replace(replaced, " | ");
        replaced = EdgeSeparatorRegex.Replace(replaced, string.Empty);
        replaced = MultiSpaceRegex.Replace(replaced, " ").Trim();
        return replaced;
    }

    /// <summary>
    /// Discord IPC rejects non-empty strings under 2 chars or over 128 UTF-8 bytes with StringOutOfRangeException.
    /// </summary>
    internal static string? SanitizeDiscordText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string trimmed = value.Trim();
        // DiscordRPC setters call .Trim() internally, so pad 1-char strings with a non-whitespace zero-width space.
        if (trimmed.Length == 1)
            trimmed += "\u200B";

        if (Encoding.UTF8.GetByteCount(trimmed) <= DiscordMaxUtf8Bytes)
            return trimmed;

        const string ellipsis = "...";
        int maxBytes = DiscordMaxUtf8Bytes - Encoding.UTF8.GetByteCount(ellipsis);
        var sb = new StringBuilder();
        int currentBytes = 0;

        // Iterate by Rune so UTF-16 surrogate pairs (emoji, rare CJK) are never split mid-character.
        foreach (Rune rune in trimmed.EnumerateRunes())
        {
            int runeBytes = rune.Utf8SequenceLength;
            if (currentBytes + runeBytes > maxBytes)
                break;

            sb.Append(rune);
            currentBytes += runeBytes;
        }

        return sb.Append(ellipsis).ToString();
    }

    private static string ComputeFingerprint(RichPresence p) =>
        $"{p.Details}\u001f{p.State}\u001f{p.Assets?.LargeImageKey}\u001f{p.Assets?.LargeImageText}\u001f{p.Timestamps?.StartUnixMilliseconds}";

    private static int GetPollingIntervalMs(Config config) =>
        Math.Clamp(config.UpdateIntervalSeconds, MinIntervalSeconds, MaxIntervalSeconds) * 1000;

    private void LogDebug(string message)
    {
        if (_configuration.DebugLogging)
            _logger.WriteLine($"[{_modConfig.ModId}] {message}");
    }

    public override bool CanSuspend() => true;
    public override bool CanUnload() => true;

    public override void Suspend()
    {
        lock (_syncLock)
        {
            _isSuspended = true;
            Interlocked.Exchange(ref _awaitingFieldLoadRetries, 0);
            _pollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            if (_discordClient != null && !_discordClient.IsDisposed)
                _discordClient.ClearPresence();
            _lastPresenceFingerprint = string.Empty;
        }
        _logger.WriteLine($"[{_modConfig.ModId}] Suspended.");
    }

    public override void Resume()
    {
        lock (_syncLock)
        {
            _isSuspended = false;
            _sessionStartUtc = DateTime.UtcNow;
            _lastPresenceFingerprint = string.Empty;
            _lastRenderedState = null;
            _lastRenderedConfig = null;
            _rateLimiter.Reset();
            Interlocked.Exchange(ref _immediatePollRequested, 1);
            if (_configuration.EnableRpc)
                _pollTimer?.Change(0, GetPollingIntervalMs(_configuration));
        }
        _logger.WriteLine($"[{_modConfig.ModId}] Resumed.");
    }

    public override void Unload() => Disposing();

    public override void Disposing()
    {
        lock (_syncLock)
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            _stateReader.SequenceTransitionDetected -= OnSequenceTransitionDetected;
            _pollTimer?.Dispose();
            _pollTimer = null;
            TeardownDiscordClientLocked();
            _stateReader.Dispose();
        }
        _logger.WriteLine($"[{_modConfig.ModId}] Unloaded.");
    }

    /// <summary>
    /// Parameterless constructor required by Reloaded-II's Startup template before StartEx instantiates the real mod.
    /// </summary>
    public Mod()
    {
        _modLoader = null!;
        _logger = null!;
        _modConfig = null!;
        _configuration = new Config();
        _stateReader = null!;
    }

    private sealed class ReloadedDiscordLogger : DiscordRPC.Logging.ILogger
    {
        private readonly Reloaded.Mod.Interfaces.ILogger _logger;
        private readonly string _modId;
        private readonly Func<bool> _isDebugEnabled;

        public LogLevel Level { get; set; } = LogLevel.Warning;

        public ReloadedDiscordLogger(Reloaded.Mod.Interfaces.ILogger logger, string modId, Func<bool> isDebugEnabled)
        {
            _logger = logger;
            _modId = modId;
            _isDebugEnabled = isDebugEnabled;
        }

        public void Trace(string message, params object[] args)
        {
            // Skip DiscordRPC's verbose per-frame pipe read/write traces to avoid console I/O overhead.
        }

        public void Info(string message, params object[] args)
        {
            if (_isDebugEnabled())
                _logger.WriteLine($"[{_modId}][Discord] {FormatSafe(message, args)}");
        }

        public void Warning(string message, params object[] args) =>
            _logger.WriteLine($"[{_modId}][Discord] {FormatSafe(message, args)}", Color.Orange);

        public void Error(string message, params object[] args) =>
            _logger.WriteLine($"[{_modId}][Discord] {FormatSafe(message, args)}", Color.Red);

        private static string FormatSafe(string message, object[] args)
        {
            if (args is not { Length: > 0 })
                return message;

            try
            {
                return string.Format(CultureInfo.InvariantCulture, message, args);
            }
            catch (FormatException)
            {
                return message;
            }
        }
    }
}
