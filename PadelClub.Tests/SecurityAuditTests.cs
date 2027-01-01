using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PadelClub.Common;
using PadelClub.Controllers;
using PadelClub.Data;
using PadelClub.Dtos;
using PadelClub.Entities;
using PadelClub.Enums;
using PadelClub.Services;
using Xunit;

namespace PadelClub.Tests;

public class SecurityAuditTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private static T WithUser<T>(T controller, int userId) where T : ControllerBase
    {
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) }, "test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity),
                TraceIdentifier = "audit-test-request"
            }
        };
        return controller;
    }

    [Fact]
    public void Public_endpoints_have_expected_rate_limit_policies()
    {
        Assert.Equal("public", typeof(CourtPublicController).GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);

        Assert.Equal("public", typeof(CourtsController).GetMethod(nameof(CourtsController.List))!
            .GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
        Assert.Equal("public", typeof(CourtsController).GetMethod(nameof(CourtsController.Get))!
            .GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
        Assert.Equal("search", typeof(ListingsController).GetMethod(nameof(ListingsController.Search))!
            .GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
        Assert.Equal("public", typeof(ListingsController).GetMethod(nameof(ListingsController.Get))!
            .GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task Wallet_moderation_writes_audit_entries()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var userId = await db.Clubs.Where(c => c.Id == seed.ClubId)
            .Select(c => c.RentalOwnerProfile.UserId).SingleAsync();

        var wallet = new Wallet
        {
            UserId = userId,
            Balance = 1_000_000m,
            LockedBalance = 1_000_000m,
            RowVersion = new byte[8],
            CreatedAt = Now.UtcDateTime
        };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();

        var toApprove = new WithdrawalRequest
        {
            WalletId = wallet.Id, Amount = 100_000m, Iban = "IR000000000000000000000000",
            Status = WithdrawalStatus.Pending, CreatedAt = Now.UtcDateTime
        };
        var toReject = new WithdrawalRequest
        {
            WalletId = wallet.Id, Amount = 100_000m, Iban = "IR000000000000000000000001",
            Status = WithdrawalStatus.Pending, CreatedAt = Now.UtcDateTime
        };
        db.WithdrawalRequests.AddRange(toApprove, toReject);
        await db.SaveChangesAsync();

        var payments = new PaymentService(new FakeGateway(), Options.Create(new PaymentOptions()));
        var controller = WithUser(new WalletController(db, new WalletService(db), payments), userId);

        Assert.IsType<NoContentResult>(await controller.Approve(toApprove.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.MarkPaid(toApprove.Id, new WithdrawalPaidDto { TrackingCode = "TRK-1" }, CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.IsType<NoContentResult>(await controller.Reject(toReject.Id, new WithdrawalRejectDto { Reason = "invalid iban" }, CancellationToken.None));

        await using var check = fixture.Create();
        var logs = await check.AuditLogs.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(new[] { "wallet.withdrawal.approve", "wallet.withdrawal.paid", "wallet.withdrawal.reject" },
            logs.Select(a => a.Action).ToArray());
        Assert.All(logs, l =>
        {
            Assert.Equal("WithdrawalRequest", l.EntityType);
            Assert.Equal(userId, l.UserId);
            Assert.Equal("audit-test-request", l.RequestId);
            Assert.False(string.IsNullOrEmpty(l.OldValuesJson));
            Assert.False(string.IsNullOrEmpty(l.NewValuesJson));
        });
    }

    [Fact]
    public async Task Listing_moderation_writes_audit_entries()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var sellerId = await db.Clubs.Where(c => c.Id == seed.ClubId)
            .Select(c => c.RentalOwnerProfile.UserId).SingleAsync();
        var cityId = await db.Cities.Select(c => c.Id).FirstAsync();

        Listing NewListing(ListingStatus status) => new()
        {
            SellerUserId = sellerId, Type = ListingType.CourtForSale, Status = status, Title = "Audit listing",
            Price = 1_000_000m, CityId = cityId, CreatedAt = Now.UtcDateTime, IsActive = true
        };

        var approved = NewListing(ListingStatus.PendingReview);
        var rejected = NewListing(ListingStatus.PendingReview);
        var revised = NewListing(ListingStatus.Published);
        db.Listings.AddRange(approved, rejected, revised);
        await db.SaveChangesAsync();

        var revisionChanges = JsonSerializer.Serialize(new ListingUpsertDto
        {
            Type = revised.Type, Title = "Updated title", Price = revised.Price, CityId = revised.CityId
        });
        var revisionApproved = new ListingRevision
        {
            ListingId = revised.Id, ChangesJson = revisionChanges, Status = ListingRevisionStatus.Pending, CreatedAt = Now.UtcDateTime
        };
        var revisionRejected = new ListingRevision
        {
            ListingId = revised.Id, ChangesJson = revisionChanges, Status = ListingRevisionStatus.Pending, CreatedAt = Now.UtcDateTime
        };
        db.ListingRevisions.AddRange(revisionApproved, revisionRejected);
        await db.SaveChangesAsync();

        var controller = WithUser(new ListingsController(db, TimeProvider.System), sellerId);
        Assert.IsType<NoContentResult>(await controller.Approve(approved.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Reject(rejected.Id, new ListingRejectDto { Reason = "bad" }, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.ApproveRevision(revisionApproved.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.RejectRevision(revisionRejected.Id, new ListingRejectDto { Reason = "bad" }, CancellationToken.None));

        await using var check = fixture.Create();
        var logs = await check.AuditLogs.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(new[]
        {
            "listing.approve", "listing.reject", "listing.revision.approve", "listing.revision.reject"
        }, logs.Select(a => a.Action).ToArray());
        Assert.All(logs, l =>
        {
            Assert.Equal(sellerId, l.UserId);
            Assert.False(string.IsNullOrEmpty(l.OldValuesJson));
            Assert.False(string.IsNullOrEmpty(l.NewValuesJson));
        });
        Assert.Equal("Listing", logs[0].EntityType);
        Assert.Equal("ListingRevision", logs[2].EntityType);
    }

    [Fact]
    public async Task Rental_owner_admin_actions_write_audit_entries()
    {
        using var fixture = new TestDb();
        await using var db = fixture.Create();
        var seed = Seed.Club(db, Now.UtcDateTime.Date);
        var profile = await db.RentalOwnerProfiles.Include(r => r.User)
            .SingleAsync(r => r.Id == db.Clubs.Where(c => c.Id == seed.ClubId).Select(c => c.RentalOwnerProfileId).Single());
        profile.IsVerified = false;
        if (!await db.Roles.AnyAsync(r => r.DisplayName == AppRoles.ClubOwner))
            db.Roles.Add(new Role { DisplayName = AppRoles.ClubOwner });
        await db.SaveChangesAsync();

        var adminId = profile.UserId;
        var cache = new ActiveUserCache(new MemoryCache(new MemoryCacheOptions()));
        var owners = new RentalOwnerService(db, new SlotService(db), TimeProvider.System, cache);
        var controller = WithUser(new AdminRentalOwnersController(owners, new FeaturedService(db), db, TimeProvider.System), adminId);

        Assert.IsType<NoContentResult>(await controller.FeatureClub(seed.ClubId, true, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.FeatureCourt(seed.CourtId, true, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Approve(profile.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Revoke(profile.Id, CancellationToken.None));

        await using var check = fixture.Create();
        var logs = await check.AuditLogs.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(new[]
        {
            "featured.club.set", "featured.court.set", "rental-owner.approve", "rental-owner.revoke"
        }, logs.Select(a => a.Action).ToArray());
        Assert.All(logs, l =>
        {
            Assert.Equal(adminId, l.UserId);
            Assert.False(string.IsNullOrEmpty(l.OldValuesJson));
            Assert.False(string.IsNullOrEmpty(l.NewValuesJson));
        });
    }
}
