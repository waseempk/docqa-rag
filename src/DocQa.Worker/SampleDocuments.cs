using DocQa.Application.AI;
using DocQa.Application.Rag;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DocQa.Worker;

/// <summary>Embeds the sample documents used by /ask and /agent, at start and after a change of model. Unchanged files are skipped.</summary>
public class SampleDocuments(Ingestor ingestor, IAiModels models, ILogger<SampleDocuments> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        string? done = null;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var model = await models.EmbeddingModelAsync(stop);
                if (model != done)
                    await ingestor.IngestFolderAsync(Path.Combine(AppContext.BaseDirectory, "Data"), stop);
                done = model;
                await Task.Delay(TimeSpan.FromSeconds(10), stop);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                log.LogError(e, "sample documents could not be embedded, will retry");
                await Task.Delay(TimeSpan.FromSeconds(30), stop);
            }
        }
    }
}
