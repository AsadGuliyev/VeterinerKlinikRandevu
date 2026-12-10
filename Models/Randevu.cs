using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace VeterinerKlinikRandevu.Models;

public class Randevu
{
    public int Id { get; set; }

    [Display(Name = "Evcil Hayvan")]
    public int EvcilHayvanId { get; set; }
    public EvcilHayvan? EvcilHayvan { get; set; }

    [Display(Name = "Hizmet")]
    public int HizmetId { get; set; }
    public Hizmet? Hizmet { get; set; }

    [Display(Name = "Veteriner")]
    public int VeterinerId { get; set; }
    public Veteriner? Veteriner { get; set; }

    [Required(ErrorMessage = "Randevu tarih ve saati zorunludur.")]
    [DataType(DataType.DateTime)]
    [Display(Name = "Başlangıç")]
    public DateTime BaslangicZamani { get; set; }

    // Randevu anındaki hizmet bilgisi (sonradan fiyat değişse de korunur)
    [Display(Name = "Süre (dk)")]
    public int SureDakika { get; set; }

    [DataType(DataType.Currency)]
    [Display(Name = "Ücret (₺)")]
    public decimal Ucret { get; set; }

    [Display(Name = "Durum")]
    public RandevuDurumu Durum { get; set; } = RandevuDurumu.Bekliyor;

    [StringLength(1000)]
    [Display(Name = "Muayene Notu")]
    public string? MuayeneNotu { get; set; }

    [Display(Name = "Oluşturulma")]
    public DateTime OlusturmaTarihi { get; set; } = DateTime.Now;

    [NotMapped]
    public DateTime BitisZamani => BaslangicZamani.AddMinutes(SureDakika);
}