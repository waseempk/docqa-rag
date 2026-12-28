using DocQa.Application.Rag;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DocQa.Worker;

/// <summary>Embeds the sample documents used by /ask and /agent, once at start. Unchanged files are skipped.</summary>
public class SampleDocuments(Ingestor ingestor, ILogger<SampleDocuments> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await ingestor.IngestFolderAsync(Path.Combine(AppContext.BaseDirectory, "Data"), stop);
                return;
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                log.LogError(e, "sample documents could not be embedded, will retry");
                await Task.Delay(TimeSpan.FromSeconds(30), stop);
            }
        }
    }
}
