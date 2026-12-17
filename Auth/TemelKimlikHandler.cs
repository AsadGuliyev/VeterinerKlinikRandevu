using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace VeterinerKlinikRandevu.Auth;

/// <summary>Ortak kimlik doğrulama şemaları: tarayıcı çerezi + API/MCP için HTTP Basic.</summary>
public static class KimlikDogrulama
{
    /// <summary>Yetkili uçlarda kullanılan şema listesi (virgülle ayrılır; sırayla denenir).
    /// "Identity.Application": IdentityApplicationCookie şemasının sabit adıdır.</summary>
    public const string Semalar = "Identity.Application," + TemelKimlikHandler.Ad;
}

/// <summary>
/// REST API ve MCP sunucusu için HTTP Basic doğrulama:
/// kullanıcı adı = e-posta, parola = Identity hesabındaki parola.
/// Rol iddiaları (Admin/Veteriner/Üye) Identity'nin kendi fabrikasından geldiği için
/// API'de de MVC'deki yetki kuralları aynen geçerlidir.
/// </summary>
public class TemelKimlikHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Ad = "ApiTemel";

    private readonly UserManager<IdentityUser> _userManager;
    private readonly IUserClaimsPrincipalFactory<IdentityUser> _iddiaFabrikasi;

    public TemelKimlikHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> secenekler,
        ILoggerFactory gunlukFabrikasi,
        System.Text.Encodings.Web.UrlEncoder kodlayici,
        UserManager<IdentityUser> userManager,
        IUserClaimsPrincipalFactory<IdentityUser> iddiaFabrikasi)
        : base(secenekler, gunlukFabrikasi, kodlayici)
    {
        _userManager = userManager;
        _iddiaFabrikasi = iddiaFabrikasi;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var baslikDegeri))
            return AuthenticateResult.NoResult();

        var baslik = baslikDegeri.ToString();
        if (!baslik.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult(); // çerezle gelmiş olabilir, şema sessizce çekilir

        string kullaniciAdi, parola;
        try
        {
            var cozulmus = Encoding.UTF8.GetString(Convert.FromBase64String(baslik["Basic ".Length..].Trim()));
            var ayirac = cozulmus.IndexOf(':');
            if (ayirac < 0) return AuthenticateResult.Fail("Basic Authorization başlığı çözümlenemedi.");
            kullaniciAdi = cozulmus[..ayirac];
            parola = cozulmus[(ayirac + 1)..];
        }
        catch (FormatException)
        {
            return AuthenticateResult.Fail("Basic Authorization başlığı base64 değil.");
        }

        var kullanici = await _userManager.FindByNameAsync(kullaniciAdi)
                        ?? await _userManager.FindByEmailAsync(kullaniciAdi);
        if (kullanici == null || !await _userManager.CheckPasswordAsync(kullanici, parola))
            return AuthenticateResult.Fail("Kullanıcı adı veya parola hatalı.");

        // Fabrika, kullanıcı iddialarının yanında rolleri de (ClaimTypes.Role) ekler
        var ilkeler = await _iddiaFabrikasi.CreateAsync(kullanici);
        return AuthenticateResult.Success(new AuthenticationTicket(ilkeler, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties? properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Basic realm=\"VeterinerKlinikRandevu\"";
        return Task.CompletedTask;
    }
}
