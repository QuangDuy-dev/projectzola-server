using System.ComponentModel.DataAnnotations;

namespace MySocialApp.Application.DTOs.Vouchers;

public record VoucherDto(
    Guid Id,
    string Code,
    string Description,
    string DiscountType,
    decimal DiscountValue,
    decimal? MaxDiscountAmount,
    decimal MinOrderAmount,
    int? UsageLimit,
    int UsedCount,
    DateTime? ExpiresAt,
    bool IsActive,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

public class CreateVoucherRequest
{
    [Required]
    [StringLength(40, MinimumLength = 2)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(255, MinimumLength = 1)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public string DiscountType { get; set; } = "Fixed";

    [Range(0.01, 1000000000)]
    public decimal DiscountValue { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    [Range(0, 1000000000)]
    public decimal MinOrderAmount { get; set; }

    public int? UsageLimit { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public bool IsActive { get; set; } = true;
}

public class UpdateVoucherRequest
{
    [Required]
    [StringLength(40, MinimumLength = 2)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(255, MinimumLength = 1)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public string DiscountType { get; set; } = "Fixed";

    [Range(0.01, 1000000000)]
    public decimal DiscountValue { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    [Range(0, 1000000000)]
    public decimal MinOrderAmount { get; set; }

    public int? UsageLimit { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public bool IsActive { get; set; } = true;
}

public class ValidateVoucherRequest
{
    [Required]
    public string Code { get; set; } = string.Empty;

    [Range(0, 1000000000)]
    public decimal OrderAmount { get; set; }
}

public record ValidateVoucherResponse(
    VoucherDto Voucher,
    decimal DiscountAmount,
    decimal FinalAmount
);
