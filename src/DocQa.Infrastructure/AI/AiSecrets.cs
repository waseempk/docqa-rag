using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// Encrypts the API keys stored in the database. The key for that lives in a folder of its own (Secrets:KeysPath),
/// so neither a copy of the database nor a backup is enough to read them.
/// </summary>
public class AiSecrets(IConfiguration configuration)
{
    private readonly Lazy<IDataProtector> _protector = new(() =>
    {
        var path = configuration["Secrets:KeysPath"] is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocQa", "secrets");
        return DataProtectionProvider.Create(new DirectoryInfo(path), b =>
        {
            b.SetApplicationName("DocQa.Secrets");
            if (configuration.GetValue("Secrets:ReadOnly", false))
                b.DisableAutomaticKeyGeneration();   // the worker only reads
        }).CreateProtector("ai-keys");
    });

    public string Protect(string secret) => _protector.Value.Protect(secret);
    public string Unprotect(string stored) => _protector.Value.Unprotect(stored);
}
