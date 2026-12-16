using System.ComponentModel.DataAnnotations;

namespace RclShared.Services;

/// <summary>
///     Eingaben des Kontaktformulars. Die ErrorMessages sind englische Loc-Keys und werden vom
///     <c>LocalizedDataAnnotationsValidator</c> übersetzt.
/// </summary>
public sealed class ContactRequest
{
    [Required(ErrorMessage = "Please enter your name.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "The name must be 2-100 characters long.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please enter your email address.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [StringLength(200, ErrorMessage = "The email address must not exceed 200 characters.")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Please enter a subject.")]
    [StringLength(150, ErrorMessage = "The subject must not exceed 150 characters.")]
    public string Subject { get; set; } = "";

    [Required(ErrorMessage = "Please enter a message.")]
    [StringLength(4000, MinimumLength = 10, ErrorMessage = "The message must be 10-4000 characters long.")]
    public string Message { get; set; } = "";

    // Honeypot - muss leer bleiben (siehe Contact.razor)
    public string? Website { get; set; }

    // Zeitstempel des Formularaufrufs für Zeitprüfung
    public DateTimeOffset OpenedAt { get; set; } = DateTimeOffset.UtcNow;
}