using Microsoft.EntityFrameworkCore;
using PadelClub.Entities;
using PadelClub.Enums;

namespace PadelClub.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BookingCheckIn> BookingCheckIns => Set<BookingCheckIn>();
    public DbSet<BookingExtra> BookingExtras => Set<BookingExtra>();
    public DbSet<BookingParticipant> BookingParticipants => Set<BookingParticipant>();
    public DbSet<BookingPriceSnapshot> BookingPriceSnapshots => Set<BookingPriceSnapshot>();
    public DbSet<BookingReschedule> BookingReschedules => Set<BookingReschedule>();
    public DbSet<BookingStatusHistory> BookingStatusHistories => Set<BookingStatusHistory>();
    public DbSet<CancellationPolicy> CancellationPolicies => Set<CancellationPolicy>();
    public DbSet<CancellationPolicyTier> CancellationPolicyTiers => Set<CancellationPolicyTier>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Club> Clubs => Set<Club>();
    public DbSet<ClubClosure> ClubClosures => Set<ClubClosure>();
    public DbSet<ClubImage> ClubImages => Set<ClubImage>();
    public DbSet<ClubPackage> ClubPackages => Set<ClubPackage>();
    public DbSet<ClubReview> ClubReviews => Set<ClubReview>();
    public DbSet<ClubSettings> ClubSettings => Set<ClubSettings>();
    public DbSet<ClubStaff> ClubStaffs => Set<ClubStaff>();
    public DbSet<ClubStatusHistory> ClubStatusHistories => Set<ClubStatusHistory>();
    public DbSet<ClubTag> ClubTags => Set<ClubTag>();
    public DbSet<Coach> Coaches => Set<Coach>();
    public DbSet<CoachAvailability> CoachAvailabilities => Set<CoachAvailability>();
    public DbSet<CoachReview> CoachReviews => Set<CoachReview>();
    public DbSet<CommissionRule> CommissionRules => Set<CommissionRule>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationParticipant> ConversationParticipants => Set<ConversationParticipant>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<CouponUsage> CouponUsages => Set<CouponUsage>();
    public DbSet<Court> Courts => Set<Court>();
    public DbSet<CourtBlock> CourtBlocks => Set<CourtBlock>();
    public DbSet<CourtBooking> CourtBookings => Set<CourtBooking>();
    public DbSet<CourtImage> CourtImages => Set<CourtImage>();
    public DbSet<CourtReview> CourtReviews => Set<CourtReview>();
    public DbSet<Sport> Sports => Set<Sport>();
    public DbSet<CourtTimeSlot> CourtTimeSlots => Set<CourtTimeSlot>();
    public DbSet<Dispute> Disputes => Set<Dispute>();
    public DbSet<Extra> Extras => Set<Extra>();
    public DbSet<FavoriteClub> FavoriteClubs => Set<FavoriteClub>();
    public DbSet<FeatureFlag> FeatureFlags => Set<FeatureFlag>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<KycDocument> KycDocuments => Set<KycDocument>();
    public DbSet<KycDocumentFile> KycDocumentFiles => Set<KycDocumentFile>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<ListingImage> ListingImages => Set<ListingImage>();
    public DbSet<ListingRevision> ListingRevisions => Set<ListingRevision>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<MatchInvite> MatchInvites => Set<MatchInvite>();
    public DbSet<MatchParticipant> MatchParticipants => Set<MatchParticipant>();
    public DbSet<MatchPayment> MatchPayments => Set<MatchPayment>();
    public DbSet<MatchPlayerRating> MatchPlayerRatings => Set<MatchPlayerRating>();
    public DbSet<MatchResult> MatchResults => Set<MatchResult>();
    public DbSet<MatchResultPlayer> MatchResultPlayers => Set<MatchResultPlayer>();
    public DbSet<MatchResultSet> MatchResultSets => Set<MatchResultSet>();
    public DbSet<MatchRule> MatchRules => Set<MatchRule>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OpeningHour> OpeningHours => Set<OpeningHour>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<PackagePurchase> PackagePurchases => Set<PackagePurchase>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Payout> Payouts => Set<Payout>();
    public DbSet<PayoutItem> PayoutItems => Set<PayoutItem>();
    public DbSet<Penalty> Penalties => Set<Penalty>();
    public DbSet<PlayerBlock> PlayerBlocks => Set<PlayerBlock>();
    public DbSet<PlayerFollow> PlayerFollows => Set<PlayerFollow>();
    public DbSet<PlayerFavorite> PlayerFavorites => Set<PlayerFavorite>();
    public DbSet<PlayerFriendship> PlayerFriendships => Set<PlayerFriendship>();
    public DbSet<PlayerProfile> PlayerProfiles => Set<PlayerProfile>();
    public DbSet<PlayerSportPreference> PlayerSportPreferences => Set<PlayerSportPreference>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostComment> PostComments => Set<PostComment>();
    public DbSet<PostLike> PostLikes => Set<PostLike>();
    public DbSet<PriceModifier> PriceModifiers => Set<PriceModifier>();
    public DbSet<PriceRule> PriceRules => Set<PriceRule>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Province> Provinces => Set<Province>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<RentalOwnerProfile> RentalOwnerProfiles => Set<RentalOwnerProfile>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<SavedListing> SavedListings => Set<SavedListing>();
    public DbSet<ScoreEvent> ScoreEvents => Set<ScoreEvent>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Tournament> Tournaments => Set<Tournament>();
    public DbSet<TournamentMatch> TournamentMatches => Set<TournamentMatch>();
    public DbSet<TournamentTeam> TournamentTeams => Set<TournamentTeam>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserDeviceToken> UserDeviceTokens => Set<UserDeviceToken>();
    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();
    public DbSet<VisitRequest> VisitRequests => Set<VisitRequest>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletTopUp> WalletTopUps => Set<WalletTopUp>();
    public DbSet<WithdrawalRequest> WithdrawalRequests => Set<WithdrawalRequest>();
    public DbSet<HomeSlide> HomeSlides => Set<HomeSlide>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<FooterSettings> FooterSettings => Set<FooterSettings>();
    public DbSet<FooterPillar> FooterPillars => Set<FooterPillar>();
    public DbSet<FooterColumn> FooterColumns => Set<FooterColumn>();
    public DbSet<FooterLink> FooterLinks => Set<FooterLink>();
    public DbSet<FooterSocialLink> FooterSocialLinks => Set<FooterSocialLink>();
    public DbSet<FooterSeoLink> FooterSeoLinks => Set<FooterSeoLink>();
    public DbSet<TimeSlotGroup> TimeSlotGroups => Set<TimeSlotGroup>();
    public DbSet<TimeSlot> TimeSlots => Set<TimeSlot>();
    public DbSet<OrderCourtSlot> OrderCourtSlots => Set<OrderCourtSlot>();
    public DbSet<PaymentGateway> PaymentGateways => Set<PaymentGateway>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();
    public DbSet<GroupPayment> GroupPayments => Set<GroupPayment>();
    public DbSet<GroupPaymentParticipant> GroupPaymentParticipants => Set<GroupPaymentParticipant>();
    public DbSet<InventoryReservation> InventoryReservations => Set<InventoryReservation>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // مبالغ به تومان؛ درصدها در کانفیگ هر انتیتی دقت جدا دارند
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
