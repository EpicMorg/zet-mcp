namespace AstroZetMcp;

/// <summary>Where the HTTP server listens and what it asks of clients.</summary>
public sealed record ServerOptions
{
    /// <summary>This computer only by default; another address needs a token.</summary>
    public string BindAddress { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 47810;

    /// <summary>Bearer token; empty = none, only allowed for this computer.</summary>
    public string Token { get; init; } = "";

    public bool IsLoopback => BindAddress is "127.0.0.1" or "localhost";

    /// <summary>Address for clients; for "all interfaces" it has the name of this computer.</summary>
    public string Url => $"http://{(BindAddress == "0.0.0.0" ? Environment.MachineName : BindAddress)}:{Port}/mcp";
}

/// <summary>Asks the user before the agent changes a file of ZET; false = refused.</summary>
public sealed record Approval(Func<string, CancellationToken, Task<bool>> Ask);
