using System.Net;
using DocQa.Infrastructure.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace DocQa.IntegrationTests;

public class FigureAccessTests(AppFixture app) : IClassFixture<AppFixture>
{
    [Fact]
    public async Task A_figure_is_found_with_its_chat_and_only_shown_to_members()
    {
        var chat = Guid.Parse(await app.CreateChatAsync("report.txt", "Report text"));
        var other = await app.CreateChatAsync("other.txt", "Other text");
        var figure = Guid.NewGuid();
        var vector = new float[1536];
        vector[0] = 1;
        await using (var db = new Factory(app.AppConnection).CreateDbContext())
        {
            var document = await db.ChatDocuments.Where(d => d.ChatId == chat).Select(d => d.Id).SingleAsync();
            db.ChatFigures.Add(new ChatFigureRow { Id = figure, ChatId = chat, DocumentId = document, MediaType = "image/jpeg", Content = [1, 2, 3] });
            db.ChatChunks.Add(new ChatChunkRow
            {
                ChatId = chat, DocumentId = document, Index = 9, Page = 2, FigureId = figure, Text = "Figure: a chart", Embedding = new Vector(vector)
            });
            await db.SaveChangesAsync();
        }

        // Even when only one text passage is asked for, the figure has its own place.
        var hits = await new PgChatSearch(new Factory(app.AppConnection)).SearchAsync(chat, vector, 1, default);
        Assert.Equal([null, figure], hits.Select(h => h.FigureId));

        var shown = await app.Owner.GetAsync($"/api/chats/{chat}/figures/{figure}");
        Assert.Equal("image/jpeg", shown.Content.Headers.ContentType!.MediaType);
        Assert.Contains("sandbox", shown.Headers.GetValues("Content-Security-Policy").Single());

        Assert.Equal(HttpStatusCode.NotFound, (await app.Outsider.GetAsync($"/api/chats/{chat}/figures/{figure}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Owner.GetAsync($"/api/chats/{other}/figures/{figure}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Anonymous().GetAsync($"/api/chats/{chat}/figures/{figure}")).StatusCode);
    }

    private sealed class Factory(string connection) : IDbContextFactory<DocQaDbContext>
    {
        public DocQaDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<DocQaDbContext>().UseNpgsql(connection, n => n.UseVector()).Options);
    }
}
