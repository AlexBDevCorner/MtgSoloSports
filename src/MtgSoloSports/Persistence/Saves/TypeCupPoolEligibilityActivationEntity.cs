namespace MtgSoloSports.Persistence.Saves;

/// <summary>
/// Single-row table (Id always 1) holding the save-specific Type Cup
/// common-pool eligibility activation (MSS-159).
/// <see cref="EffectiveFromSeasonNumber"/> is the first source season whose
/// Type Cup includes common-pool athletes; earlier source seasons keep the
/// original league-members-only eligibility. New and uninitialized saves use
/// 1 (Pool eligible from their first Type Cup); an initialized save upgraded
/// during source season N backfills to the first even source season after N,
/// so the currently started source season keeps its policy even when its
/// squads are still unselected. <see cref="EligibilityVersion"/> pins the
/// activation (1 is the MSS-159 upgrade). Independent of the Chaos and Cup
/// selection-formula activations.
/// </summary>
public sealed class TypeCupPoolEligibilityActivationEntity
{
    public int Id { get; set; }

    public int EffectiveFromSeasonNumber { get; set; }

    public int EligibilityVersion { get; set; }
}
