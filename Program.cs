using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinikRandevu.Auth;
using VeterinerKlinikRandevu.Data;
using VeterinerKlinikRandevu.Mcp;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);
// Türkçe tarih biçimi, ondalık ayracı nokta (tarayıcı ve sunucu aynı biçimi kullansın)
var kultur = (CultureInfo)new CultureInfo("tr-TR").Clone();
kultur.NumberFormat.NumberDecimalSeparator = ".";
kultur.NumberFormat.NumberGroupSeparator = ",";
kultur.NumberFormat.CurrencyDecimalSeparator = ".";
kultur.NumberFormat.CurrencyGroupSeparator = ",";
CultureInfo.DefaultThreadCurrentCulture = kultur;
CultureInfo.DefaultThreadCurrentUICulture = kultur;

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;

    // Ödevdeki admin şifresi "sau" olduğu için kurallar gevşetildi
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 3;
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();

// İş kuralları tek yerde: MVC, REST API ve MCP bu servisi ortak kullanır
builder.Services.AddScoped<VeterinerKlinikRandevu.Services.IRandevuServisi, VeterinerKlinikRandevu.Services.RandevuServisi>();

// REST API ve MCP, tarayıcı çerezinin yanında HTTP Basic de kabul eder (curl / MCP Inspector)
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, TemelKimlikHandler>(TemelKimlikHandler.Ad, null);

// /api ve /mcp yollarında Identity bizi login sayfasına YÖNLENDİRMESİN; JSON 401/403 dönsün
builder.Services.ConfigureApplicationCookie(seçenek =>
{
    seçenek.Events.OnRedirectToLogin = baglam =>
    {
        if (ApiYoluMu(baglam.Request.Path)) baglam.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else baglam.Response.Redirect(baglam.RedirectUri);
        return Task.CompletedTask;
    };
    seçenek.Events.OnRedirectToAccessDenied = baglam =>
    {
        if (ApiYoluMu(baglam.Request.Path)) baglam.Response.StatusCode = StatusCodes.Status403Forbidden;
        else baglam.Response.Redirect(baglam.RedirectUri);
        return Task.CompletedTask;
    };
});

static bool ApiYoluMu(Microsoft.AspNetCore.Http.PathString yol) =>
    yol.StartsWithSegments("/api") || yol.StartsWithSegments("/mcp");

// MCP sunucusu (Streamable HTTP): 3 araç, aynı DI kapsamı ve aynı iş kuralları
builder.Services.AddHttpContextAccessor();
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly(); // McpAracları sınıfındaki [McpServerTool] işaretli 3 araç

var app = builder.Build();
await SeedData.InitializeAsync(app.Services);
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

// MCP uç noktası: /mcp — çerez veya HTTP Basic ile doğrulanmış kullanıcı şart
app.MapMcp("/mcp")
   .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = KimlikDogrulama.Semalar });

app.Run();
