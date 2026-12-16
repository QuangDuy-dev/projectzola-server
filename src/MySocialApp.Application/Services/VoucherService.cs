using Microsoft.EntityFrameworkCore;
using MySocialApp.Application.DTOs.Vouchers;
using MySocialApp.Application.Interfaces;
using MySocialApp.Domain.Entities;

namespace MySocialApp.Application.Services;

public class VoucherService : IVoucherService
{
    private readonly IApplicationDbContext _context;

    public VoucherService(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<VoucherDto>> GetActiveAsync()
    {
        var now = DateTime.UtcNow;
        var vouchers = await _context.Vouchers
            .AsNoTracking()
            .Where(v => v.IsActive
                        && (v.ExpiresAt == null || v.ExpiresAt > now)
                        && (v.UsageLimit == null || v.UsedCount < v.UsageLimit))
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync();

        return vouchers.Select(MapToDto).ToList();
    }

    public async Task<ValidateVoucherResponse> ValidateAsync(string code, decimal orderAmount)
    {
        var normalizedCode = NormalizeCode(code);
        var voucher = await _context.Vouchers
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Code == normalizedCode)
            ?? throw new KeyNotFoundException($"Mã voucher \"{normalizedCode}\" không tồn tại.");

        var discount = ValidateAndComputeDiscount(voucher, orderAmount);
        var finalAmount = Math.Max(0m, orderAmount - discount);
        return new ValidateVoucherResponse(MapToDto(voucher), discount, finalAmount);
    }

    public async Task<IReadOnlyList<VoucherDto>> GetAllAsync()
    {
        var vouchers = await _context.Vouchers
            .AsNoTracking()
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync();

        return vouchers.Select(MapToDto).ToList();
    }

    public async Task<VoucherDto> CreateAsync(CreateVoucherRequest request)
    {
        var normalizedCode = NormalizeCode(request.Code);
        var discountType = NormalizeDiscountType(request.DiscountType);

        if (discountType == "Percent" && (request.DiscountValue <= 0 || request.DiscountValue > 100))
            throw new InvalidOperationException("Giá trị giảm theo % phải nằm trong khoảng 1 - 100.");

        var exists = await _context.Vouchers.AnyAsync(v => v.Code == normalizedCode);
        if (exists)
            throw new InvalidOperationException($"Mã voucher \"{normalizedCode}\" đã tồn tại.");

        var now = DateTime.UtcNow;
        var voucher = new Voucher
        {
            Id = Guid.NewGuid(),
            Code = normalizedCode,
            Description = request.Description.Trim(),
            DiscountType = discountType,
            DiscountValue = request.DiscountValue,
            MaxDiscountAmount = request.MaxDiscountAmount,
            MinOrderAmount = request.MinOrderAmount,
            UsageLimit = request.UsageLimit,
            UsedCount = 0,
            ExpiresAt = request.ExpiresAt?.ToUniversalTime(),
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Vouchers.Add(voucher);
        await _context.SaveChangesAsync();
        return MapToDto(voucher);
    }

    public async Task<VoucherDto> UpdateAsync(Guid id, UpdateVoucherRequest request)
    {
        var voucher = await _context.Vouchers.FindAsync(id)
            ?? throw new KeyNotFoundException("Không tìm thấy voucher.");

        var normalizedCode = NormalizeCode(request.Code);
        var discountType = NormalizeDiscountType(request.DiscountType);

        if (discountType == "Percent" && (request.DiscountValue <= 0 || request.DiscountValue > 100))
            throw new InvalidOperationException("Giá trị giảm theo % phải nằm trong khoảng 1 - 100.");

        var duplicate = await _context.Vouchers.AnyAsync(v => v.Id != id && v.Code == normalizedCode);
        if (duplicate)
            throw new InvalidOperationException($"Mã voucher \"{normalizedCode}\" đã tồn tại.");

        voucher.Code = normalizedCode;
        voucher.Description = request.Description.Trim();
        voucher.DiscountType = discountType;
        voucher.DiscountValue = request.DiscountValue;
        voucher.MaxDiscountAmount = request.MaxDiscountAmount;
        voucher.MinOrderAmount = request.MinOrderAmount;
        voucher.UsageLimit = request.UsageLimit;
        voucher.ExpiresAt = request.ExpiresAt?.ToUniversalTime();
        voucher.IsActive = request.IsActive;
        voucher.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return MapToDto(voucher);
    }

    public async Task DeleteAsync(Guid id)
    {
        var voucher = await _context.Vouchers.FindAsync(id)
            ?? throw new KeyNotFoundException("Không tìm thấy voucher.");

        _context.Vouchers.Remove(voucher);
        await _context.SaveChangesAsync();
    }

    internal static decimal ValidateAndComputeDiscount(Voucher voucher, decimal orderAmount)
    {
        if (!voucher.IsActive)
            throw new InvalidOperationException($"Voucher \"{voucher.Code}\" hiện đang tạm ngưng.");

        if (voucher.ExpiresAt.HasValue && voucher.ExpiresAt.Value <= DateTime.UtcNow)
            throw new InvalidOperationException($"Voucher \"{voucher.Code}\" đã hết hạn.");

        if (voucher.UsageLimit.HasValue && voucher.UsedCount >= voucher.UsageLimit.Value)
            throw new InvalidOperationException($"Voucher \"{voucher.Code}\" đã hết lượt sử dụng.");

        if (orderAmount < voucher.MinOrderAmount)
            throw new InvalidOperationException($"Voucher \"{voucher.Code}\" yêu cầu đơn tối thiểu {voucher.MinOrderAmount:N0}₫.");

        decimal discount;
        if (string.Equals(voucher.DiscountType, "Percent", StringComparison.OrdinalIgnoreCase))
        {
            discount = Math.Round(orderAmount * voucher.DiscountValue / 100m, 0, MidpointRounding.AwayFromZero);
            if (voucher.MaxDiscountAmount.HasValue && discount > voucher.MaxDiscountAmount.Value)
                discount = voucher.MaxDiscountAmount.Value;
        }
        else
        {
            discount = voucher.DiscountValue;
        }

        return Math.Min(orderAmount, Math.Max(0m, discount));
    }

    private static string NormalizeCode(string code)
    {
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new InvalidOperationException("Mã voucher không được để trống.");
        return normalized;
    }

    private static string NormalizeDiscountType(string discountType)
    {
        if (string.Equals(discountType?.Trim(), "Percent", StringComparison.OrdinalIgnoreCase))
            return "Percent";
        if (string.Equals(discountType?.Trim(), "Fixed", StringComparison.OrdinalIgnoreCase))
            return "Fixed";
        throw new InvalidOperationException("Loại giảm giá phải là 'Percent' hoặc 'Fixed'.");
    }

    private static VoucherDto MapToDto(Voucher v) => new(
        v.Id,
        v.Code,
        v.Description,
        v.DiscountType,
        v.DiscountValue,
        v.MaxDiscountAmount,
        v.MinOrderAmount,
        v.UsageLimit,
        v.UsedCount,
        v.ExpiresAt,
        v.IsActive,
        v.CreatedAt,
        v.UpdatedAt
    );
}
