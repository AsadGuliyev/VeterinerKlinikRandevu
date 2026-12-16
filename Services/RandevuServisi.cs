using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.Services;

/// <summary>İş kuralı sonucu; başarısızsa kullanıcıya gösterilecek gerekçeyle döner.</summary>
public record IslemSonucu(bool Basarili, string? Hata = null)
{
    public static IslemSonucu Basari() => new(true);
    public static IslemSonucu Hatali(string hata) => new(false, hata);
}

/// <summary>Bir hekimin seçilen gün için boş saatleri (MVC, REST API ve MCP aynı DTO'yu kullanır).</summary>
public record MusaitVeteriner(int VeterinerId, string AdSoyad, string KlinikAd, List<DateTime> Saatler);

public interface IRandevuServisi
{
    Task<List<MusaitVeteriner>> MusaitVeterinerlerAsync(int hizmetId, DateTime tarih);
    Task<(bool Uygun, string? Sebep)> RandevuyaMusaitMiAsync(int veterinerId, int hizmetId, DateTime baslangic);
    Task<IslemSonucu> RandevuOlusturAsync(string sahipId, int evcilHayvanId, int hizmetId, int veterinerId, DateTime baslangic);
    Task<IslemSonucu> OnaylaAsync(int randevuId, string kullaniciId, bool adminMi);
    Task<IslemSonucu> ReddetAsync(int randevuId, string kullaniciId, bool adminMi);
    Task<IslemSonucu> TamamlaAsync(int randevuId, string kullaniciId, bool adminMi, string? muayeneNotu);
    Task<IslemSonucu> NotGuncelleAsync(int randevuId, string kullaniciId, bool adminMi, string? muayeneNotu);
    Task<IslemSonucu> IptalAsync(int randevuId, string kullaniciId, bool adminMi);
}

/// <summary>
/// Randevu iş kuralları TEK yerde burada yaşar: müsaitlik + çakışma hesabı,
/// oluşturma, onay/red, tamamlama/muayene notu ve iptal.
/// MVC, REST API ve MCP sunucusu bu servisi ortak kullanır.
/// </summary>
public class RandevuServisi : IRandevuServisi
{
    // Boş saatler bu adımla üretilir
    private const int SlotAdimiDk = 30;

    // Bu durumdaki randevular hekimin takvimini bloke eder
    private static readonly RandevuDurumu[] BlokeEdenDurumlar =
        { RandevuDurumu.Bekliyor, RandevuDurumu.Onaylandi };

    private readonly ApplicationDbContext _db;

    public RandevuServisi(ApplicationDbContext db)
    {
        _db = db;
    }

    // ------------------------- Müsaitlik / çakışma -------------------------

    public async Task<List<MusaitVeteriner>> MusaitVeterinerlerAsync(int hizmetId, DateTime tarih)
    {
        var hizmet = await _db.Hizmetler.AsNoTracking().FirstOrDefaultAsync(h => h.Id == hizmetId);
        if (hizmet == null) return new List<MusaitVeteriner>();

        var gun = tarih.Date;
        var gunSonu = gun.AddDays(1);
        var gununAdi = gun.DayOfWeek;

        // Seçilen hizmeti verebilen hekimler + o güne ait müsaitlikleri
        var hekimler = await _db.Veterinerler.AsNoTracking()
            .Include(v => v.Klinik)
            .Include(v => v.Musaitlikler.Where(m => m.Gun == gununAdi))
            .Where(v => v.VeterinerHizmetler.Any(vh => vh.HizmetId == hizmetId))
            .ToListAsync();

        // Gün boyu takvimi bloke eden randevular (tek sorguda çekilir, bellekte süzülür)
        var blokeRandevular = await _db.Randevular.AsNoTracking()
            .Where(r => BlokeEdenDurumlar.Contains(r.Durum)
                        && r.BaslangicZamani >= gun && r.BaslangicZamani < gunSonu)
            .ToListAsync();

        var sonuc = new List<MusaitVeteriner>();
        foreach (var vet in hekimler)
        {
            var vetRandevulari = blokeRandevular.Where(r => r.VeterinerId == vet.Id).ToList();
            var saatler = new List<DateTime>();

            var adim = TimeSpan.FromMinutes(SlotAdimiDk);
            var hizmetSuresi = TimeSpan.FromMinutes(hizmet.SureDakika);
            foreach (var m in vet.Musaitlikler.OrderBy(m => m.BaslangicSaati))
            {
                // Hizmet süresi aralığa sığmalı; klinik saatleri müsaitlik girilirken garantilenmiş olur
                var t = m.BaslangicSaati;
                while (t.Add(hizmetSuresi) <= m.BitisSaati)
                {
                    var slot = gun + t;
                    if (slot > DateTime.Now
                        && !vetRandevulari.Any(r => CakisiyorMu(slot, hizmet.SureDakika, r.BaslangicZamani, r.SureDakika)))
                    {
                        saatler.Add(slot);
                    }
                    t = t.Add(adim);
                }
            }

            if (saatler.Count > 0)
            {
                sonuc.Add(new MusaitVeteriner(vet.Id, vet.AdSoyad, vet.Klinik?.Ad ?? "", saatler));
            }
        }

        return sonuc;
    }

    public async Task<(bool Uygun, string? Sebep)> RandevuyaMusaitMiAsync(int veterinerId, int hizmetId, DateTime baslangic)
    {
        var hizmet = await _db.Hizmetler.AsNoTracking().FirstOrDefaultAsync(h => h.Id == hizmetId);
        if (hizmet == null) return (false, "Hizmet bulunamadı.");

        if (baslangic <= DateTime.Now)
            return (false, "Geçmiş bir saat için randevu oluşturulamaz.");

        int sure = hizmet.SureDakika;
        var bitis = baslangic.AddMinutes(sure);

        // 1) Hekimin o gündeki müsaitlik aralığı (klinik çalışma saatleri girerken denetlenmiştir)
        var gununAdi = baslangic.DayOfWeek;
        var basSaati = baslangic.TimeOfDay;
        var bitSaati = bitis.TimeOfDay;
        var musaitlikler = await _db.Musaitlikler.AsNoTracking()
            .Where(m => m.VeterinerId == veterinerId && m.Gun == gununAdi)
            .ToListAsync();
        if (!musaitlikler.Any(m => basSaati >= m.BaslangicSaati && bitSaati <= m.BitisSaati))
        {
            return (false, $"{baslangic:dd.MM.yyyy} günü için hekimin müsaitlik saatleri bu randevuyu (hizmet süresi dahil) kapsamıyor.");
        }

        // 2) Mevcut randevularla çakışma (hizmet süresi hesabın içindedir)
        var celisan = await _db.Randevular.AnyAsync(r => r.VeterinerId == veterinerId
            && BlokeEdenDurumlar.Contains(r.Durum)
            && r.BaslangicZamani < bitis && r.BaslangicZamani.AddMinutes(r.SureDakika) > baslangic);
        if (celisan)
        {
            return (false, $"Bu saatte hekimin başka bir randevusu var (hizmet süresi {sure} dk olduğu için çakışma oluşuyor). Lütfen başka bir saat seçin.");
        }

        return (true, null);
    }

    // ------------------------- Oluşturma -------------------------

    public async Task<IslemSonucu> RandevuOlusturAsync(string sahipId, int evcilHayvanId, int hizmetId, int veterinerId, DateTime baslangic)
    {
        var hayvan = await _db.EvcilHayvanlar.FirstOrDefaultAsync(p => p.Id == evcilHayvanId && p.SahipId == sahipId);
        if (hayvan == null) return IslemSonucu.Hatali("Evcil hayvan bulunamadı veya size ait değil.");

        var hizmet = await _db.Hizmetler.AsNoTracking().FirstOrDefaultAsync(h => h.Id == hizmetId);
        if (hizmet == null) return IslemSonucu.Hatali("Hizmet bulunamadı.");

        var veteriner = await _db.Veterinerler.AsNoTracking()
            .Include(v => v.VeterinerHizmetler)
            .FirstOrDefaultAsync(v => v.Id == veterinerId);
        if (veteriner == null) return IslemSonucu.Hatali("Veteriner bulunamadı.");

        if (!veteriner.VeterinerHizmetler.Any(vh => vh.HizmetId == hizmetId))
            return IslemSonucu.Hatali($"{veteriner.AdSoyad} bu hizmeti vermiyor.");

        var (uygun, sebep) = await RandevuyaMusaitMiAsync(veterinerId, hizmetId, baslangic);
        if (!uygun) return IslemSonucu.Hatali(sebep!);

        // Aynı hayvanın bu saatlerde başka randevusu olmasın
        var bitis = baslangic.AddMinutes(hizmet.SureDakika);
        var hayvanCelismesi = await _db.Randevular.AnyAsync(r => r.EvcilHayvanId == evcilHayvanId
            && BlokeEdenDurumlar.Contains(r.Durum)
            && r.BaslangicZamani < bitis && r.BaslangicZamani.AddMinutes(r.SureDakika) > baslangic);
        if (hayvanCelismesi)
            return IslemSonucu.Hatali($"{hayvan.Ad} adlı hayvanın bu saatlerde başka bir randevusu zaten var.");

        var randevu = new Randevu
        {
            EvcilHayvanId = evcilHayvanId,
            HizmetId = hizmetId,
            VeterinerId = veterinerId,
            BaslangicZamani = baslangic,
            // Hizmet bilgileri randevu anında kopyalanır (sonradan fiyat/süre değişse de korunur)
            SureDakika = hizmet.SureDakika,
            Ucret = hizmet.Ucret,
            Durum = RandevuDurumu.Bekliyor
        };

        _db.Randevular.Add(randevu);
        await _db.SaveChangesAsync();
        return IslemSonucu.Basari();
    }

    // ------------------------- Onay / Red / Tamamlama / İptal -------------------------

    public async Task<IslemSonucu> OnaylaAsync(int randevuId, string kullaniciId, bool adminMi)
    {
        var (randevu, yetkiHatasi) = await YetkiliHekimRandevusuAsync(randevuId, kullaniciId, adminMi);
        if (yetkiHatasi != null) return yetkiHatasi;

        if (randevu!.Durum != RandevuDurumu.Bekliyor)
            return IslemSonucu.Hatali("Yalnızca \"Bekliyor\" durumundaki randevular onaylanabilir.");

        randevu.Durum = RandevuDurumu.Onaylandi;
        await _db.SaveChangesAsync();
        return IslemSonucu.Basari();
    }

    public async Task<IslemSonucu> ReddetAsync(int randevuId, string kullaniciId, bool adminMi)
    {
        var (randevu, yetkiHatasi) = await YetkiliHekimRandevusuAsync(randevuId, kullaniciId, adminMi);
        if (yetkiHatasi != null) return yetkiHatasi;

        if (randevu!.Durum != RandevuDurumu.Bekliyor)
            return IslemSonucu.Hatali("Yalnızca \"Bekliyor\" durumundaki randevular reddedilebilir.");

        randevu.Durum = RandevuDurumu.Reddedildi;
        await _db.SaveChangesAsync();
        return IslemSonucu.Basari();
    }

    public async Task<IslemSonucu> TamamlaAsync(int randevuId, string kullaniciId, bool adminMi, string? muayeneNotu)
    {
        var (randevu, yetkiHatasi) = await YetkiliHekimRandevusuAsync(randevuId, kullaniciId, adminMi);
        if (yetkiHatasi != null) return yetkiHatasi;

        if (randevu!.Durum != RandevuDurumu.Onaylandi)
            return IslemSonucu.Hatali("Yalnızca onaylanmış randevular tamamlanmış olarak işaretlenebilir.");

        var notHatasi = MuayeneNotuKontrol(muayeneNotu);
        if (notHatasi != null) return notHatasi;

        randevu.Durum = RandevuDurumu.Tamamlandi;
        randevu.MuayeneNotu = muayeneNotu!.Trim();
        await _db.SaveChangesAsync();
        return IslemSonucu.Basari();
    }

    public async Task<IslemSonucu> NotGuncelleAsync(int randevuId, string kullaniciId, bool adminMi, string? muayeneNotu)
    {
        var (randevu, yetkiHatasi) = await YetkiliHekimRandevusuAsync(randevuId, kullaniciId, adminMi);
        if (yetkiHatasi != null) return yetkiHatasi;

        if (randevu!.Durum != RandevuDurumu.Tamamlandi)
            return IslemSonucu.Hatali("Muayene notu yalnızca tamamlanmış randevulara yazılabilir.");

        var notHatasi = MuayeneNotuKontrol(muayeneNotu);
        if (notHatasi != null) return notHatasi;

        randevu.MuayeneNotu = muayeneNotu!.Trim();
        await _db.SaveChangesAsync();
        return IslemSonucu.Basari();
    }

    public async Task<IslemSonucu> IptalAsync(int randevuId, string kullaniciId, bool adminMi)
    {
        var randevu = await _db.Randevular
            .Include(r => r.EvcilHayvan)
            .FirstOrDefaultAsync(r => r.Id == randevuId);
        if (randevu == null) return IslemSonucu.Hatali("Randevu bulunamadı.");

        // Hayvanın sahibi ya da Admin iptal edebilir
        if (!adminMi && randevu.EvcilHayvan!.SahipId != kullaniciId)
            return IslemSonucu.Hatali("Bu randevuyu iptal etme yetkiniz yok.");

        if (randevu.Durum != RandevuDurumu.Bekliyor && randevu.Durum != RandevuDurumu.Onaylandi)
            return IslemSonucu.Hatali("Bu durumdaki bir randevu iptal edilemez.");

        randevu.Durum = RandevuDurumu.IptalEdildi;
        await _db.SaveChangesAsync();
        return IslemSonucu.Basari();
    }

    // ------------------------- Yardımcılar -------------------------

    // Onay/red/tamamlama yalnızca ilgili hekim (veya Admin) tarafından yapılabilir
    private async Task<(Randevu? Randevu, IslemSonucu? YetkiHatasi)> YetkiliHekimRandevusuAsync(int randevuId, string kullaniciId, bool adminMi)
    {
        var randevu = await _db.Randevular
            .Include(r => r.Veteriner)
            .FirstOrDefaultAsync(r => r.Id == randevuId);
        if (randevu == null) return (null, IslemSonucu.Hatali("Randevu bulunamadı."));

        if (!adminMi && randevu.Veteriner?.UserId != kullaniciId)
            return (null, IslemSonucu.Hatali("Bu randevu üzerinde işlem yapma yetkiniz yok."));

        return (randevu, null);
    }

    private static IslemSonucu? MuayeneNotuKontrol(string? not)
    {
        if (string.IsNullOrWhiteSpace(not))
            return IslemSonucu.Hatali("Muayene notu boş olamaz.");
        if (not.Trim().Length > 1000)
            return IslemSonucu.Hatali("Muayene notu en fazla 1000 karakter olabilir.");
        return null;
    }

    private static bool CakisiyorMu(DateTime bas, int sure, DateTime digeri, int digeriSure) =>
        bas < digeri.AddMinutes(digeriSure) && bas.AddMinutes(sure) > digeri;
}
