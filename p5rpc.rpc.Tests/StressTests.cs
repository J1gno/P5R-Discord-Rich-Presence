using p5rpc.rpc.Configuration;
using p5rpc.rpc.Template.Configuration;
using System.Text;
using Xunit;

namespace p5rpc.rpc.Tests;

public class StressTests
{
    private static readonly DateTime SessionStart = new(2026, 6, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime BattleStart = new(2026, 6, 23, 12, 5, 0, DateTimeKind.Utc);

    [Fact]
    public void Stress_BuildPresence_10000RandomizedParallelStates_NeverThrowsOrViolatesDiscordLimits()
    {
        var styles = Enum.GetValues<PresenceDisplayStyle>();
        var dateStyles = Enum.GetValues<DateDisplayStyle>();
        var activities = Enum.GetValues<P5RActivityKind>();
        var times = Enum.GetValues<P5RTimeOfDay>();
        var weathers = Enum.GetValues<P5RWeather>();
        var sequences = Enum.GetValues<P5RSequenceType>();

        string[] spoilerPalaces =
        {
            "Niijima's Casino", "Shido's Cruiser", "Qliphoth World", "Depths of Mementos", "Maruki's Laboratory"
        };

        string[] wildTemplates =
        {
            "", "   ", "X", "{Location}", "{Date} - {TimeOfDay} | {Weather} | {Yen}",
            "Lv. {Level} | {Palace} ({Floor})", "{NonExistent} - | - {Unknown}",
            string.Concat(Enumerable.Repeat("🎭", 80)) + " {Location}",
            new string('¥', 90) + " {Palace}",
            "{{{Location}}} -- | -- ({Floor})"
        };

        Parallel.For(0, 10_000, i =>
        {
            var rng = new Random(i * 7919 + 17);
            bool hideSpoilers = rng.Next(2) == 0;
            bool isSpoiler = rng.Next(3) == 0;
            bool isThirdSem = rng.Next(4) == 0;
            int month = isThirdSem ? rng.Next(1, 4) : rng.Next(4, 13);
            int day = rng.Next(1, 28);
            int year = month >= 4 ? 2016 : 2017;
            var date = new DateOnly(year, month, day);

            string palace = isSpoiler ? spoilerPalaces[rng.Next(spoilerPalaces.Length)] : "Kaneshiro's Bank";
            var activity = activities[rng.Next(activities.Length)];

            var state = new P5RGameState
            {
                IsReady = true,
                Sequence = sequences[rng.Next(sequences.Length)],
                Activity = activity,
                Month = month,
                Day = day,
                Date = date,
                DayOfWeek = date.DayOfWeek,
                TimeOfDay = times[rng.Next(times.Length)],
                IsThirdSemester = isThirdSem,
                Weather = weathers[rng.Next(weathers.Length)],
                LocationName = activity is P5RActivityKind.Palace ? palace : "Shibuya - Station Square",
                PalaceName = activity is P5RActivityKind.Palace ? palace : string.Empty,
                FloorName = activity is P5RActivityKind.Palace ? $"Area {rng.Next(1, 15)}" : string.Empty,
                IsInPalace = activity is P5RActivityKind.Palace or P5RActivityKind.SafeRoom,
                IsInMementos = activity == P5RActivityKind.Mementos,
                IsInBattle = activity == P5RActivityKind.Battle,
                IsStoryBoss = isSpoiler && activity == P5RActivityKind.Battle,
                IsSpoilerArea = isSpoiler,
                PlayerLevel = rng.Next(-5, 110),
                Yen = rng.Next(-100, 10_000_000)
            };

            var config = new Config
            {
                DisplayStyle = styles[rng.Next(styles.Length)],
                DateStyle = dateStyles[rng.Next(dateStyles.Length)],
                HideSpoilers = hideSpoilers,
                ShowElapsedTimestamp = rng.Next(2) == 0,
                ShowBattleElapsedTimestamp = rng.Next(2) == 0,
                ShowOverworldLocation = rng.Next(2) == 0,
                ShowPalaceAndMementosFloor = rng.Next(2) == 0,
                ShowDateAndTime = rng.Next(2) == 0,
                ShowWeather = rng.Next(2) == 0,
                ShowBattleStatus = rng.Next(2) == 0,
                ShowPlayerLevel = rng.Next(2) == 0,
                ShowYen = rng.Next(2) == 0,
                ShowLargeImage = rng.Next(2) == 0,
                UpdateIntervalSeconds = rng.Next(-50, 200),
                CustomDetailsFormat = wildTemplates[rng.Next(wildTemplates.Length)],
                CustomStateFormat = wildTemplates[rng.Next(wildTemplates.Length)],
                CustomPalaceDetailsFormat = wildTemplates[rng.Next(wildTemplates.Length)],
                CustomBattleDetailsFormat = wildTemplates[rng.Next(wildTemplates.Length)],
                CustomBattleStateFormat = wildTemplates[rng.Next(wildTemplates.Length)],
                LargeImageTextFormat = wildTemplates[rng.Next(wildTemplates.Length)]
            };

            var presence = Mod.BuildPresence(state, config, SessionStart, BattleStart);

            AssertValidDiscordString(presence.Details);
            AssertValidDiscordString(presence.State);
            if (presence.Assets != null)
                AssertValidDiscordString(presence.Assets.LargeImageText);

            // When HideSpoilers is enabled, spoiler Palace names must never leak into Details or State.
            if (hideSpoilers && isSpoiler)
            {
                foreach (var sp in spoilerPalaces)
                {
                    Assert.DoesNotContain(sp, presence.Details ?? string.Empty);
                    Assert.DoesNotContain(sp, presence.State ?? string.Empty);
                }
            }

            // When ShowPlayerLevel is disabled, preset modes must never render a dangling "Lv." label.
            if (!config.ShowPlayerLevel && config.DisplayStyle != PresenceDisplayStyle.Custom)
            {
                Assert.DoesNotContain("Lv.", presence.Details ?? string.Empty);
                Assert.DoesNotContain("Lv.", presence.State ?? string.Empty);
            }
        });
    }

    [Fact]
    public void Stress_ResolveFieldInfo_ExhaustiveEdgeValues_NeverThrows()
    {
        short[] majors = { short.MinValue, -1, 0, 1, 2, 3, 5, 6, 7, 9, 10, 11, 151, 154, 159, 160, 161, 162, 190, 191, 199, 250, short.MaxValue };
        short[] minors = { short.MinValue, -1, 0, 1, 2, 3, 51, 59, 102, 130, short.MaxValue };
        var contexts = Enum.GetValues<P5RStateReader.LastFieldContext>();
        var sequences = Enum.GetValues<P5RSequenceType>();

        foreach (short major in majors)
        foreach (short minor in minors)
        foreach (var seq in sequences)
        foreach (var ctx in contexts)
        {
            var info = P5RStateReader.ResolveFieldInfo(
                major, minor, seq, isSafeRoomFlag: false, mementosFloor: 5,
                isStoryBoss: false, isThirdSemester: false, ctx, P5RTimeOfDay.AfterSchool, DayOfWeek.Thursday);

            Assert.False(string.IsNullOrWhiteSpace(info.LocationName));
        }
    }

    [Fact]
    public void Stress_UniqueTransitionAndEventLabels_AreContextAwareAndNonGeneric()
    {
        Assert.Equal("Reviewing Infiltration Log",
            P5RStateReader.ResolveTransitionLabel(P5RSequenceType.DungeonResult, P5RStateReader.LastFieldContext.Palace));
        Assert.Equal("Turning the Calendar",
            P5RStateReader.ResolveTransitionLabel(P5RSequenceType.Calendar, P5RStateReader.LastFieldContext.Leblanc));
        Assert.Equal("Riding the Subway",
            P5RStateReader.ResolveTransitionLabel(P5RSequenceType.Load, P5RStateReader.LastFieldContext.Overworld));
        Assert.Equal("Navigating the Metaverse",
            P5RStateReader.ResolveTransitionLabel(P5RSequenceType.Load, P5RStateReader.LastFieldContext.Palace));
        Assert.Equal("Take Your Time...",
            P5RStateReader.ResolveTransitionLabel(P5RSequenceType.Load, P5RStateReader.LastFieldContext.None));

        Assert.Equal("In a Palace Scene",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.AfterSchool, DayOfWeek.Wednesday, P5RStateReader.LastFieldContext.Palace));
        Assert.Equal("In a Mementos Scene",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.AfterSchool, DayOfWeek.Wednesday, P5RStateReader.LastFieldContext.Mementos));
        Assert.Equal("Commuting on the Train",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.EarlyMorning, DayOfWeek.Thursday, P5RStateReader.LastFieldContext.Overworld));
        Assert.Equal("Attending Class",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.Morning, DayOfWeek.Thursday, P5RStateReader.LastFieldContext.Overworld));
        Assert.Equal("Morning Conversation",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.Morning, DayOfWeek.Sunday, P5RStateReader.LastFieldContext.Overworld));
        Assert.Equal("On Lunch Break",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.Lunchtime, DayOfWeek.Thursday, P5RStateReader.LastFieldContext.Overworld));
        Assert.Equal("Late-Night Group Chat",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.LateNight, DayOfWeek.Thursday, P5RStateReader.LastFieldContext.Leblanc));
        Assert.Equal("Catching Up at Café Leblanc",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.Evening, DayOfWeek.Thursday, P5RStateReader.LastFieldContext.Leblanc));
        Assert.Equal("Consulting the Velvet Room",
            P5RStateReader.ResolveEventLabel(P5RTimeOfDay.AfterSchool, DayOfWeek.Thursday, P5RStateReader.LastFieldContext.VelvetRoom));
    }

    [Fact]
    public void Stress_SanitizeDiscordText_EmojiAndMultiByteUnicode_NeverSplitsSurrogates()
    {
        // 40 x 4-byte emoji = 160 UTF-8 bytes; must truncate cleanly without invalid UTF-16 surrogates.
        string emojis = string.Concat(Enumerable.Repeat("🎭", 40));
        string? result = Mod.SanitizeDiscordText(emojis);

        Assert.NotNull(result);
        Assert.True(Encoding.UTF8.GetByteCount(result!) <= 128);
        Assert.EndsWith("...", result);
        // Verify every Rune is valid (no broken lone surrogates).
        foreach (Rune r in result!.EnumerateRunes())
            Assert.NotEqual(Rune.ReplacementChar, r);
    }

    [Fact]
    public void Stress_ConfigurableRapidSaves_NeverDropsLiveReloadSubscriber()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"p5rpc_stress_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string configPath = Path.Combine(tempDir, "Config.json");

        Config? activeConfig = null;
        try
        {
            activeConfig = Configurable<Config>.FromFile(configPath, "StressTest");
            activeConfig.Save!();

            int reloadCount = 0;
            var latestSignal = new ManualResetEventSlim(false);
            int targetInterval = 0;

            activeConfig.ConfigurationUpdated += updated =>
            {
                activeConfig = (Config)updated;
                Interlocked.Increment(ref reloadCount);
                if (activeConfig.UpdateIntervalSeconds == Volatile.Read(ref targetInterval))
                    latestSignal.Set();
            };

            // Rapidly write 10 consecutive config updates (simulating user toggling settings repeatedly).
            for (int step = 1; step <= 10; step++)
            {
                latestSignal.Reset();
                Volatile.Write(ref targetInterval, step + 1);
                var toSave = new Config { UpdateIntervalSeconds = step + 1, ShowYen = step % 2 == 0 };
                File.WriteAllText(configPath, System.Text.Json.JsonSerializer.Serialize(toSave, Configurable<Config>.SerializerOptions));
                Assert.True(latestSignal.Wait(TimeSpan.FromSeconds(3)), $"Live reload subscriber was lost on rapid save #{step}!");
            }

            Assert.True(reloadCount >= 10);
            Assert.Equal(11, activeConfig!.UpdateIntervalSeconds);
        }
        finally
        {
            activeConfig?.DisposeEvents();
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static void AssertValidDiscordString(string? text)
    {
        if (text == null)
            return;

        Assert.True(text.Length >= 2, $"Discord rejects 1-char strings: '{text}'");
        Assert.True(Encoding.UTF8.GetByteCount(text) <= 128, $"Exceeded 128 UTF-8 bytes: '{text}'");
        foreach (Rune r in text.EnumerateRunes())
            Assert.NotEqual(Rune.ReplacementChar, r);
    }
}
