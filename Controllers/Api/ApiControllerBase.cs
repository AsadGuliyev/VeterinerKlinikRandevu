using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VeterinerKlinikRandevu.Auth;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Services;

namespace VeterinerKlinikRandevu.Controllers.Api;

/// <summary>
/// REST API denetleyicilerinin ortak tabanı.
/// Kimlik doğrulama: tarayıcı çerezi VEYA HTTP Basic (curl / MCP Inspector / entegrasyonlar).
/// İş kuralı hataları doğru HTTP durum koduna çevrilir:
/// 400 geçersiz girdi, 403 yetkisiz, 404 bulunamadı, 409 çakışma/durum uyuşmazlığı.
/// </summary>
[ApiController]
[Authorize(AuthenticationSchemes = KimlikDogrulama.Semalar)]
public abstract class ApiControllerBase : ControllerBase
{
    protected string KullaniciId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    protected bool AdminMi => User.IsInRole(Roller.Admin);

    /// <summary>İş kuralı sonucunu HTTP durum koduna eşler.</summary>
    protected IActionResult IslemSonucuYaniti(IslemSonucu sonuc) => sonuc.Kod switch
    {
        IslemHatasi.Bulunamadi => NotFound(new { hata = sonuc.Hata }),
        IslemHatasi.Yetkisiz => StatusCode(StatusCodes.Status403Forbidden, new { hata = sonuc.Hata }),
        IslemHatasi.DurumUygunDegil => Conflict(new { hata = sonuc.Hata }), // 409
        _ => BadRequest(new { hata = sonuc.Hata })
    };
}
