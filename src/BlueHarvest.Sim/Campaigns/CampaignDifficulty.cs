namespace BlueHarvest.Sim.Campaigns;

/// <summary>
/// How hard a campaign is, chosen when it's made and kept for good (P3d). Character creation (P8) sets the starting
/// point budget from it; until then it decides only whether the campaign has a save-anywhere slot.
/// </summary>
public enum CampaignDifficulty
{
    Unlimited,
    Easy,
    Normal,
    Hard,
    Hardcore,
}

/// <summary>What a difficulty gives.</summary>
public static class DifficultyRules
{
    /// <summary>
    /// Whether the campaign has a save-anywhere slot that can be loaded while the survivor lives (F-7: easy mode;
    /// unlimited too). Every campaign saves on quit and on sleep.
    /// </summary>
    public static bool HasQuickSlot(CampaignDifficulty difficulty) =>
        difficulty is CampaignDifficulty.Unlimited or CampaignDifficulty.Easy;

    /// <summary>
    /// The points a new survivor's build has to spend (character creation, P8): none to count for unlimited, then
    /// +20, +10, 0 and −10. The numbers are the design's first guess and will be tuned.
    /// </summary>
    public static int? PointBudget(CampaignDifficulty difficulty) => difficulty switch
    {
        CampaignDifficulty.Unlimited => null,
        CampaignDifficulty.Easy => 20,
        CampaignDifficulty.Normal => 10,
        CampaignDifficulty.Hard => 0,
        CampaignDifficulty.Hardcore => -10,
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
    };
}
