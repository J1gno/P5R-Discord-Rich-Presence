using p5rpc.rpc.Configuration;
using Xunit;

namespace p5rpc.rpc.Tests;

public class PresenceTests
{
    private static readonly DateTime SessionStart = new(2026, 4, 18, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime BattleStart = new(2026, 4, 18, 12, 5, 0, DateTimeKind.Utc);

    [Fact]
    public void BuildPresence_Overworld_FormatsTokensAndIcons()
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
            LargeImageKey = "leblanc",
            PlayerLevel = 12
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Cafe Leblanc", presence.Details);
        Assert.Equal("04/18 (Mon) - After School | Rain", presence.State);
        Assert.Equal(config.DefaultLargeImageKey, presence.Assets.LargeImageKey);
        Assert.Null(presence.Assets.SmallImageKey);
    }

    [Fact]
    public void BuildPresence_HideSpoilers_MasksThirdSemesterPalaceAndDate()
    {
        var config = new Config { HideSpoilers = true };
        var resolved = P5RStateReader.ResolveFieldInfo(
            major: 160, minor: 5, sequence: P5RSequenceType.Field,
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
            LargeImageKey = resolved.LargeImageKey
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal(config.HiddenPalaceFallback, presence.Details);
        Assert.Null(presence.State);
        Assert.Equal(config.DefaultLargeImageKey, presence.Assets.LargeImageKey);
        Assert.Null(presence.Assets.SmallImageKey);
    }

    [Fact]
    public void BuildPresence_PrivacyToggles_UseFallbacksWithoutDanglingSeparators()
    {
        var config = new Config
        {
            ShowDateAndTime = false,
            ShowWeather = true,
            ShowOverworldLocation = false,
            HiddenLocationFallback = "Exploring Tokyo"
        };

        var state = new P5RGameState
        {
            IsReady = true,
            Sequence = P5RSequenceType.Field,
            Activity = P5RActivityKind.Overworld,
            Date = new DateOnly(2016, 5, 10),
            TimeOfDay = P5RTimeOfDay.Evening,
            Weather = P5RWeather.PollenWarning,
            LocationName = "Yongen-Jaya",
            LargeImageKey = "yongen_jaya"
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, null);

        Assert.Equal("Exploring Tokyo", presence.Details);
        Assert.Equal("Pollen Warning", presence.State);
        Assert.Equal(config.DefaultLargeImageKey, presence.Assets.LargeImageKey);
    }

    [Fact]
    public void BuildPresence_BattleMode_UsesBattleTemplateAndBattleTimestamp()
    {
        var config = new Config
        {
            HideSpoilers = false,
            ShowBattleStatus = true,
            ShowBattleElapsedTimestamp = true,
            ShowPlayerLevel = true
        };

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
            PlayerLevel = 11,
            LargeImageKey = "battle"
        };

        var presence = Mod.BuildPresence(state, config, SessionStart, BattleStart);

        Assert.Equal("In Battle - Kamoshida's Castle", presence.Details);
        Assert.Equal("Lv. 11 | Area 2", presence.State);
        Assert.Equal(new DiscordRPC.Timestamps(BattleStart).StartUnixMilliseconds, presence.Timestamps.StartUnixMilliseconds);
    }

    [Fact]
    public void ResolveFieldInfo_Sequence4InTokyo_IsOverworldNotBattle()
    {
        var resolved = P5RStateReader.ResolveFieldInfo(
            major: 3, minor: 2, sequence: (P5RSequenceType)4,
            isSafeRoomFlag: false, mementosFloor: 0, isStoryBoss: false, isThirdSemester: false);

        Assert.Equal(P5RActivityKind.Overworld, resolved.Activity);
        Assert.Equal("Cafe Leblanc", resolved.LocationName);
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

    [Fact]
    public void ResolveFieldInfo_ClassifiesVelvetRoomSafeRoomAndMementosDaat()
    {
        var velvet = P5RStateReader.ResolveFieldInfo(10, 3, P5RSequenceType.Field, false, 0, false, false);
        Assert.Equal(P5RActivityKind.VelvetRoom, velvet.Activity);
        Assert.Equal("Velvet Room", velvet.LocationName);
        Assert.False(velvet.IsSpoiler);

        var safeRoom = P5RStateReader.ResolveFieldInfo(151, 91, P5RSequenceType.Field, false, 0, false, false);
        Assert.Equal(P5RActivityKind.SafeRoom, safeRoom.Activity);
        Assert.Equal("Safe Room", safeRoom.FloorName);
        Assert.False(safeRoom.IsSpoiler);

        var daat = P5RStateReader.ResolveFieldInfo(199, 1, P5RSequenceType.Field, false, 4, false, true);
        Assert.Equal(P5RActivityKind.Mementos, daat.Activity);
        Assert.Equal("Path of Da'at", daat.PalaceName);
        Assert.Equal("Area 4", daat.FloorName);
        Assert.True(daat.IsSpoiler);
    }
}
