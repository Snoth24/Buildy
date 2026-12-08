namespace Buildy.Modules.Identity.Application.PlatformAdmin;

/// <summary>
/// SA-01 data visibility: contact details are masked in platform lists and shown in full only in the
/// detail of one account or tenant. "ana.perez@example.com" becomes "a***@example.com".
/// </summary>
public static class ContactMasking
{
    public static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var at = email.LastIndexOf('@');
        return at <= 0 || at == email.Length - 1
            ? "***"
            : $"{email[0]}***{email[at..]}";
    }
}
