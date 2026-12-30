namespace RclShared.Services;

/// <param name="Notice">Shown after success instead of the usual thank you, already translated.</param>
public sealed record ContactResult(bool Success, string? ErrorMessage = null, string? Notice = null);

public interface IContactFormService
{
    Task<ContactResult> SendAsync(ContactRequest request, CancellationToken cancellationToken = default);
}