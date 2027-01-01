using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record FooterSettingsDto(int Id, string BrandName, string? BrandDescription, string? LogoUrl,
    string? SupportPhone, string? SupportEmail, string? WorkingHours, string? Address, string CopyrightText,
    int SeoLinksVisibleCount, DateTimeOffset UpdatedAt);

public record FooterPillarDto(int Id, string Title, string? Subtitle, string? IconUrl, int SortOrder, bool IsActive);
public record FooterLinkDto(int Id, int ColumnId, string Label, string Url, bool OpenInNewTab, int SortOrder, bool IsActive);
public record FooterColumnDto(int Id, string Title, int SortOrder, bool IsActive, List<FooterLinkDto> Links);
public record FooterSocialLinkDto(int Id, string Title, string Url, string? IconUrl, int SortOrder, bool IsActive);
public record FooterSeoLinkDto(int Id, string Label, string Url, int SortOrder, bool IsActive);

public record FooterPublicDto(FooterSettingsDto Settings, List<FooterPillarDto> Pillars, List<FooterColumnDto> Columns,
    List<FooterSocialLinkDto> SocialLinks, List<FooterSeoLinkDto> SeoLinks);

public sealed class FooterSettingsUpsertDto
{
    [Required, MaxLength(120)] public string BrandName { get; set; } = "فیکسه";
    [MaxLength(1000)] public string? BrandDescription { get; set; }
    [MaxLength(500)] public string? LogoUrl { get; set; }
    [MaxLength(100)] public string? SupportPhone { get; set; }
    [MaxLength(200)] public string? SupportEmail { get; set; }
    [MaxLength(200)] public string? WorkingHours { get; set; }
    [MaxLength(500)] public string? Address { get; set; }
    [Required, MaxLength(500)] public string CopyrightText { get; set; } = "کلیه حقوق این سرویس متعلق به فیکسه است.";
    [Range(1, 50)] public int SeoLinksVisibleCount { get; set; } = 12;
}

public sealed class FooterPillarUpsertDto
{
    [Required, MaxLength(150)] public string Title { get; set; } = null!;
    [MaxLength(500)] public string? Subtitle { get; set; }
    [MaxLength(500)] public string? IconUrl { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class FooterColumnUpsertDto
{
    [Required, MaxLength(150)] public string Title { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public List<FooterLinkUpsertDto>? Links { get; set; }
}

public sealed class FooterLinkUpsertDto
{
    [Required, MaxLength(150)] public string Label { get; set; } = null!;
    [Required, MaxLength(500)] public string Url { get; set; } = null!;
    public bool OpenInNewTab { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public int ColumnId { get; set; }
}

public sealed class FooterSocialLinkUpsertDto
{
    [Required, MaxLength(100)] public string Title { get; set; } = null!;
    [Required, MaxLength(500)] public string Url { get; set; } = null!;
    [MaxLength(500)] public string? IconUrl { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class FooterSeoLinkUpsertDto
{
    [Required, MaxLength(200)] public string Label { get; set; } = null!;
    [Required, MaxLength(500)] public string Url { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public static class FooterDtos
{
    public static FooterSettingsDto ToDto(Entities.FooterSettings x)
        => new(x.Id, x.BrandName, x.BrandDescription, x.LogoUrl, x.SupportPhone, x.SupportEmail,
            x.WorkingHours, x.Address, x.CopyrightText, x.SeoLinksVisibleCount, x.UpdatedAt);

    public static FooterPillarDto ToDto(Entities.FooterPillar x)
        => new(x.Id, x.Title, x.Subtitle, x.IconUrl, x.SortOrder, x.IsActive);

    public static FooterColumnDto ToDto(Entities.FooterColumn x)
        => new(x.Id, x.Title, x.SortOrder, x.IsActive,
            x.Links.OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(ToDto).ToList());

    public static FooterLinkDto ToDto(Entities.FooterLink x)
        => new(x.Id, x.ColumnId, x.Label, x.Url, x.OpenInNewTab, x.SortOrder, x.IsActive);

    public static FooterSocialLinkDto ToDto(Entities.FooterSocialLink x)
        => new(x.Id, x.Title, x.Url, x.IconUrl, x.SortOrder, x.IsActive);

    public static FooterSeoLinkDto ToDto(Entities.FooterSeoLink x)
        => new(x.Id, x.Label, x.Url, x.SortOrder, x.IsActive);
}
