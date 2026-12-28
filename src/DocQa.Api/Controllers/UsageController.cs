using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/admin/usage")]
[Authorize(Policy = Policies.Admin)]
public class UsageController(DocQaDbContext db) : ControllerBase
{
    private const int MaxDays = 366;

    private record Row(string Bucket, string Source, Guid? ChatId, string Provider, string Model, int Calls, long InputTokens, long OutputTokens, decimal CostUsd);

    /// <summary>Tokens and cost per chat, for whole days in the time zone of the person who asks. One day is split into hours.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(DateOnly from, DateOnly to, string timeZone, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber >= MaxDays)
            return Problem("Choose a period of at most a year.", statusCode: 400);
        if (timeZone.Length > 64 || !await db.Database
                .SqlQuery<bool>($"""SELECT EXISTS (SELECT FROM pg_timezone_names WHERE name = {timeZone}) AS "Value" """).SingleAsync(ct))
            return Problem("Unknown time zone.", statusCode: 400);

        var hourly = from == to;
        var unit = hourly ? "hour" : "day";
        var end = to.AddDays(1);
        var rows = await db.Database.SqlQuery<Row>($"""
            SELECT to_char(date_trunc({unit}, "At" AT TIME ZONE {timeZone}), 'YYYY-MM-DD"T"HH24') AS "Bucket",
                   "Source", "ChatId", "Provider", "Model",
                   count(*)::int AS "Calls", sum("InputTokens")::bigint AS "InputTokens",
                   sum("OutputTokens")::bigint AS "OutputTokens", sum("CostUsd") AS "CostUsd"
            FROM ai_usage
            WHERE "At" >= {from}::timestamp AT TIME ZONE {timeZone} AND "At" < {end}::timestamp AT TIME ZONE {timeZone}
            GROUP BY 1, 2, 3, 4, 5
            """).ToListAsync(ct);

        var ids = rows.Select(r => r.ChatId).OfType<Guid>().Distinct().ToList();
        var chats = await db.Chats.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var names = rows.Select(r => (Key: KeyOf(r), r.ChatId, r.Source)).Distinct().ToDictionary(r => r.Key, r => r.ChatId is { } id
            ? chats.GetValueOrDefault(id, "Deleted chat")
            : r.Source == "documents" ? "Reading documents" : "Programs (API)");

        var since = await db.AiUsage.MinAsync(u => (DateTimeOffset?)u.At, ct);
        return Ok(new UsageDto(hourly, since, names, rows
            .Select(r => new UsageRowDto(r.Bucket, KeyOf(r), r.Provider, r.Model, r.Calls, r.InputTokens, r.OutputTokens, r.CostUsd)).ToList()));

        static string KeyOf(Row r) => r.ChatId?.ToString() ?? r.Source;
    }
}
