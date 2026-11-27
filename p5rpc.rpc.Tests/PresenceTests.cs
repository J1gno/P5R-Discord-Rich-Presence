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
            LocationName = "Cafe Leblanc",
            PlayerLevel = 12,
            Yen = 54000
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Cafe Leblanc", presence.Details);
        Assert.Equal("04/18 (Mon) - After School | Rain", presence.State);
        Assert.Equal("p5r_logo", presence.Assets.LargeImageKey);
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
            LocationName = "Shinjuku",
            PlayerLevel = 81,
            Yen = 8046
        };

        var detailed = Mod.BuildPresence(state, new Config { DisplayStyle = PresenceDisplayStyle.Detailed, ShowYen = true }, SessionStart, null);
        Assert.Equal("06/23 (Thu) - After School | Rain | Lv. 81 | ¥8,046", detailed.State);

        var minimal = Mod.BuildPresence(state, new Config { DisplayStyle = PresenceDisplayStyle.Minimal, ShowYen = true }, SessionStart, null);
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
            LocationName = "Cafe Leblanc",
            PlayerLevel = 55,
            Yen = 12000
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Hanging out at Cafe Leblanc", presence.Details);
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
    [InlineData(2, 6, "Shujin Academy - Class 2-D")]
    [InlineData(3, 2, "Cafe Leblanc")]
    [InlineData(5, 1, "Kichijoji")]
    [InlineData(6, 1, "Shinjuku")]
    [InlineData(7, 1, "Akihabara")]
    [InlineData(9, 2, "Yongen-Jaya")]
    [InlineData(11, 5, "Aoyama-Itchome")]
    public void ResolveFieldInfo_OverworldMajors_MatchP5RFieldTable(short major, short minor, string expected)
    {
        var resolved = P5RStateReader.ResolveFieldInfo(
            major, minor, P5RSequenceType.Field,
            isSafeRoomFlag: false, mementosFloor: 0, isStoryBoss: false, isThirdSemester: false);

        Assert.Equal(P5RActivityKind.Overworld, resolved.Activity);
        Assert.Equal(expected, resolved.LocationName);
    }

    [Theory]
    [InlineData(159, 51, "Shido's Cruiser (Safe Room)", P5RActivityKind.SafeRoom, true)]
    [InlineData(160, 2, "Qliphoth World", P5RActivityKind.Palace, true)]
    [InlineData(161, 1, "Depths of Mementos", P5RActivityKind.Palace, true)]
    [InlineData(162, 51, "Maruki's Laboratory (Safe Room)", P5RActivityKind.SafeRoom, true)]
    [InlineData(190, 1, "Mementos", P5RActivityKind.Mementos, false)]
    public void ResolveFieldInfo_LateGamePalacesSafeRoomsAndGenericMementos_ResolveAccurately(
        short major, short minor, string expectedLocation, P5RActivityKind expectedActivity, bool expectedSpoiler)
    {
        var resolved = P5RStateReader.ResolveFieldInfo(
            major, minor, P5RSequenceType.Field,
            isSafeRoomFlag: false, mementosFloor: 0, isStoryBoss: false, isThirdSemester: false);

        Assert.Equal(expectedActivity, resolved.Activity);
        Assert.Equal(expectedLocation, resolved.LocationName);
        Assert.Equal(expectedSpoiler, resolved.IsSpoiler);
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
