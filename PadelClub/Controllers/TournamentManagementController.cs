using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PadelClub.Controllers;

// مدیریت تورنمنت توسط باشگاه؛ مالکیت هر تورنمنت در سرویس چک می‌شود
[Route("api/manage/tournaments")]
[Authorize(Policy = Policies.ClubManage)]
public class TournamentManagementController(TournamentManagementService tournaments) : AppControllerBase
{
    [HttpPost]
    public async Task<ActionResult<int>> Create(TournamentUpsertDto dto, CancellationToken ct)
        => Respond(await tournaments.CreateAsync(CurrentUserId, IsAdmin, dto, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, TournamentUpsertDto dto, CancellationToken ct)
        => Respond(await tournaments.UpdateAsync(id, CurrentUserId, IsAdmin, dto, ct));

    [HttpPost("{id:int}/open-registration")]
    public async Task<IActionResult> OpenRegistration(int id, CancellationToken ct)
        => Respond(await tournaments.OpenRegistrationAsync(id, CurrentUserId, IsAdmin, ct));

    [HttpPost("{id:int}/close-registration")]
    public async Task<IActionResult> CloseRegistration(int id, CancellationToken ct)
        => Respond(await tournaments.CloseRegistrationAsync(id, CurrentUserId, IsAdmin, ct));

    [HttpPut("{id:int}/seeds")]
    public async Task<IActionResult> SetSeeds(int id, SeedsUpdateDto dto, CancellationToken ct)
        => Respond(await tournaments.SetSeedsAsync(id, CurrentUserId, IsAdmin, dto, ct));

    [HttpPost("{id:int}/start")]
    public async Task<IActionResult> Start(int id, CancellationToken ct)
        => Respond(await tournaments.StartAsync(id, CurrentUserId, IsAdmin, ct));

    [HttpPut("{id:int}/matches/{matchId:int}/schedule")]
    public async Task<IActionResult> Schedule(int id, int matchId, ScheduleMatchDto dto, CancellationToken ct)
        => Respond(await tournaments.ScheduleMatchAsync(id, matchId, CurrentUserId, IsAdmin, dto, ct));

    [HttpPost("{id:int}/matches/{matchId:int}/result")]
    public async Task<IActionResult> Result(int id, int matchId, MatchResultDto dto, CancellationToken ct)
        => Respond(await tournaments.EnterResultAsync(id, matchId, CurrentUserId, IsAdmin, dto, ct));

    [HttpPost("{id:int}/matches/{matchId:int}/walkover")]
    public async Task<IActionResult> Walkover(int id, int matchId, WalkoverDto dto, CancellationToken ct)
        => Respond(await tournaments.WalkoverAsync(id, matchId, CurrentUserId, IsAdmin, dto, ct));

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, TournamentCancelDto dto, CancellationToken ct)
        => Respond(await tournaments.CancelAsync(id, CurrentUserId, IsAdmin, dto, ct));
}
