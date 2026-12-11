using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Models;

namespace VeterinerKlinikRandevu.Data;

public class ApplicationDbContext : IdentityDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Klinik> Klinikler => Set<Klinik>();
    public DbSet<Hizmet> Hizmetler => Set<Hizmet>();
    public DbSet<UzmanlikAlani> UzmanlikAlanlari => Set<UzmanlikAlani>();
    public DbSet<Veteriner> Veterinerler => Set<Veteriner>();
    public DbSet<VeterinerHizmet> VeterinerHizmetler => Set<VeterinerHizmet>();
    public DbSet<Musaitlik> Musaitlikler => Set<Musaitlik>();
    public DbSet<EvcilHayvan> EvcilHayvanlar => Set<EvcilHayvan>();
    public DbSet<AsiKaydi> AsiKayitlari => Set<AsiKaydi>();
    public DbSet<Randevu> Randevular => Set<Randevu>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Klinik -> Hizmet (1-N)
        builder.Entity<Hizmet>(e =>
        {
            e.Property(x => x.Ucret).HasPrecision(10, 2);
            e.HasOne(x => x.Klinik)
             .WithMany(k => k.Hizmetler)
             .HasForeignKey(x => x.KlinikId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // Klinik -> Veteriner (1-N), Veteriner <-> UzmanlikAlani (N-N)
        builder.Entity<Veteriner>(e =>
        {
            e.HasOne(x => x.Klinik)
             .WithMany(k => k.Veterinerler)
             .HasForeignKey(x => x.KlinikId)
             .OnDelete(DeleteBehavior.Restrict);

            // Giriş hesabı silinirse veteriner kaydı kalır, UserId boşalır
            e.HasOne(x => x.User)
             .WithMany()
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.SetNull);

            e.HasMany(x => x.Uzmanliklar)
             .WithMany(u => u.Veterinerler)
             .UsingEntity(j => j.ToTable("VeterinerUzmanliklar"));
        });

        // Veteriner <-> Hizmet (N-N, ara tablo)
        builder.Entity<VeterinerHizmet>(e =>
        {
            e.HasKey(x => new { x.VeterinerId, x.HizmetId });

            e.HasOne(x => x.Veteriner)
             .WithMany(v => v.VeterinerHizmetler)
             .HasForeignKey(x => x.VeterinerId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.Hizmet)
             .WithMany(h => h.VeterinerHizmetler)
             .HasForeignKey(x => x.HizmetId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // Veteriner -> Musaitlik (1-N)
        builder.Entity<Musaitlik>(e =>
        {
            e.HasOne(x => x.Veteriner)
             .WithMany(v => v.Musaitlikler)
             .HasForeignKey(x => x.VeterinerId)
             .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => new { x.VeterinerId, x.Gun });
        });

        // Üye (IdentityUser) -> EvcilHayvan (1-N)
        builder.Entity<EvcilHayvan>(e =>
        {
            e.HasOne(x => x.Sahip)
             .WithMany()
             .HasForeignKey(x => x.SahipId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // EvcilHayvan -> AsiKaydi (1-N)
        builder.Entity<AsiKaydi>(e =>
        {
            e.HasOne(x => x.EvcilHayvan)
             .WithMany(p => p.AsiKayitlari)
             .HasForeignKey(x => x.EvcilHayvanId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // Randevu: EvcilHayvan, Hizmet ve Veteriner'e bağlı
        builder.Entity<Randevu>(e =>
        {
            e.Property(x => x.Ucret).HasPrecision(10, 2);

            e.HasOne(x => x.EvcilHayvan)
             .WithMany(p => p.Randevular)
             .HasForeignKey(x => x.EvcilHayvanId)
             .OnDelete(DeleteBehavior.Cascade);

            // Randevusu olan hizmet/veteriner silinemesin
            e.HasOne(x => x.Hizmet)
             .WithMany(h => h.Randevular)
             .HasForeignKey(x => x.HizmetId)
             .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Veteriner)
             .WithMany(v => v.Randevular)
             .HasForeignKey(x => x.VeterinerId)
             .OnDelete(DeleteBehavior.Restrict);

            // Çakışma sorgularını hızlandırır
            e.HasIndex(x => new { x.VeterinerId, x.BaslangicZamani });
        });
    }
}