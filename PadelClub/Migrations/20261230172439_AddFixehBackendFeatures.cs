using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PadelClub.Migrations
{
    /// <inheritdoc />
    public partial class AddFixehBackendFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CourtReviews_CourtId",
                table: "CourtReviews");

            migrationBuilder.DropIndex(
                name: "IX_ClubReviews_ClubId",
                table: "ClubReviews");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AvatarUpdatedAt",
                table: "PlayerProfiles",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasLighting",
                table: "Courts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RulesNotes",
                table: "Courts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SurfaceType",
                table: "Courts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "PlayerProfileId",
                table: "CourtReviews",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "AuthorName",
                table: "CourtReviews",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "بازیکن مهمان");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "CourtReviews",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<string>(
                name: "RequesterHash",
                table: "CourtReviews",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "CourtReviews",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AlterColumn<int>(
                name: "PlayerProfileId",
                table: "ClubReviews",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "AuthorName",
                table: "ClubReviews",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "بازیکن مهمان");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "ClubReviews",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<string>(
                name: "RequesterHash",
                table: "ClubReviews",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "ClubReviews",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AlterColumn<DateTime>(
                name: "StartTime",
                table: "CartItems",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AlterColumn<DateTime>(
                name: "EndTime",
                table: "CartItems",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AlterColumn<int>(
                name: "CourtId",
                table: "CartItems",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "ClubId",
                table: "CartItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProductId",
                table: "CartItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Quantity",
                table: "CartItems",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "FooterColumns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FooterColumns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FooterPillars",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Subtitle = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IconUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FooterPillars", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FooterSeoLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FooterSeoLinks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FooterSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BrandName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    BrandDescription = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LogoUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SupportPhone = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SupportEmail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    WorkingHours = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CopyrightText = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SeoLinksVisibleCount = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FooterSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FooterSocialLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IconUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FooterSocialLinks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrderCourtSlots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    CourtId = table.Column<int>(type: "int", nullable: false),
                    CourtBookingId = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderCourtSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderCourtSlots_CourtBookings_CourtBookingId",
                        column: x => x.CourtBookingId,
                        principalTable: "CourtBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderCourtSlots_Courts_CourtId",
                        column: x => x.CourtId,
                        principalTable: "Courts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderCourtSlots_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TimeSlotGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeSlotGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FooterLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ColumnId = table.Column<int>(type: "int", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    OpenInNewTab = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FooterLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FooterLinks_FooterColumns_ColumnId",
                        column: x => x.ColumnId,
                        principalTable: "FooterColumns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TimeSlots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GroupId = table.Column<int>(type: "int", nullable: false),
                    Time = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    EndTime = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TimeSlots_TimeSlotGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "TimeSlotGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "FooterColumns",
                columns: new[] { "Id", "IsActive", "SortOrder", "Title" },
                values: new object[,]
                {
                    { 1, true, 1, "فیکسه" },
                    { 2, true, 2, "خدمات کاربران" },
                    { 3, true, 3, "همکاری و اطلاعات" },
                    { 4, true, 4, "تماس و شبکه‌های اجتماعی" }
                });

            migrationBuilder.InsertData(
                table: "FooterPillars",
                columns: new[] { "Id", "IconUrl", "IsActive", "SortOrder", "Subtitle", "Title" },
                values: new object[,]
                {
                    { 1, "/icons/user.svg", true, 1, "انتخاب زمین، ساعت و پرداخت آنلاین در چند مرحله ساده", "رزرو سریع و شفاف" },
                    { 2, "/icons/padel.svg", true, 2, "پیدا کردن هم‌بازی، ثبت‌نام در مسابقات و رزرو مربی", "هم‌بازی و مربی یکجا" },
                    { 3, "/icons/shield.svg", true, 3, "پاسخ‌گویی به سوالات و پیگیری رزروها کنار شما هستیم", "پشتیبانی و همراهی" }
                });

            migrationBuilder.InsertData(
                table: "FooterSettings",
                columns: new[] { "Id", "Address", "BrandDescription", "BrandName", "CopyrightText", "IsActive", "LogoUrl", "SeoLinksVisibleCount", "SupportEmail", "SupportPhone", "UpdatedAt", "WorkingHours" },
                values: new object[] { 1, null, "رزرو آنلاین زمین ورزشی، هم‌بازی، مربی و بازارچه باشگاه‌ها", "فیکسه", "کلیه حقوق این سرویس متعلق به فیکسه است.", true, null, 12, null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null });

            migrationBuilder.InsertData(
                table: "TimeSlotGroups",
                columns: new[] { "Id", "IsActive", "Slug", "SortOrder", "Title" },
                values: new object[,]
                {
                    { 1, true, "morning", 1, "صبح" },
                    { 2, true, "noon", 2, "ظهر" },
                    { 3, true, "afternoon", 3, "عصر" },
                    { 4, true, "night", 4, "شب" }
                });

            migrationBuilder.InsertData(
                table: "FooterLinks",
                columns: new[] { "Id", "ColumnId", "IsActive", "Label", "OpenInNewTab", "SortOrder", "Url" },
                values: new object[,]
                {
                    { 1, 1, true, "رزرو زمین", false, 1, "/clubs" },
                    { 2, 1, true, "تورنمنت‌ها", false, 2, "/tournaments" },
                    { 3, 1, true, "مسابقات", false, 3, "/matches" },
                    { 4, 1, true, "مربیان", false, 4, "/coaches" },
                    { 5, 1, true, "بازارچه", false, 5, "/store" },
                    { 6, 2, true, "راهنمای رزرو", false, 1, "/help/booking" },
                    { 7, 2, true, "قوانین و مقررات", false, 2, "/terms" },
                    { 8, 2, true, "پرسش و پاسخ", false, 3, "/faq" },
                    { 9, 2, true, "پشتیبانی و ثبت بازخورد", false, 4, "/support" },
                    { 10, 3, true, "پنل باشگاه", false, 1, "/club-panel" },
                    { 11, 3, true, "ثبت مجموعه ورزشی", false, 2, "/register-club" },
                    { 12, 3, true, "درباره ما", false, 3, "/about" },
                    { 13, 3, true, "تماس با ما", false, 4, "/contact" }
                });

            migrationBuilder.InsertData(
                table: "TimeSlots",
                columns: new[] { "Id", "EndTime", "GroupId", "IsActive", "Label", "SortOrder", "Time" },
                values: new object[,]
                {
                    { 1, "07:00", 1, true, "06:00 تا 07:00", 1, "06:00" },
                    { 2, "08:00", 1, true, "07:00 تا 08:00", 2, "07:00" },
                    { 3, "09:00", 1, true, "08:00 تا 09:00", 3, "08:00" },
                    { 4, "10:00", 1, true, "09:00 تا 10:00", 4, "09:00" },
                    { 5, "11:00", 1, true, "10:00 تا 11:00", 5, "10:00" },
                    { 6, "12:00", 1, true, "11:00 تا 12:00", 6, "11:00" },
                    { 7, "13:00", 2, true, "12:00 تا 13:00", 1, "12:00" },
                    { 8, "14:00", 2, true, "13:00 تا 14:00", 2, "13:00" },
                    { 9, "15:00", 2, true, "14:00 تا 15:00", 3, "14:00" },
                    { 10, "16:00", 2, true, "15:00 تا 16:00", 4, "15:00" },
                    { 11, "17:00", 3, true, "16:00 تا 17:00", 1, "16:00" },
                    { 12, "18:00", 3, true, "17:00 تا 18:00", 2, "17:00" },
                    { 13, "19:00", 3, true, "18:00 تا 19:00", 3, "18:00" },
                    { 14, "20:00", 3, true, "19:00 تا 20:00", 4, "19:00" },
                    { 15, "21:00", 4, true, "20:00 تا 21:00", 1, "20:00" },
                    { 16, "22:00", 4, true, "21:00 تا 22:00", 2, "21:00" },
                    { 17, "23:00", 4, true, "22:00 تا 23:00", 3, "22:00" },
                    { 18, "00:00", 4, true, "23:00 تا 00:00", 4, "23:00" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_CourtReviews_CourtId_Status_CreatedAt",
                table: "CourtReviews",
                columns: new[] { "CourtId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CourtReviews_RequesterHash_CourtId",
                table: "CourtReviews",
                columns: new[] { "RequesterHash", "CourtId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClubReviews_ClubId_Status_CreatedAt",
                table: "ClubReviews",
                columns: new[] { "ClubId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ClubReviews_RequesterHash_ClubId",
                table: "ClubReviews",
                columns: new[] { "RequesterHash", "ClubId" });

            migrationBuilder.CreateIndex(
                name: "IX_CartItems_ProductId",
                table: "CartItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_FooterLinks_ColumnId",
                table: "FooterLinks",
                column: "ColumnId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderCourtSlots_CourtBookingId",
                table: "OrderCourtSlots",
                column: "CourtBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderCourtSlots_CourtId",
                table: "OrderCourtSlots",
                column: "CourtId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderCourtSlots_OrderId",
                table: "OrderCourtSlots",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_TimeSlotGroups_Slug",
                table: "TimeSlotGroups",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TimeSlotGroups_SortOrder",
                table: "TimeSlotGroups",
                column: "SortOrder");

            migrationBuilder.CreateIndex(
                name: "IX_TimeSlots_GroupId_Time",
                table: "TimeSlots",
                columns: new[] { "GroupId", "Time" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TimeSlots_SortOrder",
                table: "TimeSlots",
                column: "SortOrder");

            migrationBuilder.AddForeignKey(
                name: "FK_CartItems_Products_ProductId",
                table: "CartItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CartItems_Products_ProductId",
                table: "CartItems");

            migrationBuilder.DropTable(
                name: "FooterLinks");

            migrationBuilder.DropTable(
                name: "FooterPillars");

            migrationBuilder.DropTable(
                name: "FooterSeoLinks");

            migrationBuilder.DropTable(
                name: "FooterSettings");

            migrationBuilder.DropTable(
                name: "FooterSocialLinks");

            migrationBuilder.DropTable(
                name: "OrderCourtSlots");

            migrationBuilder.DropTable(
                name: "TimeSlots");

            migrationBuilder.DropTable(
                name: "FooterColumns");

            migrationBuilder.DropTable(
                name: "TimeSlotGroups");

            migrationBuilder.DropIndex(
                name: "IX_CourtReviews_CourtId_Status_CreatedAt",
                table: "CourtReviews");

            migrationBuilder.DropIndex(
                name: "IX_CourtReviews_RequesterHash_CourtId",
                table: "CourtReviews");

            migrationBuilder.DropIndex(
                name: "IX_ClubReviews_ClubId_Status_CreatedAt",
                table: "ClubReviews");

            migrationBuilder.DropIndex(
                name: "IX_ClubReviews_RequesterHash_ClubId",
                table: "ClubReviews");

            migrationBuilder.DropIndex(
                name: "IX_CartItems_ProductId",
                table: "CartItems");

            migrationBuilder.DropColumn(
                name: "AvatarUpdatedAt",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "HasLighting",
                table: "Courts");

            migrationBuilder.DropColumn(
                name: "RulesNotes",
                table: "Courts");

            migrationBuilder.DropColumn(
                name: "SurfaceType",
                table: "Courts");

            migrationBuilder.DropColumn(
                name: "AuthorName",
                table: "CourtReviews");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "CourtReviews");

            migrationBuilder.DropColumn(
                name: "RequesterHash",
                table: "CourtReviews");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "CourtReviews");

            migrationBuilder.DropColumn(
                name: "AuthorName",
                table: "ClubReviews");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "ClubReviews");

            migrationBuilder.DropColumn(
                name: "RequesterHash",
                table: "ClubReviews");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "ClubReviews");

            migrationBuilder.DropColumn(
                name: "ClubId",
                table: "CartItems");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "CartItems");

            migrationBuilder.DropColumn(
                name: "Quantity",
                table: "CartItems");

            migrationBuilder.AlterColumn<int>(
                name: "PlayerProfileId",
                table: "CourtReviews",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "PlayerProfileId",
                table: "ClubReviews",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "StartTime",
                table: "CartItems",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "EndTime",
                table: "CartItems",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CourtId",
                table: "CartItems",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourtReviews_CourtId",
                table: "CourtReviews",
                column: "CourtId");

            migrationBuilder.CreateIndex(
                name: "IX_ClubReviews_ClubId",
                table: "ClubReviews",
                column: "ClubId");
        }
    }
}
