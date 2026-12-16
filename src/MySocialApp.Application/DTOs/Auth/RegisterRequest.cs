using System.ComponentModel.DataAnnotations;

namespace MySocialApp.Application.DTOs.Auth;

public class RegisterRequest
{
    [Required]
    [StringLength(50, MinimumLength = 3)]
    [RegularExpression(@"^[a-zA-Z0-9._-]{3,50}$", ErrorMessage = "Tên đăng nhập chỉ được chứa chữ cái không dấu, chữ số, dấu chấm (.), gạch dưới (_) hoặc gạch ngang (-), không có khoảng trắng.")]
    public string Username { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string DisplayName { get; set; } = string.Empty;

    [Required]
    [StringLength(10, MinimumLength = 4)]
    public string OtpCode { get; set; } = string.Empty;
}
