using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PadelClub.Entities;

namespace PadelClub.Data.Configurations;

public class FooterSettingsConfiguration : IEntityTypeConfiguration<FooterSettings>
{
    public void Configure(EntityTypeBuilder<FooterSettings> builder)
    {
        builder.ToTable("FooterSettings");
        builder.Property(x => x.BrandName).HasMaxLength(120).IsRequired();
        builder.Property(x => x.BrandDescription).HasMaxLength(1000);
        builder.Property(x => x.LogoUrl).HasMaxLength(500);
        builder.Property(x => x.SupportPhone).HasMaxLength(100);
        builder.Property(x => x.SupportEmail).HasMaxLength(200);
        builder.Property(x => x.WorkingHours).HasMaxLength(200);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.CopyrightText).HasMaxLength(500).IsRequired();
        builder.HasData(new FooterSettings
        {
            Id = 1,
            BrandName = "فیکسه",
            BrandDescription = "رزرو آنلاین زمین ورزشی، هم‌بازی، مربی و بازارچه باشگاه‌ها",
            CopyrightText = "کلیه حقوق این سرویس متعلق به فیکسه است.",
            SeoLinksVisibleCount = 12,
            UpdatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            IsActive = true
        });
    }
}

public class FooterPillarConfiguration : IEntityTypeConfiguration<FooterPillar>
{
    public void Configure(EntityTypeBuilder<FooterPillar> builder)
    {
        builder.ToTable("FooterPillars");
        builder.Property(x => x.Title).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Subtitle).HasMaxLength(500);
        builder.Property(x => x.IconUrl).HasMaxLength(500);
        builder.HasData(
            new FooterPillar { Id = 1, Title = "رزرو سریع و شفاف", Subtitle = "انتخاب زمین، ساعت و پرداخت آنلاین در چند مرحله ساده", IconUrl = "/icons/user.svg", SortOrder = 1, IsActive = true },
            new FooterPillar { Id = 2, Title = "هم‌بازی و مربی یکجا", Subtitle = "پیدا کردن هم‌بازی، ثبت‌نام در مسابقات و رزرو مربی", IconUrl = "/icons/padel.svg", SortOrder = 2, IsActive = true },
            new FooterPillar { Id = 3, Title = "پشتیبانی و همراهی", Subtitle = "پاسخ‌گویی به سوالات و پیگیری رزروها کنار شما هستیم", IconUrl = "/icons/shield.svg", SortOrder = 3, IsActive = true });
    }
}

public class FooterColumnConfiguration : IEntityTypeConfiguration<FooterColumn>
{
    public void Configure(EntityTypeBuilder<FooterColumn> builder)
    {
        builder.ToTable("FooterColumns");
        builder.Property(x => x.Title).HasMaxLength(150).IsRequired();
        builder.HasData(
            new FooterColumn { Id = 1, Title = "فیکسه", SortOrder = 1, IsActive = true },
            new FooterColumn { Id = 2, Title = "خدمات کاربران", SortOrder = 2, IsActive = true },
            new FooterColumn { Id = 3, Title = "همکاری و اطلاعات", SortOrder = 3, IsActive = true },
            new FooterColumn { Id = 4, Title = "تماس و شبکه‌های اجتماعی", SortOrder = 4, IsActive = true });
    }
}

public class FooterLinkConfiguration : IEntityTypeConfiguration<FooterLink>
{
    public void Configure(EntityTypeBuilder<FooterLink> builder)
    {
        builder.ToTable("FooterLinks");
        builder.Property(x => x.Label).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Url).HasMaxLength(500).IsRequired();
        builder.HasOne(x => x.Column).WithMany(c => c.Links).HasForeignKey(x => x.ColumnId).OnDelete(DeleteBehavior.Cascade);
        builder.HasData(
            new FooterLink { Id = 1, ColumnId = 1, Label = "رزرو زمین", Url = "/clubs", SortOrder = 1, IsActive = true },
            new FooterLink { Id = 2, ColumnId = 1, Label = "تورنمنت‌ها", Url = "/tournaments", SortOrder = 2, IsActive = true },
            new FooterLink { Id = 3, ColumnId = 1, Label = "مسابقات", Url = "/matches", SortOrder = 3, IsActive = true },
            new FooterLink { Id = 4, ColumnId = 1, Label = "مربیان", Url = "/coaches", SortOrder = 4, IsActive = true },
            new FooterLink { Id = 5, ColumnId = 1, Label = "بازارچه", Url = "/store", SortOrder = 5, IsActive = true },
            new FooterLink { Id = 6, ColumnId = 2, Label = "راهنمای رزرو", Url = "/help/booking", SortOrder = 1, IsActive = true },
            new FooterLink { Id = 7, ColumnId = 2, Label = "قوانین و مقررات", Url = "/terms", SortOrder = 2, IsActive = true },
            new FooterLink { Id = 8, ColumnId = 2, Label = "پرسش و پاسخ", Url = "/faq", SortOrder = 3, IsActive = true },
            new FooterLink { Id = 9, ColumnId = 2, Label = "پشتیبانی و ثبت بازخورد", Url = "/support", SortOrder = 4, IsActive = true },
            new FooterLink { Id = 10, ColumnId = 3, Label = "پنل باشگاه", Url = "/club-panel", SortOrder = 1, IsActive = true },
            new FooterLink { Id = 11, ColumnId = 3, Label = "ثبت مجموعه ورزشی", Url = "/register-club", SortOrder = 2, IsActive = true },
            new FooterLink { Id = 12, ColumnId = 3, Label = "درباره ما", Url = "/about", SortOrder = 3, IsActive = true },
            new FooterLink { Id = 13, ColumnId = 3, Label = "تماس با ما", Url = "/contact", SortOrder = 4, IsActive = true });
    }
}

public class FooterSocialLinkConfiguration : IEntityTypeConfiguration<FooterSocialLink>
{
    public void Configure(EntityTypeBuilder<FooterSocialLink> builder)
    {
        builder.ToTable("FooterSocialLinks");
        builder.Property(x => x.Title).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Url).HasMaxLength(500).IsRequired();
        builder.Property(x => x.IconUrl).HasMaxLength(500);
    }
}

public class FooterSeoLinkConfiguration : IEntityTypeConfiguration<FooterSeoLink>
{
    public void Configure(EntityTypeBuilder<FooterSeoLink> builder)
    {
        builder.ToTable("FooterSeoLinks");
        builder.Property(x => x.Label).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Url).HasMaxLength(500).IsRequired();
    }
}
