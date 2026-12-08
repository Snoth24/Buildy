using Buildy.Modules.Sites.Application.Abstractions;
using DnsClient;
using Microsoft.Extensions.Logging;

namespace Buildy.Modules.Sites.Infrastructure.Services;

/// <summary>Looks up TXT records with the system resolvers (no caching, short timeout).</summary>
public sealed class DnsDomainVerifier(ILogger<DnsDomainVerifier> logger) : IDomainVerifier
{
    private static readonly LookupClient Client = new(new LookupClientOptions
    {
        UseCache = false,
        Timeout = TimeSpan.FromSeconds(5),
        Retries = 1,
        ThrowDnsErrors = false
    });

    public async Task<bool> HasTxtRecordAsync(string recordName, string expectedValue, CancellationToken ct = default)
    {
        try
        {
            var response = await Client.QueryAsync(recordName, QueryType.TXT, QueryClass.IN, ct);
            return response.Answers
                .TxtRecords()
                .SelectMany(r => r.Text)
                .Any(text => string.Equals(text.Trim(), expectedValue, StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is DnsResponseException or OperationCanceledException or System.Net.Sockets.SocketException)
        {
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            logger.LogInformation("TXT lookup for {RecordName} failed: {Message}", recordName, ex.Message);
            return false;
        }
    }
}
