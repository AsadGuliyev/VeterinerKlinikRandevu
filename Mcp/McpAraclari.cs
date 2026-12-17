using System.ComponentModel;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;
using VeterinerKlinikRandevu.Services;

namespace VeterinerKlinikRandevu.Mcp;

/// <summary>
/// MCP sunucusu araçları. MVC ve REST API ile AYNI iş kuralı servisini (IRandevuServisi)
/// ve aynı DbContext'i kullanır; kimlik, gelen HTTP isteğindeki (çerez veya Basic) kullanıcıdır.
/// Böylece model (MCP istemcisi) üzerinden de olsa bir kullanıcı yalnızca kendi verisini görür.
/// </summary>
[McpServerToolType]
public static class McpAraclari
{
    [McpServerTool(Name = "uygun_saatler")]
    [Description("Belirli bir hizmet ve gün için müsait veterinerleri ve boş randevu saatlerini listeler. 'hizmet' parametresi hizmetin adı (kısmi ad yeterli) veya Id'sidir; 'tarih' yyyy-MM-dd biçiminde olmalıdır.")]
    public static async Task<string> UygunSaatlerAsync(
        IHttpContextAccessor httpContext,
        ApplicationDbContext db,
        IRandevuServisi randevuServisi,
        [Description("Hizmet adı veya Id'si, örn. 'aşı' ya da 3")] string hizmet,
        [Description("Tarih, yyyy-MM-dd biçiminde, örn. 2026-12-21")] string tarih)
    {
        var (hata, _) = AktifKullanici(httpContext);
        if (hata != null) return hata;

        if (!DateTime.TryParse(tarih, out var gun))
            return $"Tarih anlaşılamadı: '{tarih}'. Lütfen yyyy-MM-dd biçiminde yazın.";

        var (hizmetKaydi, hizmetHata) = await HizmetBulAsync(db, hizmet);
        if (hizmetKaydi == null) return hizmetHata!;

        var musaitler = await randevuServisi.MusaitVeterinerlerAsync(hizmetKaydi.Id, gun.Date);
        if (musaitler.Count == 0)
            return $"{gun:dd.MM.yyyy} tarihinde '{hizmetKaydi.Ad}' hizmeti için uygun hekim/saat bulunamadı.";

        var satirlar = musaitler.Select(m =>
            $"• {m.AdSoyad} ({m.KlinikAd}): {string.Join(", ", m.Saatler.Select(s => s.ToString("HH:mm")))}");

        return $"{gun:dd.MM.yyyy} — {hizmetKaydi.Ad} ({hizmetKaydi.SureDakika} dk, {hizmetKaydi.Ucret:0.##} ₺):"
             + Environment.NewLine + string.Join(Environment.NewLine, satirlar);
    }

    [McpServerTool(Name = "asi_takvimi")]
    [Description("Giriş yapmış kullanıcının evcil hayvanlarının aşı geçmişi ve takvimini döner: yapılan aşılar, sonraki doz tarihleri ve gecikmiş doz uyarıları. İsteğe bağlı 'hayvanAdi' ile tek hayvana daraltılabilir.")]
    public static async Task<string> AsiTakvimiAsync(
        IHttpContextAccessor httpContext,
        ApplicationDbContext db,
        [Description("İsteğe bağlı: yalnızca bu ada sahip/kısmi adı eşleşen hayvan, örn. 'Fındık'")] string? hayvanAdi = null)
    {
        var (hata, kullanici) = AktifKullanici(httpContext);
        if (hata != null) return hata;

        var adminMi = kullanici!.IsInRole(Roller.Admin);

        // Üye yalnızca kendi hayvanlarını görür (Admin tümünü)
        var sorgu = db.EvcilHayvanlar.AsNoTracking()
            .Include(p => p.AsiKayitlari)
            .Where(p => adminMi || p.SahipId == kullanici.FindFirstValue(ClaimTypes.NameIdentifier));

        if (!string.IsNullOrWhiteSpace(hayvanAdi))
        {
            var alt = hayvanAdi.Trim().ToLower();
            sorgu = sorgu.Where(p => p.Ad.ToLower().Contains(alt));
        }

        var hayvanlar = await sorgu.OrderBy(p => p.Ad).ToListAsync();
        if (hayvanlar.Count == 0)
            return hayvanAdi == null
                ? "Kayıtlı evcil hayvanınız yok."
                : $"'{hayvanAdi}' adında (veya adı eşleşen) bir hayvanınız bulunamadı.";

        var bugun = DateTime.Today;
        var parcalar = new List<string>();

        foreach (var hayvan in hayvanlar)
        {
            var asilar = hayvan.AsiKayitlari.OrderByDescending(a => a.YapilmaTarihi).ToList();
            if (asilar.Count == 0)
            {
                parcalar.Add($"{hayvan.Ad} ({hayvan.Tur}): henüz aşı kaydı yok.");
                continue;
            }

            var satirlar = asilar.Select(a =>
            {
                var temel = $"  • {a.AsiAdi} — yapıldı: {a.YapilmaTarihi:dd.MM.yyyy}";
                if (a.SonrakiDozTarihi == null) return temel + ", tekrar dozu tanımlanmamış";

                var gun = (a.SonrakiDozTarihi.Value.Date - bugun).Days;
                return gun < 0
                    ? temel + $", sonraki doz: {a.SonrakiDozTarihi:dd.MM.yyyy} → GECİKMİŞ ({-gun} gün)"
                    : temel + $", sonraki doz: {a.SonrakiDozTarihi:dd.MM.yyyy} ({gun} gün kaldı)";
            });

            parcalar.Add($"{hayvan.Ad} ({hayvan.Tur}{(string.IsNullOrEmpty(hayvan.Irk) ? "" : ", " + hayvan.Irk)}):"
                + Environment.NewLine + string.Join(Environment.NewLine, satirlar));
        }

        return string.Join(Environment.NewLine + Environment.NewLine, parcalar);
    }

    [McpServerTool(Name = "randevu_olustur")]
    [Description("Giriş yapmış kullanıcının hayvanı için randevu oluşturur. Hekim belirtilmezse o saatte uygun olan ilk hekim otomatik seçilir. Çakışma/müsaitlik kuralları uygulama ile birebir aynıdır; başarısızlıkta gerekçe metni döner.")]
    public static async Task<string> RandevuOlusturAsync(
        IHttpContextAccessor httpContext,
        ApplicationDbContext db,
        IRandevuServisi randevuServisi,
        [Description("Hayvanın adı, örn. 'Fındık'")] string hayvanAdi,
        [Description("Hizmet adı veya Id'si, örn. 'aşı' ya da 3")] string hizmet,
        [Description("Tarih, yyyy-MM-dd biçiminde")] string tarih,
        [Description("Başlangıç saati, HH:mm biçiminde, örn. 10:00")] string saat,
        [Description("İsteğe bağlı: veteriner Id'si; boş bırakılırsa uygun ilk hekim seçilir")] int? veterinerId = null)
    {
        var (hata, kullanici) = AktifKullanici(httpContext);
        if (hata != null) return hata;

        var sahipId = kullanici!.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var adminMi = kullanici.IsInRole(Roller.Admin);

        // 1) Hayvan: sahibiyle (Admin hariç), Id'siyle veya adıyla bulunur
        List<EvcilHayvan> hayvanlar;
        if (int.TryParse(hayvanAdi.Trim(), out var hayvanId))
        {
            var t = await db.EvcilHayvanlar.AsNoTracking()
                .Where(p => p.Id == hayvanId && (adminMi || p.SahipId == sahipId))
                .ToListAsync();
            hayvanlar = t;
        }
        else
        {
            var alt = hayvanAdi.Trim().ToLower();
            hayvanlar = await db.EvcilHayvanlar.AsNoTracking()
                .Where(p => (adminMi || p.SahipId == sahipId) && p.Ad.ToLower().Contains(alt))
                .OrderBy(p => p.Ad)
                .ToListAsync();
        }

        if (hayvanlar.Count == 0)
            return $"'{hayvanAdi}' adında (veya Id'sinde) bir hayvanınız bulunamadı. Önce 'asi_takvimi' aracıyla hayvanlarınızı listeleyebilirsiniz.";
        if (hayvanlar.Count > 1)
            return $"'{hayvanAdi}' birden fazla hayvanla eşleşiyor: {string.Join(", ", hayvanlar.Select(h => $"{h.Id} - {h.Ad} ({h.Tur})"))}. Adı daha net verin ya da hayvanın Id'sini yazın.";

        var hayvan = hayvanlar[0];

        // 2) Hizmet
        var (hizmetKaydi, hizmetHata) = await HizmetBulAsync(db, hizmet);
        if (hizmetKaydi == null) return hizmetHata!;

        // 3) Tarih + saat
        if (!DateTime.TryParse(tarih, out var gun) || !TimeSpan.TryParse(saat, out var saatDilimi))
            return "Tarih (yyyy-MM-dd) veya saat (HH:mm) biçimi anlaşılamadı.";
        var baslangic = gun.Date + saatDilimi;

        // 4) Hekim: belirtilmişse olduğu gibi kullanılır (servis yine de uygunken onaylar),
        //    yoksa o hizmeti verenler arasından bu saate uygun ilk hekim seçilir
        var (vet, secimHata) = veterinerId.HasValue
            ? (await db.Veterinerler.AsNoTracking().Include(v => v.Klinik).FirstOrDefaultAsync(v => v.Id == veterinerId.Value), (string?)null)
            : await UygunIlkHekimBulAsync(db, randevuServisi, hizmetKaydi.Id, baslangic);

        if (vet == null) return secimHata ?? "Bu saat için uygun hekim bulunamadı.";

        // Admin başkasının hayvanına randevu oluşturabilir; üye yalnızca kendi hayvanına
        var olusturanSahipId = adminMi ? hayvan.SahipId : sahipId;

        var sonuc = await randevuServisi.RandevuOlusturAsync(
            olusturanSahipId, hayvan.Id, hizmetKaydi.Id, vet.Id, baslangic);

        if (!sonuc.Basarili) return "Randevu oluşturulamadı: " + sonuc.Hata;

        return $"Randevu oluşturuldu — #{sonuc.Id} | {hayvan.Ad} ({hayvan.Tur}) | {hizmetKaydi.Ad} | "
             + $"{vet.AdSoyad} ({vet.Klinik?.Ad}) | {baslangic:dd.MM.yyyy HH:mm} | Durum: Bekliyor (onay bekleniyor).";
    }

    // ------------------------- Yardımcılar -------------------------

    // Araç çağrısı HTTP isteği içinde çalışır; giriş yapmış kullanıcı zorunludur
    private static (string? Hata, ClaimsPrincipal? Kullanici) AktifKullanici(IHttpContextAccessor accessor)
    {
        var kullanici = accessor.HttpContext?.User;
        if (kullanici?.Identity?.IsAuthenticated != true)
            return ("Hata: MCP uç noktasına kimlik doğrulaması olmadan bağlanıldı. "
                  + "Lütfen Inspector'da Authorization başlığıyla (Basic) giriş yapın.", null);

        return (null, kullanici);
    }

    // Ad (kısmi, büyük/küçük harf duyarsız) veya Id ile tek hizmet çözümü
    private static async Task<(Hizmet? Hizmet, string? Hata)> HizmetBulAsync(ApplicationDbContext db, string metin)
    {
        metin = metin.Trim();

        if (int.TryParse(metin, out var id))
        {
            var h = await db.Hizmetler.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return h == null ? (null, $"Id'si {id} olan bir hizmet yok.") : (h, null);
        }

        var alt = metin.ToLower();
        var bulunan = await db.Hizmetler.AsNoTracking()
            .Where(x => x.Ad.ToLower().Contains(alt))
            .OrderBy(x => x.Ad)
            .ToListAsync();

        return bulunan.Count switch
        {
            0 => (null, $"'{metin}' adında bir hizmet bulunamadı."),
            1 => (bulunan[0], null),
            _ => (null, $"'{metin}' birden fazla hizmetle eşleşiyor: "
                      + string.Join(", ", bulunan.Select(x => $"{x.Id} - {x.Ad} (klinik {x.KlinikId})"))
                      + ". Tam adı ya da Id'yi kullanın.")
        };
    }

    // O hizmeti veren hekimler arasından verilen başlangıç saatine uygun ilkini bulur
    private static async Task<(Veteriner? Vet, string? Hata)> UygunIlkHekimBulAsync(
        ApplicationDbContext db, IRandevuServisi servis, int hizmetId, DateTime baslangic)
    {
        var hekimler = await db.Veterinerler.AsNoTracking()
            .Include(v => v.Klinik)
            .Where(v => v.VeterinerHizmetler.Any(vh => vh.HizmetId == hizmetId))
            .OrderBy(v => v.Id)
            .ToListAsync();

        if (hekimler.Count == 0)
            return (null, "Bu hizmeti veren hiçbir hekim yok.");

        foreach (var hekim in hekimler)
        {
            var (uygun, _, _) = await servis.RandevuyaMusaitMiAsync(hekim.Id, hizmetId, baslangic);
            if (uygun) return (hekim, null);
        }

        // Alternatif öner: o günün boş saatleri
        var musaitler = await servis.MusaitVeterinerlerAsync(hizmetId, baslangic.Date);
        var oneri = string.Join("; ", musaitler
            .Where(m => m.Saatler.Count > 0)
            .Select(m => $"{m.AdSoyad}: {string.Join(", ", m.Saatler.Take(4).Select(s => s.ToString("HH:mm")))}"));

        return (null, $"{baslangic:dd.MM.yyyy HH:mm} için uygun hekim yok."
            + (oneri.Length > 0 ? " O günün boş saatlerinden bazıları → " + oneri : ""));
    }
}
