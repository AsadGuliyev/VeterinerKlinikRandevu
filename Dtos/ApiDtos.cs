using System.ComponentModel.DataAnnotations;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.Dtos;

// ============================ İstek (girdi) DTO'ları ============================

/// <summary>POST /api/randevular istek gövdesi.</summary>
public class RandevuOlusturRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "evcilHayvanId zorunludur.")]
    public int EvcilHayvanId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "hizmetId zorunludur.")]
    public int HizmetId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "veterinerId zorunludur.")]
    public int VeterinerId { get; set; }

    // ISO 8601 beklenir: 2026-12-21T10:00:00
    [Required(ErrorMessage = "baslangicZamani zorunludur (örn. 2026-12-21T10:00:00).")]
    public DateTime BaslangicZamani { get; set; }
}

/// <summary>POST /api/randevular/{id}/tamamla istek gövdesi.</summary>
public class TamamlamaRequest
{
    [Required(ErrorMessage = "muayeneNotu zorunludur.")]
    [StringLength(1000, ErrorMessage = "Muayene notu en fazla 1000 karakter olabilir.")]
    public string MuayeneNotu { get; set; } = string.Empty;
}

// ============================ Yanıt (çıktı) DTO'ları ============================
// Entity'ler olduğu gibi dışarı açılmaz; alan adları ve biçimi API sözleşmesidir.

public class RandevuDto
{
    public int Id { get; set; }
    public int EvcilHayvanId { get; set; }
    public int HizmetId { get; set; }
    public int VeterinerId { get; set; }
    public string EvcilHayvanAd { get; set; } = string.Empty;
    public string HayvanTur { get; set; } = string.Empty;
    public string HizmetAd { get; set; } = string.Empty;
    public string VeterinerAd { get; set; } = string.Empty;
    public string KlinikAd { get; set; } = string.Empty;
    public DateTime BaslangicZamani { get; set; }
    public DateTime BitisZamani { get; set; }
    public int SureDakika { get; set; }
    public decimal Ucret { get; set; }
    public string Durum { get; set; } = string.Empty;
    public string? MuayeneNotu { get; set; }

    public static RandevuDto From(Randevu r) => new()
    {
        Id = r.Id,
        EvcilHayvanId = r.EvcilHayvanId,
        HizmetId = r.HizmetId,
        VeterinerId = r.VeterinerId,
        EvcilHayvanAd = r.EvcilHayvan?.Ad ?? string.Empty,
        HayvanTur = r.EvcilHayvan?.Tur ?? string.Empty,
        HizmetAd = r.Hizmet?.Ad ?? string.Empty,
        VeterinerAd = r.Veteriner?.AdSoyad ?? string.Empty,
        KlinikAd = r.Veteriner?.Klinik?.Ad ?? string.Empty,
        BaslangicZamani = r.BaslangicZamani,
        BitisZamani = r.BitisZamani,
        SureDakika = r.SureDakika,
        Ucret = r.Ucret,
        Durum = r.Durum.ToString(),
        MuayeneNotu = r.MuayeneNotu
    };
}

public class HizmetDto
{
    public int Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public int SureDakika { get; set; }
    public decimal Ucret { get; set; }
    public string KlinikAd { get; set; } = string.Empty;
}

public class HayvanDto
{
    public int Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public string Tur { get; set; } = string.Empty;
    public string? Irk { get; set; }
    public DateTime DogumTarihi { get; set; }
    public double Kilo { get; set; }
}

public class AsiKaydiDto
{
    public string AsiAdi { get; set; } = string.Empty;
    public DateTime YapilmaTarihi { get; set; }
    public DateTime? SonrakiDozTarihi { get; set; }
    /// <summary>Sonraki doz tarihi geçmişse true (aşı takvimi gecikmiş).</summary>
    public bool DozGecmisMi { get; set; }
}

/// <summary>GET /api/rapor/asi-gecmisi/{hayvanId} yanıtı.</summary>
public class HayvanAsiGecmisiDto
{
    public int EvcilHayvanId { get; set; }
    public string Ad { get; set; } = string.Empty;
    public string Tur { get; set; } = string.Empty;
    /// <summary>En yakın bekleyen doz tarihi (yoksa null).</summary>
    public DateTime? YaklasanDozTarihi { get; set; }
    public List<AsiKaydiDto> Asilar { get; set; } = new();
}

/// <summary>LINQ GroupBy ile üretilen ciro raporunda tek satır.</summary>
public class CiroSatirDto
{
    public string Ad { get; set; } = string.Empty;
    public int RandevuAdedi { get; set; }
    public decimal ToplamTutar { get; set; }
}

public class VeterinerCiroSatirDto
{
    public string VeterinerAd { get; set; } = string.Empty;
    public string KlinikAd { get; set; } = string.Empty;
    public int RandevuAdedi { get; set; }
    public decimal ToplamTutar { get; set; }
}

/// <summary>GET /api/rapor/ciro yanıtı (yalnızca Tamamlandi randevular sayılır).</summary>
public class CiroRaporuDto
{
    public DateTime Baslangic { get; set; }
    public DateTime Bitis { get; set; }
    public int? KlinikId { get; set; }
    public int TamamlananRandevu { get; set; }
    public decimal ToplamCiro { get; set; }
    public List<CiroSatirDto> HizmetBazinda { get; set; } = new();
    public List<VeterinerCiroSatirDto> VeterinerBazinda { get; set; } = new();
}
