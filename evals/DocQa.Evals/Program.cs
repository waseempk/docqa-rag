using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
var apiKey = Environment.GetEnvironmentVariable("DOCQA_API_KEY")
    ?? throw new InvalidOperationException("Set the DOCQA_API_KEY environment variable.");

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(90) };
http.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

var cases = JsonSerializer.Deserialize<List<EvalCase>>(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "evals.json")), json)!;

int passed = 0;
long totalMs = 0;
decimal totalCost = 0;
var byType = new Dictionary<string, (int Passed, int Total)>();

foreach (var c in cases)
{
    List<string> problems;
    string answer = "";

    try
    {
        var r = (await http.GetFromJsonAsync<AskResult>(
            $"/{c.Endpoint ?? "ask"}?q={Uri.EscapeDataString(c.Question)}", json))!;
        answer = r.Answer;
        totalMs += r.Milliseconds;
        totalCost += r.CostUsd;
        problems = Check(c, r);
    }
    catch (Exception ex)
    {
        problems = [$"request failed: {ex.Message}"];
    }

    bool ok = problems.Count == 0;
    if (ok) passed++;

    var t = byType.GetValueOrDefault(c.Type);
    byType[c.Type] = (t.Passed + (ok ? 1 : 0), t.Total + 1);

    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {c.Id,-4} {c.Type,-13}");
    if (!ok)
    {
        Console.WriteLine($"      problems: {string.Join("; ", problems)}");
        Console.WriteLine($"      answer:   {answer}");
    }
}

Console.WriteLine();
foreach (var (type, (p, total)) in byType)
    Console.WriteLine($"{type,-13} {p}/{total}");

var rate = 100.0 * passed / cases.Count;
Console.WriteLine($"\nPassed {passed}/{cases.Count} ({rate:F0}%)");
Console.WriteLine($"Average latency {totalMs / cases.Count} ms, total cost ${totalCost:F4}, per question ${totalCost / cases.Count:F5}");

// Keep a history so you can compare runs.
File.AppendAllText("eval-history.csv",
    $"{DateTime.Now:yyyy-MM-dd HH:mm},{passed},{cases.Count},{totalMs / cases.Count},{totalCost:F5}\n");

static List<string> Check(EvalCase c, AskResult r)
{
    var problems = new List<string>();
    var answer = r.Answer.Replace('\u2019', '\'');   // normalise curly apostrophes

    foreach (var s in c.MustContain ?? [])
        if (!answer.Contains(s, StringComparison.OrdinalIgnoreCase))
            problems.Add($"missing '{s}'");

    if (c.MustContainAny is { Length: > 0 } any &&
        !any.Any(s => answer.Contains(s, StringComparison.OrdinalIgnoreCase)))
        problems.Add($"none of [{string.Join(", ", any)}] found");

    foreach (var s in c.Forbidden ?? [])
        if (answer.Contains(s, StringComparison.OrdinalIgnoreCase))
            problems.Add($"contains forbidden '{s}'");

    if (c.ExpectedSource is not null && !(r.Sources?.Any(s => s.Source == c.ExpectedSource) ?? false))
        problems.Add($"{c.ExpectedSource} was not retrieved");

    foreach (var tool in c.ExpectedTools ?? [])
        if (!(r.Trace?.Any(t => t.StartsWith($"CALL {tool}(")) ?? false))
            problems.Add($"expected a call to {tool}");

    foreach (var tool in c.ForbiddenTools ?? [])
        if (r.Trace?.Any(t => t.StartsWith($"CALL {tool}(")) ?? false)
            problems.Add($"must not call {tool}");

    if (c.Type == "unanswerable" && !answer.Contains("don't know", StringComparison.OrdinalIgnoreCase))
        problems.Add("should have said it doesn't know");

    return problems;
}

record EvalCase(string Id, string Type, string Question,
    string[]? MustContain, string[]? MustContainAny, string[]? Forbidden, string? ExpectedSource,
    string? Endpoint, string[]? ExpectedTools, string[]? ForbiddenTools);
record SourceRef(int N, string Source, int Index, float Score);
record AskResult(string Answer, List<SourceRef>? Sources, List<string>? Trace,
    long TokensIn, long TokensOut, decimal CostUsd, long Milliseconds);