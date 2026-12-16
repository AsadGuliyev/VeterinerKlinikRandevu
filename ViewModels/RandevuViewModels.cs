using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using VeterinerKlinikRandevu.Services;

namespace VeterinerKlinikRandevu.ViewModels;

public class RandevuOlusturViewModel
{
    [Display(Name = "Evcil Hayvan")]
    [Range(1, int.MaxValue, ErrorMessage = "Evcil hayvan seçiniz.")]
    public int EvcilHayvanId { get; set; }

    [Display(Name = "Hizmet")]
    [Range(1, int.MaxValue, ErrorMessage = "Hizmet seçiniz.")]
    public int HizmetId { get; set; }

    [Required(ErrorMessage = "Tarih seçiniz.")]
    [DataType(DataType.Date)]
    [Display(Name = "Tarih")]
    public DateTime? Tarih { get; set; }

    // Formda "hekimId|yyyy-MM-ddTHH:mm" biçiminde gelir (hekim + saat birlikte seçilir)
    [Display(Name = "Saat")]
    public string? SecilenSaat { get; set; }

    public SelectList? Hayvanlar { get; set; }
    public SelectList? Hizmetler { get; set; }
    public List<MusaitVeteriner> MusaitVeterinerler { get; set; } = new();
    public bool UygunlukArandi { get; set; }

    public (int? VeterinerId, DateTime Baslangic) SecileniCoz()
    {
        if (string.IsNullOrWhiteSpace(SecilenSaat)) return (null, default);

        var parcalar = SecilenSaat.Split('|');
        if (parcalar.Length != 2) return (null, default);
        if (!int.TryParse(parcalar[0], out var id)) return (null, default);
        if (!DateTime.TryParse(parcalar[1], System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var baslangic)) return (null, default);

        return (id, baslangic);
    }
}
