using Trainer.Core.ModManagement;
using Trainer.Games.BloodDungeon.Features;

namespace Trainer.Tests;

public class FeatureTests
{
    private readonly FakeMemory _game = FakeMemory.InRun();
    private readonly FeatureManager _mods = new(BloodDungeonFeatures.Create(), new RunGuard(), new NullLog());

    public FeatureTests() => _mods.Attach(_game);

    public static TheoryData<string> AllIds => [.. BloodDungeonFeatures.Create().Select(f => f.Metadata.Id)];

    private bool IsOn(string id) => _mods.Features.Single(f => f.Metadata.Id == id).IsEnabled;

    [Theory, MemberData(nameof(AllIds))]
    public void Each_mod_turns_on_and_off(string id)
    {
        Assert.True(_mods.Enable(id));
        Assert.True(IsOn(id));
        Assert.Equal(1, _mods.ActiveCount);
        Assert.True(_mods.Disable(id));
        Assert.False(IsOn(id));
    }

    [Theory, MemberData(nameof(AllIds))]
    public void Each_mod_flags_the_run_so_the_score_is_not_uploaded(string id)
    {
        _mods.Enable(id);
        Assert.Equal(RunGuard.Mark, _game.Values["global.cheating"]);
        _mods.Disable(id);
        Assert.Equal(RunGuard.Mark, _game.Values["global.cheating"]); // stays flagged until the game starts a new run
    }

    [Fact]
    public void The_flag_blocks_the_score_without_showing_the_notice()
    {
        const double comparison = 0.00001, trueAbove = 0.5; // how the game compares with zero and tests for true
        Assert.True(RunGuard.Mark > comparison, "The score would be sent");
        Assert.False(RunGuard.Mark > trueAbove, "The notice would be shown");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_flag_replaces_any_earlier_value(double before)
    {
        _game.Values["global.cheating"] = before;
        Assert.True(_mods.Enable("GodMode"));
        Assert.Equal(RunGuard.Mark, _game.Values["global.cheating"]);
    }

    [Theory, MemberData(nameof(AllIds))]
    public void Nothing_is_activated_if_the_run_cannot_be_flagged(string id)
    {
        _game.ReadOnly.Add("global.cheating");
        var before = _game.Values.ToDictionary(p => p.Key, p => p.Value);
        Assert.False(_mods.Enable(id));
        Assert.False(IsOn(id));
        Assert.Equal(before, _game.Values);
    }

    [Theory]
    [InlineData("global.daily", 1.0, GuardResult.RestrictedMode)]
    [InlineData("ScoreKeeper.hits", null, GuardResult.NoActiveRun)]
    [InlineData("global.daily", null, GuardResult.RestrictedMode)]
    public void Mods_are_refused_outside_a_normal_run(string path, double? value, GuardResult expected)
    {
        if (value is { } v) _game.Values[path] = v; else _game.Values.Remove(path);
        Assert.All(_mods.Features, f => Assert.False(_mods.Enable(f.Metadata.Id)));
        Assert.Equal(expected, _mods.Readiness);
        Assert.Equal(0, _game.Values["global.cheating"]);
    }

    [Fact]
    public void Oxygen_waits_while_the_player_is_away()
    {
        _game.Values.Remove("Player.oxygen");
        Assert.True(_mods.Enable("InfiniteOxygen"));
        for (var i = 0; i < 50; i++) _mods.Tick();
        Assert.True(IsOn("InfiniteOxygen"));
        Assert.False(_game.Values.ContainsKey("Player.oxygen"));
        _game.Values["Player.oxygen"] = 5;
        _mods.Tick();
        Assert.Equal(_game.Values["global.oxygenMax"], _game.Values["Player.oxygen"]);
    }

    [Fact]
    public void Mods_turn_off_when_the_run_ends()
    {
        _mods.SetValue("DamageMultiplier", 5);
        _game.Values.Remove("ScoreKeeper.hits");
        for (var i = 0; i < 5; i++) _mods.Tick();
        Assert.Equal(0, _mods.ActiveCount);
        Assert.Equal(GuardResult.NoActiveRun, _mods.Readiness);
        Assert.Equal(1.075, _game.Values["global.cached_stats.dmg"], 9);
    }

    [Fact]
    public void One_failed_read_of_the_run_does_not_turn_everything_off()
    {
        _mods.SetValue("DamageMultiplier", 5);
        _mods.Enable("InfiniteMoney");
        for (var i = 0; i < 20; i++)
        {
            _game.Values.Remove("ScoreKeeper.hits");
            _game.Values["global.treasureCollectedThisRun"] = 1;
            _mods.Tick();
            Assert.Equal(1, _game.Values["global.treasureCollectedThisRun"]); // nothing is written while unsure
            _game.Values["ScoreKeeper.hits"] = 2;
            _mods.Tick();
        }
        Assert.Equal(2, _mods.ActiveCount);
        Assert.Equal(900, _game.Values["global.treasureCollectedThisRun"]);
    }

    [Fact]
    public void A_multiplier_is_undone_even_if_the_first_attempt_fails()
    {
        _mods.SetValue("DamageMultiplier", 5);
        _game.HideNextRead = "global.cached_stats.dmg";
        _mods.Disable("DamageMultiplier");
        Assert.Equal(1.075, _game.Values["global.cached_stats.dmg"], 9);
    }

    [Theory]
    [InlineData("GodMode", "ScoreKeeper.godMode", 1)]
    [InlineData("GodMode", "ScoreKeeper.godMode", 4)]
    [InlineData("InfiniteJumps", "global.cached_stats.jumps", 1)]
    [InlineData("InfiniteJumps", "global.cached_stats.jumps", 4)]
    [InlineData("DamageMultiplier", "global.cached_stats.dmg", 4)]
    public void Turning_off_gets_through_a_moment_without_access(string id, string path, int failures)
    {
        var before = _game.Values[path];
        Assert.True(_mods.Enable(id));
        Assert.NotEqual(before, _game.Values[path]);
        _game.Unreachable = (path, failures);
        _mods.Disable(id);
        Assert.Equal(before, _game.Values[path], 9);
    }

    /// <summary>The game recalculates its values now and then, sometimes at the very moment of the click.</summary>
    [Theory]
    [InlineData("MoneyMultiplier", "global.cached_stats.money", true)]
    [InlineData("GodMode", "ScoreKeeper.godMode", true)]
    [InlineData("MoneyMultiplier", "global.cached_stats.money", false)]
    [InlineData("MoneyMultiplier", "ScoreKeeper.hits", false)]
    [InlineData("MoneyMultiplier", "global.cheating", false)]
    public void A_mod_turns_on_even_if_the_first_attempt_fails(string id, string path, bool afterWriting)
    {
        if (afterWriting) _game.HideAfterWrite = path;
        else _game.HideNextRead = path;
        Assert.True(_mods.Enable(id));
        Assert.True(IsOn(id));
        _mods.Disable(id);
        Assert.Equal(id == "GodMode" ? 0 : 1, _game.Values[id == "GodMode" ? "ScoreKeeper.godMode" : "global.cached_stats.money"]);
    }

    private void OpenTheUpgradeScreen()
    {
        _game.Compared["global.cached_stats.dmg"] = 1.075;
        _game.Compared["global.cached_stats.cooldown"] = 1.35; // the upgrade under the cursor would add 0.05
        _game.Compared["global.cached_stats.jumps"] = 1;
    }

    [Fact]
    public void Nothing_stays_after_turning_the_mods_off_on_the_upgrade_screen()
    {
        OpenTheUpgradeScreen();
        string[] ids = ["DamageMultiplier", "OneHitKill", "AttackSpeed", "NoCooldown", "InfiniteJumps"];
        for (var round = 0; round < 60; round++)
        {
            foreach (var id in ids) Assert.True(_mods.Enable(id), $"{id} in round {round}");
            _mods.Tick();
            Assert.Equal((21500, 52, 99), (Math.Round(_game.Values["global.cached_stats.dmg"], 6), Math.Round(_game.Values["global.cached_stats.cooldown"], 6), _game.Values["global.cached_stats.jumps"]));
            if (round % 2 == 0) _mods.ResetAll();
            else foreach (var id in ids) _mods.Disable(id);
            Assert.Equal((1.075, 1.3, 0), (Math.Round(_game.Values["global.cached_stats.dmg"], 6), Math.Round(_game.Values["global.cached_stats.cooldown"], 6), _game.Values["global.cached_stats.jumps"]));
        }
    }

    [Fact]
    public void The_upgrade_screen_does_not_change_the_mods_that_are_on()
    {
        _mods.SetValue("DamageMultiplier", 5);
        _mods.Enable("NoCooldown");
        OpenTheUpgradeScreen();
        for (var i = 0; i < 1500; i++)
        {
            _mods.Tick();
            Thread.SpinWait(5000);
            Assert.Equal((5.375, 26), (Math.Round(_game.Values["global.cached_stats.dmg"], 6), Math.Round(_game.Values["global.cached_stats.cooldown"], 6)));
        }
        _game.Compared.Clear();
        _game.Values["global.cached_stats.cooldown"] = 1.35; // the upgrade was picked
        _mods.Tick();
        Assert.Equal(27, _game.Values["global.cached_stats.cooldown"], 6);
    }

    [Fact]
    public void Health_is_refilled_every_tick()
    {
        _mods.Enable("InfiniteHealth");
        Assert.Equal(4, _game.Values["ScoreKeeper.hits"]);
        _game.Values["ScoreKeeper.hits"] = 1;
        _mods.Tick();
        Assert.Equal(4, _game.Values["ScoreKeeper.hits"]);
    }

    [Fact]
    public void Multiplier_follows_the_game_when_it_recalculates()
    {
        _mods.SetValue("DamageMultiplier", 5);
        Assert.Equal(5.375, _game.Values["global.cached_stats.dmg"], 9);
        _game.Values["global.cached_stats.dmg"] = 1.2; // an upgrade was picked
        _mods.Tick();
        Assert.Equal(6, _game.Values["global.cached_stats.dmg"], 9);
        _mods.SetValue("DamageMultiplier", 2);
        Assert.Equal(2.4, _game.Values["global.cached_stats.dmg"], 9);
        _mods.SetValue("DamageMultiplier", 1);
        Assert.False(IsOn("DamageMultiplier"));
        Assert.Equal(1.2, _game.Values["global.cached_stats.dmg"], 9);
    }

    [Theory]
    [InlineData("OneHitKill", "global.cached_stats.dmg", 1.125, 11250)]
    [InlineData("DamageMultiplier", "global.cached_stats.dmg", 1.125, 2.25)]
    [InlineData("MoneyMultiplier", "global.cached_stats.money", 1.5, 3)]
    [InlineData("GameSpeed", "@gamespeed", 50, 100)]
    public void Nothing_is_multiplied_twice_when_the_check_after_writing_fails(string id, string path, double upgraded, double expected)
    {
        Assert.True(_mods.Enable(id));
        _game.HideAfterWrite = path;
        _game.Values[path] = upgraded; // the game recalculates, and the next check read fails
        for (var i = 0; i < 5; i++) _mods.Tick();
        Assert.Null(_game.HideAfterWrite);
        Assert.Equal(expected, _game.Values[path], 6);
        _mods.Disable(id);
        Assert.Equal(upgraded, _game.Values[path], 6);
    }

    [Fact]
    public void A_failed_check_while_turning_off_leaves_nothing_behind()
    {
        _mods.Enable("OneHitKill");
        _game.HideAfterWrite = "global.cached_stats.dmg";
        _mods.Disable("OneHitKill");
        Assert.Equal(1.075, _game.Values["global.cached_stats.dmg"], 9);
        _mods.Enable("DamageMultiplier");
        Assert.Equal(2.15, _game.Values["global.cached_stats.dmg"], 9);
    }

    [Fact]
    public void Attack_speed_and_no_cooldown_combine_and_restore()
    {
        _mods.SetValue("AttackSpeed", 2);
        _mods.Enable("NoCooldown");
        Assert.Equal(52, _game.Values["global.cached_stats.cooldown"], 9);
        _mods.Disable("NoCooldown");
        Assert.Equal(2.6, _game.Values["global.cached_stats.cooldown"], 9);
        _mods.Disable("AttackSpeed");
        Assert.Equal(1.3, _game.Values["global.cached_stats.cooldown"], 9);
    }

    [Fact]
    public void One_hit_kill_and_damage_combine_and_restore()
    {
        _mods.SetValue("DamageMultiplier", 2);
        _mods.Enable("OneHitKill");
        Assert.Equal(21500, _game.Values["global.cached_stats.dmg"], 6);
        _mods.Disable("DamageMultiplier");
        Assert.Equal(10750, _game.Values["global.cached_stats.dmg"], 6);
        _mods.Disable("OneHitKill");
        Assert.Equal(1.075, _game.Values["global.cached_stats.dmg"], 9);
    }

    private double Bones { get => _game.Values[BoneMultiplierFeature.Wallet]; set => _game.Values[BoneMultiplierFeature.Wallet] = value; }
    private double Basket { get => _game.Values[BoneMultiplierFeature.Basket]; set => _game.Values[BoneMultiplierFeature.Basket] = value; }

    [Fact]
    public void Bones_earned_are_multiplied_once_and_kept()
    {
        _mods.SetValue("BoneMultiplier", 5);
        for (var i = 0; i < 5; i++) _mods.Tick();
        Assert.Equal(100, Bones); // what was already owned is not multiplied
        Bones += 2;
        for (var i = 0; i < 5; i++) _mods.Tick();
        Assert.Equal(110, Bones);
        Basket += 3;
        for (var i = 0; i < 5; i++) _mods.Tick();
        Assert.Equal((110, 15), (Bones, Basket));
        _mods.Disable("BoneMultiplier");
        Bones += 1;
        _mods.Tick();
        Assert.Equal(111, Bones);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Bones_paid_from_the_basket_are_not_multiplied_again(bool readInBetween)
    {
        Basket = 20;
        _mods.SetValue("BoneMultiplier", 10);
        for (var i = 0; i < 20; i++)
        {
            Basket--;
            if (readInBetween) _mods.Tick();
            Bones++;
            _mods.Tick();
        }
        Assert.Equal((120, 0), (Bones, Basket));
    }

    [Fact]
    public void Bones_respect_the_wallet_limit_and_purchases()
    {
        Bones = 66660;
        _mods.SetValue("BoneMultiplier", 10);
        Bones += 3;
        _mods.Tick();
        Assert.Equal(66666, Bones);
        Bones -= 6000;
        _mods.Tick();
        Assert.Equal(60666, Bones);
    }

    [Fact]
    public void All_mods_together_then_reset_restores_what_is_temporary()
    {
        foreach (var f in _mods.Features) Assert.True(_mods.Enable(f.Metadata.Id));
        Assert.Equal(17, _mods.ActiveCount);
        _mods.Tick();
        _mods.ResetAll();
        Assert.Equal(0, _mods.ActiveCount);
        Assert.All(_mods.Features, f => Assert.Equal(f.Metadata.DefaultValue, f.Value));
        Assert.Equal(0, _game.Values["ScoreKeeper.godMode"]);
        Assert.Equal(60, _game.Values["@gamespeed"], 9);
        Assert.Equal(1.3, _game.Values["global.cached_stats.cooldown"], 9);
        Assert.Equal(0, _game.Values["global.cached_stats.jumps"]);
    }

    /// <summary>What Player_Step does in some places, not in every frame: what is left is cut down to the maximum.</summary>
    private double JumpsAfterAFrame() =>
        _game.Values["Player.doubleJumpsLeft"] = Math.Min(_game.Values["Player.doubleJumpsLeft"], _game.Values["global.cached_stats.jumps"]);

    /// <summary>Clicking on the trainer pauses the game, so this is how the mod is usually turned off.</summary>
    [Theory]
    [InlineData(false, "reset")]
    [InlineData(true, "reset")]
    [InlineData(true, "toggle")]
    [InlineData(true, "disconnect")]
    public void No_air_jump_is_left_after_turning_the_mod_off(bool paused, string how)
    {
        Assert.True(_mods.Enable("InfiniteJumps"));
        _mods.Tick();
        Assert.Equal(99, _game.Values["Player.doubleJumpsLeft"]);
        _game.Paused = paused;
        for (var i = 0; i < 5; i++) _mods.Tick();
        if (how == "reset") _mods.ResetAll();
        else if (how == "toggle") _mods.Toggle("InfiniteJumps");
        else _mods.Detach();
        Assert.Equal(0, _game.Values["Player.doubleJumpsLeft"]);
        Assert.Equal(0, _game.Values["global.cached_stats.jumps"]);
    }

    [Fact]
    public void Air_jumps_already_used_are_not_given_back()
    {
        _game.Values["global.cached_stats.jumps"] = 2;
        _mods.Enable("InfiniteJumps");
        _game.Values["Player.doubleJumpsLeft"] = 1; // changed by the game in the instant before
        _mods.Disable("InfiniteJumps");
        Assert.Equal(1, _game.Values["Player.doubleJumpsLeft"]);
    }

    [Fact]
    public void Air_jumps_never_run_out()
    {
        Assert.True(_mods.Enable("InfiniteJumps"));
        for (var i = 0; i < 500; i++)
        {
            Assert.True(JumpsAfterAFrame() > 0);
            _game.Values["Player.doubleJumpsLeft"]--;
            _mods.Tick();
        }
        Assert.True(IsOn("InfiniteJumps"));
    }

    [Fact]
    public void Jumps_gained_from_an_upgrade_are_kept_when_the_mod_is_off()
    {
        _mods.Enable("InfiniteJumps");
        _game.Values["global.cached_stats.jumps"] = 2; // the game recalculates its stats
        _game.HideAfterWrite = "global.cached_stats.jumps";
        for (var i = 0; i < 3; i++) _mods.Tick();
        Assert.True(JumpsAfterAFrame() > 2);
        _mods.Disable("InfiniteJumps");
        Assert.Equal(2, _game.Values["global.cached_stats.jumps"]);
        Assert.Equal(2, JumpsAfterAFrame());
    }

    [Fact]
    public void Infinite_jumps_wait_while_the_player_is_away()
    {
        _game.Values.Remove("Player.doubleJumpsLeft");
        Assert.True(_mods.Enable("InfiniteJumps"));
        for (var i = 0; i < 50; i++) _mods.Tick();
        Assert.True(IsOn("InfiniteJumps"));
        _game.Values["Player.doubleJumpsLeft"] = 0;
        _mods.Tick();
        Assert.True(JumpsAfterAFrame() > 0);
    }

    [Fact]
    public void Money_stays_below_the_quest_target_and_never_drops()
    {
        _mods.Enable("InfiniteMoney");
        Assert.Equal(900, _game.Values["global.treasureCollectedThisRun"]);
        _game.Values["global.treasureCollectedThisRun"] = 950;
        _mods.Tick();
        Assert.Equal(950, _game.Values["global.treasureCollectedThisRun"]);
    }

    [Fact]
    public void One_failing_mod_is_turned_off_alone()
    {
        _mods.Enable("GodMode");
        _mods.Enable("SuperLuck");
        _game.Values.Remove("global.cached_stats.luck");
        for (var i = 0; i < 10; i++) _mods.Tick();
        Assert.False(IsOn("SuperLuck"));
        Assert.True(IsOn("GodMode"));
    }

    [Fact]
    public void A_value_the_game_rejects_is_never_shown_as_on()
    {
        _game.ReadOnly.Add("ScoreKeeper.godMode");
        Assert.False(_mods.Enable("GodMode"));
        Assert.False(IsOn("GodMode"));
    }

    [Fact]
    public void Every_multiplier_goes_from_one_to_ten() =>
        Assert.All(_mods.Features.Where(f => f.Metadata.Type == FeatureType.Multiplier), f => Assert.Equal(Enumerable.Range(1, 10).Select(i => (double)i), f.Metadata.Values));

    [Fact]
    public void Values_outside_the_list_are_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _mods.SetValue("GameSpeed", 50));
}
