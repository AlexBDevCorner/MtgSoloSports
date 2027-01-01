namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed record HeadToHeadTotals(
    int Meetings,
    int AthleteFinishedAhead,
    int OpponentFinishedAhead);
