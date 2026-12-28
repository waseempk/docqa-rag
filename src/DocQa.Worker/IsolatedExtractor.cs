using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DocQa.Application.Chats;

namespace DocQa.Worker;

/// <summary>
/// Reads each file in its own short-lived process. A file made to crash, hang or fill the memory of the reader
/// ends only that process. It is given no secrets either, so there is nothing for a malicious file to steal.
/// </summary>
public class IsolatedExtractor
{
    private const string MemoryLimit = "0x20000000";   // 512 MB, .NET reads this setting as hexadecimal

    // The only environment variables the child gets.
    private static readonly string[] Allowed = ["PATH", "DOTNET_ROOT", "SystemRoot", "TEMP", "TMP", "TMPDIR"];

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(60);

    public async Task<IReadOnlyList<PageText>> ExtractAsync(string fileName, byte[] content, CancellationToken ct)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            // Only the extension is passed on, never the name the user chose.
            ArgumentList = { typeof(WorkerApp).Assembly.Location, "extract", Path.GetExtension(fileName).ToLowerInvariant() },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var name in start.Environment.Keys.Except(Allowed, StringComparer.OrdinalIgnoreCase).ToList())
            start.Environment.Remove(name);
        start.Environment["DOTNET_GCHeapHardLimit"] = MemoryLimit;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        using var process = Process.Start(start)!;
        try
        {
            // Read while writing, so neither side can block the other.
            var output = new MemoryStream();
            var errors = new MemoryStream();
            var reading = Task.WhenAll(
                process.StandardOutput.BaseStream.CopyToAsync(output, timeout.Token),
                process.StandardError.BaseStream.CopyToAsync(errors, timeout.Token));
            try
            {
                await process.StandardInput.BaseStream.WriteAsync(content, timeout.Token);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The child ended early. Its exit code says so below.
            }

            await reading;
            await process.WaitForExitAsync(timeout.Token);

            if (process.ExitCode != 0)
                throw new InvalidDataException("The file could not be read.",
                    new Exception(Encoding.UTF8.GetString(errors.ToArray())));   // the details are only for the log

            var result = JsonSerializer.Deserialize<ExtractResult>(output.ToArray())!;
            return result.Error is null ? result.Pages : throw new InvalidDataException(result.Error);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidDataException("The file took too long to read.");
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }
}
