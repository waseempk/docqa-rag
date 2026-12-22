namespace DocQa.Application.Agent;

/// <summary>Who is calling. Decided by the server from the credential, never by the client.</summary>
public enum CallerRole
{
    Customer,
    SupportAgent
}