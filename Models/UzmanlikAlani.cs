using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinikRandevu.Models;

public class UzmanlikAlani
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Uzmanlık alanı adı zorunludur.")]
    [StringLength(80)]
    [Display(Name = "Uzmanlık Alanı")]
    public string Ad { get; set; } = string.Empty;

    public ICollection<Veteriner> Veterinerler { get; set; } = new List<Veteriner>();
}