using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Dtos;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.Services;

namespace VeterinerKlinikRandevu.Controllers.Api;

/// <summary>
/// Randevu uçları. Tüm yazma işlemleri MVC ile AYNI iş kuralı servisini (IRandevuServisi)
/// kullandığı için kurallar iki arayüzde birebir aynıdır.
/// </summary>
[Route("api/randevular")]
public class RandevularApiController : ApiControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IRandevuServisi _servis;

    public RandevularApiController(ApplicationDbContext db, IRandevuServisi servis)
    {
        _db = db;
        _servis = servis;
    }

    /// <summary>
    /// GET /api/randevular — Üye yalnızca kendi hayvanlarının, Veteriner kendi randevularının,
    /// Admin hepsinin listesini alır (MVC'deki Randevularim() kuralının aynısı).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Listele([FromQuery] RandevuDurumu? durum = null)
    {
        var sorgu = KapsamimdakiRandevular();
        if (durum.HasValue) sorgu = sorgu.Where(r => r.Durum == durum.Value);

        var liste = await sorgu.OrderByDescending(r => r.BaslangicZamani).ToListAsync();
        return Ok(liste.Select(RandevuDto.From));
    }

    /// <summary>GET /api/randevular/{id} — yetki kapsamı dışındaysa 404 (varlık sızdırılmaz).</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detay(int id)
    {
        var randevu = await KapsamimdakiRandevular().FirstOrDefaultAsync(r => r.Id == id);
        if (randevu == null) return NotFound(new { hata = "Randevu bulunamadı." });
        return Ok(RandevuDto.From(randevu));
    }

    /// <summary>
    /// POST /api/randevular — randevu oluşturur.
    /// 201 created, 400 doğrulama/geçersiz saat, 404 hayvan/hizmet/hekim, 409 çakışma.
    /// </summary>
    [HttpPost]
    [Consumes("application/json")] // tarayıcının çerezle form POST edip CSRF üretmesini engeller
    public async Task<IActionResult> Olustur(RandevuOlusturRequest istek)
    {
        // Admin, sahibini belirttiği hayvana randevu oluşturabilir; Üye yalnızca kendi hayvanına
        var sahipId = KullaniciId;
        if (AdminMi)
        {
            var hayvanSahibi = await _db.EvcilHayvanlar.AsNoTracking()
                .Where(p => p.Id == istek.EvcilHayvanId)
                .Select(p => p.SahipId)
                .FirstOrDefaultAsync();
            if (hayvanSahibi == null) return NotFound(new { hata = "Evcil hayvan bulunamadı." });
            sahipId = hayvanSahibi;
        }

        var sonuc = await _servis.RandevuOlusturAsync(
            sahipId, istek.EvcilHayvanId, istek.HizmetId, istek.VeterinerId, istek.BaslangicZamani);

        if (!sonuc.Basarili) return IslemSonucuYaniti(sonuc);

        var olusan = await DetaySorgusu().FirstAsync(r => r.Id == sonuc.Id);
        return CreatedAtAction(nameof(Detay), new { id = sonuc.Id }, RandevuDto.From(olusan));
    }

    /// <summary>POST /api/randevular/{id}/onayla — yalnızca ilgili hekim veya Admin.</summary>
    [HttpPost("{id:int}/onayla")]
    public async Task<IActionResult> Onayla(int id) =>
        await IslemSonrasinaDonAsync(id, await _servis.OnaylaAsync(id, KullaniciId, AdminMi));

    /// <summary>POST /api/randevular/{id}/reddet — yalnızca ilgili hekim veya Admin.</summary>
    [HttpPost("{id:int}/reddet")]
    public async Task<IActionResult> Reddet(int id) =>
        await IslemSonrasinaDonAsync(id, await _servis.ReddetAsync(id, KullaniciId, AdminMi));

    /// <summary>POST /api/randevular/{id}/tamamla — muayene notu zorunlu gövdeyle gelir.</summary>
    [HttpPost("{id:int}/tamamla")]
    [Consumes("application/json")]
    public async Task<IActionResult> Tamamla(int id, TamamlamaRequest istek) =>
        await IslemSonrasinaDonAsync(id, await _servis.TamamlaAsync(id, KullaniciId, AdminMi, istek.MuayeneNotu));

    /// <summary>POST /api/randevular/{id}/iptal — hayvanın sahibi veya Admin.</summary>
    [HttpPost("{id:int}/iptal")]
    public async Task<IActionResult> Iptal(int id) =>
        await IslemSonrasinaDonAsync(id, await _servis.IptalAsync(id, KullaniciId, AdminMi));

    // ------------------------- Yardımcılar -------------------------

    // Kullanıcının görebileceği randevular (sahip / ilgili hekim / admin)
    private IQueryable<Randevu> KapsamimdakiRandevular()
    {
        var sorgu = DetaySorgusu();
        return AdminMi
            ? sorgu
            : sorgu.Where(r => r.EvcilHayvan!.SahipId == KullaniciId || r.Veteriner!.UserId == KullaniciId);
    }

    private IQueryable<Randevu> DetaySorgusu() =>
        _db.Randevular.AsNoTracking()
            .Include(r => r.EvcilHayvan)
            .Include(r => r.Hizmet)
            .Include(r => r.Veteriner!).ThenInclude(v => v.Klinik);

    private async Task<IActionResult> IslemSonrasinaDonAsync(int id, IslemSonucu sonuc)
    {
        if (!sonuc.Basarili) return IslemSonucuYaniti(sonuc);

        var randevu = await DetaySorgusu().FirstOrDefaultAsync(r => r.Id == id);
        return Ok(RandevuDto.From(randevu!));
    }
}
