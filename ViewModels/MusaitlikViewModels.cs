using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.ViewModels;

public class MusaitlikEkleViewModel
{
    public int VeterinerId { get; set; }

    [Display(Name = "Gün")]
    public DayOfWeek Gun { get; set; } = DayOfWeek.Monday;

    [Required(ErrorMessage = "Başlangıç saati zorunludur.")]
    [DataType(DataType.Time)]
    [Display(Name = "Başlangıç")]
    public TimeSpan BaslangicSaati { get; set; } = new TimeSpan(9, 0, 0);

    [Required(ErrorMessage = "Bitiş saati zorunludur.")]
    [DataType(DataType.Time)]
    [Display(Name = "Bitiş")]
    public TimeSpan BitisSaati { get; set; } = new TimeSpan(12, 0, 0);
}

public class MusaitlikListViewModel
{
    public Veteriner Veteriner { get; set; } = null!;
    public List<Musaitlik> Liste { get; set; } = new();
    public MusaitlikEkleViewModel Yeni { get; set; } = new();
    public SelectList Gunler { get; set; } = null!;
}