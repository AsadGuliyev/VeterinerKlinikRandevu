using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace VeterinerKlinikRandevu.Models;

public class Veteriner
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100)]
    [Display(Name = "Ad Soyad")]
    public string AdSoyad { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Biyografi")]
    public string? Biyografi { get; set; }

    [Display(Name = "Klinik")]
    public int KlinikId { get; set; }
    public Klinik? Klinik { get; set; }

    // Veteriner rolündeki giriş hesabı
    public string? UserId { get; set; }
    public IdentityUser? User { get; set; }

    public ICollection<UzmanlikAlani> Uzmanliklar { get; set; } = new List<UzmanlikAlani>();
    public ICollection<VeterinerHizmet> VeterinerHizmetler { get; set; } = new List<VeterinerHizmet>();
    public ICollection<Musaitlik> Musaitlikler { get; set; } = new List<Musaitlik>();
    public ICollection<Randevu> Randevular { get; set; } = new List<Randevu>();
}