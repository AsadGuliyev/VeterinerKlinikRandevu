using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.Controllers;

[Authorize(Roles = $"{Roller.Uye},{Roller.Admin}")]
public class AsiKaydiController : Controller
{
    private readonly ApplicationDbContext _db;

    public AsiKaydiController(ApplicationDbContext db)
    {
        _db = db;
    }

    private string KullaniciId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private IQueryable<EvcilHayvan> Hayvanlarim() =>
        User.IsInRole(Roller.Admin)
            ? _db.EvcilHayvanlar
            : _db.EvcilHayvanlar.Where(p => p.SahipId == KullaniciId);

    // Aşı kaydına, yalnızca sahibi olduğun hayvan üzerinden erişilir
    private IQueryable<AsiKaydi> Kayitlarim() =>
        User.IsInRole(Roller.Admin)
            ? _db.AsiKayitlari
            : _db.AsiKayitlari.Where(a => a.EvcilHayvan!.SahipId == KullaniciId);

    public async Task<IActionResult> Create(int hayvanId)
    {
        var hayvan = await Hayvanlarim().AsNoTracking().FirstOrDefaultAsync(p => p.Id == hayvanId);
        if (hayvan == null) return NotFound();

        ViewBag.HayvanAdi = hayvan.Ad;
        return View(new AsiKaydi { EvcilHayvanId = hayvanId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("AsiAdi,YapilmaTarihi,SonrakiDozTarihi,EvcilHayvanId")] AsiKaydi kayit)
    {
        var hayvan = await Hayvanlarim().AsNoTracking().FirstOrDefaultAsync(p => p.Id == kayit.EvcilHayvanId);
        if (hayvan == null) return NotFound();

        TarihKontrolEt(kayit);
        if (!ModelState.IsValid)
        {
            ViewBag.HayvanAdi = hayvan.Ad;
            return View(kayit);
        }

        _db.AsiKayitlari.Add(kayit);
        await _db.SaveChangesAsync();

        TempData["Basari"] = "Aşı kaydı eklendi.";
        return RedirectToAction("Details", "EvcilHayvan", new { id = kayit.EvcilHayvanId });
    }

    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();

        var kayit = await Kayitlarim().AsNoTracking()
            .Include(a => a.EvcilHayvan)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (kayit == null) return NotFound();

        ViewBag.HayvanAdi = kayit.EvcilHayvan!.Ad;
        return View(kayit);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id, [Bind("Id,AsiAdi,YapilmaTarihi,SonrakiDozTarihi")] AsiKaydi kayit)
    {
        if (id != kayit.Id) return NotFound();

        var mevcut = await Kayitlarim().Include(a => a.EvcilHayvan).FirstOrDefaultAsync(a => a.Id == id);
        if (mevcut == null) return NotFound();

        TarihKontrolEt(kayit);
        if (!ModelState.IsValid)
        {
            kayit.EvcilHayvanId = mevcut.EvcilHayvanId;
            ViewBag.HayvanAdi = mevcut.EvcilHayvan!.Ad;
            return View(kayit);
        }

        // Sadece izin verilen alanlar güncellenir, hayvan değiştirilemez
        mevcut.AsiAdi = kayit.AsiAdi;
        mevcut.YapilmaTarihi = kayit.YapilmaTarihi;
        mevcut.SonrakiDozTarihi = kayit.SonrakiDozTarihi;
        await _db.SaveChangesAsync();

        TempData["Basari"] = "Aşı kaydı güncellendi.";
        return RedirectToAction("Details", "EvcilHayvan", new { id = mevcut.EvcilHayvanId });
    }

    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null) return NotFound();

        var kayit = await Kayitlarim().AsNoTracking()
            .Include(a => a.EvcilHayvan)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (kayit == null) return NotFound();

        return View(kayit);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var kayit = await Kayitlarim().FirstOrDefaultAsync(a => a.Id == id);
        if (kayit == null) return NotFound();

        var hayvanId = kayit.EvcilHayvanId;
        _db.AsiKayitlari.Remove(kayit);
        await _db.SaveChangesAsync();

        TempData["Basari"] = "Aşı kaydı silindi.";
        return RedirectToAction("Details", "EvcilHayvan", new { id = hayvanId });
    }

    private void TarihKontrolEt(AsiKaydi kayit)
    {
        if (kayit.YapilmaTarihi.Date > DateTime.Today)
        {
            ModelState.AddModelError(nameof(AsiKaydi.YapilmaTarihi), "Aşı tarihi gelecekte olamaz.");
        }
    }
}