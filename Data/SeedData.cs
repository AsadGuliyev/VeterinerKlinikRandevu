using VeterinerKlinikRandevu.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace VeterinerKlinikRandevu.Data;

public static class Roller
{
    public const string Admin = "Admin";
    public const string Veteriner = "Veteriner";
    public const string Uye = "Uye";
}

public static class SeedData
{
    private const string AdminEmail = "b231200557@sakarya.edu.tr";
    private const string AdminSifre = "sau";

    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;

        // Veritabanı yoksa oluşturur, eksik migration varsa uygular
        var db = sp.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();

        // Roller
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var rol in new[] { Roller.Admin, Roller.Veteriner, Roller.Uye })
        {
            if (!await roleManager.RoleExistsAsync(rol))
            {
                await roleManager.CreateAsync(new IdentityRole(rol));
            }
        }

        // Admin kullanıcısı
        var userManager = sp.GetRequiredService<UserManager<IdentityUser>>();
        var admin = await userManager.FindByEmailAsync(AdminEmail);
        if (admin == null)
        {
            admin = new IdentityUser
            {
                UserName = AdminEmail,
                Email = AdminEmail,
                EmailConfirmed = true
            };

            var sonuc = await userManager.CreateAsync(admin, AdminSifre);
            if (!sonuc.Succeeded)
            {
                var hata = string.Join("; ", sonuc.Errors.Select(e => e.Description));
                throw new InvalidOperationException("Admin oluşturulamadı: " + hata);
            }
        }

        if (!await userManager.IsInRoleAsync(admin, Roller.Admin))
        {
            await userManager.AddToRoleAsync(admin, Roller.Admin);
        }
        // Uzmanlık alanları (ilk çalıştırmada)
        if (!await db.UzmanlikAlanlari.AnyAsync())
        {
            db.UzmanlikAlanlari.AddRange(
                new UzmanlikAlani { Ad = "Küçük Hayvan" },
                new UzmanlikAlani { Ad = "Egzotik Hayvan" },
                new UzmanlikAlani { Ad = "Cerrahi" },
                new UzmanlikAlani { Ad = "Dermatoloji" });
            await db.SaveChangesAsync();
        }

        // Rolü olmayan mevcut kullanıcılar Üye olsun
        foreach (var kullanici in await userManager.Users.ToListAsync())
        {
            if ((await userManager.GetRolesAsync(kullanici)).Count == 0)
            {
                await userManager.AddToRoleAsync(kullanici, Roller.Uye);
            }
        }
    }
}