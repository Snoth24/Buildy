namespace Buildy.Modules.Sites.Application.Abstractions;

/// <summary>Checks DNS to prove that a customer controls a custom domain.</summary>
public interface IDomainVerifier
{
    /// <summary>
    /// True when a TXT record named <paramref name="recordName"/> contains
    /// <paramref name="expectedValue"/>. DNS errors and timeouts return false.
    /// </summary>
    Task<bool> HasTxtRecordAsync(string recordName, string expectedValue, CancellationToken ct = default);
}
