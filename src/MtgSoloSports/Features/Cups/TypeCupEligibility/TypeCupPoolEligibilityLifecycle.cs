using Microsoft.EntityFrameworkCore;
using MtgSoloSports.Persistence.Saves;
using MtgSoloSports.Shared;

namespace MtgSoloSports.Features.Cups.TypeCupEligibility;

/// <summary>
/// Save-specific Type Cup common-pool eligibility activation (MSS-159).
/// Activation persists the first source season whose Type Cup candidate set
/// includes common-pool athletes (source-season membership with
/// <c>LeagueId == null</c>). New and uninitialized saves use 1; an initialized
/// save upgraded during source season N backfills to the first even source
/// season after N. The currently started source season therefore keeps its
/// eligibility policy even when squads are still unselected, a prepared but
/// unstarted successor counts as future, and a save upgraded during Season 20
/// first includes Pool in Season 22. Independent of Chaos and the Cup
/// selection-formula activation. Idempotent, consumes no sporting RNG and
/// never moves the boundary on retry.
/// </summary>
public static class TypeCupPoolEligibilityLifecycle
{
    public const int ActivationId = 1;

    public const int EligibilityVersion = 1;

    /// <summary>
    /// True when the Type Cup for <paramref name="sourceSeasonNumber"/> uses the
    /// expanded candidate set including common-pool athletes.
    /// </summary>
    public static bool IncludesPool(
        TypeCupPoolEligibilityActivationEntity activation,
        int sourceSeasonNumber)
    {
        ArgumentNullException.ThrowIfNull(activation);
        if (sourceSeasonNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceSeasonNumber));
        }

        ValidateActivation(activation);
        return sourceSeasonNumber >= activation.EffectiveFromSeasonNumber;
    }

    public static async Task<TypeCupPoolEligibilityActivationEntity> EnsureActivationAsync(
        SaveDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        DetachUncommittedActivation(context);
        TypeCupPoolEligibilityActivationEntity? existing = await context.TypeCupPoolEligibilityActivations
            .SingleOrDefaultAsync(e => e.Id == ActivationId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            ValidateActivation(existing);
            return existing;
        }

        int effectiveFrom = await ComputeLegacyEffectiveFromAsync(context, cancellationToken).ConfigureAwait(false);
        return await InsertActivationAsync(context, effectiveFrom, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ComputeLegacyEffectiveFromAsync(
        SaveDbContext context, CancellationToken cancellationToken)
    {
        // Uninitialized saves and saves with no started season include Pool
        // from their first Type Cup.
        bool hasSeasons = await context.Seasons.AnyAsync(cancellationToken).ConfigureAwait(false);
        if (!hasSeasons)
        {
            return 1;
        }

        // Use the currently started season, never max-persisted + 1: a
        // prepared but unstarted successor is a future season and must become
        // the first supported Type Cup when it is even. SaveMetadata is the
        // started-season source of truth; a legacy save missing it falls back
        // to the highest persisted season.
        SaveMetadataEntity? metadata = await context.SaveMetadata
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == 1, cancellationToken)
            .ConfigureAwait(false);
        int current = metadata?.CurrentSeason
            ?? await context.Seasons.MaxAsync(e => e.SeasonNumber, cancellationToken).ConfigureAwait(false);
        return FirstEvenAfter(current);
    }

    internal static int FirstEvenAfter(int seasonNumber)
    {
        if (seasonNumber < 1)
        {
            return 1;
        }

        int next = checked(seasonNumber + 1);
        return next % 2 == 0 ? next : checked(next + 1);
    }

    private static async Task<TypeCupPoolEligibilityActivationEntity> InsertActivationAsync(
        SaveDbContext context, int effectiveFrom, CancellationToken cancellationToken)
    {
        var created = new TypeCupPoolEligibilityActivationEntity
        {
            Id = ActivationId,
            EffectiveFromSeasonNumber = effectiveFrom,
            EligibilityVersion = EligibilityVersion,
        };
        ValidateActivation(created);
        context.TypeCupPoolEligibilityActivations.Add(created);
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return created;
        }
        catch (DbUpdateException ex) when (IsActivationUniqueViolation(ex))
        {
            context.Entry(created).State = EntityState.Detached;
            TypeCupPoolEligibilityActivationEntity? winner = await context.TypeCupPoolEligibilityActivations
                .SingleOrDefaultAsync(e => e.Id == ActivationId, cancellationToken)
                .ConfigureAwait(false);
            if (winner is not null)
            {
                ValidateActivation(winner);
                return winner;
            }

            throw;
        }
    }

    private static void DetachUncommittedActivation(SaveDbContext context)
    {
        TypeCupPoolEligibilityActivationEntity? staged = context.TypeCupPoolEligibilityActivations.Local
            .FirstOrDefault(e => e.Id == ActivationId);
        if (staged is not null && context.Entry(staged).State == EntityState.Added)
        {
            context.Entry(staged).State = EntityState.Detached;
        }
    }

    private static bool IsActivationUniqueViolation(DbUpdateException ex)
    {
        for (Exception? current = ex.InnerException; current is not null; current = current.InnerException)
        {
            if (current is Microsoft.Data.Sqlite.SqliteException sqlite
                && (sqlite.SqliteErrorCode == 19
                    || sqlite.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    internal static void ValidateActivation(TypeCupPoolEligibilityActivationEntity activation)
    {
        ArgumentNullException.ThrowIfNull(activation);
        if (activation.EffectiveFromSeasonNumber < 1)
        {
            throw new SaveCorruptionException("Type Cup Pool eligibility effective season must be positive.");
        }

        if (activation.EligibilityVersion != EligibilityVersion)
        {
            throw new SaveCorruptionException(
                $"Type Cup Pool eligibility version must be {EligibilityVersion}, was {activation.EligibilityVersion}.");
        }
    }

    public static async Task<TypeCupPoolEligibilityActivationEntity> LoadActivationAsync(
        SaveDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await EnsureActivationAsync(context, cancellationToken).ConfigureAwait(false);
    }
}
