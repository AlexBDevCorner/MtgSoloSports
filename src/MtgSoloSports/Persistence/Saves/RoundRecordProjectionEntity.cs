namespace MtgSoloSports.Persistence.Saves;

public sealed class RoundRecordProjectionEntity
{
    public required string Competition { get; set; }
    public int Partition { get; set; }
    public int LastRoundId { get; set; }
    public required string LeadersJson { get; set; }
}
