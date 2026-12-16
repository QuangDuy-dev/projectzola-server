using MySocialApp.Application.DTOs.Vouchers;

namespace MySocialApp.Application.Interfaces;

public interface IVoucherService
{
    Task<IReadOnlyList<VoucherDto>> GetActiveAsync();
    Task<ValidateVoucherResponse> ValidateAsync(string code, decimal orderAmount);
    Task<IReadOnlyList<VoucherDto>> GetAllAsync();
    Task<VoucherDto> CreateAsync(CreateVoucherRequest request);
    Task<VoucherDto> UpdateAsync(Guid id, UpdateVoucherRequest request);
    Task DeleteAsync(Guid id);
}
