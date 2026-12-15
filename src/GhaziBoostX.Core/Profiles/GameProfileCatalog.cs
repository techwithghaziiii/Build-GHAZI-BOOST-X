using GhaziBoostX.Core.Hardware;

namespace GhaziBoostX.Core.Profiles;

/// <summary>
/// Built-in game profiles. Recommendations are conservative starting points based on hardware tier,
/// not guaranteed results. Anything the app cannot safely write is marked ManualInGameUi.
/// </summary>
public sealed class GameProfileCatalog
{
    private readonly List<GameProfile> _profiles = new();

    public GameProfileCatalog()
    {
        Add(Build("pubg-mobile", "PUBG Mobile",
            new[] { "AndroidEmulator", "aow_exe", "AndroidEmulatorEx", "AndroidEmulatorEn" },
            runsOnGameLoop: true,
            notes: "Runs inside Tencent GameLoop. Process names are matched only inside the detected GameLoop install folder.",
            low: (30, "720p"), mid: (60, "900p"), high: (90, "1080p")));

        Add(Build("free-fire", "Free Fire",
            new[] { "HD-Player", "HD-Frontend" },
            runsOnGameLoop: false,
            notes: "Typically runs on BlueStacks/MSI/other emulators, not GameLoop. Detection requires the emulator install path.",
            low: (30, "720p"), mid: (60, "900p"), high: (90, "1080p")));

        Add(Build("cod-mobile", "Call of Duty: Mobile",
            new[] { "AndroidEmulator", "aow_exe" },
            runsOnGameLoop: true,
            notes: "Runs inside Tencent GameLoop. Shares emulator process names with PUBG Mobile, so the active game cannot be told apart by process name alone.",
            low: (30, "720p"), mid: (60, "900p"), high: (90, "1080p")));
    }

    public IReadOnlyList<GameProfile> All => _profiles;

    public GameProfile? Find(string id) =>
        _profiles.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Registers an additional game (future releases / user-imported profiles).</summary>
    public void Add(GameProfile profile)
    {
        if (_profiles.Any(p => p.Id.Equals(profile.Id, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A profile with id '{profile.Id}' already exists.");
        _profiles.Add(profile);
    }

    private static GameProfile Build(
        string id, string name, string[] processes, bool runsOnGameLoop, string notes,
        (int fps, string res) low, (int fps, string res) mid, (int fps, string res) high)
    {
        TierRecommendation Tier(HardwareTier t, (int fps, string res) v, string power, string priority) =>
            new(t, v.fps, v.res, new[]
            {
                new ProfileSetting("PowerPlan", power, SettingSupport.AppliedByWindowsSetting,
                    "Switch Windows power plan (previous plan is saved and restored)."),
                new ProfileSetting("ProcessPriority", priority, SettingSupport.AppliedByWindowsSetting,
                    "Set priority of verified emulator processes only; reverted when Game Mode ends."),
                new ProfileSetting("FpsCap", v.fps.ToString(), SettingSupport.ManualInGameUi,
                    "Set the frame rate in the game/emulator settings. Actual FPS depends on your hardware and display."),
                new ProfileSetting("Resolution", v.res, SettingSupport.ManualInGameUi,
                    "Set the render resolution in the emulator settings.")
            });

        return new GameProfile(id, name, processes, runsOnGameLoop, notes,
            new Dictionary<HardwareTier, TierRecommendation>
            {
                [HardwareTier.Low] = Tier(HardwareTier.Low, low, "Balanced", "Normal"),
                [HardwareTier.Mid] = Tier(HardwareTier.Mid, mid, "High performance", "AboveNormal"),
                [HardwareTier.High] = Tier(HardwareTier.High, high, "High performance", "AboveNormal")
            });
    }
}
