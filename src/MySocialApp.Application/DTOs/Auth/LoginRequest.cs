using System.ComponentModel.DataAnnotations;

namespace MySocialApp.Application.DTOs.Auth;

public class LoginRequest : IValidatableObject
{
    public string? Username { get; set; }
    public string? Identifier { get; set; }
    public string? Email { get; set; }

    [Required]
    public string Password { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Identifier) &&
            string.IsNullOrWhiteSpace(Username) &&
            string.IsNullOrWhiteSpace(Email))
        {
            yield return new ValidationResult(
                "Username or email is required.",
                new[] { nameof(Identifier) });
        }
    }
}
