using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roller.Admin)]
public class KlinikController : Controller
{
    private readonly ApplicationDbContext _db;

    public KlinikController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var klinikler = await _db.Klinikler.AsNoTracking().OrderBy(k => k.Ad).ToListAsync();
        return View(klinikler);
    }

    public IActionResult Create()
    {
        return View(new Klinik());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Ad,Adres,Telefon,AcilisSaati,KapanisSaati")] Klinik klinik)
    {
        SaatleriKontrolEt(klinik);
        if (!ModelState.IsValid)
        {
            return View(klinik);
        }

        _db.Klinikler.Add(klinik);
        await _db.SaveChangesAsync();
        TempData["Basari"] = "Klinik eklendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();

        var klinik = await _db.Klinikler.FindAsync(id);
        if (klinik == null) return NotFound();

        return View(klinik);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Ad,Adres,Telefon,AcilisSaati,KapanisSaati")] Klinik klinik)
    {
        if (id != klinik.Id) return NotFound();

        SaatleriKontrolEt(klinik);
        if (!ModelState.IsValid)
        {
            return View(klinik);
        }

        try
        {
            _db.Update(klinik);
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!await _db.Klinikler.AnyAsync(k => k.Id == id)) return NotFound();
            throw;
        }

        TempData["Basari"] = "Klinik güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null) return NotFound();

        var klinik = await _db.Klinikler.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id);
        if (klinik == null) return NotFound();

        return View(klinik);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var klinik = await _db.Klinikler.FindAsync(id);
        if (klinik == null) return RedirectToAction(nameof(Index));

        // Veritabanında Restrict tanımlı; önce kullanıcıya anlaşılır mesaj veriyoruz
        bool bagliKayitVar =
            await _db.Hizmetler.AnyAsync(h => h.KlinikId == id) ||
            await _db.Veterinerler.AnyAsync(v => v.KlinikId == id);

        if (bagliKayitVar)
        {
            TempData["Hata"] = "Bu kliniğe bağlı hizmet veya veteriner var. Önce onları silin.";
            return RedirectToAction(nameof(Index));
        }

        _db.Klinikler.Remove(klinik);
        await _db.SaveChangesAsync();
        TempData["Basari"] = "Klinik silindi.";
        return RedirectToAction(nameof(Index));
    }

    private void SaatleriKontrolEt(Klinik klinik)
    {
        if (klinik.KapanisSaati <= klinik.AcilisSaati)
        {
            ModelState.AddModelError(nameof(Klinik.KapanisSaati), "Kapanış saati açılış saatinden sonra olmalıdır.");
        }
    }
}