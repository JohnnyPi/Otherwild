#nullable enable
using Otherwild.Sim.Campaigns;

namespace Otherwild.Game.Saves;

/// <summary>
/// The game's saves, shared by every scene (P3d): the store over the user folder (<see cref="GodotSaveFiles"/>) and the profile, read once and kept.
/// </summary>
public static class GameSaves
{
    private static CampaignStore? _store;
    private static PlayerProfile? _profile;

    public static CampaignStore Store => _store ??= new CampaignStore(new GodotSaveFiles());

    /// <summary>The player's profile: the one wallet across every campaign.</summary>
    public static PlayerProfile Profile
    {
        get
        {
            if (_profile is null)
                (_profile, ProfileProblem) = Store.LoadProfile();
            return _profile;
        }
    }

    /// <summary>Why the saved profile couldn't be read (it was kept aside and a new one started), or null.</summary>
    public static string? ProfileProblem { get; private set; }

    public static void SaveProfile() => Store.SaveProfile(Profile);
}
