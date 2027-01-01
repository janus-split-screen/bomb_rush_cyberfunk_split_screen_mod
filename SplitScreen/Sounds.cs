using Reptile;

namespace SplitScreen;

/// What can be heard in a match. All from the game's own sounds, loud in every view alike.
static class Sounds
{
    static void Play(SfxCollectionID from, AudioClipID id) => Core.Instance.AudioManager.PlaySfxUI(from, id);

    public static void Tick() => Play(SfxCollectionID.MenuSfx, AudioClipID.selectionMove);
    public static void Go() => Play(SfxCollectionID.MenuSfx, AudioClipID.confirm);
    /// Beacon or crown.
    public static void Got() => Play(SfxCollectionID.MenuSfx, AudioClipID.musicCollectablePickup);
    public static void Appears() => Play(SfxCollectionID.EnvironmentSfx, AudioClipID.BMXGatewayApproved);
    public static void Bad() => Play(SfxCollectionID.EnvironmentSfx, AudioClipID.BMXGatewayDenied);
    public static void Hit() => Play(SfxCollectionID.CombatSfx, AudioClipID.ShieldAttackHit);
    public static void Notice() => Play(SfxCollectionID.MenuSfx, AudioClipID.repPickup);
    public static void Win() => Play(SfxCollectionID.EnvironmentSfx, AudioClipID.MascotUnlock);
}
