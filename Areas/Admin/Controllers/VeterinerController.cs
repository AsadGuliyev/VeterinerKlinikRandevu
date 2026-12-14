using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.ViewModels;

namespace VeterinerKlinikRandevu.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roller.Admin)]
public class VeterinerController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<IdentityUser> _userManager;

    public VeterinerController(ApplicationDbContext db, UserManager<IdentityUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var liste = await _db.Veterinerler
            .AsNoTracking()
            .Include(v => v.Klinik)
            .Include(v => v.Uzmanliklar)
            .Include(v => v.VeterinerHizmetler)
            .OrderBy(v => v.AdSoyad)
            .ToListAsync();
        return View(liste);
    }

    public async Task<IActionResult> Create()
    {
        var vm = new VeterinerFormViewModel();
        await ListeleriYukle(vm, yeniKayit: true);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(VeterinerFormViewModel vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Email))
            ModelState.AddModelError(nameof(vm.Email), "Giriş e-postası zorunludur.");
        if (string.IsNullOrWhiteSpace(vm.Sifre))
            ModelState.AddModelError(nameof(vm.Sifre), "Şifre zorunludur.");
        await HizmetleriDogrula(vm);

        if (!ModelState.IsValid)
        {
            await ListeleriYukle(vm, yeniKayit: true);
            return View(vm);
        }

        // Veteriner giriş hesabı
        var user = new IdentityUser { UserName = vm.Email, Email = vm.Email, EmailConfirmed = true };
        var sonuc = await _userManager.CreateAsync(user, vm.Sifre!);
        if (!sonuc.Succeeded)
        {
            foreach (var hata in sonuc.Errors)
                ModelState.AddModelError(string.Empty, hata.Description);
            await ListeleriYukle(vm, yeniKayit: true);
            return View(vm);
        }
        await _userManager.AddToRoleAsync(user, Roller.Veteriner);

        var veteriner = new Veteriner
        {
            AdSoyad = vm.AdSoyad,
            Biyografi = vm.Biyografi,
            KlinikId = vm.KlinikId,
            UserId = user.Id
        };
        veteriner.Uzmanliklar = await _db.UzmanlikAlanlari
            .Where(u => vm.UzmanlikIdleri.Contains(u.Id)).ToListAsync();
        foreach (var hizmetId in vm.HizmetIdleri.Distinct())
            veteriner.VeterinerHizmetler.Add(new VeterinerHizmet { HizmetId = hizmetId });

        _db.Veterinerler.Add(veteriner);
        await _db.SaveChangesAsync();

        TempData["Basari"] = "Veteriner eklendi. Şimdi müsaitlik saatlerini tanımlayabilirsiniz.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();

        var v = await _db.Veterinerler.AsNoTracking()
            .Include(x => x.Uzmanliklar)
            .Include(x => x.VeterinerHizmetler)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();

        var vm = new VeterinerFormViewModel
        {
            Id = v.Id,
            AdSoyad = v.AdSoyad,
            Biyografi = v.Biyografi,
            KlinikId = v.KlinikId,
            UzmanlikIdleri = v.Uzmanliklar.Select(u => u.Id).ToList(),
            HizmetIdleri = v.VeterinerHizmetler.Select(h => h.HizmetId).ToList()
        };
        await ListeleriYukle(vm, yeniKayit: false);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, VeterinerFormViewModel vm)
    {
        if (id != vm.Id) return NotFound();

        await HizmetleriDogrula(vm);
        if (!ModelState.IsValid)
        {
            await ListeleriYukle(vm, yeniKayit: false);
            return View(vm);
        }

        var v = await _db.Veterinerler
            .Include(x => x.Uzmanliklar)
            .Include(x => x.VeterinerHizmetler)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();

        v.AdSoyad = vm.AdSoyad;
        v.Biyografi = vm.Biyografi;
        v.KlinikId = vm.KlinikId;

        // Uzmanlıklar: seçilmeyenleri çıkar, yeni seçilenleri ekle
        foreach (var u in v.Uzmanliklar.Where(u => !vm.UzmanlikIdleri.Contains(u.Id)).ToList())
            v.Uzmanliklar.Remove(u);
        var mevcutUzmanlik = v.Uzmanliklar.Select(u => u.Id).ToHashSet();
        var eklenecekler = await _db.UzmanlikAlanlari
            .Where(u => vm.UzmanlikIdleri.Contains(u.Id) && !mevcutUzmanlik.Contains(u.Id))
            .ToListAsync();
        foreach (var u in eklenecekler)
            v.Uzmanliklar.Add(u);

        // Hizmetler: aynı yöntem
        foreach (var vh in v.VeterinerHizmetler.Where(h => !vm.HizmetIdleri.Contains(h.HizmetId)).ToList())
            v.VeterinerHizmetler.Remove(vh);
        var mevcutHizmet = v.VeterinerHizmetler.Select(h => h.HizmetId).ToHashSet();
        foreach (var hizmetId in vm.HizmetIdleri.Distinct().Where(h => !mevcutHizmet.Contains(h)))
            v.VeterinerHizmetler.Add(new VeterinerHizmet { HizmetId = hizmetId });

        await _db.SaveChangesAsync();
        TempData["Basari"] = "Veteriner güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null) return NotFound();

        var v = await _db.Veterinerler.AsNoTracking()
            .Include(x => x.Klinik)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();

        return View(v);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var v = await _db.Veterinerler.FindAsync(id);
        if (v == null) return RedirectToAction(nameof(Index));

        if (await _db.Randevular.AnyAsync(r => r.VeterinerId == id))
        {
            TempData["Hata"] = "Bu veterinerin randevuları var, silinemez.";
            return RedirectToAction(nameof(Index));
        }

        var userId = v.UserId;
        _db.Veterinerler.Remove(v);
        await _db.SaveChangesAsync();

        // Giriş hesabını da kaldır
        if (userId != null)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user != null) await _userManager.DeleteAsync(user);
        }

        TempData["Basari"] = "Veteriner silindi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ListeleriYukle(VeterinerFormViewModel vm, bool yeniKayit)
    {
        var klinikler = await _db.Klinikler.AsNoTracking().OrderBy(k => k.Ad).ToListAsync();
        ViewBag.Klinikler = new SelectList(klinikler, "Id", "Ad", vm.KlinikId);
        ViewBag.Uzmanliklar = await _db.UzmanlikAlanlari.AsNoTracking().OrderBy(u => u.Ad).ToListAsync();
        ViewBag.Hizmetler = await _db.Hizmetler.AsNoTracking()
            .Include(h => h.Klinik)
            .OrderBy(h => h.Klinik!.Ad).ThenBy(h => h.Ad)
            .ToListAsync();
        ViewBag.YeniKayit = yeniKayit;
    }

    // Seçilen hizmetler, seçilen kliniğe ait olmalı
    private async Task HizmetleriDogrula(VeterinerFormViewModel vm)
    {
        if (vm.KlinikId <= 0) return;

        if (!await _db.Klinikler.AnyAsync(k => k.Id == vm.KlinikId))
        {
            ModelState.AddModelError(nameof(vm.KlinikId), "Seçilen klinik bulunamadı.");
            return;
        }

        var secilen = vm.HizmetIdleri.Distinct().ToList();
        var gecerliSayisi = await _db.Hizmetler
            .CountAsync(h => secilen.Contains(h.Id) && h.KlinikId == vm.KlinikId);
        if (gecerliSayisi != secilen.Count)
        {
            ModelState.AddModelError(string.Empty, "Seçilen hizmetler, seçilen kliniğe ait olmalıdır.");
        }
    }
}