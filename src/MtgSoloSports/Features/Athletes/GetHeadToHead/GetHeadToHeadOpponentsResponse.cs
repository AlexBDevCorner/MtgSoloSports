namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed record GetHeadToHeadOpponentsResponse(
    Guid SaveId,
    int AthleteId,
    HeadToHeadAthlete Athlete,
    IReadOnlyList<HeadToHeadOpponent> Results);
