namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed record HeadToHeadOpponent(
    int AthleteId,
    string Name,
    string SportingColorName,
    bool IsActive,
    string? CurrentLeagueName);
