using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySocialApp.Application.DTOs.Common;
using MySocialApp.Application.DTOs.Vouchers;
using MySocialApp.Application.Interfaces;

namespace MySocialApp.Api.Controllers;

[ApiController]
public class VouchersController : ControllerBase
{
    private readonly IVoucherService _voucherService;

    public VouchersController(IVoucherService voucherService)
    {
        _voucherService = voucherService;
    }

    [HttpGet("api/vouchers/active")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<VoucherDto>>>> GetActive()
    {
        var vouchers = await _voucherService.GetActiveAsync();
        return Ok(ApiResponse<IReadOnlyList<VoucherDto>>.SuccessResponse(vouchers));
    }

    [HttpPost("api/vouchers/validate")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<ValidateVoucherResponse>>> Validate([FromBody] ValidateVoucherRequest request)
    {
        var result = await _voucherService.ValidateAsync(request.Code, request.OrderAmount);
        return Ok(ApiResponse<ValidateVoucherResponse>.SuccessResponse(result));
    }

    [HttpGet("api/admin/vouchers")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<VoucherDto>>>> AdminGetAll()
    {
        var vouchers = await _voucherService.GetAllAsync();
        return Ok(ApiResponse<IReadOnlyList<VoucherDto>>.SuccessResponse(vouchers));
    }

    [HttpPost("api/admin/vouchers")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ApiResponse<VoucherDto>>> AdminCreate([FromBody] CreateVoucherRequest request)
    {
        var created = await _voucherService.CreateAsync(request);
        return Ok(ApiResponse<VoucherDto>.SuccessResponse(created, "Tạo voucher thành công."));
    }

    [HttpPut("api/admin/vouchers/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ApiResponse<VoucherDto>>> AdminUpdate(Guid id, [FromBody] UpdateVoucherRequest request)
    {
        var updated = await _voucherService.UpdateAsync(id, request);
        return Ok(ApiResponse<VoucherDto>.SuccessResponse(updated, "Cập nhật voucher thành công."));
    }

    [HttpDelete("api/admin/vouchers/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ApiResponse<object>>> AdminDelete(Guid id)
    {
        await _voucherService.DeleteAsync(id);
        return Ok(ApiResponse<object>.SuccessResponse(new { id }, "Đã xóa voucher."));
    }
}
