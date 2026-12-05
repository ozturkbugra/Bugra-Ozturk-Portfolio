# BugraOzturkPortfolio — Proje Mimarisi ve Teknik Dokümantasyon

Bu doküman, **BugraOzturkPortfolio** projesinin mimarisini, çalışma mantığını, veritabanı yapısını, güvenlik/kimlik doğrulama akışlarını ve tasarım sistemini özetler.

---

## 1. Genel Bakış ve Teknoloji Yığını

- **Framework:** .NET 8.0 (`net8.0`) — ASP.NET Core MVC
- **Çözüm Dosyası:** `BugraOzturkPortfolio.slnx`
- **Veritabanı & ORM:** Microsoft SQL Server + Entity Framework Core `8.0.27`
- **Kimlik Doğrulama & Güvenlik:**
  - Cookie Authentication (`BugraPortfolio.Auth`, `HttpOnly`)
  - PBKDF2-SHA512 parola hashleme (`PasswordHasher`, 100.000 iterasyon, 16-byte salt, 32-byte key)
  - TOTP tabanlı 2FA (Google Authenticator) — `Otp.NET 1.4.1`
  - ASP.NET Core DataProtection anahtarları `./keys` klasöründe saklanır
- **Gerçek Zamanlı İletişim:** ASP.NET Core SignalR (`/messageHub` — `MessageHub`)
- **E-posta Yönetimi:** `MailKit 4.17.0` & `MimeKit 4.17.0` (IMAP/SMTP) + `System.Net.Mail` (şifre sıfırlama)
- **Birincil Anahtar Stratejisi:** `RT.Comb 4.0.3` (`Provider.Sql.Create()`) ile sıralı `Guid` (COMB GUID) üretimi
- **Dil / Lokalizasyon:** Varsayılan kültür `tr-TR` (`UseRequestLocalization`)

---

## 2. Katmanlı Mimari (N-Tier Architecture)

Çözüm 4 ana projeden oluşur:

```text
BugraOzturkPortfolio/
├── BugraOzturkPortfolio.Entities/      # Domain entity'leri, BaseEntity ve Enum'lar
├── BugraOzturkPortfolio.DataAccess/    # AppDbContext, Fluent API Configurations, Migrations, Repository & UnitOfWork
├── BugraOzturkPortfolio.Business/      # İş mantığı servisleri (Abstract/Concrete), Security, DbInitializer
└── BugraOzturkPortfolio.Web/           # MVC Controllers, Areas/Admin, ViewComponents, Middlewares, Hubs, Views, wwwroot
```

### Katman Sorumlulukları
1. **Entities (`BugraOzturkPortfolio.Entities`)**
   - `Common/BaseEntity.cs`: Tüm varlıkların miras aldığı temel sınıf (`Id`, `CreatedDate`, `UpdatedDate`, `IsActive`, `IsDeleted`).
   - `Concrete/`: 15 tablo entity'si + `ScriptPosition` enum'u.
2. **DataAccess (`BugraOzturkPortfolio.DataAccess`)**
   - `Context/AppDbContext.cs`: EF Core `DbContext`, `ApplyConfigurationsFromAssembly` ile tüm `IEntityTypeConfiguration<T>` sınıflarını otomatik yükler.
   - `Configurations/`: Her tablo için alan uzunlukları, zorunluluklar, index'ler ve ilişki davranışları (`Cascade`).
   - `Repositories/`: `IGenericRepository<T>` / `GenericRepository<T>` (`AsNoTracking()` ile okuma sorguları) ve `IUnitOfWork` / `UnitOfWork` (dinamik repository önbellekleme + `SaveChangesAsync`).
3. **Business (`BugraOzturkPortfolio.Business`)**
   - `Abstract/` & `Concrete/`: Her domain entity'si için servis arayüzleri ve somut sınıflar (`AboutService`, `ProjectService`, `AuthService`, `VisitorLogService`, `EmailService`, vb.).
   - `Security/PasswordHasher.cs`: Salted PBKDF2-SHA512 hash üretimi ve doğrulama.
   - `Concrete/DbInitializer.cs`: Uygulama başlangıcında aktif kullanıcı yoksa varsayılan `admin` kullanıcısını seed eder.
4. **Web (`BugraOzturkPortfolio.Web`)**
   - **Public Controllers:** `AnasayfaController`, `AboutController`, `ResumeController`, `ServicesController`, `PortfolioController`, `ProjectController`, `ContactController`.
   - **Public ViewComponents:** `Head`, `Header`, `Hero`, `About`, `Skills`, `Resume`, `Services`, `Portfolio`, `Testimonials`, `Contact`, `SiteScript`, `LayoutScript`.
   - **Admin Area (`Areas/Admin`):** `[Area("Admin")]` ve `[Authorize]` korumalı yönetim paneli (`Dashboard`, `Auth`, `About`, `Category`, `Project`, `Education`, `Experience`, `Skill`, `Service`, `Testimonial`, `ContactMessage`, `Email`, `Calendar`, `SiteSetting`, `SiteScript`, `User`, `Profile`).
   - **Middlewares:** `VisitorTrackerMiddleware`.
   - **Hubs:** `MessageHub` (`/messageHub`).
   - **Services & Helpers:** `EmailManagementService` (IMAP/SMTP), `FileHelper` (`wwwroot` altına dosya yükleme).

---

## 3. Uygulama Nasıl Çalışır? (Temel Akışlar)

### 3.1. HTTP İstek Hattı (`Program.cs`)
1. `UseHttpsRedirection()` & `UseStaticFiles()`
2. `UseRouting()` & `UseRequestLocalization("tr-TR")`
3. `UseSession()` (10 dakika `IdleTimeout` — iletişim formu captcha ve geçici durumlar için)
4. `UseAuthentication()` & `UseAuthorization()`
5. `UseMiddleware<VisitorTrackerMiddleware>()`
6. Route eşlemeleri:
   - `{area:exists}/{controller=Dashboard}/{action=Index}/{id?}`
   - `{controller=Anasayfa}/{action=Index}/{id?}`
   - SignalR Hub: `/messageHub`
7. Başlangıçta `DbInitializer.SeedAsync(unitOfWork)` çalıştırılır.

### 3.2. Ziyaretçi Takibi (`VisitorTrackerMiddleware` & `VisitorLogService`)
- `/Admin`, `/uploads` ve dosya uzantısı içeren (`.`) istekler **hariç** tüm sayfa istekleri yakalanır.
- İstek arka planda (`Task.Run` + yeni `IServiceScope`) `IVisitorLogService.LogVisitAsync(ipAddress, userAgent)` metodunu tetikler.
- Türkiye saat dilimine (`Turkey Standard Time`) göre günün tarihi alınır; `{ip}_{userAgent}_{yyyyMMdd}` verisi **SHA-256** ile hash'lenerek günlük tekil ziyaretçi (`VisitorLogs`) olarak kaydedilir (aynı gün aynı hash varsa tekrar eklenmez).

### 3.3. İletişim Formu & SignalR Bildirimi (`ContactController`)
- `POST /Contact/SendMessage` üzerinden form gönderilir.
- `HttpContext.Session.GetInt32("CaptchaResult")` ile matematiksel bot doğrulaması yapılır.
- Mesaj `ContactMessages` tablosuna kaydedilir (IP ve User-Agent bilgisiyle).
- Kayıt başarılıysa `IHubContext<MessageHub>` aracılığıyla tüm bağlı istemcilere `"ReceiveNewMessage"` olayı yayınlanır; Admin paneli anlık bildirim alır.

### 3.4. Admin Kimlik Doğrulama & 2FA (`Areas/Admin/Controllers/AuthController.cs`)
- Giriş yolu: `/Admin/Auth/Login` (Cookie: `BugraPortfolio.Auth`).
- Kullanıcı adı/şifre `PasswordHasher.VerifyPassword` ile doğrulanır.
- Kullanıcının `IsTwoFactorEnabled` değeri `true` ise bilgiler geçici olarak `TempData` içinde tutulur ve `/Admin/Auth/Verify2FA` adımına yönlendirilir. `Otp.NET` (`Totp`, 30sn adım, 6 hane, SHA1) ile doğrulama sonrası oturum açılır.
- Şifre sıfırlama: `GeneratePasswordResetTokenAsync` 2 saat geçerli 64 karakterlik token üretir ve `IEmailService` ile mail gönderir.

### 3.5. E-posta Yönetimi (`EmailManagementService`)
- `appsettings.json` içindeki `EmailSettings` (`ImapServer`, `ImapPort`, `SmtpServer`, `SmtpPort`, `SenderName`, `EmailAddress`, `Password`) bilgilerini kullanır.
- MailKit `ImapClient` ile `INBOX`, `Sent` ve `Trash` klasörlerinden mesajları ve gömülü (`cid:`) / ekli dosyaları (Base64) okur.
- `SmtpClient` ile HTML e-posta gönderir ve gönderilen maili IMAP `Sent` klasörüne kopyalar.

### 3.6. Proje Yönetimi ve Dosya Yükleme (`ProjectService` & `FileHelper`)
- Proje başlığından Türkçe karakter dönüşümlü benzersiz `Slug` üretilir (`GenerateSlug`).
- Çoklu kategori eşlemesi (`ProjectCategoryMappings`), galeri görselleri (`ProjectImages`) ve özellikler (`ProjectFeatures`) yönetilir.
- Görseller `FileHelper` ile `wwwroot/uploads/...` dizinine GUID isimle kaydedilir; proje veya galeri görseli silindiğinde fiziksel dosya da diskten silinir. Admin panelinde görsel kırpma için `Cropper.js` kullanılır.

---

## 4. Veritabanı Yapısı (`AppDbContext` — 16 Tablo)

Tüm `BaseEntity` türevli tablolarda ortak alanlar:
- `Id` (`Guid`, PK — `RT.Comb` sıralı GUID)
- `CreatedDate` (`DateTime`)
- `UpdatedDate` (`DateTime?`)
- `IsActive` (`bool`, varsayılan `true`)
- `IsDeleted` (`bool`, soft delete flag, varsayılan `false`)

### Tablolar ve İlişkiler

| Tablo Adı | Entity | Önemli Alanlar & Kısıtlamalar | İlişkiler / İndeksler |
| :--- | :--- | :--- | :--- |
| `Abouts` | `About` | `Title` (100), `Description`, `ImageUrl` (500), `CvUrl?` (500), `Email` (100), `Phone` (20), `Address` (250), Sosyal medya URL'leri (200) | Tekil profil/hakkımda kaydı |
| `Categories` | `Category` | `Name` (50), `Slug` (60) | `ProjectCategoryMappings` (1:N) |
| `Projects` | `Project` | `Title` (150), `Slug` (150), `ShortDescription` (250), `FullDescription`, `CoverImageUrl` (500), `Client` (100), `ProjectDate?`, `ProjectUrl?` (500), `GithubUrl?` (500), `Order` | **Unique Index:** `Slug`<br>`ProjectCategoryMappings` (1:N)<br>`ProjectImages` (1:N, Cascade)<br>`ProjectFeatures` (1:N, Cascade) |
| `ProjectCategoryMappings` | `ProjectCategoryMapping` | `ProjectId` (Guid), `CategoryId` (Guid) — `BaseEntity` miras almaz | **Composite PK:** `(ProjectId, CategoryId)`<br>Cascade Delete |
| `ProjectImages` | `ProjectImage` | `ProjectId` (Guid, FK), `ImageUrl` (500), `Order` | `Project` (N:1, Cascade) |
| `ProjectFeatures` | `ProjectFeature` | `ProjectId` (Guid, FK), `Title` (100), `Description` (250), `IconClass` (50), `Order` | `Project` (N:1, Cascade) |
| `Educations` | `Education` | `InstitutionName` (150), `Degree` (100), `FieldOfStudy` (100), `Description?`, `StartDate`, `EndDate?` | — |
| `Experiences` | `Experience` | `CompanyName` (150), `Position` (100), `Description` (1000), `Location` (100), `StartDate`, `EndDate?` | — |
| `Skills` | `Skill` | `Title` (500), `GroupName` (500), `Percentage` (int), `Order` | `IsDeleted` default `false` |
| `Services` | `Service` | `Title` (100), `Description`, `IconClass` (50), `Order` | — |
| `Testimonials` | `Testimonial` | `FullName` (100), `Company` (100), `Position` (100), `Comment` (500), `ImageUrl?` (500), `Order` | — |
| `ContactMessages` | `ContactMessage` | `FullName` (100), `Email` (100), `PhoneNumber` (20), `Subject` (150), `Body` (2000), `IsRead` (bool), `IpAddress` (45), `UserAgent?` (500) | — |
| `SiteSettings` | `SiteSetting` | `MetaTitle` (70), `MetaKeywords` (200), `MetaDescription` (160), `FaviconUrl` (500), `AppleTouchIconUrl` (500) | SEO ve site ikon ayarları |
| `SiteScripts` | `SiteScript` | `Name`, `Url?`, `Code?`, `Position` (`ScriptPosition`: `Header=1`, `BodyStart=2`, `BodyEnd=3`), `IsActive` | Layout'a dinamik script enjeksiyonu |
| `Users` | `User` | `Username` (50), `Email` (100), `FirstName` (50), `LastName` (50), `PasswordHash` (500), `IsTwoFactorEnabled`, `TwoFactorSecretKey?` (200), `PasswordResetToken?` (200), `ResetTokenExpireDate?` | **Unique Index:** `Username`, `Email` |
| `VisitorLogs` | `VisitorLog` | `VisitorHash` (SHA-256), `VisitDate` (`DateTime`) | Günlük tekil ziyaretçi analizi |

---

## 5. Rotalar (Routing)

### Public (Ön Yüz) Rotaları
- `/` (`Anasayfa/Index`): Ana sayfa (ViewComponent'ler ile tek sayfa / bölümlü portfolyo görünümü)
- `/hakkimda` (`AboutController`)
- `/ozgecmis` (`ResumeController`)
- `/hizmetler` (`ServicesController`)
- `/portfolyo` (`PortfolioController`)
- `/proje/{slug}` (`ProjectController.Detail`)
- `/iletisim` (`ContactController.Index`) & `POST /Contact/SendMessage`

### Admin Area Rotaları (`/Admin/...`)
- `/Admin/Dashboard` — Günlük/haftalık/aylık/yıllık ziyaretçi istatistikleri, mesaj ve proje özetleri, grafikler
- `/Admin/Auth/{Login|Verify2FA|ForgotPassword|ResetPassword|Logout}`
- `/Admin/Project` & `/Admin/Project/Detail/{id}` — Proje CRUD, sıralama, galeri ve özellik yönetimi
- `/Admin/Category`, `/Admin/About`, `/Admin/Education`, `/Admin/Experience`, `/Admin/Skill`, `/Admin/Service`, `/Admin/Testimonial`
- `/Admin/ContactMessage` — Gelen iletişim mesajları listesi ve detayı
- `/Admin/Email/Inbox` — IMAP/SMTP tabanlı canlı e-posta istemcisi
- `/Admin/Calendar` — Ziyaretçi geçmişi takvim görünümü
- `/Admin/SiteSetting`, `/Admin/SiteScript`, `/Admin/User`, `/Admin/Profile`

---

## 6. Tasarım Stili ve UI Sistemi

Proje iki ayrı tema sistemine sahiptir:

### 6.1. Public UI (`wwwroot/UI/` — SnapFolio / Bootstrap 5.3.7)
- **Tema Karakteri:** Koyu (Dark) minimalist portfolyo teması (`--background-color: #1f1f1f`).
- **Renk Paleti (`wwwroot/UI/assets/scss/_variables.scss`):**
  - `--background-color`: `#1f1f1f`
  - `--surface-color`: `#232323`
  - `--default-color` / `--heading-color`: `#ffffff`
  - `--accent-color`: `#ececec`
  - `--contrast-color`: `#310606`
  - `.light-background` preset: `#2c2c2c` / `#323232`
  - `.dark-background` preset: `#040b14` / `#151f2b`
- **Tipografi:**
  - Gövde: `Roboto` (`--default-font`)
  - Başlıklar: `Ubuntu` (`--heading-font`)
  - Navigasyon: `Nunito` (`--nav-font`)
- **Ön Yüz Kütüphaneleri:** Bootstrap 5, Bootstrap Icons, AOS (Scroll animasyonları), GLightbox, Isotope Layout, PureCounter, Swiper, Typed.js, Waypoints.
- **Ek Özellik:** Sayfa altında sabit çerez bilgilendirme çubuğu (`#cookieNoticeBar`) ve `SiteScript` ViewComponent ile dinamik Header/BodyStart/BodyEnd script enjeksiyonu.

### 6.2. Admin Paneli (`wwwroot/Admin/` — FlexAdmin)
- **Tema Karakteri:** Light/Dark mod destekli modern yönetim paneli.
- **Renk Paleti (`wwwroot/Admin/assets/scss/base/_variables.scss`):**
  - `--background-color`: `#f4f7fb` (Light mode)
  - `--surface-color`: `#ffffff`
  - `--default-color`: `#1c2635`
  - `--heading-color`: `#0f1728`
  - `--accent-color`: `#0ea5a4` (Teal)
  - `--border-color`: `#dde5f1`
  - `--success-color`: `#16a34a`
- **Tipografi:**
  - Gövde & Menü: `Manrope`
  - Başlıklar: `Sora`
  - Kod / Monospace: `JetBrains Mono`
- **Bileşen & Kütüphaneler:** Bootstrap 5, Bootstrap Icons, Remixicon, FontAwesome, Phosphor Icons, Lucide Icons, Simple-DataTables, Quill Editor, Choices.js, Flatpickr, Cropper.js.

---

## 7. Geliştirme ve Konfigürasyon Notları

- **`appsettings.json`:**
  - `ConnectionStrings:DefaultConnection`: SQL Server bağlantı dizesi (`BugraOzturkPortfolioDb`).
  - `EmailSettings`: MailKit (`ImapServer`, `ImapPort`, `SmtpServer`, `SmtpPort`, `SenderName`, `EmailAddress`, `Password`) ve `EmailService` (`Host`, `Port`, `User`, `FromAddress`, `Password`) ayarları.
- **Migration Komutları:** EF Core migration'ları `BugraOzturkPortfolio.DataAccess` projesinde yer alır (`Migrations/`).
- **Varsayılan Seed Kullanıcı:** Veritabanında aktif kullanıcı yoksa `DbInitializer` tarafından `admin` / `123456` kullanıcısı otomatik oluşturulur (ilk kurulum sonrası değiştirilmelidir).
