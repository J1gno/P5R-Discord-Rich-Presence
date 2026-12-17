using p5rpc.rpc.Template.Configuration;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace p5rpc.rpc.Configuration;

public enum PresenceDisplayStyle
{
    Standard,
    Detailed,
    Minimal,
    Custom
}

public enum DateDisplayStyle
{
    MonthDayWithWeekday,
    DayMonthWithWeekday,
    MonthNameWithWeekday,
    MonthDayOnly
}

public class Config : Configurable<Config>
{
    private const string CatSimple = "1. Simple Settings";
    private const string CatVisibility = "2. What to Show on Discord";
    private const string CatAdvanced = "3. Advanced (Optional)";

    [Category(CatSimple)]
    [Display(Order = 1)]
    [DisplayName("Enable Discord Rich Presence")]
    [Description("Turn Discord Rich Presence on or off while playing Persona 5 Royal. Changes apply immediately in-game.")]
    [DefaultValue(true)]
    public bool EnableRpc { get; set; } = true;

    [Category(CatSimple)]
    [Display(Order = 2)]
    [DisplayName("Display Style")]
    [Description("Standard: Clean layout using your checkboxes below. Detailed: Also shows Weather in Palaces/Mementos and Date/Time in Battles. Minimal: Location & Date/Time only. Custom: Uses the templates in Advanced.")]
    [DefaultValue(PresenceDisplayStyle.Standard)]
    public PresenceDisplayStyle DisplayStyle { get; set; } = PresenceDisplayStyle.Standard;

    [Category(CatSimple)]
    [Display(Order = 3)]
    [DisplayName("Date Format Style")]
    [Description("Pick how dates look on Discord: MonthDayWithWeekday (06/23 (Thu)), DayMonthWithWeekday (23/06 (Thu)), MonthNameWithWeekday (Jun 23 (Thu)), or MonthDayOnly (06/23).")]
    [DefaultValue(DateDisplayStyle.MonthDayWithWeekday)]
    public DateDisplayStyle DateStyle { get; set; } = DateDisplayStyle.MonthDayWithWeekday;

    [Category(CatSimple)]
    [Display(Order = 4)]
    [DisplayName("Hide Story Spoilers")]
    [Description("Replaces late-game Palace names, 3rd Semester dates/areas, Path of Da'at, and story bosses with spoiler-free text so you don't spoil friends.")]
    [DefaultValue(true)]
    public bool HideSpoilers { get; set; } = true;

    [Category(CatSimple)]
    [Display(Order = 5)]
    [DisplayName("Show Playtime Timer")]
    [Description("Displays how long you have been playing Persona 5 Royal on your Discord profile.")]
    [DefaultValue(true)]
    public bool ShowElapsedTimestamp { get; set; } = true;

    [Category(CatSimple)]
    [Display(Order = 6)]
    [DisplayName("Reset Timer During Battles")]
    [Description("When in a battle, shows how long the current fight has lasted instead of total session playtime.")]
    [DefaultValue(false)]
    public bool ShowBattleElapsedTimestamp { get; set; } = false;

    [Category(CatVisibility)]
    [Display(Order = 10)]
    [DisplayName("Show Tokyo Locations")]
    [Description("Shows exact real-world places like Café Leblanc, Shibuya, or Kichijoji. When off, shows 'Exploring Tokyo'.")]
    [DefaultValue(true)]
    public bool ShowOverworldLocation { get; set; } = true;

    [Category(CatVisibility)]
    [Display(Order = 11)]
    [DisplayName("Show Palace & Mementos Details")]
    [Description("Shows which Palace, Safe Room, or Mementos path/floor you are in. When off, shows 'Infiltrating a Palace' or 'Exploring Mementos'.")]
    [DefaultValue(true)]
    public bool ShowPalaceAndMementosFloor { get; set; } = true;

    [Category(CatVisibility)]
    [Display(Order = 12)]
    [DisplayName("Show In-Game Date & Time")]
    [Description("Shows the calendar date and time of day (e.g., After School, Evening).")]
    [DefaultValue(true)]
    public bool ShowDateAndTime { get; set; } = true;

    [Category(CatVisibility)]
    [Display(Order = 13)]
    [DisplayName("Show In-Game Weather")]
    [Description("Shows the current Tokyo weather (e.g., Clear, Rain, Cloudy, Pollen Warning).")]
    [DefaultValue(true)]
    public bool ShowWeather { get; set; } = true;

    [Category(CatVisibility)]
    [Display(Order = 14)]
    [DisplayName("Show Battle Status")]
    [Description("Switches your Discord status to 'In Battle' while fighting Shadows.")]
    [DefaultValue(true)]
    public bool ShowBattleStatus { get; set; } = true;

    [Category(CatVisibility)]
    [Display(Order = 15)]
    [DisplayName("Show Protagonist Name")]
    [Description("Shows your protagonist's in-game name (e.g., Ren Amamiya) on your Discord status. Updates automatically when switching saves.")]
    [DefaultValue(false)]
    public bool ShowProtagonistName { get; set; } = false;

    [Category(CatVisibility)]
    [Display(Order = 16)]
    [DisplayName("Show Joker's Level")]
    [Description("Shows or hides Joker's current level (e.g., Lv. 81) on your Discord status. Turn off for a shorter bottom line.")]
    [DefaultValue(true)]
    public bool ShowPlayerLevel { get; set; } = true;

    [Category(CatVisibility)]
    [Display(Order = 17)]
    [DisplayName("Show Current Yen")]
    [Description("Shows your current Yen balance (e.g., ¥8,466) on the bottom line.")]
    [DefaultValue(false)]
    public bool ShowYen { get; set; } = false;

    [Category(CatVisibility)]
    [Display(Order = 18)]
    [DisplayName("Show Persona 5 Royal Logo")]
    [Description("Shows the Persona 5 Royal artwork on your Discord activity card.")]
    [DefaultValue(true)]
    public bool ShowLargeImage { get; set; } = true;

    [Category(CatAdvanced)]
    [Display(Order = 20)]
    [DisplayName("Update Interval (Seconds)")]
    [Description("How often to check the game for status changes (1-60 seconds). Default: 5. Most users don't need to change this.")]
    [DefaultValue(5)]
    public int UpdateIntervalSeconds { get; set; } = 5;

    [Category(CatAdvanced)]
    [Display(Order = 21)]
    [DisplayName("Custom Top Line (Custom Style Only)")]
    [Description("Only used when Display Style = Custom. Tokens: {Location}, {Palace}, {Floor}, {Date}, {DayOfWeek}, {TimeOfDay}, {Weather}, {Protagonist}, {FirstName}, {LastName}, {Level}, {Yen}, {Activity}.")]
    [DefaultValue("{Location}")]
    public string CustomDetailsFormat { get; set; } = "{Location}";

    [Category(CatAdvanced)]
    [Display(Order = 22)]
    [DisplayName("Custom Bottom Line (Custom Style Only)")]
    [Description("Only used when Display Style = Custom. Tokens: {Location}, {Palace}, {Floor}, {Date}, {DayOfWeek}, {TimeOfDay}, {Weather}, {Protagonist}, {FirstName}, {LastName}, {Level}, {Yen}, {Activity}.")]
    [DefaultValue("{Date} - {TimeOfDay} | {Weather} | Lv. {Level} | {Yen}")]
    public string CustomStateFormat { get; set; } = "{Date} - {TimeOfDay} | {Weather} | Lv. {Level} | {Yen}";

    [Category(CatAdvanced)]
    [Display(Order = 23)]
    [DisplayName("Custom Palace Top Line (Custom Style Only)")]
    [Description("Only used when Display Style = Custom while inside a Palace or Mementos.")]
    [DefaultValue("{Palace} - {Floor}")]
    public string CustomPalaceDetailsFormat { get; set; } = "{Palace} - {Floor}";

    [Category(CatAdvanced)]
    [Display(Order = 24)]
    [DisplayName("Custom Battle Top Line (Custom Style Only)")]
    [Description("Only used when Display Style = Custom while in battle.")]
    [DefaultValue("In Battle - {Location}")]
    public string CustomBattleDetailsFormat { get; set; } = "In Battle - {Location}";

    [Category(CatAdvanced)]
    [Display(Order = 25)]
    [DisplayName("Custom Battle Bottom Line (Custom Style Only)")]
    [Description("Only used when Display Style = Custom while in battle.")]
    [DefaultValue("Lv. {Level} | {Floor}")]
    public string CustomBattleStateFormat { get; set; } = "Lv. {Level} | {Floor}";

    [Category(CatAdvanced)]
    [Display(Order = 26)]
    [DisplayName("Logo Hover Text")]
    [Description("Text shown when hovering over the Persona 5 Royal logo in Discord. Supports {Tokens}.")]
    [DefaultValue("{Location}")]
    public string LargeImageTextFormat { get; set; } = "{Location}";

    [Category(CatAdvanced)]
    [Display(Order = 27)]
    [DisplayName("Discord Application ID")]
    [Description("Leave as default unless you created your own Discord Developer Portal app.")]
    [DefaultValue("1575721357902086244")]
    public string DiscordApplicationId { get; set; } = "1575721357902086244";

    [Category(CatAdvanced)]
    [Display(Order = 28)]
    [DisplayName("Discord Logo Asset Key")]
    [Description("Asset name uploaded in your Discord App's Art Assets. Leave as 'p5r_logo' unless using your own App ID.")]
    [DefaultValue("p5r_logo")]
    public string LargeImageAssetKey { get; set; } = "p5r_logo";

    [Category(CatAdvanced)]
    [Display(Order = 29)]
    [DisplayName("Debug Logging")]
    [Description("Prints diagnostic state & Discord logs to the Reloaded-II console. Leave off unless troubleshooting.")]
    [DefaultValue(false)]
    public bool DebugLogging { get; set; } = false;
}

/// <summary>
/// Required by Reloaded-II's Configurator template to expose Config.json in the launcher UI.
/// </summary>
public class ConfiguratorMixin : ConfiguratorMixinBase
{
}
