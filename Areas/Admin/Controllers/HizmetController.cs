using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roller.Admin)]
public class HizmetController : Controller
{
    private readonly ApplicationDbContext _db;

    public HizmetController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var hizmetler = await _db.Hizmetler
            .AsNoTracking()
            .Include(h => h.Klinik)
            .OrderBy(h => h.Klinik!.Ad)
            .ThenBy(h => h.Ad)
            .ToListAsync();
        return View(hizmetler);
    }

    public async Task<IActionResult> Create()
    {
        await KlinikleriYukle();
        return View(new Hizmet());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Ad,Aciklama,SureDakika,Ucret,KlinikId")] Hizmet hizmet)
    {
        await KlinikKontrolEt(hizmet);
        if (!ModelState.IsValid)
        {
            await KlinikleriYukle(hizmet.KlinikId);
            return View(hizmet);
        }

        _db.Hizmetler.Add(hizmet);
        await _db.SaveChangesAsync();
        TempData["Basari"] = "Hizmet eklendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();

        var hizmet = await _db.Hizmetler.FindAsync(id);
        if (hizmet == null) return NotFound();

        await KlinikleriYukle(hizmet.KlinikId);
        return View(hizmet);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Ad,Aciklama,SureDakika,Ucret,KlinikId")] Hizmet hizmet)
    {
        if (id != hizmet.Id) return NotFound();

        await KlinikKontrolEt(hizmet);
        if (!ModelState.IsValid)
        {
            await KlinikleriYukle(hizmet.KlinikId);
            return View(hizmet);
        }

        try
        {
            _db.Update(hizmet);
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!await _db.Hizmetler.AnyAsync(h => h.Id == id)) return NotFound();
            throw;
        }

        TempData["Basari"] = "Hizmet güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null) return NotFound();

        var hizmet = await _db.Hizmetler
            .AsNoTracking()
            .Include(h => h.Klinik)
            .FirstOrDefaultAsync(h => h.Id == id);
        if (hizmet == null) return NotFound();

        return View(hizmet);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var hizmet = await _db.Hizmetler.FindAsync(id);
        if (hizmet == null) return RedirectToAction(nameof(Index));

        if (await _db.Randevular.AnyAsync(r => r.HizmetId == id))
        {
            TempData["Hata"] = "Bu hizmete ait randevular var, silinemez.";
            return RedirectToAction(nameof(Index));
        }

        _db.Hizmetler.Remove(hizmet);
        await _db.SaveChangesAsync();
        TempData["Basari"] = "Hizmet silindi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task KlinikleriYukle(int? seciliId = null)
    {
        var klinikler = await _db.Klinikler.AsNoTracking().OrderBy(k => k.Ad).ToListAsync();
        ViewBag.Klinikler = new SelectList(klinikler, "Id", "Ad", seciliId);
    }

    private async Task KlinikKontrolEt(Hizmet hizmet)
    {
        if (hizmet.KlinikId != 0 && !await _db.Klinikler.AnyAsync(k => k.Id == hizmet.KlinikId))
        {
            ModelState.AddModelError(nameof(Hizmet.KlinikId), "Seçilen klinik bulunamadı.");
        }
    }
}