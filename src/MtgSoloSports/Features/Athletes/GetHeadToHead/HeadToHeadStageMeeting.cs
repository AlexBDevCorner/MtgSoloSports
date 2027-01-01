namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed record HeadToHeadStageMeeting(
    int SeasonNumber,
    int LeagueId,
    string LeagueName,
    int StageNumber,
    int AthleteRank,
    int OpponentRank);
