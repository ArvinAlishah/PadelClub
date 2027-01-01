namespace PadelClub.Entities;

public class FooterSettings : BaseEntity
{
    public string BrandName { get; set; } = "فیکسه";
    public string? BrandDescription { get; set; }
    public string? LogoUrl { get; set; }
    public string? SupportPhone { get; set; }
    public string? SupportEmail { get; set; }
    public string? WorkingHours { get; set; }
    public string? Address { get; set; }
    public string CopyrightText { get; set; } = "کلیه حقوق این سرویس متعلق به فیکسه است.";
    public int SeoLinksVisibleCount { get; set; } = 12;
    public DateTimeOffset UpdatedAt { get; set; }
}

public class FooterPillar : BaseEntity
{
    public string Title { get; set; } = null!;
    public string? Subtitle { get; set; }
    public string? IconUrl { get; set; }
    public int SortOrder { get; set; }
}

public class FooterColumn : BaseEntity
{
    public string Title { get; set; } = null!;
    public int SortOrder { get; set; }
    public List<FooterLink> Links { get; set; } = new();
}

public class FooterLink : BaseEntity
{
    public int ColumnId { get; set; }
    public FooterColumn Column { get; set; } = null!;
    public string Label { get; set; } = null!;
    public string Url { get; set; } = null!;
    public bool OpenInNewTab { get; set; }
    public int SortOrder { get; set; }
}

public class FooterSocialLink : BaseEntity
{
    public string Title { get; set; } = null!;
    public string Url { get; set; } = null!;
    public string? IconUrl { get; set; }
    public int SortOrder { get; set; }
}

public class FooterSeoLink : BaseEntity
{
    public string Label { get; set; } = null!;
    public string Url { get; set; } = null!;
    public int SortOrder { get; set; }
}
