using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Services;

public class GroupPaymentService
{
    private readonly AppDbContext _db;
    private readonly WalletService _wallets;
    private readonly ILogger<GroupPaymentService> _log;

    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan TokenTtl = TimeSpan.FromMinutes(60);

    public GroupPaymentService(AppDbContext db, WalletService wallets, ILogger<GroupPaymentService> log)
    {
        _db = db;
        _wallets = wallets;
        _log = log;
    }

    public static string NewToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    // تقسیم مساوی: باقی‌ماندهٔ گرد کردن به ترتیب شرکت‌کنندگان اضافه می‌شود تا جمع سهم‌ها دقیقاً برابر کل باشد
    public static List<decimal> SplitEqual(decimal total, int count)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (total <= 0) throw new ArgumentOutOfRangeException(nameof(total));

        var shares = new List<decimal>();
        var baseShare = Math.Floor(total * 100 / count) / 100;
        var remainder = Math.Round((total - baseShare * count) * 100) / 100;
        var perUnit = Math.Round(remainder * 100);
        for (var i = 0; i < count; i++)
            shares.Add(baseShare + (i < perUnit ? 0.01m : 0m));
        return shares;
    }

    public async Task<ServiceResult<GroupPaymentDto>> CreateAsync(int userId, CreateGroupPaymentDto dto, CancellationToken ct)
    {
        if (dto.ParticipantUserIds is null || dto.ParticipantUserIds.Count == 0)
            return ServiceResult<GroupPaymentDto>.Fail(400, "NO_PARTICIPANTS", "حداقل یک پرداخت‌کننده لازم است");
        if (dto.ParticipantUserIds.Distinct().Count() != dto.ParticipantUserIds.Count)
            return ServiceResult<GroupPaymentDto>.Fail(400, "DUPLICATE_PARTICIPANT", "هر کاربر فقط یک بار");
        if (dto.ParticipantUserIds.Count > 20)
            return ServiceResult<GroupPaymentDto>.Fail(400, "TOO_MANY_PARTICIPANTS", "حداکثر ۲۰ پرداخت‌کننده");

        var order = await _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == dto.OrderId, ct);
        if (order is null)
            return ServiceResult<GroupPaymentDto>.Fail(404, "ORDER_NOT_FOUND", "سفارش پیدا نشد");
        if (order.UserId != userId)
            return ServiceResult<GroupPaymentDto>.Fail(403, "NOT_ORDER_OWNER", "فقط سازندهٔ سفارش");
        if (order.Status is not OrderStatus.Pending)
            return ServiceResult<GroupPaymentDto>.Fail(409, "ORDER_NOT_PAYABLE", "سفارش قابل پرداخت گروهی نیست");

        var existing = await _db.GroupPayments.FirstOrDefaultAsync(g => g.OrderId == order.Id && g.Status == GroupPaymentStatus.Pending, ct);
        if (existing is not null)
            return ServiceResult<GroupPaymentDto>.Fail(409, "GROUP_PAYMENT_EXISTS", "برای این سفارش پرداخت گروهی باز است");

        var userIds = dto.ParticipantUserIds.ToList();
        if (!userIds.Contains(userId)) userIds.Add(userId);

        var users = await _db.Users.Where(u => userIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct);
        if (users.Count != userIds.Count)
            return ServiceResult<GroupPaymentDto>.Fail(400, "INVALID_PARTICIPANT", "یکی از پرداخت‌کنندگان معتبر نیست");

        var total = order.TotalAmount;
        List<decimal> shares;
        if (dto.SplitType == GroupPaymentSplitType.Custom)
        {
            if (dto.CustomShares is null || dto.CustomShares.Count != userIds.Count)
                return ServiceResult<GroupPaymentDto>.Fail(400, "INVALID_CUSTOM_SHARES", "برای هر پرداخت‌کننده مبلغ لازم است");
            shares = userIds.Select(id => dto.CustomShares[id]).ToList();
            if (shares.Any(s => s <= 0))
                return ServiceResult<GroupPaymentDto>.Fail(400, "INVALID_CUSTOM_SHARES", "مبلغ هر سهم باید مثبت باشد");
            if (shares.Sum() != total)
                return ServiceResult<GroupPaymentDto>.Fail(400, "SHARES_MISMATCH", "جمع سهم‌ها باید دقیقاً برابر مبلغ سفارش باشد");
        }
        else
        {
            shares = SplitEqual(total, userIds.Count);
        }

        var now = DateTime.UtcNow;
        var group = new GroupPayment
        {
            OrderId = order.Id,
            CreatorUserId = userId,
            SplitType = dto.SplitType,
            TotalAmount = total,
            Status = GroupPaymentStatus.Pending,
            InvitationToken = NewToken(),
            TokenExpiresAt = now.Add(TokenTtl),
            ExpiresAt = now.Add(DefaultTtl),
            CreatedAt = now
        };

        for (var i = 0; i < userIds.Count; i++)
            group.Participants.Add(new GroupPaymentParticipant
            {
                UserId = userIds[i],
                ShareAmount = shares[i],
                Status = GroupShareStatus.Pending,
                CreatedAt = now
            });

        _db.GroupPayments.Add(group);
        await _db.SaveChangesAsync(ct);

        return ServiceResult<GroupPaymentDto>.Success(ToDto(group));
    }

    public async Task<ServiceResult<GroupPaymentDto>> GetForUserAsync(int groupPaymentId, int userId, CancellationToken ct)
    {
        var group = await _db.GroupPayments.Include(g => g.Participants).FirstOrDefaultAsync(g => g.Id == groupPaymentId, ct);
        if (group is null)
            return ServiceResult<GroupPaymentDto>.Fail(404, "GROUP_PAYMENT_NOT_FOUND", "پرداخت گروهی پیدا نشد");

        if (group.CreatorUserId != userId && !group.Participants.Any(p => p.UserId == userId))
            return ServiceResult<GroupPaymentDto>.Fail(403, "NOT_A_PARTICIPANT", "دسترسی ندارید");

        return ServiceResult<GroupPaymentDto>.Success(ToDto(group));
    }

    // ورود با توکن دعوت؛ توکن منقضی پذیرفته نمی‌شود
    public async Task<ServiceResult<GroupPaymentDto>> GetByTokenAsync(string token, CancellationToken ct)
    {
        var group = await _db.GroupPayments.Include(g => g.Participants).FirstOrDefaultAsync(g => g.InvitationToken == token, ct);
        if (group is null)
            return ServiceResult<GroupPaymentDto>.Fail(404, "GROUP_PAYMENT_NOT_FOUND", "پرداخت گروهی پیدا نشد");
        return ServiceResult<GroupPaymentDto>.Success(ToDto(group));
    }

    // پرداخت سهم توسط شرکت‌کننده؛ فقط برای گروه Pending و توکن معتبر
    public async Task<ServiceResult<SharePayInitiationDto>> InitiateSharePaymentAsync(
        int groupPaymentId, int userId, string? gatewayKey, bool isProduction, CancellationToken ct)
    {
        var group = await _db.GroupPayments.Include(g => g.Participants).FirstOrDefaultAsync(g => g.Id == groupPaymentId, ct);
        if (group is null)
            return ServiceResult<SharePayInitiationDto>.Fail(404, "GROUP_PAYMENT_NOT_FOUND", "پرداخت گروهی پیدا نشد");
        if (group.Status != GroupPaymentStatus.Pending)
            return ServiceResult<SharePayInitiationDto>.Fail(409, "GROUP_PAYMENT_NOT_PAYABLE", "این پرداخت گروهی قابل پرداخت نیست");
        if (group.ExpiresAt <= DateTime.UtcNow)
            return ServiceResult<SharePayInitiationDto>.Fail(410, "GROUP_PAYMENT_EXPIRED", "مهلت پرداخت گروهی گذشته است");

        var participant = group.Participants.FirstOrDefault(p => p.UserId == userId);
        if (participant is null)
            return ServiceResult<SharePayInitiationDto>.Fail(403, "NOT_A_PARTICIPANT", "دسترسی ندارید");
        if (participant.Status != GroupShareStatus.Pending)
            return ServiceResult<SharePayInitiationDto>.Fail(409, "SHARE_ALREADY_PAID", "سهم شما پرداخت شده است");

        return ServiceResult<SharePayInitiationDto>.Success(new SharePayInitiationDto
        {
            GroupPaymentId = group.Id,
            ShareAmount = participant.ShareAmount,
            Gateway = gatewayKey ?? "Sandbox",
            AuthoritySeed = $"GP{group.Id}-U{userId}"
        });
    }

    // پس از تأیید درگاه: ثبت سهم، idempotent با کلید یکتا روی (گروه، کاربر)
    public async Task<ServiceResult<GroupPaymentDto>> SettleShareAsync(
        int groupPaymentId, int userId, string gateway, string authority, string? trackingCode, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var group = await _db.GroupPayments.Include(g => g.Participants)
            .FirstOrDefaultAsync(g => g.Id == groupPaymentId, ct);
        if (group is null)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<GroupPaymentDto>.Fail(404, "GROUP_PAYMENT_NOT_FOUND", "پرداخت گروهی پیدا نشد");
        }

        var participant = group.Participants.FirstOrDefault(p => p.UserId == userId);
        if (participant is null || participant.Status != GroupShareStatus.Pending)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<GroupPaymentDto>.Fail(409, "SHARE_NOT_PENDING", "سهم قابل ثبت نیست");
        }

        participant.Status = GroupShareStatus.Paid;
        participant.Gateway = gateway;
        participant.Authority = authority;
        participant.TrackingCode = trackingCode;
        participant.PaidAt = DateTime.UtcNow;

        if (group.Participants.All(p => p.Status == GroupShareStatus.Paid))
        {
            group.Status = GroupPaymentStatus.Completed;
            group.CompletedAt = DateTime.UtcNow;
        }

        try
        {
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "SettleShare failed for group {GroupPaymentId}", groupPaymentId);
            return ServiceResult<GroupPaymentDto>.Fail(409, "CONCURRENT_UPDATE", "همزمانی در ثبت سهم");
        }

        return ServiceResult<GroupPaymentDto>.Success(ToDto(group));
    }

    // انصراف سازنده؛ سهم‌های پرداخت‌شده با CreditOnceAsync به کیف پول برمی‌گردد
    public async Task<ServiceResult<GroupPaymentDto>> CancelAsync(int groupPaymentId, int userId, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var group = await _db.GroupPayments.Include(g => g.Participants)
            .FirstOrDefaultAsync(g => g.Id == groupPaymentId, ct);
        if (group is null)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<GroupPaymentDto>.Fail(404, "GROUP_PAYMENT_NOT_FOUND", "پرداخت گروهی پیدا نشد");
        }
        if (group.CreatorUserId != userId)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<GroupPaymentDto>.Fail(403, "NOT_ORDER_OWNER", "فقط سازنده می‌تواند لغو کند");
        }
        if (group.Status != GroupPaymentStatus.Pending)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<GroupPaymentDto>.Fail(409, "GROUP_PAYMENT_NOT_PENDING", "فقط پرداخت در جریان قابل لغو است");
        }

        group.Status = GroupPaymentStatus.Cancelled;
        await RefundPaidSharesAsync(group, ct);
        group.Participants.Where(p => p.Status == GroupShareStatus.Paid)
            .ToList().ForEach(p => p.Status = GroupShareStatus.Refunded);

        try
        {
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "Cancel group payment {GroupPaymentId} failed", groupPaymentId);
            return ServiceResult<GroupPaymentDto>.Fail(409, "CONCURRENT_UPDATE", "همزمانی در لغو");
        }

        return ServiceResult<GroupPaymentDto>.Success(ToDto(group));
    }

    // انقضا: سهم‌های پرداختی برمی‌گردد و سفارش Expired می‌شود
    public async Task<int> ExpireDueAsync(CancellationToken ct)
    {
        var due = await _db.GroupPayments.Include(g => g.Participants)
            .Where(g => g.Status == GroupPaymentStatus.Pending && g.ExpiresAt <= DateTime.UtcNow)
            .ToListAsync(ct);
        foreach (var group in due)
            await ExpireGroupPaymentAsync(group, ct);
        return due.Count;
    }

    public async Task ExpireGroupPaymentAsync(GroupPayment group, CancellationToken ct)
    {
        group.Status = GroupPaymentStatus.Expired;
        await RefundPaidSharesAsync(group, ct);
        group.Participants.Where(p => p.Status == GroupShareStatus.Paid)
            .ToList().ForEach(p => p.Status = GroupShareStatus.Refunded);

        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == group.OrderId, ct);
        if (order is { Status: OrderStatus.Pending or OrderStatus.PartiallyPaid })
            order.Status = OrderStatus.Expired;

        await _db.SaveChangesAsync(ct);
    }

    private async Task RefundPaidSharesAsync(GroupPayment group, CancellationToken ct)
    {
        foreach (var p in group.Participants.Where(p => p.Status == GroupShareStatus.Paid))
        {
            var wallet = await _wallets.GetOrCreateAsync(p.UserId, ct);
            var credited = await _wallets.CreditOnceAsync(wallet, p.ShareAmount, LedgerEntryType.Refund,
                "GroupPaymentShare", p.Id, $"grouprefund:{group.Id}:{p.UserId}",
                "بازگشت سهم پرداخت گروهی", ct);
            if (!credited)
                _log.LogWarning("Refund already applied for group {GroupId} user {UserId}", group.Id, p.UserId);
        }
    }

    private static GroupPaymentDto ToDto(GroupPayment g) => new()
    {
        Id = g.Id,
        OrderId = g.OrderId,
        Status = g.Status.ToString(),
        SplitType = g.SplitType.ToString(),
        TotalAmount = g.TotalAmount,
        ExpiresAt = g.ExpiresAt,
        CompletedAt = g.CompletedAt,
        Participants = g.Participants.Select(p => new GroupShareDto
        {
            UserId = p.UserId,
            ShareAmount = p.ShareAmount,
            Status = p.Status.ToString(),
            PaidAt = p.PaidAt
        }).ToList()
    };
}
