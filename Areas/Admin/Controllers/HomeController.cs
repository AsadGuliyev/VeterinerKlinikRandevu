using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;

namespace VeterinerKlinikRandevu.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roller.Admin)]
public class HomeController : Controller
{
    private readonly ApplicationDbContext _db;

    public HomeController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.KlinikSayisi = await _db.Klinikler.CountAsync();
        ViewBag.HizmetSayisi = await _db.Hizmetler.CountAsync();
        return View();
    }
}