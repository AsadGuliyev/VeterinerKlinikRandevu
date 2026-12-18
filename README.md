# VeterinerKlinikRandevu

Bu projede, ASP.NET Core MVC kullanarak bir Veteriner Kliniği Randevu ve Hasta Takip Sistemi geliştirilmesi
hedeflenmektedir. Sistem; veteriner kliniklerinin sunduğu hizmetleri, veteriner hekimlerin uzmanlık
alanlarını, evcil hayvanların muayene ve aşı geçmişini ve hayvan sahiplerinin randevularını yönetebilecek
nitelikte olacaktır. Uygulama ayrıca, kendi işlevlerini bir yapay zekâ asistanının çağırabileceği araçlar olarak
sunan bir MCP (Model Context Protocol) sunucusu içerecektir. Böylece hayvan sahibi bir yapay zekâ
asistanına “Pamuk’un bir sonraki aşısı ne zaman?” diye sorduğunda asistan cevabı doğrudan bu
uygulamadan alabilecektir.

**Öğrenci:** Asad Guliyev — **Öğrenci No:** B231200557 — **Ders:** Web Programlama, A Grubu (Sakarya Üniversitesi, 2026-2027 Güz)

**GitHub:** https://github.com/AsadGuliyev/VeterinerKlinikRandevu

---

## 1. Teknoloji ve Mimari

| Katman | Teknoloji |
|---|---|
| Web arayüzü | ASP.NET Core MVC (net10.0) + Razor Views + Bootstrap 5 & Bootstrap Icons (özel zümrüt tema, `wwwroot/css/site.css`) |
| Kimlik & Roller | ASP.NET Core Identity — `Admin`, `Veteriner`, `Üye`; Türkçe yerelleştirilmiş giriş sayfası |
| Veri erişimi | EF Core + SQLite (`app.db`), Code First migration |
| REST API | ASP.NET Core Web API controller'ları (`/api/...`) |
| MCP sunucusu | `ModelContextProtocol.AspNetCore` 2.4.1 — Streamable HTTP (`/mcp`) |

**Tek iş kuralı kaynağı:** Tüm kurallar (müsaitlik, 30 dk slot adımı, hizmet süresi dahil çakışma kontrolü,
onay/red/tamamlama/iptal durum makinesi, muayene notu kuralları) `Services/RandevuServisi.cs` içindeki
`IRandevuServisi`nde yaşar. **MVC, REST API ve MCP üçü de aynı servisi kullanır** — kural tekrarı yoktur.

**Kimlik doğrulama:** Tarayıcı tarafında Identity çerezi; REST API ve MCP ayrıca **HTTP Basic** de kabul
eder (`Auth/TemelKimlikHandler.cs`). `/api` ve `/mcp` yollarında Identity bizi login sayfasına yönlendirmez,
JSON **401/403** döner.

## 2. Veritabanı — ER Diyagramı

Modelin merkezinde ASP.NET Core Identity'in `AspNetUsers` tablosu yer alır: bir kullanıcı **birden çok
EvcilHayvan**'a sahip olabilir (1:N, `SahipId`), veteriner hekimler ise kendi kullanıcı hesaplarıyla
1:1 eşleşen bir `Veteriner` kaydı taşır. Her **Veteriner** bir **Klinik**'te görev yapar (N:1) ve
çok-çok ilişkiyle verebildiği **Hizmet**'leri (VeterinerHizmetler) tanımlar; çalışma saatleri
`Musaitlik` kayıtlarıyla gün-saat aralığı olarak tutulur. Her **EvcilHayvan**'ın çok sayıda
**AsiKaydi** (sonraki doz tarihiyle birlikte) ve **Randevu** kaydı bulunur; randevu, hekim + hizmet +
tarih/saat bilgilerini ve `RandevuDurumu` durum makinesini (Bekliyor → Onaylandı/Reddedildi →
Tamamlandı / İptal) tek satırda saklar. Böylece müsaitlik, çakışma ve aşı takibi kuralları ilişkisel
bütünlük içinde tek kaynaklı çalışır.

```mermaid
erDiagram
    AspNetUsers ||--o{ EvcilHayvan : "sahip olur (SahipId)"
    AspNetUsers ||--o| Veteriner : "giriş hesabı (UserId)"
    Klinik ||--o{ Hizmet : "sunar"
    Klinik ||--o{ Veteriner : "çalıştırır"
    Veteriner ||--o{ Musaitlik : "gün+saat aralığı"
    Veteriner ||--o{ Randevu : "verir"
    Hizmet ||--o{ Randevu : "kapsar"
    Hizmet }o--o{ Veteriner : "VeterinerHizmetler (N-N)"
    UzmanlikAlani }o--o{ Veteriner : "VeterinerUzmanliklar (N-N)"
    EvcilHayvan ||--o{ AsiKaydi : "aşısı"
    EvcilHayvan ||--o{ Randevu : "sahibi"

    Klinik {
        int Id PK
        string Ad
        string Adres
        string Telefon
        TimeSpan AcilisSaati
        TimeSpan KapanisSaati
    }
    Hizmet {
        int Id PK
        string Ad
        int SureDakika
        decimal Ucret
        int KlinikId FK
    }
    Veteriner {
        int Id PK
        string AdSoyad
        int KlinikId FK
        string UserId FK
    }
    Musaitlik {
        int Id PK
        int VeterinerId FK
        DayOfWeek Gun
        TimeSpan BaslangicSaati
        TimeSpan BitisSaati
    }
    EvcilHayvan {
        int Id PK
        string Ad
        string Tur
        string Irk
        DateTime DogumTarihi
        double Kilo
        string SahipId FK
    }
    AsiKaydi {
        int Id PK
        string AsiAdi
        DateTime YapilmaTarihi
        DateTime? SonrakiDozTarihi
        int EvcilHayvanId FK
    }
    Randevu {
        int Id PK
        int EvcilHayvanId FK
        int HizmetId FK
        int VeterinerId FK
        DateTime BaslangicZamani
        int SureDakika
        decimal Ucret
        RandevuDurumu Durum
        string MuayeneNotu
    }
```

## 3. Roller ve İş Kuralları

- **Üye:** hayvan ve aşı kaydı yönetir, randevu alır, kendi randevularını görür/iptal eder.
- **Veteriner:** kendi randevularını onaylar/reddeder, tamamlar + muayene notu yazar.
- **Admin:** tüm CRUD + yetkililik yönetimi; her randevu üzerinde işlem yapabilir.

Randevu durum makinesi: `Bekliyor → Onaylandi → Tamamlandi`; `Bekliyor → Reddedildi`;
`Bekliyor/Onaylandi → IptalEdildi`. Yalnızca `Bekliyor/Onaylandi` randevular takvimi bloke eder.

## 4. REST API (`/api`)

Uçlar; `[Authorize]` (çerez **veya** HTTP Basic) ile korunur. Yazma uçları `application/json` bekler.

| Method | Yol | Açıklama | Roller |
|---|---|---|---|
| GET | `/api/hizmetler` | Hizmet listesi (Id, ad, süre, ücret) | her rol |
| GET | `/api/hayvanlarim` | Giriş yapan üyenin hayvanları | her rol |
| GET | `/api/randevular` | Yetki kapsamındaki randevular (`?durum=`) | her rol |
| GET | `/api/randevular/{id}` | Randevu detayı | ilgili taraflar |
| POST | `/api/randevular` | Randevu oluştur (çakışma kontrollü) | her rol* |
| POST | `/api/randevular/{id}/onayla` · `/reddet` | Onay / red | hekim, Admin |
| POST | `/api/randevular/{id}/tamamla` | Tamamla + muayene notu | hekim, Admin |
| POST | `/api/randevular/{id}/iptal` | İptal | sahip, Admin |
| GET | `/api/rapor/uygun-hekimler?hizmetId=&tarih=` | **LINQ:** çakışma kontrollü boş saatler | her rol |
| GET | `/api/rapor/asi-gecmisi/{hayvanId}` | **LINQ:** aşı geçmişi + gecikmiş doz | sahip, Admin |
| GET | `/api/rapor/ciro?baslangic=&bitis=&klinikId=` | **LINQ GroupBy:** hizmet/hekim bazlı ciro | Admin, Veteriner |

\* Yalnızca `Tamamlandi` randevular ciroya girer; `bitis` verilmezse `baslangic + 30 gün` alınır.

### HTTP durum kodları

| Kod | Ne zaman |
|---|---|
| 200 | Başarılı okuma/işlem güncellemesi |
| 201 | Randevu oluşturuldu (`Location` başlığı + oluşturulan DTO) |
| 400 | Doğrulama hatası, eksik sorgu parametresi, geçmiş saat, müsaitlik dışı saat |
| 401 | Kimlik yok/yanlış (çerez yok, Basic parolası hatalı) — login'e yönlendirme yerine JSON |
| 403 | Rol/yetki yetersiz (ör. Üye ciro raporu isteyemez, yabancı randevu onaylanamaz) |
| 404 | Kayıt yok **veya** kullanıcının yetki kapsamında değil (bilgi sızdırılmaz) |
| 409 | İş kuralı çakışması: hekim/hayvan saat çakışması, durum makinesine aykırı geçiş |

İş kuralı hataları `Services/RandevuServisi.cs` içinde `IslemHatasi` enum'u ile türlendirilir
(`GecerersizGirdi/Bulunamadi/Yetkisiz/DurumUygunDegil`); API bunu 400/404/403/409'a çevirir.

### curl örnekleri (gerçek çıktılarıyla)

```bash
# Kimlik yok -> 401
curl -i http://localhost:5008/api/hizmetler

# Basic kimlikle hizmet listesi -> 200
curl -u "b231200557@sakarya.edu.tr:sau" http://localhost:5008/api/hizmetler
# [{"id":2,"ad":"Muayene","sureDakika":30,"ucret":250.0,"klinikAd":"Merkez Veteriner Kliniği"}]

# LINQ raporu: 21.12.2026 için uygun hekim ve saatler
curl -u "b231200557@sakarya.edu.tr:sau" "http://localhost:5008/api/rapor/uygun-hekimler?hizmetId=2&tarih=2026-12-21"
# {"hizmet":"Muayene","tarih":"2026-12-21T00:00:00","musaitVeterinerler":[{"veterinerId":1,
#   "adSoyad":"Ali","klinikAd":"Merkez Veteriner Kliniği","saatler":[... "10:00","10:30","11:00"...]}]}

# Aşı geçmişi — gecikmiş doz işaretli
curl -u "b231200557@sakarya.edu.tr:sau" http://localhost:5008/api/rapor/asi-gecmisi/3
# {"ad":"Pamuk","yaklasanDozTarihi":"2027-05-10...","asilar":[...,
#   {"asiAdi":"Kuduz Aşısı","sonrakiDozTarihi":"2026-11-01...","dozGecmisMi":true}]}

# Ciro raporu (Admin/Veteriner; Üye 403 alır)
curl -u "b231200557@sakarya.edu.tr:sau" "http://localhost:5008/api/rapor/ciro?baslangic=2026-12-01&bitis=2026-12-31"
# {"tamamlananRandevu":2,"toplamCiro":500.0,"hizmetBazinda":[{"ad":"Muayene","randevuAdedi":2,...}],...}

# Randevu oluştur -> 201 ; aynı saat tekrar -> 409
curl -X POST -u "b231200557@sakarya.edu.tr:sau" -H "Content-Type: application/json" \
  -d '{"evcilHayvanId":3,"hizmetId":2,"veterinerId":1,"baslangicZamani":"2026-12-21T11:00:00"}' \
  http://localhost:5008/api/randevular
```

## 5. MCP Sunucusu (`/mcp`)

`ModelContextProtocol.AspNetCore` ile **Streamable HTTP** transportu; uç nokta `/mcp`,
kimlik doğrulaması REST API ile aynı (çerez / HTTP Basic — `RequireAuthorization`).

Üç araç, MVC/REST ile aynı `IRandevuServisi`ni kullanır ve **çağrıyı yapan HTTP kullanıcısının
kimliğiyle** çalışır (Üye yalnızca kendi hayvanını görür):

| Araç | Görevi |
|---|---|
| `uygun_saatler` | Hizmet (ad/Id) + tarih için müsait hekimleri ve boş saatleri listeler |
| `asi_takvimi` | Kullanıcının hayvanlarının aşı geçmişi, sonraki dozlar, GECİKMİŞ uyarıları |
| `randevu_olustur` | Hayvan + hizmet + tarih + saat ile randevu oluşturur; hekim verilmezse uygun ilk hekim seçilir; çakışmada alternatif saat önerir |

### MCP Inspector ile deneme

1. Uygulamayı çalıştırın: `dotnet run --launch-profile http` → `http://localhost:5008`
2. Ayrı terminalde: `npx @modelcontextprotocol/inspector`
3. Transport: **Streamable HTTP**, Server URL: `http://localhost:5008/mcp`
4. **Authentication → Custom Headers** bölümüne ekleyin (Base64: `e-posta:parola`):

   ```
   Authorization: Basic YjIzMTIwMDU1N0BzYWthcnlhLmVkdS50cjpzYXU=
   ```
   (`b231200557@sakarya.edu.tr` : `sau` hesabının Base64'ü)
5. **Connect** → **List Tools** → araçları çağırın.

Doğrulama çıktısı beklenen örnekler:

- `uygun_saatler {hizmet:"muayene", tarih:"2026-12-21"}` →
  `21.12.2026 — Muayene (30 dk, 250 ₺): • Ali (Merkez Veteriner Kliniği): 09:00, 09:30, ...`
- `asi_takvimi {hayvanAdi:"Pamuk"}` → Kuduz aşısı satırı `→ GECİKMİŞ (46 gün)` içerir.
- `randevu_olustur {hayvanAdi:"Pamuk", hizmet:"Muayene", tarih:"2026-12-21", saat:"09:00"}` →
  doluysa: `09:00 için uygun hekim yok. O günün boş saatlerinden bazıları → Ali: 09:30, 10:00, ...`
- Kimlik başlığı olmadan Connect → **401** (yetkilendirme kanıtı).

### MCP Inspector ekran görüntüleri

**1 — Bağlantı ve araç listesi:** `demo@uye.com` Basic kimliğiyle Connect → sunucu 3 aracı bildiriyor.

![MCP Inspector - List Tools](docs/ekranlar/mcp-1-list-tools.png)

**2 — `uygun_saatler {"hizmet":"muayene","tarih":"2026-12-21"}`:** gerçek çıktı (09:00 dolu olduğu için listelenmiyor).

![MCP Inspector - uygun_saatler](docs/ekranlar/mcp-2-uygun-saatler.png)

**3 — `asi_takvimi {"hayvanAdi":"Pamuk"}`:** gecikmiş Kuduz aşısı doz uyarısıyla birlikte.

![MCP Inspector - asi_takvimi](docs/ekranlar/mcp-3-asi-takvimi.png)

**4 — `randevu_olustur {"hayvanAdi":"Pamuk","hizmet":"Muayene","tarih":"2026-12-21","saat":"09:00"}`:**
dolu saat reddedildi, MVC ile birebir aynı çakışma kuralı işledi ve boş saatler önerildi.

![MCP Inspector - randevu_olustur](docs/ekranlar/mcp-4-randevu-olustur.png)

**5 — Kimlik başlığı olmadan bağlantı:** `Authorization` başlığı olmayan istemcide sunucu
`POST /mcp` için **401 UNAUTHORIZED** döner (Network sekmesinde görünür); yetkisiz araç çağrısı yapılamaz.

![MCP Inspector - kimlik olmadan 401](docs/ekranlar/mcp-5-401.png)

## 6. Uygulamayı Çalıştırma

```bash
dotnet restore
dotnet run --launch-profile http     # http://localhost:5008
```

- Veritabanı ilk açılışta otomatik migrate edilir (`app.db`, SQLite) — ek komut gerekmez.
- Seed: roller (`Admin/Veteriner/Üye`), admin hesabı `b231200557@sakarya.edu.tr` / `sau`, uzmanlık alanları.
- API/MCP denemesi için demo üye: `demo@uye.com` / `Demo123` (yalnızca deneme amaçlı).

## 7. Web Arayüzü (Yenilenen Tema)

Arayüz, düz Identity iskeletinden tam bir veteriner kliniği sitesine dönüştürüldü:

- **Tema:** Bootstrap 5 üzerine `wwwroot/css/site.css` içinde özel CSS değişkenleri
  (`--vet-green`, `--vet-green-2`, `--vet-emerald`) ve Bootstrap Icons ikon seti.
  Tam yükseklikli düzen: koyu zümrüt gradyan **navbar** (rol bazlı linkler: Randevular,
  Evcil Hayvanlar, Admin Paneli, Gizlilik) → içerik → üç kolonlu **footer**
  (kliniğin tanıtımı + sosyal medya ikonları, hızlı linkler, adres/telefon/e-posta/çalışma saatleri).
- **Ana sayfa (pazarlama açılışı):** hero ("Hemen Randevu Al" CTA + kalp-atışı ikonu) →
  güven şeridi (5.000+ Mutlu Pati, 10+ yıl, 7/24 acil, %100 online takip) →
  6 hizmet kartı (muayene, aşı, cerrahi, laboratuvar, diş, kuaför) →
  "Nasıl Çalışır?" 3 adım → çalışma saatleri + SSS akordeonu (Bootstrap collapse) → alt CTA bandı.
- **Türkçe giriş:** Identity'nin İngilizci varsayılan sayfası `Areas/Identity/Pages/Account/Login.cshtml`
  ile override edildi — "Giriş Yap", "Beni hatırla", "Hesabınız yok mu? Kayıt Olun";
  `returnUrl` ve doğrulama mesajları korunur.
- **KVKK Gizlilik sayfası:** `Home/Privacy`, 6698 sayılı KVKK kapsamında aydınlatma metni
  (toplanan veriler, kullanım amacı, bilgi güvenliği, KVKK başvuru adresi) —
  navbar ve footer'dan erişilir; projenin ders projesi olduğu açıkça not düşüldü.

## 8. Geliştirme Günlüğü (11 farklı gün — GitHub Insights → Commits)

| Tarih | Günün commit'i |
|---|---|
| 8 Ara | Repo başlatıldı, proje tanıtım README'si |
| 9 Ara | ASP.NET Core MVC projesi + Identity iskeleti |
| 10 Ara | Entity sınıfları (Klinik, Hizmet, Veteriner, EvcilHayvan, AsiKaydi, Randevu) |
| 11 Ara | DbContext, ilişkiler, ilk migration |
| 12 Ara | Roller, parola kuralları, admin seed |
| 13 Ara | Admin paneli; Klinik ve Hizmet CRUD |
| 14 Ara | Veteriner CRUD, müsaitlik yönetimi, üye rolü otomatik atama |
| 15 Ara | Evcil hayvan ve aşı kaydı CRUD (sahiplik kontrollü) |
| 16 Ara | Randevu alma, slot/çakışma hesabı, onay/red/tamamlama, muayene notu |
| 17 Ara | **REST API (DTO + durum kodları + LINQ raporları), MCP sunucusu (3 araç + yetki), README raporu** |
| 18 Ara | **Arayüz yenileme (zümrüt tema: navbar/hero/hizmetler/SSS/footer), Türkçe giriş sayfası, KVKK gizlilik sayfası, güncel ekran görüntüleri** |

## 9. Uygulama Ekran Görüntüleri

Tüm ekran görüntüleri yenilenen arayüzle (zümrüt tema, Türkçe giriş) alınmıştır.

### Ana sayfa ve kimlik doğrulama

![Ana sayfa — hero, güven şeridi, hizmetler ve SSS](docs/ekranlar/00-anasayfa.png)
![Giriş — Türkçe yerelleştirilmiş Identity sayfası](docs/ekranlar/01-giris.png)
![Üye kaydı](docs/ekranlar/02-kayit.png)

### Admin paneli (yetkili)

![Admin panel](docs/ekranlar/03-admin-panel.png)
![Klinikler](docs/ekranlar/04-admin-klinikler.png)
![Hizmetler](docs/ekranlar/05-admin-hizmetler.png)
![Veterinerler](docs/ekranlar/06-admin-veterinerler.png)
![Müsaitlik yönetimi](docs/ekranlar/07-admin-musaitlik.png)

### Üye akışı (hayvan → aşı takvimi → randevu)

![Evcil hayvanlarım](docs/ekranlar/08-evcil-hayvanlarim.png)
![Aşı takvimi — gecikmiş doz uyarısıyla](docs/ekranlar/09-asi-takvimi.png)
![Randevu oluşturma — uygun hekim ve saatler](docs/ekranlar/10-randevu-olustur.png)
![Randevularım — "Bekliyor" durumundaki randevu](docs/ekranlar/11-randevularim.png)
