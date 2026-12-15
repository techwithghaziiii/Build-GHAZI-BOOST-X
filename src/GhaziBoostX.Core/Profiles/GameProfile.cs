using GhaziBoostX.Core.Hardware;

namespace GhaziBoostX.Core.Profiles;

/// <summary>How reliably the app can apply a setting for a given game.</summary>
public enum SettingSupport
{
    /// <summary>Applied by the app via a documented Windows mechanism and reversible.</summary>
    AppliedByWindowsSetting,
    /// <summary>Guidance only: the user must change it in the game's/emulator's own UI.</summary>
    ManualInGameUi,
    /// <summary>No verified adapter exists for the installed version.</summary>
    Unsupported
}

public sealed record ProfileSetting(string Key, string Value, SettingSupport Support, string Explanation);

public sealed record TierRecommendation(
    HardwareTier Tier,
    int RecommendedFpsCap,
    string RecommendedResolution,
    IReadOnlyList<ProfileSetting> Settings);

/// <summary>A per-game optimization profile. Add a game by adding one entry to the catalog.</summary>
public sealed record GameProfile(
    string Id,
    string DisplayName,
    IReadOnlyList<string> ProcessNames,
    bool RunsOnGameLoop,
    string Notes,
    IReadOnlyDictionary<HardwareTier, TierRecommendation> Tiers)
{
    public TierRecommendation? ForTier(HardwareTier tier) =>
        Tiers.TryGetValue(tier, out var r) ? r : null;
}
