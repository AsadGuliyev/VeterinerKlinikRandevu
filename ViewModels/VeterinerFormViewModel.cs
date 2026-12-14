using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinikRandevu.ViewModels;

public class VeterinerFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100)]
    [Display(Name = "Ad Soyad")]
    public string AdSoyad { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Biyografi")]
    public string? Biyografi { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Klinik seçiniz.")]
    [Display(Name = "Klinik")]
    public int KlinikId { get; set; }

    public List<int> UzmanlikIdleri { get; set; } = new();
    public List<int> HizmetIdleri { get; set; } = new();

    // Sadece yeni kayıtta kullanılır (Veteriner rolündeki giriş hesabı)
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    [Display(Name = "Giriş E-postası")]
    public string? Email { get; set; }

    [DataType(DataType.Password)]
    [Display(Name = "Şifre")]
    public string? Sifre { get; set; }
}