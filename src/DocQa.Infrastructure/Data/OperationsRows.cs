namespace DocQa.Infrastructure.Data;

/// <summary>A draft until ApprovedAt is set.</summary>
public class TicketRow
{
    public int Id { get; set; }
    public required string DraftId { get; set; }
    public required string Summary { get; set; }
    public required string Priority { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
}

/// <summary>How often one person did one thing on one day.</summary>
public class UsageRow
{
    public required string UserId { get; set; }
    public DateOnly Day { get; set; }
    public required string Kind { get; set; }
    public int Count { get; set; }
}

/// <summary>Who changed what. The app's database account can add entries but not change or delete them.</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Actor { get; set; }
    public required string Action { get; set; }
    public required string Target { get; set; }
}
