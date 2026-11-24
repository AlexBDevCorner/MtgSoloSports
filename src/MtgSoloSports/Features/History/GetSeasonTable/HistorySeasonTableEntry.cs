namespace MtgSoloSports.Features.History.GetSeasonTable;

/// <summary>
/// Final season rank and its change since the penultimate stage.
/// </summary>
public sealed record HistorySeasonTableEntry(
    int AthleteId,
    string Name,
    int SeasonRank,
    int TotalChampionshipPointsThousandths,
    int TotalStageScoreThousandths,
    int TotalBaseScoreThousandths,
    int StageWins,
    int RoundWins,
    bool IsChampion,
    int? PositionChange);
