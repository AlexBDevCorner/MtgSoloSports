namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed record GetHeadToHeadResponse(
    Guid SaveId,
    int AthleteId,
    int OpponentId,
    HeadToHeadAthlete Athlete,
    HeadToHeadAthlete Opponent,
    HeadToHeadTotals Stage,
    HeadToHeadTotals Season,
    IReadOnlyList<HeadToHeadStageMeeting> LatestStageMeetings);
