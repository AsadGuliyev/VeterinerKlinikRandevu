using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.ViewModels;

namespace VeterinerKlinikRandevu.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roller.Admin)]
public class MusaitlikController : Controller
{
    private readonly ApplicationDbContext _db;

    public MusaitlikController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(int veterinerId)
    {
        var vm = await ModelHazirla(veterinerId, new MusaitlikEkleViewModel { VeterinerId = veterinerId });
        if (vm == null) return NotFound();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Yeni")] MusaitlikEkleViewModel yeni)
    {
        var vet = await _db.Veterinerler.Include(v => v.Klinik)
            .FirstOrDefaultAsync(v => v.Id == yeni.VeterinerId);
        if (vet == null) return NotFound();

        if (yeni.BitisSaati <= yeni.BaslangicSaati)
        {
            ModelState.AddModelError("Yeni.BitisSaati", "Bitiş saati başlangıçtan sonra olmalıdır.");
        }

        var klinik = vet.Klinik!;
        if (yeni.BaslangicSaati < klinik.AcilisSaati || yeni.BitisSaati > klinik.KapanisSaati)
        {
            ModelState.AddModelError(string.Empty,
                $"Müsaitlik, klinik çalışma saatleri ({klinik.AcilisSaati:hh\\:mm} - {klinik.KapanisSaati:hh\\:mm}) içinde olmalıdır.");
        }

        // Aynı gün çakışan aralık var mı (saat karşılaştırması bellekte yapılıyor)
        var ayniGun = await _db.Musaitlikler
            .Where(m => m.VeterinerId == yeni.VeterinerId && m.Gun == yeni.Gun)
            .ToListAsync();
        if (ayniGun.Any(m => yeni.BaslangicSaati < m.BitisSaati && yeni.BitisSaati > m.BaslangicSaati))
        {
            ModelState.AddModelError(string.Empty, "Bu gün için çakışan bir müsaitlik aralığı zaten var.");
        }

        if (!ModelState.IsValid)
        {
            var vm = await ModelHazirla(yeni.VeterinerId, yeni);
            return View("Index", vm);
        }

        _db.Musaitlikler.Add(new Musaitlik
        {
            VeterinerId = yeni.VeterinerId,
            Gun = yeni.Gun,
            BaslangicSaati = yeni.BaslangicSaati,
            BitisSaati = yeni.BitisSaati
        });
        await _db.SaveChangesAsync();

        TempData["Basari"] = "Müsaitlik eklendi.";
        return RedirectToAction(nameof(Index), new { veterinerId = yeni.VeterinerId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, int veterinerId)
    {
        var m = await _db.Musaitlikler.FirstOrDefaultAsync(x => x.Id == id && x.VeterinerId == veterinerId);
        if (m != null)
        {
            _db.Musaitlikler.Remove(m);
            await _db.SaveChangesAsync();
            TempData["Basari"] = "Müsaitlik silindi.";
        }
        return RedirectToAction(nameof(Index), new { veterinerId });
    }

    private async Task<MusaitlikListViewModel?> ModelHazirla(int veterinerId, MusaitlikEkleViewModel yeni)
    {
        var vet = await _db.Veterinerler.AsNoTracking()
            .Include(v => v.Klinik)
            .FirstOrDefaultAsync(v => v.Id == veterinerId);
        if (vet == null) return null;

        var liste = await _db.Musaitlikler.AsNoTracking()
            .Where(m => m.VeterinerId == veterinerId)
            .ToListAsync();
        // Pazartesi'den başlayarak sırala
        liste = liste.OrderBy(m => ((int)m.Gun + 6) % 7).ThenBy(m => m.BaslangicSaati).ToList();

        var gunAdlari = CultureInfo.CurrentCulture.DateTimeFormat;
        var gunler = new[]
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
            DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
        }.Select(g => new SelectListItem(gunAdlari.GetDayName(g), ((int)g).ToString()));

        return new MusaitlikListViewModel
        {
            Veteriner = vet,
            Liste = liste,
            Yeni = yeni,
            Gunler = new SelectList(gunler, "Value", "Text", ((int)yeni.Gun).ToString())
        };
    }
}