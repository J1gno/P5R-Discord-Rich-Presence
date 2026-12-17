using p5rpc.rpc.Configuration;
using Xunit;

namespace p5rpc.rpc.Tests;

public class PresenceTests
{
    private static readonly DateTime SessionStart = new(2026, 4, 18, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime BattleStart = new(2026, 4, 18, 12, 5, 0, DateTimeKind.Utc);

    [Fact]
    public void BuildPresence_StandardOverworld_FormatsCleanly()
    {
        var config = new Config();
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Month = 4,
            Day = 18,
            Date = new DateOnly(2016, 4, 18),
            DayOfWeek = DayOfWeek.Monday,
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Rain,
            LocationName = "Café Leblanc",
            PlayerLevel = 12,
            Yen = 54000
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Café Leblanc", presence.Details);
        Assert.Equal("04/18 (Mon) - After School | Rain | Lv. 12", presence.State);
        Assert.Equal("p5r_logo", presence.Assets.LargeImageKey);
    }

    [Fact]
    public void BuildPresence_ShowPlayerLevelToggle_WorksAcrossAllActivities()
    {
        var overworld = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Date = new DateOnly(2016, 6, 23),
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Rain,
            LocationName = "Café Leblanc",
            PlayerLevel = 81,
            Yen = 8466
        };

        var palace = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Palace,
            Date = new DateOnly(2016, 6, 22),
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            LocationName = "Kaneshiro's Bank",
            PalaceName = "Kaneshiro's Bank",
            FloorName = "Area 1",
            IsInPalace = true,
            PlayerLevel = 81,
            Yen = 8466
        };

        var battle = palace with
        {
            Sequence = P5RSequenceType.Battle,
            Activity = P5RActivityKind.Battle,
            IsInBattle = true
        };

        var levelOn = new Config { ShowPlayerLevel = true, ShowYen = true };
        var levelOff = new Config { ShowPlayerLevel = false, ShowYen = true };

        Assert.Equal("06/23 (Thu) - After School | Rain | Lv. 81 | ¥8,466", Mod.BuildPresence(overworld, levelOn, SessionStart, null).State);
        Assert.Equal("06/23 (Thu) - After School | Rain | ¥8,466", Mod.BuildPresence(overworld, levelOff, SessionStart, null).State);

        Assert.Equal("06/22 (Wed) - After School | Lv. 81 | ¥8,466", Mod.BuildPresence(palace, levelOn, SessionStart, null).State);
        Assert.Equal("06/22 (Wed) - After School | ¥8,466", Mod.BuildPresence(palace, levelOff, SessionStart, null).State);

        Assert.Equal("Lv. 81 | Area 1 | ¥8,466", Mod.BuildPresence(battle, levelOn, SessionStart, BattleStart).State);
        Assert.Equal("Area 1 | ¥8,466", Mod.BuildPresence(battle, levelOff, SessionStart, BattleStart).State);

        var customOff = new Config
        {
            DisplayStyle = PresenceDisplayStyle.Custom,
            ShowPlayerLevel = false,
            CustomStateFormat = "Lv. {Level} Exploring"
        };
        Assert.Equal("Exploring", Mod.BuildPresence(overworld, customOff, SessionStart, null).State);
    }

    [Fact]
    public void BuildPresence_ShowYenEnabled_AppearsImmediatelyInStandardMode()
    {
        var config = new Config { ShowYen = true };
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Month = 6,
            Day = 23,
            Date = new DateOnly(2016, 6, 23),
            DayOfWeek = DayOfWeek.Thursday,
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Rain,
            LocationName = "Kichijoji",
            Yen = 8466
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Kichijoji", presence.Details);
        Assert.Equal("06/23 (Thu) - After School | Rain | ¥8,466", presence.State);
    }

    [Fact]
    public void BuildPresence_DetailedAndMinimalPresets_ChangeDisplayedFields()
    {
        var palace = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Palace,
            Month = 6,
            Day = 23,
            Date = new DateOnly(2016, 6, 23),
            DayOfWeek = DayOfWeek.Thursday,
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Rain,
            LocationName = "Kaneshiro's Bank",
            PalaceName = "Kaneshiro's Bank",
            FloorName = "Area 1",
            IsInPalace = true,
            PlayerLevel = 81,
            Yen = 8046
        };

        var standard = Mod.BuildPresence(palace, new Config { DisplayStyle = PresenceDisplayStyle.Standard, ShowYen = true }, SessionStart, null);
        Assert.Equal("06/23 (Thu) - After School | Lv. 81 | ¥8,046", standard.State);

        var detailed = Mod.BuildPresence(palace, new Config { DisplayStyle = PresenceDisplayStyle.Detailed, ShowYen = true }, SessionStart, null);
        Assert.Equal("06/23 (Thu) - After School | Rain | Lv. 81 | ¥8,046", detailed.State);

        var minimal = Mod.BuildPresence(palace, new Config { DisplayStyle = PresenceDisplayStyle.Minimal, ShowYen = true }, SessionStart, null);
        Assert.Equal("Kaneshiro's Bank", minimal.Details);
        Assert.Equal("06/23 (Thu) - After School", minimal.State);
    }

    [Theory]
    [InlineData(DateDisplayStyle.MonthDayWithWeekday, "06/23 (Thu)")]
    [InlineData(DateDisplayStyle.DayMonthWithWeekday, "23/06 (Thu)")]
    [InlineData(DateDisplayStyle.MonthNameWithWeekday, "Jun 23 (Thu)")]
    [InlineData(DateDisplayStyle.MonthDayOnly, "06/23")]
    public void BuildPresence_DateStyleDropdown_FormatsAllPresets(DateDisplayStyle style, string expectedDate)
    {
        var config = new Config { DateStyle = style, ShowWeather = false };
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Month = 6,
            Day = 23,
            Date = new DateOnly(2016, 6, 23),
            DayOfWeek = DayOfWeek.Thursday,
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            LocationName = "Shinjuku"
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);
        Assert.Equal($"{expectedDate} - After School", presence.State);
    }

    [Fact]
    public void BuildPresence_CustomStyle_UsesCustomTemplates()
    {
        var config = new Config
        {
            DisplayStyle = PresenceDisplayStyle.Custom,
            CustomDetailsFormat = "Hanging out at {Location}",
            CustomStateFormat = "Lv. {Level} | {Yen}",
            ShowYen = true
        };
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            LocationName = "Café Leblanc",
            PlayerLevel = 55,
            Yen = 12000
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Hanging out at Café Leblanc", presence.Details);
        Assert.Equal("Lv. 55 | ¥12,000", presence.State);
    }

    [Fact]
    public void BuildPresence_HideSpoilers_MasksThirdSemesterPalaceAndDate()
    {
        var config = new Config { HideSpoilers = true };
        var resolved = P5RStateReader.ResolveFieldInfo(
            major: 162, minor: 5, sequence: P5RSequenceType.Field,
            isSafeRoomFlag: false, mementosFloor: 0, isStoryBoss: false, isThirdSemester: true);

        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = resolved.Activity,
            Month = 1,
            Day = 20,
            Date = new DateOnly(2017, 1, 20),
            DayOfWeek = DayOfWeek.Friday,
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Snow,
            IsThirdSemester = true,
            LocationName = resolved.LocationName,
            PalaceName = resolved.PalaceName,
            FloorName = resolved.FloorName,
            IsInPalace = resolved.IsInPalace,
            IsSpoilerArea = resolved.IsSpoiler,
            PlayerLevel = 90
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Infiltrating a Palace", presence.Details);
        Assert.Equal("Lv. 90", presence.State);
        Assert.Equal("p5r_logo", presence.Assets.LargeImageKey);
    }

    [Fact]
    public void BuildPresence_PrivacyToggles_CleanlyOmitHiddenFields()
    {
        var config = new Config
        {
            ShowDateAndTime = false,
            ShowWeather = true,
            ShowOverworldLocation = false
        };

        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Date = new DateOnly(2016, 5, 10),
            TimeOfDay = P5RTimeOfDay.Evening,
            Weather = P5RWeather.PollenWarning,
            LocationName = "Yongen-Jaya"
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Exploring Tokyo", presence.Details);
        Assert.Equal("Pollen Warning", presence.State);
    }

    [Fact]
    public void BuildPresence_BattleMode_ShowsLevelFloorAndDefaultSessionTimestamp()
    {
        var config = new Config { HideSpoilers = false };
        Assert.False(config.ShowBattleElapsedTimestamp);

        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Battle,
            Activity = P5RActivityKind.Battle,
            LocationName = "Kamoshida's Castle",
            PalaceName = "Kamoshida's Castle",
            FloorName = "Area 2",
            IsInPalace = true,
            IsInBattle = true,
            PlayerLevel = 11
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, BattleStart);

        Assert.Equal("In Battle - Kamoshida's Castle", presence.Details);
        Assert.Equal("Lv. 11 | Area 2", presence.State);
        Assert.Equal(new DiscordRPC.Timestamps(SessionStart).StartUnixMilliseconds, presence.Timestamps.StartUnixMilliseconds);

        config.ShowBattleElapsedTimestamp = true;
        var withBattleTimer = Mod.BuildPresence(state, config, SessionStart, BattleStart);
        Assert.Equal(new DiscordRPC.Timestamps(BattleStart).StartUnixMilliseconds, withBattleTimer.Timestamps.StartUnixMilliseconds);
    }

    [Fact]
    public void BuildPresence_BattleWithHiddenPalace_DoesNotShowAwkwardPrefix()
    {
        var config = new Config
        {
            HideSpoilers = false,
            ShowBattleStatus = true,
            ShowPalaceAndMementosFloor = false,
            ShowPlayerLevel = true
        };

        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Battle,
            Activity = P5RActivityKind.Battle,
            LocationName = "Kaneshiro's Bank",
            PalaceName = "Kaneshiro's Bank",
            FloorName = "Area 1",
            IsInPalace = true,
            IsInBattle = true,
            PlayerLevel = 81
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, BattleStart);

        Assert.Equal("In Battle", presence.Details);
        Assert.Equal("Lv. 81", presence.State);
    }

    [Fact]
    public void BuildPresence_BattleStatusDisabled_HidesBattleLabel()
    {
        var config = new Config
        {
            HideSpoilers = false,
            ShowBattleStatus = false,
            ShowOverworldLocation = false
        };

        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Battle,
            Activity = P5RActivityKind.Battle,
            LocationName = "Boss Battle",
            IsInBattle = true
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, BattleStart);

        Assert.Equal("Exploring Tokyo", presence.Details);
    }

    [Theory]
    [InlineData(1, 1, "Shibuya - Station Square")]
    [InlineData(1, 5, "Shibuya - Ginza Line Gate")]
    [InlineData(1, 6, "Shibuya - Accessway (Hideout)")]
    [InlineData(2, 6, "Shujin Academy - Class 2-D")]
    [InlineData(2, 16, "Shujin Academy - Counseling Room")]
    [InlineData(3, 2, "Café Leblanc")]
    [InlineData(5, 1, "Kichijoji")]
    [InlineData(6, 1, "Shinjuku")]
    [InlineData(7, 1, "Akihabara")]
    [InlineData(8, 2, "Ginza - Sushi Shop")]
    [InlineData(9, 2, "Yongen-Jaya")]
    [InlineData(10, 12, "Shinjuku - Crossroads")]
    [InlineData(11, 5, "Aoyama-Itchome")]
    [InlineData(13, 15, "Hawaii - Hotel")]
    [InlineData(20, 13, "Maihama - Destinyland")]
    [InlineData(21, 1, "Hometown")]
    [InlineData(22, 1, "Thieves Den")]
    public void ResolveFieldInfo_OverworldMajors_MatchP5RFieldTable(short major, short minor, string expected)
    {
        var resolved = P5RStateReader.ResolveFieldInfo(
            major, minor, P5RSequenceType.Field,
            isSafeRoomFlag: false, mementosFloor: 0, isStoryBoss: false, isThirdSemester: false);

        Assert.Equal(P5RActivityKind.Overworld, resolved.Activity);
        Assert.Equal(expected, resolved.LocationName);
    }

    [Theory]
    [InlineData(150, 2, "Casino", "Escape Route", P5RActivityKind.Palace, false, false, 0)]
    [InlineData(154, 2, "Kaneshiro's Bank", "Front Hall", P5RActivityKind.Palace, false, false, 0)]
    [InlineData(159, 4, "Shido's Cruiser", "Central Passage", P5RActivityKind.Palace, true, false, 0)]
    [InlineData(159, 51, "Shido's Cruiser (Safe Room)", "Safe Room", P5RActivityKind.SafeRoom, true, false, 0)]
    [InlineData(160, 2, "Qliphoth World", "Path to the Grail 1F", P5RActivityKind.Palace, true, false, 0)]
    [InlineData(160, 10, "Velvet Room", "", P5RActivityKind.VelvetRoom, true, false, 0)]
    [InlineData(161, 1, "Depths of Mementos", "Entrance", P5RActivityKind.Palace, true, false, 0)]
    [InlineData(162, 1, "???'s Palace", "Entrance", P5RActivityKind.Palace, true, false, 0)]
    [InlineData(162, 2, "???'s Palace", "Entrance Hall", P5RActivityKind.Palace, true, false, 0)]
    [InlineData(59, 131, "Shido's Cruiser", "Story Area", P5RActivityKind.Palace, true, false, 0)]
    [InlineData(254, 10, "Kaneshiro's Bank", "Center Vault", P5RActivityKind.Battle, false, false, 0)]
    [InlineData(190, 1, "Mementos", "Entrance", P5RActivityKind.Mementos, false, false, 0)]
    [InlineData(191, 1, "Mementos: Path of Qimranut", "Area 1", P5RActivityKind.Mementos, false, false, 1)]
    [InlineData(191, 51, "Mementos: Path of Aiyatsbus", "Area 4", P5RActivityKind.Mementos, false, false, 4)]
    [InlineData(192, 1, "Mementos: Path of Sheriruth", "Area 12", P5RActivityKind.Mementos, true, false, 12)]
    [InlineData(192, 61, "Mementos: Path of Iweleth", "Path End", P5RActivityKind.Mementos, true, false, 0)]
    [InlineData(192, 62, "Mementos: Hall of the Grail", "Final Area", P5RActivityKind.Mementos, true, false, 0)]
    [InlineData(193, 15, "Mementos: Path of Chemdah", "Area 5 (Rest Area)", P5RActivityKind.SafeRoom, false, true, 5)]
    [InlineData(193, 51, "Mementos: Path of Kaitul", "", P5RActivityKind.Mementos, false, false, 0)]
    [InlineData(194, 1, "Mementos: Path of Akzeriyyuth", "Area 8", P5RActivityKind.Mementos, false, false, 8)]
    [InlineData(194, 51, "Mementos: Path of Adyeshach", "Area 9", P5RActivityKind.Mementos, false, false, 9)]
    [InlineData(195, 11, "Mementos: Path of Da'at", "Cognitive Control Room", P5RActivityKind.Mementos, true, false, 16)]
    public void ResolveFieldInfo_LateGamePalacesSafeRoomsAndMementos_ResolveAccurately(
        short major, short minor, string expectedLocation, string expectedFloor,
        P5RActivityKind expectedActivity, bool expectedSpoiler, bool isSafeRoomFlag, int mementosFloor)
    {
        var resolved = P5RStateReader.ResolveFieldInfo(
            major, minor, P5RSequenceType.Field,
            isSafeRoomFlag: isSafeRoomFlag, mementosFloor: mementosFloor, isStoryBoss: false, isThirdSemester: false);

        Assert.Equal(expectedActivity, resolved.Activity);
        Assert.Equal(expectedLocation, resolved.LocationName);
        Assert.Equal(expectedFloor, resolved.FloorName);
        Assert.Equal(expectedSpoiler, resolved.IsSpoiler);
    }

    [Theory]
    [InlineData(191, 1, 66, 1)]
    [InlineData(191, 1, 65, 2)]
    [InlineData(191, 51, 64, 1)]
    [InlineData(191, 51, 63, 2)]
    [InlineData(191, 51, 58, 7)]
    [InlineData(193, 1, 57, 1)]
    [InlineData(193, 1, 50, 8)]
    [InlineData(193, 51, 49, 1)]
    [InlineData(193, 51, 40, 10)]
    [InlineData(194, 1, 39, 1)]
    [InlineData(194, 1, 28, 12)]
    [InlineData(194, 51, 27, 1)]
    [InlineData(194, 51, 15, 13)]
    [InlineData(192, 1, 14, 1)]
    [InlineData(192, 1, 1, 14)]
    [InlineData(195, 1, 12, 12)]
    [InlineData(195, 1, 70, 4)]
    [InlineData(191, 51, 99, 0)]
    [InlineData(194, 1, 63, 0)]
    public void NormalizeMementosFloor_ResolvesCountdownAndBoundsPerPath(
        short major, short minor, int rawFloor, int expectedFloor)
    {
        Assert.Equal(expectedFloor, P5RStateReader.NormalizeMementosFloor(major, minor, rawFloor));
    }

    [Fact]
    public void ResolveFieldInfo_OdaibaPalace_HidesMarukiNameUntilThirdSemesterReveal()
    {
        var oct = P5RStateReader.ResolveFieldInfo(162, 1, P5RSequenceType.Field, false, 0, false, isThirdSemester: false, month: 10, day: 3);
        Assert.Equal("???'s Palace", oct.LocationName);
        Assert.Equal("Entrance", oct.FloorName);
        Assert.True(oct.IsSpoiler);

        var jan2 = P5RStateReader.ResolveFieldInfo(162, 2, P5RSequenceType.Field, false, 0, false, isThirdSemester: true, month: 1, day: 2);
        Assert.Equal("???'s Palace", jan2.LocationName);

        var jan9 = P5RStateReader.ResolveFieldInfo(162, 51, P5RSequenceType.Field, true, 0, false, isThirdSemester: true, month: 1, day: 9);
        Assert.Equal("Maruki's Laboratory (Safe Room)", jan9.LocationName);
        Assert.Equal(P5RActivityKind.SafeRoom, jan9.Activity);
        Assert.True(jan9.IsSpoiler);
    }

    [Fact]
    public void Config_DisplayOrders_PlaceAdvancedCategoryAtVeryBottom()
    {
        var ordered = typeof(Config).GetProperties()
            .Select(p => (
                Category: p.GetCustomAttributes(typeof(System.ComponentModel.CategoryAttribute), false)
                    .OfType<System.ComponentModel.CategoryAttribute>().FirstOrDefault()?.Category,
                Order: p.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.DisplayAttribute), false)
                    .OfType<System.ComponentModel.DataAnnotations.DisplayAttribute>().FirstOrDefault()?.GetOrder()))
            .Where(x => x.Category != null)
            .ToList();

        Assert.All(ordered, x => Assert.True(x.Order.HasValue));
        Assert.Equal(ordered.Count, ordered.Select(x => x.Order!.Value).Distinct().Count());

        var categoryOrder = ordered
            .OrderBy(x => x.Order!.Value)
            .Select(x => x.Category!)
            .Distinct()
            .ToList();

        Assert.Equal(
            new[] { "1. Simple Settings", "2. What to Show on Discord", "3. Advanced (Optional)" },
            categoryOrder);
    }

    [Fact]
    public void DecodeP5RName_SupportsAsciiAtlusJpAndEfigsAccents()
    {
        Assert.Equal("Ren Amamiya", P5RStateReader.DecodeP5RName("Ren Amamiya\0\0"u8));

        byte[] jpEncoded = [0x80, 0xB2, 0x80, 0xC5, 0x80, 0xCE, 0x20, 0x80, 0xA1, 0x00];
        Assert.Equal("Ren A", P5RStateReader.DecodeP5RName(jpEncoded));

        byte[] efigs = [(byte)'R', (byte)'e', (byte)'n', (byte)' ', (byte)'J', (byte)'o', (byte)'s', 0x84, 0x9E, 0x00];
        Assert.Equal("Ren José", P5RStateReader.DecodeP5RName(efigs));

        Assert.Equal(string.Empty, P5RStateReader.DecodeP5RName([0x00, 0x00, 0x00]));
        Assert.Equal(string.Empty, P5RStateReader.DecodeP5RName([0x82, 0x71, 0x82, 0x4F, 0x00]));
        Assert.Equal(string.Empty, P5RStateReader.DecodeP5RName([0x01, 0xFF, (byte)'A', 0x00]));
    }

    [Fact]
    public void ParseProtagonistNameBlock_HidesUnsetOrPlaceholderNamesUntilEntered()
    {
        byte[] empty = new byte[80];
        Assert.Equal((string.Empty, string.Empty, string.Empty), P5RStateReader.ParseProtagonistNameBlock(empty));

        byte[] placeholders = new byte[80];
        "BBB"u8.CopyTo(placeholders);
        "CCC"u8.CopyTo(placeholders.AsSpan(20));
        "AAA"u8.CopyTo(placeholders.AsSpan(40));
        Assert.Equal((string.Empty, string.Empty, string.Empty), P5RStateReader.ParseProtagonistNameBlock(placeholders));

        byte[] partial = new byte[80];
        "Ren"u8.CopyTo(partial.AsSpan(20));
        Assert.Equal((string.Empty, string.Empty, string.Empty), P5RStateReader.ParseProtagonistNameBlock(partial));

        byte[] valid = new byte[80];
        "Amamiya"u8.CopyTo(valid);
        "Ren"u8.CopyTo(valid.AsSpan(20));
        "Ren Amamiya"u8.CopyTo(valid.AsSpan(40));
        Assert.Equal(("Ren Amamiya", "Ren", "Amamiya"), P5RStateReader.ParseProtagonistNameBlock(valid));
    }

    [Fact]
    public void BuildPresence_ShowProtagonistNameToggle_FormatsCleanlyAcrossModes()
    {
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Date = new DateOnly(2016, 6, 23),
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Rain,
            LocationName = "Café Leblanc",
            PlayerLevel = 81,
            ProtagonistName = "Ren Amamiya",
            ProtagonistFirstName = "Ren",
            ProtagonistLastName = "Amamiya"
        };

        var offPresence = Mod.BuildPresence(state, new Config { ShowProtagonistName = false }, SessionStart, null);
        Assert.Equal("06/23 (Thu) - After School | Rain | Lv. 81", offPresence.State);

        var onPresence = Mod.BuildPresence(state, new Config { ShowProtagonistName = true }, SessionStart, null);
        Assert.Equal("06/23 (Thu) - After School | Rain | Ren Amamiya | Lv. 81", onPresence.State);

        var battleState = state with
        {
            Sequence = P5RSequenceType.Battle,
            Activity = P5RActivityKind.Battle,
            IsInBattle = true,
            IsInPalace = true,
            PalaceName = "Kaneshiro's Bank",
            LocationName = "Kaneshiro's Bank",
            FloorName = "Front Hall"
        };
        var battlePresence = Mod.BuildPresence(battleState, new Config { ShowProtagonistName = true }, SessionStart, BattleStart);
        Assert.Equal("Ren Amamiya | Lv. 81 | Front Hall", battlePresence.State);

        var customPresence = Mod.BuildPresence(state, new Config
        {
            DisplayStyle = PresenceDisplayStyle.Custom,
            ShowProtagonistName = true,
            CustomDetailsFormat = "{FirstName} at {Location}",
            CustomStateFormat = "{Protagonist} | Lv. {Level}"
        }, SessionStart, null);
        Assert.Equal("Ren at Café Leblanc", customPresence.Details);
        Assert.Equal("Ren Amamiya | Lv. 81", customPresence.State);
    }

    [Fact]
    public void BuildPresence_OverworldSpoilerAndZeroYen_HandledProperly()
    {
        var odaiba = P5RStateReader.ResolveFieldInfo(12, 28, P5RSequenceType.Field, false, 0, false, false);
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = odaiba.Activity,
            Date = new DateOnly(2016, 10, 3),
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Clear,
            LocationName = odaiba.LocationName,
            IsSpoilerArea = odaiba.IsSpoiler,
            HasPlayerStats = true,
            PlayerLevel = 45,
            Yen = 0
        };

        var masked = Mod.BuildPresence(state, new Config { HideSpoilers = true, ShowYen = true }, SessionStart, null);
        Assert.Equal("Exploring Tokyo", masked.Details);
        Assert.Equal("10/03 (Mon) - After School | Lv. 45 | ¥0", masked.State);

        var unmasked = Mod.BuildPresence(state, new Config { HideSpoilers = false, ShowYen = true }, SessionStart, null);
        Assert.Equal("Odaiba - Construction Site", unmasked.Details);
        Assert.Equal("10/03 (Mon) - After School | Clear | Lv. 45 | ¥0", unmasked.State);
    }

    [Fact]
    public void BuildPresence_TransitionAndCutsceneAfterSpoilerPalace_ShowsTransitionNotPalace()
    {
        var config = new Config { HideSpoilers = true };
        var transition = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.DungeonResult,
            Activity = P5RActivityKind.Loading,
            IsLoading = true,
            IsSpoilerArea = true,
            Date = new DateOnly(2016, 12, 9),
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            LocationName = "Reviewing Infiltration Log",
            PlayerLevel = 99
        };

        var presence = Mod.BuildPresence(transition, config, SessionStart, null);
        Assert.Equal("Reviewing Infiltration Log", presence.Details);

        var cutscene = transition with
        {
            Sequence = P5RSequenceType.Movie,
            Activity = P5RActivityKind.Event,
            IsLoading = false,
            IsSpoilerArea = false,
            LocationName = "Watching an Anime Cutscene"
        };
        var cutscenePresence = Mod.BuildPresence(cutscene, config, SessionStart, null);
        Assert.Equal("Watching an Anime Cutscene", cutscenePresence.Details);
    }

    [Fact]
    public void BuildInheritedBattleState_PreservesPalaceFloorAndSpoilerFlagWhenFieldIsSentinel()
    {
        var palacePrior = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Palace,
            Month = 6,
            Day = 22,
            Date = new DateOnly(2016, 6, 22),
            DayOfWeek = DayOfWeek.Wednesday,
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Cloudy,
            FieldMajor = 154,
            FieldMinor = 2,
            LocationName = "Kaneshiro's Bank",
            PalaceName = "Kaneshiro's Bank",
            FloorName = "Area 2",
            IsInPalace = true,
            PlayerLevel = 81,
            Yen = 8466
        };

        var battleState = P5RStateReader.BuildInheritedBattleState(
            palacePrior, P5RSequenceType.Battle, 6, 22, palacePrior.Date, DayOfWeek.Wednesday,
            P5RTimeOfDay.AfterSchool, P5RWeather.Cloudy, false, false, 81, 8466);

        var presence = Mod.BuildPresence(battleState, new Config { HideSpoilers = false }, SessionStart, BattleStart);
        Assert.Equal("In Battle - Kaneshiro's Bank", presence.Details);
        Assert.Equal("Lv. 81 | Area 2", presence.State);

        var spoilerBattle = P5RStateReader.BuildInheritedBattleState(
            palacePrior with { LocationName = "Shido's Cruiser", PalaceName = "Shido's Cruiser", IsSpoilerArea = true },
            P5RSequenceType.Battle, 12, 9, new DateOnly(2016, 12, 9), DayOfWeek.Friday,
            P5RTimeOfDay.AfterSchool, P5RWeather.Clear, false, false, 99, 0);

        var spoilerPresence = Mod.BuildPresence(spoilerBattle, new Config { HideSpoilers = true }, SessionStart, BattleStart);
        Assert.Equal("In a Battle", spoilerPresence.Details);
        Assert.Equal("Lv. 99", spoilerPresence.State);

        // Velvet Room challenge battle should preserve Velvet Room context instead of generic Metaverse.
        var velvetBattle = P5RStateReader.BuildInheritedBattleState(
            palacePrior with { LocationName = "Velvet Room", PalaceName = string.Empty, FloorName = string.Empty, IsInPalace = false, IsVelvetRoom = true },
            P5RSequenceType.Battle, 6, 22, palacePrior.Date, DayOfWeek.Wednesday,
            P5RTimeOfDay.AfterSchool, P5RWeather.Cloudy, false, false, 81, 0);
        Assert.Equal("In Battle - Velvet Room", Mod.BuildPresence(velvetBattle, new Config { HideSpoilers = false }, SessionStart, BattleStart).Details);

        // Fallback when no prior Palace/Mementos exists must not repeat the word "Battle".
        var genericBattle = P5RStateReader.BuildInheritedBattleState(
            P5RGameState.MainMenuDefault, P5RSequenceType.Battle, 6, 22, palacePrior.Date, DayOfWeek.Wednesday,
            P5RTimeOfDay.AfterSchool, P5RWeather.Cloudy, false, false, 81, 0);
        var genericPresence = Mod.BuildPresence(genericBattle, new Config { HideSpoilers = false }, SessionStart, BattleStart);
        Assert.Equal("In Battle - Metaverse", genericPresence.Details);
    }

    [Fact]
    public void BuildPresence_VelvetRoom_OmitsWeatherInStandardAndShowsInDetailed()
    {
        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.VelvetRoom,
            Date = new DateOnly(2016, 6, 22),
            TimeOfDay = P5RTimeOfDay.AfterSchool,
            Weather = P5RWeather.Cloudy,
            LocationName = "Velvet Room",
            IsVelvetRoom = true,
            PlayerLevel = 81,
            Yen = 8466
        };

        var standard = Mod.BuildPresence(state, new Config { DisplayStyle = PresenceDisplayStyle.Standard }, SessionStart, null);
        Assert.Equal("Velvet Room", standard.Details);
        Assert.Equal("06/22 (Wed) - After School | Lv. 81", standard.State);

        var detailed = Mod.BuildPresence(state, new Config { DisplayStyle = PresenceDisplayStyle.Detailed }, SessionStart, null);
        Assert.Equal("06/22 (Wed) - After School | Cloudy | Lv. 81", detailed.State);
    }

    [Fact]
    public void SanitizeDiscordText_TruncatesOver128Utf8Bytes()
    {
        string longText = new('A', 200);
        string? sanitized = Mod.SanitizeDiscordText(longText);

        Assert.NotNull(sanitized);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(sanitized!) <= 128);
        Assert.EndsWith("...", sanitized);
    }
}
