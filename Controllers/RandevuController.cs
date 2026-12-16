using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.Services;
using VeterinerKlinikRandevu.ViewModels;

namespace VeterinerKlinikRandevu.Controllers;

[Authorize(Roles = $"{Roller.Uye},{Roller.Veteriner},{Roller.Admin}")]
public class RandevuController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IRandevuServisi _servis;

    public RandevuController(ApplicationDbContext db, IRandevuServisi servis)
    {
        _db = db;
        _servis = servis;
    }

    private string KullaniciId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool AdminMi => User.IsInRole(Roller.Admin);

    private Task<Veteriner?> VeterinerimAsync() =>
        _db.Veterinerler.AsNoTracking().FirstOrDefaultAsync(v => v.UserId == KullaniciId);

    // Üye yalnızca kendi hayvanlarının, veteriner kendi randevularının randevularını görür; Admin hepsini
    private IQueryable<Randevu> Randevularim()
    {
        var sorgu = _db.Randevular.AsNoTracking()
            .Include(r => r.EvcilHayvan)
            .Include(r => r.Hizmet)
            .Include(r => r.Veteriner);

        return AdminMi
            ? sorgu
            : sorgu.Where(r => r.EvcilHayvan!.SahipId == KullaniciId || r.Veteriner!.UserId == KullaniciId);
    }

    public async Task<IActionResult> Index()
    {
        var liste = await Randevularim()
            .OrderByDescending(r => r.BaslangicZamani)
            .ToListAsync();
        return View(liste);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();

        var randevu = await Randevularim()
            .Include(r => r.EvcilHayvan!.AsiKayitlari)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (randevu == null) return NotFound();   // sahiplik/yetki kontrolü sorgunun içinde

        var veteriner = await VeterinerimAsync();
        ViewData["HekimMi"] = veteriner != null && randevu.VeterinerId == veteriner.Id;
        ViewData["SahipMi"] = randevu.EvcilHayvan!.SahipId == KullaniciId;
        return View(randevu);
    }

    // ------------------------- Randevu alma (Üye) -------------------------

    public async Task<IActionResult> Create(int hayvanId = 0, int hizmetId = 0, DateTime? tarih = null)
    {
        var vm = await FormModelHazirlaAsync(new RandevuOlusturViewModel
        {
            EvcilHayvanId = hayvanId,
            HizmetId = hizmetId,
            Tarih = tarih?.Date
        });

        // Hayvan + hizmet + tarih seçilince uygun hekim ve saatleri getir
        if (vm.EvcilHayvanId > 0 && vm.HizmetId > 0 && vm.Tarih.HasValue)
        {
            vm.UygunlukArandi = true;
            vm.MusaitVeterinerler = await _servis.MusaitVeterinerlerAsync(vm.HizmetId, vm.Tarih.Value);
        }

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RandevuOlusturViewModel vm)
    {
        if (vm.Tarih.HasValue) vm.Tarih = vm.Tarih.Value.Date;

        var (veterinerId, baslangic) = vm.SecileniCoz();
        if (veterinerId == null)
        {
            ModelState.AddModelError(nameof(vm.SecilenSaat), "Lütfen uygun saatlerden birini seçin.");
        }

        if (vm.Tarih.HasValue && baslangic != default && baslangic.Date != vm.Tarih.Value.Date)
        {
            ModelState.AddModelError(nameof(vm.SecilenSaat), "Seçilen saat ile tarih uyuşmuyor, formu yeniden deneyin.");
        }

        if (!ModelState.IsValid)
        {
            return View(await FormModelHazirlaAsync(vm));
        }

        var sonuc = await _servis.RandevuOlusturAsync(KullaniciId, vm.EvcilHayvanId, vm.HizmetId, veterinerId!.Value, baslangic);
        if (!sonuc.Basarili)
        {
            ModelState.AddModelError(string.Empty, sonuc.Hata!);
            var geri = await FormModelHazirlaAsync(vm);
            geri.UygunlukArandi = true;
            geri.MusaitVeterinerler = await _servis.MusaitVeterinerlerAsync(vm.HizmetId, vm.Tarih!.Value);
            return View(geri);
        }

        TempData["Basari"] = "Randevunuz oluşturuldu. Onay için hekim/admin bekleniyor.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------- Onay / Red (Veteriner veya Admin) -------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Onayla(int id) =>
        await IslemSonrasinaDonAsync(await _servis.OnaylaAsync(id, KullaniciId, AdminMi), "Randevu onaylandı.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reddet(int id) =>
        await IslemSonrasinaDonAsync(await _servis.ReddetAsync(id, KullaniciId, AdminMi), "Randevu reddedildi.");

    // ------------------------- Tamamlama + muayene notu (Veteriner) -------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Tamamla(int id, string? not) =>
        await IslemSonrasinaDonAsync(await _servis.TamamlaAsync(id, KullaniciId, AdminMi, not), "Randevu tamamlandı, muayene notu kaydedildi.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NotGuncelle(int id, string? not) =>
        await IslemSonrasinaDonAsync(await _servis.NotGuncelleAsync(id, KullaniciId, AdminMi, not), "Muayene notu güncellendi.");

    // ------------------------- İptal (Sahip veya Admin) -------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Iptal(int id) =>
        await IslemSonrasinaDonAsync(await _servis.IptalAsync(id, KullaniciId, AdminMi), "Randevu iptal edildi.");

    // ------------------------- Yardımcılar -------------------------

    private async Task<IActionResult> IslemSonrasinaDonAsync(IslemSonucu sonuc, string basariMesaji)
    {
        if (sonuc.Basarili) TempData["Basari"] = basariMesaji;
        else TempData["Hata"] = sonuc.Hata;

        var idRoute = RouteData.Values["id"];
        return idRoute != null ? RedirectToAction(nameof(Details), new { id = idRoute })
                               : RedirectToAction(nameof(Index));
    }

    private async Task<RandevuOlusturViewModel> FormModelHazirlaAsync(RandevuOlusturViewModel vm)
    {
        var hayvanlar = await _db.EvcilHayvanlar.AsNoTracking()
            .Where(p => p.SahipId == KullaniciId)
            .OrderBy(p => p.Ad)
            .ToListAsync();

        vm.Hayvanlar = new SelectList(
            hayvanlar.Select(p => new { p.Id, Goster = $"{p.Ad} ({p.Tur}{(string.IsNullOrEmpty(p.Irk) ? "" : ", " + p.Irk)})" }),
            "Id", "Goster", vm.EvcilHayvanId);

        var hizmetler = await _db.Hizmetler.AsNoTracking()
            .OrderBy(h => h.Ad)
            .ToListAsync();

        vm.Hizmetler = new SelectList(
            hizmetler.Select(h => new { h.Id, Goster = $"{h.Ad} — {h.SureDakika} dk — {h.Ucret:0.##} ₺" }),
            "Id", "Goster", vm.HizmetId);

        return vm;
    }
}
