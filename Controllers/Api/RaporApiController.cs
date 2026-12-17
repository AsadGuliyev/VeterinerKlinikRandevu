using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Auth;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Dtos;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.Services;

namespace VeterinerKlinikRandevu.Controllers.Api;

/// <summary>
/// LINQ filtreli rapor uçları: uygun hekimler, aşı geçmişi ve ciro raporu.
/// </summary>
[Route("api/rapor")]
public class RaporApiController : ApiControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IRandevuServisi _servis;

    public RaporApiController(ApplicationDbContext db, IRandevuServisi servis)
    {
        _db = db;
        _servis = servis;
    }

    /// <summary>
    /// GET /api/rapor/uygun-hekimler?hizmetId=1&amp;tarih=2026-12-21
    /// Seçilen hizmete göre o gün boş saatleri olan hekimleri döner (çakışma kontrollü).
    /// Eksik parametre → 400, olmayan hizmet → 404.
    /// </summary>
    [HttpGet("uygun-hekimler")]
    public async Task<IActionResult> UygunHekimler([FromQuery] int? hizmetId, [FromQuery] DateTime? tarih)
    {
        if (hizmetId is not > 0)
            return BadRequest(new { hata = "hizmetId sorgu parametresi zorunludur." });
        if (tarih == null)
            return BadRequest(new { hata = "tarih sorgu parametresi zorunludur (yyyy-MM-dd)." });

        var hizmet = await _db.Hizmetler.AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == hizmetId.Value);
        if (hizmet == null) return NotFound(new { hata = "Hizmet bulunamadı." });

        var musaitler = await _servis.MusaitVeterinerlerAsync(hizmet.Id, tarih.Value.Date);
        return Ok(new { hizmet = hizmet.Ad, tarih = tarih.Value.Date, musaitVeterinerler = musaitler });
    }

    /// <summary>
    /// GET /api/rapor/asi-gecmisi/{hayvanId}
    /// Hayvanın aşı kayıtları + gecikmiş doz işareti + en yakın bekleyen doz.
    /// Yalnızca hayvanın sahibi veya Admin erişebilir; değilmiş gibi 404 döner.
    /// </summary>
    [HttpGet("asi-gecmisi/{hayvanId:int}")]
    public async Task<IActionResult> AsiGecmisi(int hayvanId)
    {
        var hayvan = await _db.EvcilHayvanlar.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == hayvanId
                && (AdminMi || p.SahipId == KullaniciId)); // LINQ sahibi rapor kapsamıyla buluşturur
        if (hayvan == null) return NotFound(new { hata = "Evcil hayvan bulunamadı." });

        var kayitlar = await _db.AsiKayitlari.AsNoTracking()
            .Where(a => a.EvcilHayvanId == hayvanId)
            .OrderByDescending(a => a.YapilmaTarihi)
            .ToListAsync();

        var bugun = DateTime.Today;
        var yanit = new HayvanAsiGecmisiDto
        {
            EvcilHayvanId = hayvan.Id,
            Ad = hayvan.Ad,
            Tur = hayvan.Tur,
            YaklasanDozTarihi = kayitlar
                .Where(a => a.SonrakiDozTarihi > bugun)
                .Select(a => a.SonrakiDozTarihi!.Value)
                .OrderBy(t => t)
                .Cast<DateTime?>()
                .FirstOrDefault(),
            Asilar = kayitlar.Select(a => new AsiKaydiDto
            {
                AsiAdi = a.AsiAdi,
                YapilmaTarihi = a.YapilmaTarihi,
                SonrakiDozTarihi = a.SonrakiDozTarihi,
                DozGecmisMi = a.SonrakiDozTarihi.HasValue && a.SonrakiDozTarihi.Value < bugun
            }).ToList()
        };

        return Ok(yanit);
    }

    /// <summary>
    /// GET /api/rapor/ciro?baslangic=2026-12-01&amp;bitis=2026-12-31&amp;klinikId=1 (klinikId opsiyonel)
    /// Yalnızca YÖNETİM (Admin) ve Veteriner rolleri. 401/403 durum kodları yetki filtresinden üretilir.
    /// Yalnızca Tamamlandi randevular ciroya girer; tarih aralığı zorunlu, bitis verilmezse +30 gün.
    /// </summary>
    [HttpGet("ciro")]
    [Authorize(Roles = $"{Roller.Admin},{Roller.Veteriner}", AuthenticationSchemes = KimlikDogrulama.Semalar)]
    public async Task<IActionResult> CiroRaporu([FromQuery] DateTime? baslangic, [FromQuery] DateTime? bitis, [FromQuery] int? klinikId)
    {
        if (baslangic == null)
            return BadRequest(new { hata = "baslangic sorgu parametresi zorunludur (yyyy-MM-dd)." });

        var bas = baslangic.Value.Date;
        var son = (bitis ?? baslangic.Value.Date.AddDays(30)).Date;
        if (son < bas)
            return BadRequest(new { hata = "bitis tarihi baslangiçtan önce olamaz." });
        var sonSonu = son.AddDays(1); // bitis günü dahildir

        // Tarih/klinik filtresi veritabanında uygulanır (LINQ Where → SQL)
        var sorgu = _db.Randevular.AsNoTracking()
            .Include(r => r.Hizmet)
            .Include(r => r.Veteriner!).ThenInclude(v => v.Klinik)
            .Where(r => r.Durum == RandevuDurumu.Tamamlandi
                        && r.BaslangicZamani >= bas && r.BaslangicZamani < sonSonu);

        if (klinikId is > 0)
            sorgu = sorgu.Where(r => r.Veteriner!.KlinikId == klinikId.Value);

        var kayitlar = await sorgu.ToListAsync();

        var yanit = new CiroRaporuDto
        {
            Baslangic = bas,
            Bitis = son,
            KlinikId = klinikId,
            TamamlananRandevu = kayitlar.Count,
            ToplamCiro = kayitlar.Sum(r => r.Ucret),
            HizmetBazinda = kayitlar
                .GroupBy(r => r.Hizmet!.Ad)
                .Select(g => new CiroSatirDto
                {
                    Ad = g.Key,
                    RandevuAdedi = g.Count(),
                    ToplamTutar = g.Sum(r => r.Ucret)
                })
                .OrderByDescending(x => x.ToplamTutar)
                .ToList(),
            VeterinerBazinda = kayitlar
                .GroupBy(r => new { r.Veteriner!.AdSoyad, KlinikAd = r.Veteriner.Klinik!.Ad })
                .Select(g => new VeterinerCiroSatirDto
                {
                    VeterinerAd = g.Key.AdSoyad,
                    KlinikAd = g.Key.KlinikAd,
                    RandevuAdedi = g.Count(),
                    ToplamTutar = g.Sum(r => r.Ucret)
                })
                .OrderByDescending(x => x.ToplamTutar)
                .ToList()
        };

        return Ok(yanit);
    }
}
