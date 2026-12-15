using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.ViewModels;

namespace VeterinerKlinikRandevu.Controllers;

[Authorize(Roles = $"{Roller.Uye},{Roller.Admin}")]
public class EvcilHayvanController : Controller
{
    private const long MaxFotoBoyutu = 2 * 1024 * 1024;
    private const string FotoKlasoru = "/uploads/hayvanlar/";
    private static readonly string[] IzinliUzantilar = { ".jpg", ".jpeg", ".png", ".webp" };

    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;

    public EvcilHayvanController(ApplicationDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    private string KullaniciId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    // Üye yalnızca kendi hayvanlarını görür, Admin hepsini
    private IQueryable<EvcilHayvan> Hayvanlarim() =>
        User.IsInRole(Roller.Admin)
            ? _db.EvcilHayvanlar
            : _db.EvcilHayvanlar.Where(p => p.SahipId == KullaniciId);

    public async Task<IActionResult> Index()
    {
        var liste = await Hayvanlarim().AsNoTracking()
            .Include(p => p.Sahip)
            .OrderBy(p => p.Ad)
            .ToListAsync();
        return View(liste);
    }

    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();

        var hayvan = await Hayvanlarim().AsNoTracking()
            .Include(p => p.Sahip)
            .Include(p => p.AsiKayitlari)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (hayvan == null) return NotFound();

        return View(hayvan);
    }

    public IActionResult Create()
    {
        return View(new HayvanFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HayvanFormViewModel vm)
    {
        DogumTarihiKontrolEt(vm);
        FotoKontrolEt(vm);
        if (!ModelState.IsValid) return View(vm);

        var hayvan = new EvcilHayvan
        {
            Ad = vm.Ad,
            Tur = vm.Tur,
            Irk = vm.Irk,
            DogumTarihi = vm.DogumTarihi!.Value,
            Kilo = vm.Kilo!.Value,
            SahipId = KullaniciId   // formdan değil, giriş yapan kullanıcıdan
        };
        if (vm.Foto is { Length: > 0 })
        {
            hayvan.FotoYolu = await FotoKaydetAsync(vm.Foto);
        }

        _db.EvcilHayvanlar.Add(hayvan);
        await _db.SaveChangesAsync();

        TempData["Basari"] = "Evcil hayvan eklendi.";
        return RedirectToAction(nameof(Details), new { id = hayvan.Id });
    }

    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();

        var hayvan = await Hayvanlarim().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (hayvan == null) return NotFound();

        return View(new HayvanFormViewModel
        {
            Id = hayvan.Id,
            Ad = hayvan.Ad,
            Tur = hayvan.Tur,
            Irk = hayvan.Irk,
            DogumTarihi = hayvan.DogumTarihi,
            Kilo = hayvan.Kilo,
            MevcutFotoYolu = hayvan.FotoYolu
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, HayvanFormViewModel vm)
    {
        if (id != vm.Id) return NotFound();

        var hayvan = await Hayvanlarim().FirstOrDefaultAsync(p => p.Id == id);
        if (hayvan == null) return NotFound();

        DogumTarihiKontrolEt(vm);
        FotoKontrolEt(vm);
        if (!ModelState.IsValid)
        {
            vm.MevcutFotoYolu = hayvan.FotoYolu;
            return View(vm);
        }

        hayvan.Ad = vm.Ad;
        hayvan.Tur = vm.Tur;
        hayvan.Irk = vm.Irk;
        hayvan.DogumTarihi = vm.DogumTarihi!.Value;
        hayvan.Kilo = vm.Kilo!.Value;

        string? eskiFoto = null;
        if (vm.Foto is { Length: > 0 })
        {
            eskiFoto = hayvan.FotoYolu;
            hayvan.FotoYolu = await FotoKaydetAsync(vm.Foto);
        }

        await _db.SaveChangesAsync();
        FotoSil(eskiFoto);

        TempData["Basari"] = "Evcil hayvan güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null) return NotFound();

        var hayvan = await Hayvanlarim().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (hayvan == null) return NotFound();

        return View(hayvan);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var hayvan = await Hayvanlarim().FirstOrDefaultAsync(p => p.Id == id);
        if (hayvan == null) return NotFound();

        var foto = hayvan.FotoYolu;
        _db.EvcilHayvanlar.Remove(hayvan);   // aşı kayıtları ve randevular cascade ile silinir
        await _db.SaveChangesAsync();
        FotoSil(foto);

        TempData["Basari"] = "Evcil hayvan silindi.";
        return RedirectToAction(nameof(Index));
    }

    private void DogumTarihiKontrolEt(HayvanFormViewModel vm)
    {
        if (vm.DogumTarihi.HasValue && vm.DogumTarihi.Value.Date > DateTime.Today)
        {
            ModelState.AddModelError(nameof(vm.DogumTarihi), "Doğum tarihi gelecekte olamaz.");
        }
    }

    private void FotoKontrolEt(HayvanFormViewModel vm)
    {
        if (vm.Foto == null || vm.Foto.Length == 0) return;

        var uzanti = Path.GetExtension(vm.Foto.FileName).ToLowerInvariant();
        if (!IzinliUzantilar.Contains(uzanti))
        {
            ModelState.AddModelError(nameof(vm.Foto), "Yalnızca JPG, PNG veya WEBP yüklenebilir.");
        }
        else if (vm.Foto.Length > MaxFotoBoyutu)
        {
            ModelState.AddModelError(nameof(vm.Foto), "Fotoğraf en fazla 2 MB olabilir.");
        }
    }

    // Dosya adını biz üretiyoruz (kullanıcının verdiği ad kullanılmaz)
    private async Task<string> FotoKaydetAsync(IFormFile foto)
    {
        var uzanti = Path.GetExtension(foto.FileName).ToLowerInvariant();
        var dosyaAdi = Guid.NewGuid().ToString("N") + uzanti;
        var klasor = Path.Combine(_env.WebRootPath, "uploads", "hayvanlar");
        Directory.CreateDirectory(klasor);

        await using var akim = System.IO.File.Create(Path.Combine(klasor, dosyaAdi));
        await foto.CopyToAsync(akim);
        return FotoKlasoru + dosyaAdi;
    }

    private void FotoSil(string? yol)
    {
        if (string.IsNullOrEmpty(yol) || !yol.StartsWith(FotoKlasoru)) return;

        var tamYol = Path.Combine(_env.WebRootPath, "uploads", "hayvanlar", Path.GetFileName(yol));
        if (System.IO.File.Exists(tamYol))
        {
            System.IO.File.Delete(tamYol);
        }
    }
}