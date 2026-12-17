using p5rpc.lib.interfaces;
using p5rpc.rpc.Configuration;
using Reloaded.Mod.Interfaces;
using System.Drawing;
using System.Reflection;
using Xunit;
using static p5rpc.lib.interfaces.Sequence;

namespace p5rpc.rpc.Tests;

public class StateReaderFlowTests
{
    private static readonly DateTime SessionStart = new(2026, 6, 22, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime BattleStart = new(2026, 6, 22, 12, 5, 0, DateTimeKind.Utc);

    [Fact]
    public void Palace_PreBossCutscene_IntoBossBattle_IntoPostBattleUnload_PreservesExactPalaceAndFloor()
    {
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            Yen = 8466,
            FieldMajor = 154,
            FieldMinor = 2,
            PrevMajor = 154,
            PrevMinor = 1
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        var config = new Config { HideSpoilers = true, ShowYen = true };

        // 1. Exploring Kaneshiro's Bank - Front Hall (154_2).
        var fieldState = reader.ReadState();
        var fieldPresence = Mod.BuildPresence(fieldState, config, SessionStart, null);
        Assert.Equal("Kaneshiro's Bank - Front Hall", fieldPresence.Details);
        Assert.Equal("06/22 (Wed) - After School | Lv. 81 | ¥8,466", fieldPresence.State);

        // 2. Pre-boss cutscene (seq=7 Event, field=-1_-1): shows Palace scene without leaking Tokyo weather.
        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.PrevMajor = 154;
        harness.PrevMinor = 2;
        harness.SetSequence(P5RSequenceType.Event);

        var eventState = reader.ReadState();
        var eventPresence = Mod.BuildPresence(eventState, config, SessionStart, null);
        Assert.Equal("In a Palace Scene", eventPresence.Details);
        Assert.Equal("06/22 (Wed) - After School | Lv. 81 | ¥8,466", eventPresence.State);

        // 3. Boss Battle starts right after Event (seq=5 Battle, field=-1_-1, boss=1):
        // Early non-spoiler Palace boss must NOT be masked as spoiler, and must retain Front Hall!
        harness.IsBoss = true;
        harness.PrevMajor = -1;
        harness.PrevMinor = -1;
        harness.SetSequence(P5RSequenceType.Battle);

        var battleState = reader.ReadState();
        var battlePresence = Mod.BuildPresence(battleState, config, SessionStart, BattleStart);
        Assert.Equal("In Battle - Kaneshiro's Bank", battlePresence.Details);
        Assert.Equal("Lv. 81 | Front Hall | ¥8,466", battlePresence.State);
        Assert.Equal(1, battleState.BattleId);

        harness.IsBoss = false;
        harness.Yen = 12466;
        harness.SetSequence(P5RSequenceType.Field);

        var postBattleUnload = reader.ReadState();
        var postUnloadPresence = Mod.BuildPresence(postBattleUnload, config, SessionStart, null);
        Assert.Equal(P5RActivityKind.Event, postBattleUnload.Activity);
        Assert.Equal("In a Palace Scene", postUnloadPresence.Details);
        Assert.Equal("06/22 (Wed) - After School | Lv. 81 | ¥12,466", postUnloadPresence.State);

        harness.FieldMajor = 154;
        harness.FieldMinor = 2;
        var reloadedRoom = reader.ReadState();
        Assert.Equal("Kaneshiro's Bank - Front Hall", Mod.BuildPresence(reloadedRoom, config, SessionStart, null).Details);
    }

    [Fact]
    public void SafeRoomExit_ImmediateBattleWithin5Seconds_NeverShowsSafeRoomDuringOrAfterFight()
    {
        var harness = new FakeP5RHarness
        {
            Month = 12,
            Day = 9,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Clear,
            Level = 99,
            Yen = 500000,
            FieldMajor = 159,
            FieldMinor = 51,
            IsSafeRoom = true
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);

        // 1. Inside Shido's Cruiser Safe Room.
        var safeState = reader.ReadState();
        Assert.Equal(P5RActivityKind.SafeRoom, safeState.Activity);
        Assert.Equal("Safe Room", safeState.FloorName);

        // 2a. Player steps into 159_4 (Central Passage) and immediately enters Battle (<5s, Prev=159_4).
        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.IsSafeRoom = false;
        harness.PrevMajor = 159;
        harness.PrevMinor = 4;
        harness.SetSequence(P5RSequenceType.Battle);

        var battleState = reader.ReadState();
        Assert.Equal("Shido's Cruiser", battleState.PalaceName);
        Assert.Equal("Central Passage", battleState.FloorName);
        Assert.True(battleState.IsSpoilerArea);

        // Spoiler mode ON masks Shido's Cruiser; Spoiler mode OFF shows Central Passage.
        Assert.Equal("In a Battle", Mod.BuildPresence(battleState, new Config { HideSpoilers = true }, SessionStart, BattleStart).Details);
        var unmasked = Mod.BuildPresence(battleState, new Config { HideSpoilers = false }, SessionStart, BattleStart);
        Assert.Equal("In Battle - Shido's Cruiser", unmasked.Details);
        Assert.Equal("Lv. 99 | Central Passage", unmasked.State);

        // 2b. Even if FLD_GET_PREV_MAJOR/MINOR still reported 159_51 (Safe Room), "Safe Room" must never appear during or after battle.
        harness.FieldMajor = 159;
        harness.FieldMinor = 51;
        harness.IsSafeRoom = true;
        harness.SetSequence(P5RSequenceType.Field);
        reader.ReadState();

        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.IsSafeRoom = false;
        harness.PrevMajor = 159;
        harness.PrevMinor = 51;
        harness.SetSequence(P5RSequenceType.Battle);

        var fallbackBattle = reader.ReadState();
        Assert.Equal(string.Empty, fallbackBattle.FloorName);
        Assert.Equal(2, fallbackBattle.BattleId);

        harness.SetSequence(P5RSequenceType.Field);
        var postBattleFrame = reader.ReadState();
        Assert.False(postBattleFrame.IsSafeRoom);
        Assert.Equal(P5RActivityKind.Event, postBattleFrame.Activity);
        Assert.Equal("In a Palace Scene", Mod.BuildPresence(postBattleFrame, new Config { HideSpoilers = false }, SessionStart, null).Details);
    }

    [Fact]
    public void HideoutInfiltration_AndMementosBattlefield_AndSub5sExitMetaverse_StayAccurate()
    {
        var harness = new FakeP5RHarness
        {
            Month = 8,
            Day = 10,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.HeatWave,
            Level = 42,
            Yen = 120000,
            FieldMajor = 193,
            FieldMinor = 51,
            MementosFloor = 7,
            PrevMajor = 1,
            PrevMinor = 6
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        var config = new Config { HideSpoilers = false, ShowYen = true };

        // 1. Exploring Mementos: Path of Kaitul - Area 7.
        var memState = reader.ReadState();
        Assert.Equal("Mementos: Path of Kaitul - Area 7", Mod.BuildPresence(memState, config, SessionStart, null).Details);

        // 2. Battle loads generic Mementos battlefield f293_001 (or -1_-1 with Overworld Prev=1_6): must keep Path of Kaitul + Area 7!
        harness.FieldMajor = 293;
        harness.FieldMinor = 1;
        harness.SetSequence(P5RSequenceType.Battle);

        var memBattle = reader.ReadState();
        var memBattlePresence = Mod.BuildPresence(memBattle, config, SessionStart, BattleStart);
        Assert.Equal("In Battle - Mementos: Path of Kaitul", memBattlePresence.Details);
        Assert.Equal("Lv. 42 | Area 7 | ¥120,000", memBattlePresence.State);

        // 3. Player exits Mementos: DungeonResult (<5s between ticks) -> Evening Story Event in Tokyo.
        // Evening event must NOT claim "In a Mementos Scene"!
        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.Time = (int)P5RTimeOfDay.Evening;
        harness.SetSequence(P5RSequenceType.DungeonResult);
        harness.SetSequence(P5RSequenceType.Event);

        var eveningEvent = reader.ReadState();
        Assert.False(eveningEvent.IsMetaverseContext);
        Assert.Equal("In a Story Scene", eveningEvent.LocationName);
    }

    [Fact]
    public void InGameSaveLoad_PreventsHybridSaveBleedAndDetectsSub5SecondLoad()
    {
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            Yen = 12207,
            FieldMajor = 154,
            FieldMinor = 1
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        var initial = reader.ReadState();
        Assert.Equal(6, initial.Month);
        Assert.Equal(81, initial.PlayerLevel);

        // Case A: Mid-Load-Data fade frame (old field 154_1 still active while new date/level/yen already loaded into RAM)
        // holds previous state cleanly instead of flashing a hybrid "Kaneshiro's Bank | 12/09 | Lv. 99".
        harness.Month = 12;
        harness.Day = 9;
        harness.Weather = (int)P5RWeather.Clear;
        harness.Level = 99;
        harness.Yen = 9305390;

        var fadeFrame = reader.ReadState();
        Assert.Equal(6, fadeFrame.Month);
        Assert.Equal(81, fadeFrame.PlayerLevel);
        Assert.Equal("Kaneshiro's Bank", fadeFrame.PalaceName);

        // Save finishes warping to Save B (159_51 Shido Safe Room): FLD_CHECK_SAVE_DATA_LOAD() becomes 1 and STAYS 1
        // for the entire stay in 159_51 until the player walks into a new area — must display Shido Safe Room immediately,
        // NEVER getting stuck on "Take Your Time...".
        harness.SaveDataLoading = 1;
        harness.FieldMajor = 159;
        harness.FieldMinor = 51;
        harness.IsSafeRoom = true;

        var saveB = reader.ReadState();
        Assert.False(saveB.IsLoading);
        Assert.Equal(12, saveB.Month);
        Assert.Equal(9, saveB.Day);
        Assert.Equal(99, saveB.PlayerLevel);
        Assert.Equal("Shido's Cruiser (Safe Room)", saveB.LocationName);

        // Subsequent polls while still standing in 159_51 with FLD_CHECK_SAVE_DATA_LOAD() == 1 must stay on Shido Safe Room.
        var stillStandingInLoadedRoom = reader.ReadState();
        Assert.False(stillStandingInLoadedRoom.IsLoading);
        Assert.Equal("Shido's Cruiser (Safe Room)", stillStandingInLoadedRoom.LocationName);

        // Case B: Fast SSD (<5s) Load between two saves in the EXACT same room (Café Leblanc 3_2, 6/22 -> 11/15) with same level/yen.
        harness.SaveDataLoading = 0;
        harness.FieldMajor = 3;
        harness.FieldMinor = 2;
        harness.IsSafeRoom = false;
        harness.Month = 6;
        harness.Day = 22;
        reader.ReadState();

        harness.Month = 11;
        harness.Day = 15;
        harness.SaveDataLoading = 1;
        harness.SetSequence(P5RSequenceType.Load);
        harness.SetSequence(P5RSequenceType.Field);

        var sameRoomLoaded = reader.ReadState();
        Assert.False(sameRoomLoaded.IsLoading);
        Assert.Equal(11, sameRoomLoaded.Month);
        Assert.Equal(15, sameRoomLoaded.Day);
        Assert.Equal("Café Leblanc", sameRoomLoaded.LocationName);
    }

    [Fact]
    public void SeamlessPalaceFieldBattle_SequenceStaysField_DetectsBattleAndRestoresAfterFight()
    {
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            Yen = 12919,
            FieldMajor = 154,
            FieldMinor = 2
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        var config = new Config { HideSpoilers = false, ShowYen = true };

        // 1. Exploring Kaneshiro's Bank - Front Hall.
        var exploring = reader.ReadState();
        Assert.Equal("Kaneshiro's Bank - Front Hall", Mod.BuildPresence(exploring, config, SessionStart, null).Details);

        // 2. Seamless Palace trash battle (CALL_FIELDBATTLE): seq stays 4(Field) and field stays 154_2,
        // while P5R's "battle" task is active in the task list.
        harness.BattleTaskActive = true;
        var inFight = reader.ReadState();
        var fightPresence = Mod.BuildPresence(inFight, config, SessionStart, BattleStart);
        Assert.True(inFight.IsInBattle);
        Assert.Equal("In Battle - Kaneshiro's Bank", fightPresence.Details);
        Assert.Equal("Lv. 81 | Front Hall | ¥12,919", fightPresence.State);
        Assert.Equal(1, inFight.BattleId);

        // 3. Battle ends: "battle" task disappears, Yen increases.
        harness.BattleTaskActive = false;
        harness.Yen = 13515;
        var afterFight = reader.ReadState();
        var afterPresence = Mod.BuildPresence(afterFight, config, SessionStart, null);
        Assert.False(afterFight.IsInBattle);
        Assert.Equal("Kaneshiro's Bank - Front Hall", afterPresence.Details);
        Assert.Equal("06/22 (Wed) - After School | Lv. 81 | ¥13,515", afterPresence.State);
    }

    [Theory]
    [InlineData(151, 2, 151, 3, "Kamoshida's Castle", "West Building 2F", false)]
    [InlineData(153, 1, 153, 5, "Madarame's Museum", "Central Garden", false)]
    [InlineData(155, 2, 155, 3, "Futaba's Pyramid", "Chamber of Guilt", false)]
    [InlineData(156, 1, 156, 8, "Okumura's Spaceport", "Production Line", false)]
    [InlineData(157, 4, 157, 15, "Niijima's Casino", "Battle Arena", true)]
    [InlineData(159, 1, 159, 4, "Shido's Cruiser", "Central Passage", true)]
    [InlineData(160, 1, 160, 3, "Qliphoth World", "Path to the Grail 2F", true)]
    [InlineData(161, 1, 161, 4, "Depths of Mementos", "Cavernous Void", true)]
    [InlineData(162, 2, 162, 5, "???'s Palace", "Garden of Eden", true)]
    public void SeamlessFieldBattle_AcrossAllPalaces_UpdatesRoomEvenIfEnteredUnder5SecondsAgo(
        short startMajor, short startMinor, short fightMajor, short fightMinor,
        string expectedPalace, string expectedRoom, bool expectedSpoiler)
    {
        var harness = new FakeP5RHarness
        {
            Month = 10,
            Day = 15,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Clear,
            Level = 75,
            Yen = 250000,
            FieldMajor = startMajor,
            FieldMinor = startMinor
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        reader.ReadState();

        // Player walks into a new room and immediately engages a seamless FIELDBATTLE (<5s):
        // must show the NEW room (never overwritten by the previous room's snapshot).
        harness.FieldMajor = fightMajor;
        harness.FieldMinor = fightMinor;
        harness.BattleTaskActive = true;

        var battleState = reader.ReadState();
        Assert.True(battleState.IsInBattle);
        Assert.Equal(expectedSpoiler, battleState.IsSpoilerArea);

        var unmasked = Mod.BuildPresence(battleState, new Config { HideSpoilers = false, ShowYen = true }, SessionStart, BattleStart);
        Assert.Equal($"In Battle - {expectedPalace}", unmasked.Details);
        Assert.Equal($"Lv. 75 | {expectedRoom} | ¥250,000", unmasked.State);

        var masked = Mod.BuildPresence(battleState, new Config { HideSpoilers = true, ShowYen = true }, SessionStart, BattleStart);
        Assert.Equal(expectedSpoiler ? "In a Battle" : $"In Battle - {expectedPalace}", masked.Details);
    }

    [Fact]
    public void SeamlessFieldBattle_InMementos_KeepsLivePathAndFloorNumber()
    {
        var harness = new FakeP5RHarness
        {
            Month = 9,
            Day = 10,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Clear,
            Level = 55,
            Yen = 180000,
            FieldMajor = 193,
            FieldMinor = 1,
            MementosFloor = 4
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        reader.ReadState();

        // Player drives into Path of Kaitul (193_51, Area 9) and hits a Shadow immediately (<5s) in a seamless battle.
        harness.FieldMajor = 193;
        harness.FieldMinor = 51;
        harness.MementosFloor = 9;
        harness.BattleTaskActive = true;

        var battle = reader.ReadState();
        var presence = Mod.BuildPresence(battle, new Config { HideSpoilers = false, ShowYen = true }, SessionStart, BattleStart);
        Assert.True(battle.IsInBattle);
        Assert.Equal("In Battle - Mementos: Path of Kaitul", presence.Details);
        Assert.Equal("Lv. 55 | Area 9 | ¥180,000", presence.State);
    }

    [Fact]
    public void MementosCountdownFloors_NormalizeToTruePerPathAreaNumbers()
    {
        var harness = new FakeP5RHarness
        {
            Month = 9,
            Day = 10,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Clear,
            Level = 55,
            Yen = 180000,
            FieldMajor = 191,
            FieldMinor = 51,
            MementosFloor = 63
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        var config = new Config { HideSpoilers = false, ShowYen = true };

        var aiyatsbus = reader.ReadState();
        Assert.Equal(2, aiyatsbus.MementosFloor);
        Assert.Equal("Mementos: Path of Aiyatsbus - Area 2", Mod.BuildPresence(aiyatsbus, config, SessionStart, null).Details);

        harness.FieldMajor = 194;
        harness.FieldMinor = 1;
        harness.MementosFloor = 39;
        var akzeriyyuth = reader.ReadState();
        Assert.Equal(1, akzeriyyuth.MementosFloor);
        Assert.Equal("Mementos: Path of Akzeriyyuth - Area 1", Mod.BuildPresence(akzeriyyuth, config, SessionStart, null).Details);

        harness.FieldMajor = 192;
        harness.FieldMinor = 1;
        harness.MementosFloor = 14;
        var sheriruth = reader.ReadState();
        Assert.Equal(1, sheriruth.MementosFloor);
        Assert.Equal("Mementos: Path of Sheriruth - Area 1", Mod.BuildPresence(sheriruth, config, SessionStart, null).Details);
    }

    [Fact]
    public void LeavingSafeRoomOrVelvetRoomIntoEvent_NeverFlashesCachedPalaceOnFieldSentinel()
    {
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            Yen = 8466,
            FieldMajor = 154,
            FieldMinor = 1
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader(readYen: true);
        var config = new Config { HideSpoilers = false };

        Assert.Equal("Kaneshiro's Bank - Bank Entrance", Mod.BuildPresence(reader.ReadState(), config, SessionStart, null).Details);

        harness.FieldMajor = 10;
        harness.FieldMinor = 3;
        Assert.Equal("Velvet Room", Mod.BuildPresence(reader.ReadState(), config, SessionStart, null).Details);

        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        var transitionFrame = reader.ReadState();
        Assert.Equal(P5RActivityKind.Event, transitionFrame.Activity);
        Assert.Equal("Consulting the Velvet Room", Mod.BuildPresence(transitionFrame, config, SessionStart, null).Details);

        harness.SetSequence(P5RSequenceType.Event);
        var eventFrame = reader.ReadState();
        Assert.Equal(P5RActivityKind.Event, eventFrame.Activity);
        Assert.Equal("Consulting the Velvet Room", Mod.BuildPresence(eventFrame, config, SessionStart, null).Details);
    }

    [Fact]
    public void DebugLogging_NormalizesFieldBattleSequenceAndSuppressesDuplicateStateLogs()
    {
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            Yen = 12919,
            FieldMajor = 154,
            FieldMinor = 2
        };
        harness.SetSequence(P5RSequenceType.Field);

        var logs = new List<string>();
        using var reader = harness.CreateReader(readYen: true, debugLogSink: logs);

        reader.ReadState();
        reader.ReadState();
        reader.ReadState();
        Assert.Single(logs, l => l.Contains("Raw state ->"));

        harness.BattleTaskActive = true;
        var battle = reader.ReadState();
        reader.ReadState();
        Assert.Equal(P5RSequenceType.Battle, battle.Sequence);
        var rawLogs = logs.Where(l => l.Contains("Raw state ->")).ToList();
        Assert.Equal(2, rawLogs.Count);
        Assert.Contains("seq=5(Battle)", rawLogs[1]);
        Assert.DoesNotContain("seq=4(Battle)", rawLogs[1]);

        harness.BattleTaskActive = false;
        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.SetSequence(P5RSequenceType.Event);
        reader.ReadState();
        reader.ReadState();
        reader.ReadState();
        Assert.Equal(3, logs.Count(l => l.Contains("Raw state ->")));
    }

    [Fact]
    public void PresenceRateLimiter_Enforces15SecondCooldownForPollsAndAllowsImmediateHooks()
    {
        var limiter = new Mod.PresenceRateLimiter(TimeSpan.FromSeconds(15));
        var t0 = new DateTime(2026, 6, 22, 12, 0, 0, DateTimeKind.Utc);

        Assert.True(limiter.TryConsumePush(t0, forceImmediate: false));
        Assert.False(limiter.HasPendingUpdate);

        Assert.False(limiter.TryConsumePush(t0.AddSeconds(5), forceImmediate: false));
        Assert.True(limiter.HasPendingUpdate);

        Assert.False(limiter.TryConsumePush(t0.AddSeconds(10), forceImmediate: false));
        Assert.True(limiter.HasPendingUpdate);

        Assert.True(limiter.TryConsumePush(t0.AddSeconds(15), forceImmediate: false));
        Assert.False(limiter.HasPendingUpdate);

        Assert.True(limiter.TryConsumePush(t0.AddSeconds(17), forceImmediate: true));
        Assert.False(limiter.HasPendingUpdate);
    }

    [Fact]
    public void SequenceHooks_TriggerImmediatelyOnMovie_DeduplicateRepeats_AndDebounceNoneFlapping()
    {
        var now = new DateTime(2026, 6, 22, 12, 0, 0, DateTimeKind.Utc);
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            FieldMajor = 3,
            FieldMinor = 2
        };

        var logs = new List<string>();
        var fired = new List<P5RSequenceType>();
        using var reader = harness.CreateReader(debugLogSink: logs, utcNow: () => now);
        reader.SequenceTransitionDetected += fired.Add;

        harness.SetSequence(P5RSequenceType.Event);
        harness.SetSequence(P5RSequenceType.Event);
        Assert.Single(fired);
        Assert.Equal(P5RSequenceType.Event, fired[0]);
        Assert.Single(logs, l => l.Contains("SequenceChanged -> raw=7(Event)"));

        harness.SetSequence(P5RSequenceType.Movie);
        Assert.Equal(2, fired.Count);
        Assert.Equal(P5RSequenceType.Movie, fired[1]);

        harness.SetSequence(P5RSequenceType.Field);
        Assert.Equal(3, fired.Count);
        harness.SetSequence(P5RSequenceType.None);
        harness.SetSequence(P5RSequenceType.Field);
        harness.SetSequence(P5RSequenceType.None);
        harness.SetSequence(P5RSequenceType.Field);
        Assert.Equal(3, fired.Count);
    }

    [Fact]
    public void TransientCalendar_SuppressedUnder1500MsAndShownOncePersisted()
    {
        var now = new DateTime(2026, 6, 22, 12, 0, 0, DateTimeKind.Utc);
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 81,
            FieldMajor = 3,
            FieldMinor = 2
        };
        harness.SetSequence(P5RSequenceType.Field);

        var fired = new List<P5RSequenceType>();
        using var reader = harness.CreateReader(utcNow: () => now);
        reader.SequenceTransitionDetected += fired.Add;

        var initial = reader.ReadState();
        Assert.Equal("Café Leblanc", initial.LocationName);

        harness.SetSequence(P5RSequenceType.Calendar);
        Assert.Empty(fired);

        now = now.AddMilliseconds(800);
        var transientState = reader.ReadState();
        Assert.Equal("Café Leblanc", transientState.LocationName);
        Assert.NotEqual(P5RSequenceType.Calendar, transientState.Sequence);

        now = now.AddMilliseconds(800);
        var persistedState = reader.ReadState();
        Assert.Equal(P5RSequenceType.Calendar, persistedState.Sequence);
        Assert.Equal("Turning the Calendar", persistedState.LocationName);
    }

    [Fact]
    public void OctoberMysteryPalaceAndPostPalaceOrNextDayEvents_ResolveAccuratelyWithoutDuplicateLogs()
    {
        var harness = new FakeP5RHarness
        {
            Month = 10,
            Day = 2,
            Time = (int)P5RTimeOfDay.Evening,
            Weather = (int)P5RWeather.Cloudy,
            Level = 53,
            FieldMajor = 3,
            FieldMinor = 2
        };
        harness.SetSequence(P5RSequenceType.Field);

        var logs = new List<string>();
        using var reader = harness.CreateReader(debugLogSink: logs);
        var unmasked = new Config { HideSpoilers = false };

        Assert.Equal("Café Leblanc", Mod.BuildPresence(reader.ReadState(), unmasked, SessionStart, null).Details);

        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.Month = 10;
        harness.Day = 3;
        harness.Time = (int)P5RTimeOfDay.Afternoon;
        harness.Weather = (int)P5RWeather.Clear;
        harness.SetSequence(P5RSequenceType.Event, eventMajor: 100, eventMinor: 1);
        var afternoonEvent = reader.ReadState();
        Assert.Equal("In a Story Scene", Mod.BuildPresence(afternoonEvent, unmasked, SessionStart, null).Details);

        int rawLogsBefore = logs.Count(l => l.Contains("Raw state ->"));
        harness.SetSequence(P5RSequenceType.Event, eventMajor: 100, eventMinor: 2);
        reader.ReadState();
        Assert.Equal(rawLogsBefore, logs.Count(l => l.Contains("Raw state ->")));

        harness.Time = (int)P5RTimeOfDay.AfterSchool;
        harness.FieldMajor = 162;
        harness.FieldMinor = 1;
        harness.SetSequence(P5RSequenceType.Field);
        var octPalace = reader.ReadState();
        Assert.Equal("???'s Palace - Entrance", Mod.BuildPresence(octPalace, unmasked, SessionStart, null).Details);

        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.SetSequence(P5RSequenceType.Battle);
        var octBattle = reader.ReadState();
        Assert.Equal("In Battle - ???'s Palace", Mod.BuildPresence(octBattle, unmasked, SessionStart, BattleStart).Details);

        harness.Time = (int)P5RTimeOfDay.Evening;
        harness.SetSequence(P5RSequenceType.Event);
        var eveningAfterPalace = reader.ReadState();
        Assert.False(eveningAfterPalace.IsMetaverseContext);
        Assert.Equal("In a Story Scene", Mod.BuildPresence(eveningAfterPalace, unmasked, SessionStart, null).Details);
    }

    [Fact]
    public void OverworldSteadyPolls_SkipBattleTaskListScan()
    {
        int battleTaskChecks = 0;
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 53,
            FieldMajor = 3,
            FieldMinor = 2,
            OnBattleTaskCheck = () => battleTaskChecks++
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader();
        reader.ReadState();
        int checksAfterInitial = battleTaskChecks;

        reader.ReadState();
        reader.ReadState();
        Assert.Equal(checksAfterInitial, battleTaskChecks);

        harness.FieldMajor = 154;
        harness.FieldMinor = 2;
        reader.ReadState();
        int checksAfterEnteringPalace = battleTaskChecks;
        reader.ReadState();
        Assert.True(battleTaskChecks > checksAfterEnteringPalace);
    }

    [Fact]
    public void SwitchingSavesMidGame_UpdatesProtagonistNameAndClearsStaleEventContext()
    {
        var harness = new FakeP5RHarness
        {
            Month = 6,
            Day = 22,
            Time = (int)P5RTimeOfDay.AfterSchool,
            Weather = (int)P5RWeather.Cloudy,
            Level = 50,
            FieldMajor = 154,
            FieldMinor = 2,
            ProtagonistName = "Ren Amamiya",
            ProtagonistFirstName = "Ren",
            ProtagonistLastName = "Amamiya"
        };
        harness.SetSequence(P5RSequenceType.Field);

        using var reader = harness.CreateReader();
        var config = new Config { ShowProtagonistName = true, HideSpoilers = false };

        var saveA = reader.ReadState();
        Assert.Equal("Ren Amamiya", saveA.ProtagonistName);
        Assert.Equal("06/22 (Wed) - After School | Ren Amamiya | Lv. 50", Mod.BuildPresence(saveA, config, SessionStart, null).State);

        harness.SetSequence(P5RSequenceType.Load);
        reader.ReadState();

        harness.Month = 4;
        harness.Day = 18;
        harness.Level = 12;
        harness.FieldMajor = -1;
        harness.FieldMinor = -1;
        harness.ProtagonistName = "Akira Kurusu";
        harness.ProtagonistFirstName = "Akira";
        harness.ProtagonistLastName = "Kurusu";
        harness.SetSequence(P5RSequenceType.Event);

        var saveBEvent = reader.ReadState();
        Assert.Equal("Akira Kurusu", saveBEvent.ProtagonistName);
        Assert.Equal("In a Story Scene", saveBEvent.LocationName);
        Assert.False(saveBEvent.IsMetaverseContext);

        harness.FieldMajor = 3;
        harness.FieldMinor = 2;
        harness.SaveDataLoading = 1;
        harness.SetSequence(P5RSequenceType.Field);

        var saveBField = reader.ReadState();
        Assert.Equal("Akira Kurusu", saveBField.ProtagonistName);
        Assert.Equal("04/18 (Mon) - After School | Cloudy | Akira Kurusu | Lv. 12", Mod.BuildPresence(saveBField, config, SessionStart, null).State);

        harness.ProtagonistName = "Joker Test";
        harness.ProtagonistFirstName = "Joker";
        harness.ProtagonistLastName = "Test";
        harness.Month = 9;
        harness.Day = 5;
        harness.Level = 65;

        var fadeHold = reader.ReadState();
        Assert.Equal("Akira Kurusu", fadeHold.ProtagonistName);

        var sameRoomSwitch = reader.ReadState();
        Assert.Equal("Joker Test", sameRoomSwitch.ProtagonistName);
        Assert.Equal(65, sameRoomSwitch.PlayerLevel);
    }

    private sealed class FakeP5RHarness : IP5RLib, ISequencer
    {
        public bool Ready { get; set; } = true;
        public bool BattleTaskActive { get; set; }
        public Action? OnBattleTaskCheck { get; set; }
        public string ProtagonistName { get; set; } = string.Empty;
        public string ProtagonistFirstName { get; set; } = string.Empty;
        public string ProtagonistLastName { get; set; } = string.Empty;
        public short FieldMajor { get; set; }
        public short FieldMinor { get; set; }
        public short PrevMajor { get; set; } = -1;
        public short PrevMinor { get; set; } = -1;
        public bool IsSafeRoom { get; set; }
        public int MementosFloor { get; set; }
        public int Month { get; set; }
        public int Day { get; set; }
        public int Time { get; set; }
        public int Weather { get; set; }
        public int Level { get; set; }
        public int Yen { get; set; }
        public bool IsBoss { get; set; }
        public int SaveDataLoading { get; set; }

        private SequenceInfo _seqInfo = new();

        public IFlowCaller FlowCaller { get; }
        public ISequencer Sequencer => this;

        public event SequenceChangedEvent? SequenceChanged;
        public event EventStartedEvent? EventStarted { add { } remove { } }

        public FakeP5RHarness()
        {
            FlowCaller = FlowCallerProxy.Create(this);
        }

        public SequenceInfo GetSequenceInfo() => _seqInfo;

        public void SetSequence(P5RSequenceType seq, int eventMajor = 0, int eventMinor = 0)
        {
            var prev = _seqInfo.CurrentSequence;
            _seqInfo = new SequenceInfo((SequenceType)(int)seq, prev, new Sequence.EventInfo(eventMajor, eventMinor));
            SequenceChanged?.Invoke(_seqInfo);
        }

        public P5RStateReader CreateReader(bool readWeather = true, bool readLevel = true, bool readYen = false, List<string>? debugLogSink = null, Func<DateTime>? utcNow = null) =>
            new(this, null, null, debugLogSink != null ? CapturingLoggerProxy.Create(debugLogSink) : NoOpProxy.CreateLogger(), () => debugLogSink != null, () => readWeather, () => readLevel, () => readYen, baseAddressOverride: (nint)0x10000000, isBattleTaskActiveOverride: () => { OnBattleTaskCheck?.Invoke(); return BattleTaskActive; }, utcNowOverride: utcNow, protagonistNameOverride: () => (ProtagonistName, ProtagonistFirstName, ProtagonistLastName));
    }

    public class FlowCallerProxy : DispatchProxy
    {
        private object? _harnessObj;

        internal static IFlowCaller Create(object harness)
        {
            var proxy = Create<IFlowCaller, FlowCallerProxy>();
            ((FlowCallerProxy)(object)proxy)._harnessObj = harness;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var h = (FakeP5RHarness)_harnessObj!;
            return targetMethod?.Name switch
            {
                nameof(IFlowCaller.Ready) => h.Ready,
                nameof(IFlowCaller.FLD_GET_MAJOR) => (int)h.FieldMajor,
                nameof(IFlowCaller.FLD_GET_MINOR) => (int)h.FieldMinor,
                nameof(IFlowCaller.FLD_GET_PREV_MAJOR) => (int)h.PrevMajor,
                nameof(IFlowCaller.FLD_GET_PREV_MINOR) => (int)h.PrevMinor,
                nameof(IFlowCaller.FLD_CHECK_SAFE_ROOM) => h.IsSafeRoom ? 1 : 0,
                nameof(IFlowCaller.FLD_GET_DNG_LEVEL) => h.MementosFloor,
                nameof(IFlowCaller.FLD_CHECK_BOSS) => h.IsBoss ? 1 : 0,
                nameof(IFlowCaller.FLD_CHECK_SAVE_DATA_LOAD) => h.SaveDataLoading,
                nameof(IFlowCaller.GET_MONTH) => h.Month,
                nameof(IFlowCaller.GET_DAY) => h.Day,
                nameof(IFlowCaller.GET_TIME) => h.Time,
                nameof(IFlowCaller.GET_WEATHER) => h.Weather,
                nameof(IFlowCaller.GET_PC_LEVEL) => h.Level,
                nameof(IFlowCaller.ADD_PC_MONEY) => h.Yen,
                _ => targetMethod?.ReturnType.IsValueType == true ? Activator.CreateInstance(targetMethod.ReturnType) : null
            };
        }
    }

    public class CapturingLoggerProxy : DispatchProxy
    {
        private List<string>? _sink;

        public static ILogger Create(List<string> sink)
        {
            var proxy = Create<ILogger, CapturingLoggerProxy>();
            ((CapturingLoggerProxy)(object)proxy)._sink = sink;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (args is { Length: > 0 } && args[0] is string msg)
                _sink?.Add(msg);
            return targetMethod?.ReturnType != typeof(void) && targetMethod?.ReturnType.IsValueType == true
                ? Activator.CreateInstance(targetMethod.ReturnType)
                : null;
        }
    }

    public class NoOpProxy : DispatchProxy
    {
        public static ILogger CreateLogger() => Create<ILogger, NoOpProxy>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.ReturnType.IsValueType == true ? Activator.CreateInstance(targetMethod.ReturnType) : null;
    }
}
