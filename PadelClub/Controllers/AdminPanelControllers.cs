using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// ---------- پنل تخصصی ادمین (جدا از بخش کاربری) ----------

[Route("api/admin/dashboard")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminDashboardController(AdminService admin) : AppControllerBase
{
    [HttpGet]
    public async Task<AdminDashboardDto> Get(CancellationToken ct) => await admin.DashboardAsync(ct);
}

[Route("api/admin/bookings")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminBookingsController(AdminService admin) : AppControllerBase
{
    [HttpGet]
    public async Task<PagedResult<AdminBookingRowDto>> Search([FromQuery] CourtBookingStatus? status, [FromQuery] int? clubId,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => await admin.SearchBookingsAsync(status, clubId, from, to, q, page, pageSize, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminBookingDetailDto>> Get(int id, CancellationToken ct)
        => Respond(await admin.BookingDetailAsync(id, ct));

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, AdminReasonDto dto, CancellationToken ct)
    {
        var result = await admin.CancelBookingAsync(id, CurrentUserId, dto.Reason.Trim(), ct);
        return result.Ok ? Ok(new { refunded = result.Value }) : Error(result.Status, result.Code!, result.Message!);
    }
}

[Route("api/admin/matches")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminMatchesController(AdminService admin) : AppControllerBase
{
    [HttpGet]
    public async Task<PagedResult<AdminMatchRowDto>> Search([FromQuery] MatchStatus? status, [FromQuery] bool? active, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => await admin.SearchMatchesAsync(status, active, q, page, pageSize, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminMatchDetailDto>> Get(int id, CancellationToken ct)
        => Respond(await admin.MatchDetailAsync(id, ct));

    [HttpPost("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetMatchActiveAsync(id, false, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetMatchActiveAsync(id, true, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("{id:int}/result/void")]
    public async Task<IActionResult> VoidResult(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetResultVoidedAsync(id, true, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("{id:int}/result/restore")]
    public async Task<IActionResult> RestoreResult(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetResultVoidedAsync(id, false, CurrentUserId, dto.Reason.Trim(), ct));
}

[Route("api/admin/coaches")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCoachesController(AdminService admin) : AppControllerBase
{
    [HttpGet]
    public async Task<PagedResult<AdminCoachRowDto>> Search([FromQuery] bool? verified, [FromQuery] bool? active, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => await admin.SearchCoachesAsync(verified, active, q, page, pageSize, ct);

    [HttpPost("{id:int}/verify")]
    public async Task<IActionResult> Verify(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetCoachVerifiedAsync(id, true, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("{id:int}/unverify")]
    public async Task<IActionResult> Unverify(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetCoachVerifiedAsync(id, false, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetCoachActiveAsync(id, false, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetCoachActiveAsync(id, true, CurrentUserId, dto.Reason.Trim(), ct));
}

// فهرست همه‌ی باشگاه‌ها (با هر وضعیت) و زمین‌ها؛ تأیید/رد/تعلیق باشگاه در ClubsController است
[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminCatalogController(AdminService admin) : AppControllerBase
{
    [HttpGet("clubs")]
    public async Task<PagedResult<AdminClubRowDto>> Clubs([FromQuery] ClubStatus? status, [FromQuery] string? q,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => await admin.SearchClubsAsync(status, q, page, pageSize, ct);

    [HttpGet("clubs/{clubId:int}/courts")]
    public async Task<List<AdminCourtRowDto>> Courts(int clubId, CancellationToken ct)
        => await admin.CourtsOfClubAsync(clubId, ct);

    [HttpPost("courts/{id:int}/deactivate")]
    public async Task<IActionResult> DeactivateCourt(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetCourtActiveAsync(id, false, CurrentUserId, dto.Reason.Trim(), ct));

    [HttpPost("courts/{id:int}/activate")]
    public async Task<IActionResult> ActivateCourt(int id, AdminReasonDto dto, CancellationToken ct)
        => Respond(await admin.SetCourtActiveAsync(id, true, CurrentUserId, dto.Reason.Trim(), ct));
}

[Route("api/admin/audit")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminAuditController(AdminService admin) : AppControllerBase
{
    [HttpGet]
    public async Task<PagedResult<AuditLogDto>> Search([FromQuery] string? action, [FromQuery] string? entityType, [FromQuery] int? userId,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 30, CancellationToken ct = default)
        => await admin.SearchAuditAsync(action, entityType, userId, from, to, page, pageSize, ct);
}
