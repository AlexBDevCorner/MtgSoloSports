namespace MtgSoloSports.Features.Athletes.GetHeadToHead;

public sealed class AthleteHeadToHeadNotFoundException : Exception
{
    public AthleteHeadToHeadNotFoundException(string message)
        : base(message)
    {
    }
}
