using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Dtos;

namespace VeterinerKlinikRandevu.Controllers.Api;

/// <summary>
/// API'yi kullananların Id bulmasını kolaylaştıran küçük referans uçları:
/// hizmet listesi ve giriş yapan üyenin hayvanları.
/// </summary>
[Route("api")]
public class VeriApiController : ApiControllerBase
{
    private readonly ApplicationDbContext _db;

    public VeriApiController(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <summary>GET /api/hizmetler — tüm hizmetler (Id, ad, süre, ücret, klinik).</summary>
    [HttpGet("hizmetler")]
    public async Task<IActionResult> Hizmetler()
    {
        var liste = await _db.Hizmetler.AsNoTracking()
            .Include(h => h.Klinik)
            .OrderBy(h => h.Ad)
            .Select(h => new HizmetDto
            {
                Id = h.Id,
                Ad = h.Ad,
                SureDakika = h.SureDakika,
                Ucret = h.Ucret,
                KlinikAd = h.Klinik!.Ad
            })
            .ToListAsync();

        return Ok(liste);
    }

    /// <summary>GET /api/hayvanlarim — giriş yapan üyenin evcil hayvanları.</summary>
    [HttpGet("hayvanlarim")]
    public async Task<IActionResult> Hayvanlarim()
    {
        var liste = await _db.EvcilHayvanlar.AsNoTracking()
            .Where(p => p.SahipId == KullaniciId)
            .OrderBy(p => p.Ad)
            .Select(p => new HayvanDto
            {
                Id = p.Id,
                Ad = p.Ad,
                Tur = p.Tur,
                Irk = p.Irk,
                DogumTarihi = p.DogumTarihi,
                Kilo = p.Kilo
            })
            .ToListAsync();

        return Ok(liste);
    }
}
