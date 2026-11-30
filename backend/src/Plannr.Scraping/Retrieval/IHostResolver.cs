using System.Net;

namespace Plannr.Scraping.Retrieval;

/// <summary>
/// Looks up which addresses a website's name points to (DNS): an outside
/// connection, so behind an interface like every other (D40). The address
/// guard and the browser fetcher use it; tests swap in a stand-in, so the
/// guard's refusals are checked exactly and offline.
/// </summary>
public interface IHostResolver
{
    /// <exception cref="System.Net.Sockets.SocketException">The name doesn't resolve.</exception>
    Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken = default);
}

/// <summary>The real one: .NET's own DNS lookup.</summary>
public sealed class DnsHostResolver : IHostResolver
{
    public Task<IPAddress[]> GetHostAddressesAsync(string host, CancellationToken cancellationToken = default) =>
        Dns.GetHostAddressesAsync(host, cancellationToken);
}
