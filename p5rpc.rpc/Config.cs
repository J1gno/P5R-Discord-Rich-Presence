using p5rpc.rpc.Template.Configuration;
using System.ComponentModel;

namespace p5rpc.rpc.Configuration;

public class Config : Configurable<Config>
{
    private const string CatGeneral = "1. General / Connection";
    private const string CatPrivacy = "2. Privacy & Spoiler Protection";
    private const string CatFormatting = "3. Custom Text Formatting";
    private const string CatVisuals = "4. Visuals & Icons";

    [Category(CatGeneral)]
    [DisplayName("Enable Discord Rich Presence")]
    [Description("Master switch to enable or disable Discord Rich Presence updates in-game.")]
    [DefaultValue(true)]
    public bool EnableRpc { get; set; } = true;

    [Category(CatGeneral)]
    [DisplayName("Discord Application ID")]
    [Description("Dedicated P5R Discord Application ID from the Discord Developer Portal. Replace with your own App ID to use custom art assets.")]
    [DefaultValue("1575721357902086244")]
    public string DiscordApplicationId { get; set; } = "1575721357902086244";

    [Category(CatGeneral)]
    [DisplayName("Polling Interval (ms)")]
    [Description("How frequently game memory is polled and checked for presence updates (milliseconds). Clamped to 1000-60000 ms.")]
    [DefaultValue(5000)]
    public int PollingIntervalMs { get; set; } = 5000;

    [Category(CatGeneral)]
    [DisplayName("Show Elapsed Playtime")]
    [Description("Displays how long your current Persona 5 Royal play session has been running.")]
    [DefaultValue(true)]
    public bool ShowElapsedTimestamp { get; set; } = true;

    [Category(CatGeneral)]
    [DisplayName("Show Battle Elapsed Time")]
    [Description("When in battle, resets the elapsed timestamp to show how long the current battle has lasted.")]
    [DefaultValue(true)]
    public bool ShowBattleElapsedTimestamp { get; set; } = true;

    [Category(CatGeneral)]
    [DisplayName("Reconnect Retry Delay (Seconds)")]
    [Description("Seconds to wait before attempting to reconnect if Discord is not running or IPC disconnects.")]
    [DefaultValue(30)]
    public int ReconnectRetryDelaySeconds { get; set; } = 30;

    [Category(CatGeneral)]
    [DisplayName("Debug Logging")]
    [Description("Writes verbose state, scan, and Discord IPC diagnostics to the Reloaded-II console.")]
    [DefaultValue(false)]
    public bool DebugLogging { get; set; } = false;

    [Category(CatPrivacy)]
    [DisplayName("Hide Spoilers")]
    [Description("Replaces late-game Palace names, 3rd Semester content/dates, Path of Da'at, and story bosses with spoiler-free generic text and icons.")]
    [DefaultValue(true)]
    public bool HideSpoilers { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Current Date & Time")]
    [Description("Displays the in-game calendar date, day of week, and time of day.")]
    [DefaultValue(true)]
    public bool ShowDateAndTime { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Weather")]
    [Description("Displays the current in-game weather condition (e.g., Clear, Rain, Pollen Warning, Heat Wave).")]
    [DefaultValue(true)]
    public bool ShowWeather { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Overworld Location")]
    [Description("Displays specific real-world Tokyo locations (e.g., Cafe Leblanc, Shibuya, Shujin Academy).")]
    [DefaultValue(true)]
    public bool ShowOverworldLocation { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Palace / Mementos Floor")]
    [Description("Displays the active Palace area, Safe Room, or Mementos path and floor number.")]
    [DefaultValue(true)]
    public bool ShowPalaceAndMementosFloor { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Battle Status")]
    [Description("Switches Rich Presence into battle formatting while actively fighting enemies.")]
    [DefaultValue(true)]
    public bool ShowBattleStatus { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Player Level")]
    [Description("Displays Joker's current level when referenced by format tokens.")]
    [DefaultValue(true)]
    public bool ShowPlayerLevel { get; set; } = true;

    [Category(CatPrivacy)]
    [DisplayName("Show Yen")]
    [Description("Displays current Yen when referenced by the {Yen} format token.")]
    [DefaultValue(false)]
    public bool ShowYen { get; set; } = false;

    [Category(CatFormatting)]
    [DisplayName("Date Format")]
    [Description("Standard .NET date format string used for {Date}. Examples: 'MM/dd (ddd)', 'dd/MM', 'MMM d'.")]
    [DefaultValue("MM/dd (ddd)")]
    public string DateFormat { get; set; } = "MM/dd (ddd)";

    [Category(CatFormatting)]
    [DisplayName("Details Format (Top Line)")]
    [Description("Top line template for overworld/general states. Tokens: {Date}, {DayOfWeek}, {TimeOfDay}, {Weather}, {Location}, {Palace}, {Floor}, {Level}, {Yen}, {Activity}.")]
    [DefaultValue("{Location}")]
    public string DetailsFormat { get; set; } = "{Location}";

    [Category(CatFormatting)]
    [DisplayName("State Format (Bottom Line)")]
    [Description("Bottom line template for overworld/general states. Tokens: {Date}, {DayOfWeek}, {TimeOfDay}, {Weather}, {Location}, {Palace}, {Floor}, {Level}, {Yen}, {Activity}.")]
    [DefaultValue("{Date} - {TimeOfDay} | {Weather}")]
    public string StateFormat { get; set; } = "{Date} - {TimeOfDay} | {Weather}";

    [Category(CatFormatting)]
    [DisplayName("Palace / Mementos Details Format")]
    [Description("Top line template when exploring a Palace or Mementos. Leave empty to reuse Details Format.")]
    [DefaultValue("{Palace} - {Floor}")]
    public string PalaceDetailsFormat { get; set; } = "{Palace} - {Floor}";

    [Category(CatFormatting)]
    [DisplayName("Battle Details Format")]
    [Description("Top line template while in active battle (when Show Battle Status is enabled).")]
    [DefaultValue("In Battle - {Location}")]
    public string BattleDetailsFormat { get; set; } = "In Battle - {Location}";

    [Category(CatFormatting)]
    [DisplayName("Battle State Format")]
    [Description("Bottom line template while in active battle (when Show Battle Status is enabled).")]
    [DefaultValue("Lv. {Level} | {Floor}")]
    public string BattleStateFormat { get; set; } = "Lv. {Level} | {Floor}";

    [Category(CatFormatting)]
    [DisplayName("Hidden Overworld Fallback")]
    [Description("Fallback text used for {Location} when Show Overworld Location is disabled.")]
    [DefaultValue("Exploring Tokyo")]
    public string HiddenLocationFallback { get; set; } = "Exploring Tokyo";

    [Category(CatFormatting)]
    [DisplayName("Hidden / Spoiler Palace Fallback")]
    [Description("Fallback text used for {Palace} / {Location} when Palace info is hidden or Hide Spoilers is active.")]
    [DefaultValue("Infiltrating a Palace")]
    public string HiddenPalaceFallback { get; set; } = "Infiltrating a Palace";

    [Category(CatFormatting)]
    [DisplayName("Hidden / Spoiler Mementos Fallback")]
    [Description("Fallback text used when Mementos path/floor is hidden or in a spoiler area.")]
    [DefaultValue("Exploring Mementos")]
    public string HiddenMementosFallback { get; set; } = "Exploring Mementos";

    [Category(CatFormatting)]
    [DisplayName("Hidden / Spoiler Battle Fallback")]
    [Description("Fallback text used for story bosses when Hide Spoilers is enabled or battle context is hidden.")]
    [DefaultValue("In a Battle")]
    public string HiddenBattleFallback { get; set; } = "In a Battle";

    [Category(CatFormatting)]
    [DisplayName("Spoiler / Story Event Fallback")]
    [Description("Fallback text used during story events or 3rd Semester scenes when Hide Spoilers is enabled.")]
    [DefaultValue("Story Event")]
    public string HiddenEventFallback { get; set; } = "Story Event";

    [Category(CatFormatting)]
    [DisplayName("Hidden Date/Time Fallback")]
    [Description("Fallback text used for {Date}/{TimeOfDay} when hidden or masked by Hide Spoilers. Leave empty to omit cleanly.")]
    [DefaultValue("")]
    public string HiddenDateFallback { get; set; } = "";

    [Category(CatFormatting)]
    [DisplayName("Hidden Weather Fallback")]
    [Description("Fallback text used for {Weather} when Show Weather is disabled. Leave empty to omit cleanly.")]
    [DefaultValue("")]
    public string HiddenWeatherFallback { get; set; } = "";

    [Category(CatFormatting)]
    [DisplayName("Hidden Floor Fallback")]
    [Description("Fallback text used for {Floor} when Show Palace / Mementos Floor is disabled. Leave empty to omit cleanly.")]
    [DefaultValue("")]
    public string HiddenFloorFallback { get; set; } = "";

    [Category(CatFormatting)]
    [DisplayName("Hidden Level Fallback")]
    [Description("Fallback text used for {Level} when Show Player Level is disabled. Leave empty to omit cleanly.")]
    [DefaultValue("")]
    public string HiddenLevelFallback { get; set; } = "";

    [Category(CatFormatting)]
    [DisplayName("Hidden Yen Fallback")]
    [Description("Fallback text used for {Yen} when Show Yen is disabled. Leave empty to omit cleanly.")]
    [DefaultValue("")]
    public string HiddenYenFallback { get; set; } = "";

    [Category(CatVisuals)]
    [DisplayName("Show Large Image")]
    [Description("Displays a large artwork asset for the current location, Palace, or title logo.")]
    [DefaultValue(true)]
    public bool ShowLargeImage { get; set; } = true;

    [Category(CatVisuals)]
    [DisplayName("Large Image Tooltip Format")]
    [Description("Hover tooltip template for the Large Image. Supports the same {Tokens} as Details/State.")]
    [DefaultValue("{Location}")]
    public string LargeImageTextFormat { get; set; } = "{Location}";

    [Category(CatVisuals)]
    [DisplayName("Default Large Image Asset Key")]
    [Description("Discord Developer Portal asset key used for the Large Image (upload your logo under this exact key).")]
    [DefaultValue("p5r_logo")]
    public string DefaultLargeImageKey { get; set; } = "p5r_logo";

    [Category(CatVisuals)]
    [DisplayName("Show Small Image")]
    [Description("Displays a small corner badge icon (requires uploading time_*/weather_*/phantom_thief assets in Discord).")]
    [DefaultValue(false)]
    public bool ShowSmallImage { get; set; } = false;

    [Category(CatVisuals)]
    [DisplayName("Small Image Icon Source")]
    [Description("Selects which state drives the small badge icon asset key.")]
    [DefaultValue(SmallImageIconMode.TimeOfDay)]
    public SmallImageIconMode SmallImageMode { get; set; } = SmallImageIconMode.TimeOfDay;

    [Category(CatVisuals)]
    [DisplayName("Small Image Tooltip Format")]
    [Description("Hover tooltip template for the Small Image. Supports the same {Tokens} as Details/State.")]
    [DefaultValue("{TimeOfDay} | {Weather}")]
    public string SmallImageTextFormat { get; set; } = "{TimeOfDay} | {Weather}";
}

public enum SmallImageIconMode
{
    TimeOfDay,
    Weather,
    PhantomThief
}

/// <summary>
/// Required by Reloaded-II's Configurator template to expose Config.json in the launcher UI.
/// </summary>
public class ConfiguratorMixin : ConfiguratorMixinBase
{
}
