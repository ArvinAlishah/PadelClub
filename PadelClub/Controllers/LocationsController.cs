using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PadelClub.Common;
using PadelClub.Data;
namespace PadelClub.Controllers;

[Route("api/locations")]
public class LocationsController : ApiControllerBase
{
    public LocationsController(AppDbContext db) : base(db) { }

    // ---------- خواندن (عمومی) ----------
    [HttpGet("provinces"), AllowAnonymous]
    public async Task<List<ProvinceDto>> GetProvinces(CancellationToken ct)
    {
        var rows = await Db.Provinces.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new ProvinceDto(p.Id, p.Name)).ToListAsync(ct);
        return rows.OrderBy(p => p.Name, PersianTextComparer.Instance).ToList();
    }

    [HttpGet("provinces/{provinceId:int}/cities"), AllowAnonymous]
    public async Task<List<CityDto>> GetCities(int provinceId, CancellationToken ct)
    {
        var rows = await Db.Cities.AsNoTracking().Where(c => c.IsActive && c.ProvinceId == provinceId)
            .Select(c => new CityDto(c.Id, c.Name, c.ProvinceId)).ToListAsync(ct);
        return rows.OrderBy(c => c.Name, PersianTextComparer.Instance).ToList();
    }

    [HttpGet("cities"), AllowAnonymous]
    public async Task<List<CityDto>> GetAllCities(CancellationToken ct)
    {
        var rows = await Db.Cities.AsNoTracking().Where(c => c.IsActive)
            .Select(c => new CityDto(c.Id, c.Name, c.ProvinceId)).ToListAsync(ct);
        return rows.OrderBy(c => c.Name, PersianTextComparer.Instance).ToList();
    }

    [HttpPatch("provinces/{id:int}/active"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> SetProvinceActive(int id, ActiveStateDto dto, CancellationToken ct)
    {
        var province = await Db.Provinces.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (province is null) return NotFound();
        if (!dto.IsActive && await Db.Cities.AnyAsync(c => c.ProvinceId == id && c.IsActive, ct))
            return Error(409, "HAS_CITIES", "ابتدا شهرهای این استان را غیرفعال کنید");
        province.IsActive = dto.IsActive;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPatch("cities/{id:int}/active"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> SetCityActive(int id, ActiveStateDto dto, CancellationToken ct)
    {
        var city = await Db.Cities.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (city is null) return NotFound();
        if (!dto.IsActive && await Db.Clubs.AnyAsync(c => c.CityId == id && c.IsActive && c.Status != ClubStatus.Archived, ct))
            return Error(409, "HAS_CLUBS", "ابتدا باشگاه‌های این شهر را بایگانی یا جابه‌جا کنید");
        city.IsActive = dto.IsActive;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("admin/provinces"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<List<AdminProvinceDto>> AdminProvinces(CancellationToken ct)
        => (await Db.Provinces.AsNoTracking().Select(p => new AdminProvinceDto(p.Id, p.Name, p.IsActive, p.Cities.Count)).ToListAsync(ct))
            .OrderBy(p => p.Name, PersianTextComparer.Instance).ToList();

    [HttpGet("admin/cities"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<List<AdminCityDto>> AdminCities(CancellationToken ct)
        => (await Db.Cities.AsNoTracking().Select(c => new AdminCityDto(c.Id, c.Name, c.ProvinceId, c.Province.Name, c.IsActive)).ToListAsync(ct))
            .OrderBy(c => c.Name, PersianTextComparer.Instance).ToList();

    // ---------- مدیریت (فقط ادمین) ----------
    [HttpPost("provinces"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ProvinceDto>> CreateProvince(ProvinceUpsertDto dto, CancellationToken ct)
    {
        var name = dto.Name.Trim();
        if (await Db.Provinces.AnyAsync(p => p.Name == name, ct))
            return Error(409, "DUPLICATE_NAME", "این استان قبلاً ثبت شده است");

        var province = new Province { Name = name };
        Db.Provinces.Add(province);
        await Db.SaveChangesAsync(ct);
        return Created($"api/locations/provinces/{province.Id}/cities", new ProvinceDto(province.Id, province.Name));
    }

    [HttpPut("provinces/{id:int}"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> UpdateProvince(int id, ProvinceUpsertDto dto, CancellationToken ct)
    {
        var province = await Db.Provinces.FirstOrDefaultAsync(p => p.Id == id && p.IsActive, ct);
        if (province is null) return NotFound();

        var name = dto.Name.Trim();
        if (await Db.Provinces.AnyAsync(p => p.Name == name && p.Id != id, ct))
            return Error(409, "DUPLICATE_NAME", "این نام قبلاً ثبت شده است");

        province.Name = name;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    // حذف نرم: کاربران و باشگاه‌های قبلی به شهر/استان وصل هستند
    [HttpDelete("provinces/{id:int}"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> DeleteProvince(int id, CancellationToken ct)
    {
        var province = await Db.Provinces.FirstOrDefaultAsync(p => p.Id == id && p.IsActive, ct);
        if (province is null) return NotFound();

        if (await Db.Cities.AnyAsync(c => c.ProvinceId == id && c.IsActive, ct))
            return Error(409, "HAS_CITIES", "ابتدا شهرهای این استان را غیرفعال کنید");

        province.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("cities"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<CityDto>> CreateCity(CityUpsertDto dto, CancellationToken ct)
    {
        if (!await Db.Provinces.AnyAsync(p => p.Id == dto.ProvinceId && p.IsActive, ct))
            return Error(400, "INVALID_PROVINCE", "استان معتبر نیست");

        var name = dto.Name.Trim();
        if (await Db.Cities.AnyAsync(c => c.ProvinceId == dto.ProvinceId && c.Name == name, ct))
            return Error(409, "DUPLICATE_NAME", "این شهر در این استان قبلاً ثبت شده است");

        var city = new City { Name = name, ProvinceId = dto.ProvinceId };
        Db.Cities.Add(city);
        await Db.SaveChangesAsync(ct);
        return Created($"api/locations/provinces/{city.ProvinceId}/cities", new CityDto(city.Id, city.Name, city.ProvinceId));
    }

    [HttpPut("cities/{id:int}"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> UpdateCity(int id, CityUpsertDto dto, CancellationToken ct)
    {
        var city = await Db.Cities.FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        if (city is null) return NotFound();

        if (!await Db.Provinces.AnyAsync(p => p.Id == dto.ProvinceId && p.IsActive, ct))
            return Error(400, "INVALID_PROVINCE", "استان معتبر نیست");

        var name = dto.Name.Trim();
        if (await Db.Cities.AnyAsync(c => c.ProvinceId == dto.ProvinceId && c.Name == name && c.Id != id, ct))
            return Error(409, "DUPLICATE_NAME", "این شهر در این استان قبلاً ثبت شده است");

        city.Name = name;
        city.ProvinceId = dto.ProvinceId;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("cities/{id:int}"), Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> DeleteCity(int id, CancellationToken ct)
    {
        var city = await Db.Cities.FirstOrDefaultAsync(c => c.Id == id && c.IsActive, ct);
        if (city is null) return NotFound();

        var hasClubs = await Db.Clubs.AnyAsync(c => c.CityId == id && c.IsActive && c.Status != ClubStatus.Archived, ct);
        if (hasClubs)
            return Error(409, "HAS_CLUBS", "ابتدا باشگاه‌های این شهر را بایگانی یا جابه‌جا کنید");

        city.IsActive = false;
        await Db.SaveChangesAsync(ct);
        return NoContent();
    }
}
