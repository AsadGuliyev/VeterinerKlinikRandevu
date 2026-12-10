using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinikRandevu.Models;

public class Musaitlik
{
    public int Id { get; set; }

    [Display(Name = "Veteriner")]
    public int VeterinerId { get; set; }
    public Veteriner? Veteriner { get; set; }

    [Display(Name = "Gün")]
    public DayOfWeek Gun { get; set; }

    [Required]
    [DataType(DataType.Time)]
    [Display(Name = "Başlangıç")]
    public TimeSpan BaslangicSaati { get; set; }

    [Required]
    [DataType(DataType.Time)]
    [Display(Name = "Bitiş")]
    public TimeSpan BitisSaati { get; set; }
}