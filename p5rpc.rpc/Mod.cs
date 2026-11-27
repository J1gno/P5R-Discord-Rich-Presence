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
    private const int MinPollingMs = 1000;
    private const int MaxPollingMs = 60_000;
    private const int DiscordMaxUtf8Bytes = 128;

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
    private DateTime _nextReconnectAttemptUtc = DateTime.MinValue;
    private string _lastPresenceFingerprint = string.Empty;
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
            () => _configuration.DebugLogging);

        lock (_syncLock)
        {
            if (_configuration.EnableRpc)
                EnsureDiscordClientLocked(forceRecreate: true);

            // Delay the first tick so p5rpc.lib and SharedScans finish startup scans before polling begins.
            int interval = ClampPollingInterval(_configuration.PollingIntervalMs);
            _pollTimer = new Timer(OnPollTick, null, interval, interval);
        }

        _logger.WriteLine($"[{_modConfig.ModId}] Initialized Persona 5 Royal Rich Presence.");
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
                previous.DiscordApplicationId?.Trim(),
                _configuration.DiscordApplicationId?.Trim(),
                StringComparison.Ordinal);

            if (_discordClient == null || appIdChanged)
            {
                _nextReconnectAttemptUtc = DateTime.MinValue;
                EnsureDiscordClientLocked(forceRecreate: true);
            }

            int newInterval = ClampPollingInterval(_configuration.PollingIntervalMs);
            if (ClampPollingInterval(previous.PollingIntervalMs) != newInterval && !_isSuspended)
                _pollTimer?.Change(0, newInterval);

            _lastPresenceFingerprint = string.Empty;
            if (!_isSuspended)
                UpdatePresenceLocked();
        }
    }

    private void OnPollTick(object? state)
    {
        if (!Monitor.TryEnter(_syncLock))
            return;

        try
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

            UpdatePresenceLocked();
        }
        catch (Exception ex)
        {
            LogDebug($"Error during RPC poll tick: {ex.Message}");
        }
        finally
        {
            Monitor.Exit(_syncLock);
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
            ScheduleReconnectLocked();
            return false;
        }

        try
        {
            var client = new DiscordRpcClient(appId)
            {
                Logger = new ReloadedDiscordLogger(_logger, _modConfig.ModId, () => _configuration.DebugLogging)
            };

            client.OnReady += (_, args) =>
                _logger.WriteLine($"[{_modConfig.ModId}] Connected to Discord as {args.User.Username}.");
            client.OnConnectionFailed += (_, args) =>
                LogDebug($"Discord IPC pipe {args.FailedPipe} unavailable; will keep retrying.");
            client.OnError += (_, args) =>
                _logger.WriteLine($"[{_modConfig.ModId}] Discord RPC error ({args.Code}): {args.Message}", Color.Orange);

            if (!client.Initialize())
            {
                client.Dispose();
                ScheduleReconnectLocked();
                return false;
            }

            _discordClient = client;
            _activeAppId = appId;
            _lastPresenceFingerprint = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            _logger.WriteLine($"[{_modConfig.ModId}] Failed to initialize Discord IPC: {ex.Message}", Color.Red);
            ScheduleReconnectLocked();
            return false;
        }
    }

    private void ScheduleReconnectLocked()
    {
        int retrySeconds = Math.Clamp(_configuration.ReconnectRetryDelaySeconds, 5, 300);
        _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(retrySeconds);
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

    private void UpdatePresenceLocked()
    {
        if (_discordClient == null || _discordClient.IsDisposed)
            return;

        var gameState = _stateReader.ReadState();

        if (gameState.IsInBattle && _configuration.ShowBattleStatus)
            _battleStartUtc ??= DateTime.UtcNow;
        else
            _battleStartUtc = null;

        var presence = BuildPresence(gameState, _configuration, _sessionStartUtc, _battleStartUtc);
        var fingerprint = ComputeFingerprint(presence);

        if (fingerprint == _lastPresenceFingerprint)
            return;

        _discordClient.SetPresence(presence);
        _lastPresenceFingerprint = fingerprint;
        LogDebug($"Updated presence -> Details='{presence.Details}', State='{presence.State}', Large='{presence.Assets?.LargeImageKey}', Small='{presence.Assets?.SmallImageKey}'");
    }

    internal static RichPresence BuildPresence(
        P5RGameState state,
        Config config,
        DateTime sessionStartUtc,
        DateTime? battleStartUtc)
    {
        bool maskSpoilers = config.HideSpoilers && (state.IsSpoilerArea || state.IsThirdSemester || state.IsStoryBoss);
        bool showBattle = config.ShowBattleStatus && state.IsInBattle;

        string dateText = ResolveDateText(state, config, maskSpoilers);
        string dayOfWeekText = ResolveDayOfWeekText(state, config, maskSpoilers);
        string timeText = ResolveTimeText(state, config, maskSpoilers);
        string weatherText = config.ShowWeather && !maskSpoilers
            ? P5RStateReader.FormatWeather(state.Weather)
            : config.HiddenWeatherFallback;

        string palaceText = ResolvePalaceText(state, config, maskSpoilers);
        string floorText = ResolveFloorText(state, config, maskSpoilers);
        string locationText = ResolveLocationText(state, config, maskSpoilers);
        string levelText = ResolveLevelText(state, config);
        string yenText = ResolveYenText(state, config);
        string activityText = ResolveActivityText(state, config, maskSpoilers, showBattle);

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
            ["Activity"] = activityText
        };

        string detailsTemplate;
        string stateTemplate;

        if (state.Activity == P5RActivityKind.MainMenu)
        {
            detailsTemplate = "On the Title Screen";
            stateTemplate = string.Empty;
        }
        else if (showBattle)
        {
            detailsTemplate = maskSpoilers
                ? config.HiddenBattleFallback
                : (string.IsNullOrWhiteSpace(config.BattleDetailsFormat) ? config.DetailsFormat : config.BattleDetailsFormat);
            stateTemplate = string.IsNullOrWhiteSpace(config.BattleStateFormat) ? config.StateFormat : config.BattleStateFormat;
        }
        else if (state.Activity == P5RActivityKind.Event && maskSpoilers)
        {
            detailsTemplate = config.HiddenEventFallback;
            stateTemplate = config.StateFormat;
        }
        else if ((state.IsInPalace || state.IsInMementos) && !string.IsNullOrWhiteSpace(config.PalaceDetailsFormat))
        {
            detailsTemplate = config.PalaceDetailsFormat;
            stateTemplate = config.StateFormat;
        }
        else
        {
            detailsTemplate = config.DetailsFormat;
            stateTemplate = config.StateFormat;
        }

        string? details = SanitizeDiscordText(ApplyTemplate(detailsTemplate, tokens));
        string? bottomState = SanitizeDiscordText(ApplyTemplate(stateTemplate, tokens));

        Assets? assets = null;
        if (config.ShowLargeImage || config.ShowSmallImage)
        {
            assets = new Assets();

            if (config.ShowLargeImage)
            {
                assets.LargeImageKey = string.IsNullOrWhiteSpace(config.DefaultLargeImageKey)
                    ? "p5r_logo"
                    : config.DefaultLargeImageKey.Trim();

                assets.LargeImageText = SanitizeDiscordText(ApplyTemplate(config.LargeImageTextFormat, tokens));
            }

            if (config.ShowSmallImage && state.Activity != P5RActivityKind.MainMenu)
            {
                assets.SmallImageKey = ResolveSmallImageKey(state, config, maskSpoilers);
                if (!string.IsNullOrEmpty(assets.SmallImageKey))
                    assets.SmallImageText = SanitizeDiscordText(ApplyTemplate(config.SmallImageTextFormat, tokens));
            }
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

    private static string ResolveDateText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (!config.ShowDateAndTime || (maskSpoilers && state.IsThirdSemester))
            return config.HiddenDateFallback;

        if (!state.Date.HasValue)
            return string.Empty;

        string format = string.IsNullOrWhiteSpace(config.DateFormat) ? "MM/dd (ddd)" : config.DateFormat;
        try
        {
            return state.Date.Value.ToString(format, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return state.Date.Value.ToString("MM/dd", CultureInfo.InvariantCulture);
        }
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
        {
            if (maskSpoilers || !config.ShowPalaceAndMementosFloor)
                return config.HiddenPalaceFallback;
            return state.PalaceName;
        }

        if (state.IsInMementos)
        {
            if (maskSpoilers || !config.ShowPalaceAndMementosFloor)
                return config.HiddenMementosFallback;
            return $"Mementos: {state.PalaceName}";
        }

        return string.Empty;
    }

    private static string ResolveFloorText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (!state.IsInPalace && !state.IsInMementos)
            return string.Empty;

        if (maskSpoilers || !config.ShowPalaceAndMementosFloor)
            return config.HiddenFloorFallback;

        return state.FloorName;
    }

    private static string ResolveLocationText(P5RGameState state, Config config, bool maskSpoilers)
    {
        if (state.Activity == P5RActivityKind.MainMenu)
            return "Title Screen";

        if (state.IsInPalace)
            return (maskSpoilers || !config.ShowPalaceAndMementosFloor) ? config.HiddenPalaceFallback : state.LocationName;

        if (state.IsInMementos)
            return (maskSpoilers || !config.ShowPalaceAndMementosFloor) ? config.HiddenMementosFallback : state.LocationName;

        if (state.Activity == P5RActivityKind.Event)
            return maskSpoilers ? config.HiddenEventFallback : state.LocationName;

        if (state.Activity == P5RActivityKind.VelvetRoom)
            return "Velvet Room";

        if (state.Activity == P5RActivityKind.Battle)
            return maskSpoilers ? config.HiddenBattleFallback : state.LocationName;

        return config.ShowOverworldLocation ? state.LocationName : config.HiddenLocationFallback;
    }

    private static string ResolveLevelText(P5RGameState state, Config config)
    {
        if (!config.ShowPlayerLevel)
            return config.HiddenLevelFallback;

        return state.PlayerLevel > 0 ? state.PlayerLevel.ToString(CultureInfo.InvariantCulture) : string.Empty;
    }

    private static string ResolveYenText(P5RGameState state, Config config)
    {
        if (!config.ShowYen)
            return config.HiddenYenFallback;

        return state.Yen > 0 ? $"¥{state.Yen:N0}" : string.Empty;
    }

    private static string ResolveActivityText(P5RGameState state, Config config, bool maskSpoilers, bool showBattle)
    {
        if (showBattle)
            return maskSpoilers ? config.HiddenBattleFallback : "In Battle";

        return state.Activity switch
        {
            P5RActivityKind.MainMenu => "Main Menu",
            P5RActivityKind.VelvetRoom => "Velvet Room",
            P5RActivityKind.SafeRoom => "Safe Room",
            P5RActivityKind.Palace => maskSpoilers ? config.HiddenPalaceFallback : "Palace Infiltration",
            P5RActivityKind.Mementos => maskSpoilers ? config.HiddenMementosFallback : "Mementos",
            P5RActivityKind.Event => config.HiddenEventFallback,
            P5RActivityKind.Overworld => "Daily Life",
            _ => "Playing Persona 5 Royal"
        };
    }

    private static string? ResolveSmallImageKey(P5RGameState state, Config config, bool maskSpoilers)
    {
        return config.SmallImageMode switch
        {
            SmallImageIconMode.PhantomThief => "phantom_thief",
            SmallImageIconMode.Weather when config.ShowWeather && !maskSpoilers && state.Weather != P5RWeather.Unknown
                => $"weather_{state.Weather.ToString().ToLowerInvariant()}",
            SmallImageIconMode.TimeOfDay when config.ShowDateAndTime && !(maskSpoilers && state.IsThirdSemester) && state.TimeOfDay != P5RTimeOfDay.Unknown
                => $"time_{state.TimeOfDay.ToString().ToLowerInvariant()}",
            _ => null
        };
    }

    private static readonly Regex TokenRegex = new(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);
    private static readonly Regex EmptyParensRegex = new(@"\(\s*\)", RegexOptions.Compiled);
    private static readonly Regex DuplicateSeparatorRegex = new(@"(?:\s*[|\-•]\s*){2,}", RegexOptions.Compiled);
    private static readonly Regex EdgeSeparatorRegex = new(@"^\s*[|\-•:]+\s*|\s*[|\-•:]+\s*$", RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);

    internal static string ApplyTemplate(string? template, IReadOnlyDictionary<string, string> tokens)
    {
        if (string.IsNullOrWhiteSpace(template))
            return string.Empty;

        string replaced = TokenRegex.Replace(template, match =>
            tokens.TryGetValue(match.Groups[1].Value, out var value) ? value ?? string.Empty : string.Empty);

        // Strip empty wrappers and dangling separators when privacy toggles hide individual tokens.
        replaced = EmptyParensRegex.Replace(replaced, string.Empty);
        replaced = Regex.Replace(replaced, @"\bLv\.\s*(?=$|[|\-•)])", string.Empty);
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
        if (trimmed.Length == 1)
            trimmed += " ";

        if (Encoding.UTF8.GetByteCount(trimmed) <= DiscordMaxUtf8Bytes)
            return trimmed;

        const string ellipsis = "...";
        int maxBytes = DiscordMaxUtf8Bytes - Encoding.UTF8.GetByteCount(ellipsis);
        var sb = new StringBuilder();
        int currentBytes = 0;

        foreach (char c in trimmed)
        {
            int charBytes = Encoding.UTF8.GetByteCount(new[] { c });
            if (currentBytes + charBytes > maxBytes)
                break;

            sb.Append(c);
            currentBytes += charBytes;
        }

        return sb.Append(ellipsis).ToString();
    }

    private static string ComputeFingerprint(RichPresence p) =>
        $"{p.Details}\u001f{p.State}\u001f{p.Assets?.LargeImageKey}\u001f{p.Assets?.LargeImageText}\u001f{p.Assets?.SmallImageKey}\u001f{p.Assets?.SmallImageText}\u001f{p.Timestamps?.StartUnixMilliseconds}";

    private static int ClampPollingInterval(int intervalMs) =>
        Math.Clamp(intervalMs, MinPollingMs, MaxPollingMs);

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
            if (_configuration.EnableRpc)
                _pollTimer?.Change(0, ClampPollingInterval(_configuration.PollingIntervalMs));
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
            if (_isDebugEnabled())
                _logger.WriteLine($"[{_modId}][Discord] {FormatSafe(message, args)}");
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

        private static string FormatSafe(string message, object[] args) =>
            args is { Length: > 0 } ? string.Format(CultureInfo.InvariantCulture, message, args) : message;
    }
}
