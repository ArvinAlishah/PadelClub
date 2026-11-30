using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// اجاره‌دهنده (مالک باشگاه): درخواست، پروفایل و داشبورد
[Route("api/rental-owner")]
public class RentalOwnerController(RentalOwnerService owners) : AppControllerBase
{
    [HttpPost("apply")]
    public async Task<ActionResult<RentalOwnerDto>> Apply(RentalOwnerApplyDto dto, CancellationToken ct)
        => Respond(await owners.ApplyAsync(CurrentUserId, dto, ct));

    [HttpGet("me")]
    public async Task<ActionResult<RentalOwnerDto>> Me(CancellationToken ct)
        => Respond(await owners.GetMineAsync(CurrentUserId, ct));

    [HttpPut("me")]
    public async Task<ActionResult<RentalOwnerDto>> Update(RentalOwnerUpdateDto dto, CancellationToken ct)
        => Respond(await owners.UpdateAsync(CurrentUserId, dto, ct));

    [HttpGet("dashboard")]
    [Authorize(Policy = Policies.ClubManage)]
    public async Task<ActionResult<RentalOwnerDashboardDto>> Dashboard(CancellationToken ct)
        => Respond(await owners.GetDashboardAsync(CurrentUserId, ct));
}
