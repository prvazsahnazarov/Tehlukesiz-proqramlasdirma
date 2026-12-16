# MedLedger — təqdimat üçün vizual interfeys

## Quraşdırma
- Mövcud işlək layihənin terminalını Ctrl+C ilə dayandırın. ZIP-dən EMR_Final qovluğunun içindəki faylları mövcud layihənin üzərinə kopyalayın. `.local` DB qovluğunu, lokal User Secrets-i saxlayın.
- START.cmd açın və ya PowerShell-də: `powershell -NoProfile -ExecutionPolicy Bypass -File .\Start.ps1`
- HTTPS panel: https://localhost:7043/ ; Swagger: https://localhost:7043/swagger
- Parollar: başqa terminalda `dotnet user-secrets list --project Api`. Bu çıxış məxfi açarları da ehtiva edir, ekran paylaşmayın. Hesablar və uyğun parol açarları: registrar → EMR_SEED_REGISTRAR, doctor_a → EMR_SEED_DOCTOR_A, doctor_b → EMR_SEED_DOCTOR_B, admin → EMR_SEED_ADMIN, auditor → EMR_SEED_AUDITOR.
- Əlavə frontend quraşdırması, Node.js, CDN, React və internet resursu tələb olunmur. API və PostgreSQL işləməlidir.

## Müəllim qarşısında 5–7 dəqiqəlik nümayiş
1. **JWT:** giriş ekranında registrar seçin, lokal parolu yazın. Sistemin rol üzrə menyu və məlumatlar verdiyini göstərin.
2. **Qeydiyyatçı:** Yeni pasiyent → ad "Demo Pasiyent", telefon "0501234567" → Qeydiyyata al. Sonra Həkim təyin et → doctor_a. Pasiyentin ID düyməsi ilə tam UUID-ni kopyalayın, ayrıca müvəqqəti qeyd edin.
3. **Həkim A:** Çıxış → doctor_a kimi daxil olun. Pasiyentlərim → Tibbi qeydlər → Yeni tibbi qeyd. Diaqnoz "DEMO-DIAGNOSIS", analiz "DEMO-RESULT". Qeyd saxlandıqdan sonra yenidən oxuna bilir.
4. **Həkim B / IDOR:** Çıxış → doctor_b. Həmin pasiyent siyahıda görünmür. Təhlükəsizlik sınağı → Klinik giriş → əvvəldən kopyalanmış UUID → Sorğunu göndər. Server həqiqətən 403 qaytarır. JWT olmadan test → 401.
5. **Qeydiyyatçı / DTO:** registrar girişində pasiyentin adı, telefonu görünür, tibbi qeydlər görünmür. Təhlükəsizlik sınağı → Klinik giriş → eyni UUID → 403.
6. **Auditor:** auditor ilə giriş → Audit jurnalı → Rədd və xətalar filtri. 403 və 401 hadisələrini göstərin. Bütövlüyü yoxla → HMAC bütöv.
7. **Admin:** admin ilə giriş → İstifadəçilər. Hesab yaratmaq və rol seçmək mümkündür; klinik məlumatlara giriş yoxdur.
8. **Avtomatlaşdırılmış test:** API-ni yenidən başladın və ikinci terminalda `dotnet run --project Tests`. Rate limit səbəbindən sınaqlar arasında 60 saniyə gözləmək və ya serveri yenidən başlatmaq lazım ola bilər.

## Texniki izah
- Frontend faylları `Api/wwwroot/index.html`, `styles.css`, `app.js`-dir. ASP.NET Core default/static file middleware ilə eyni HTTPS domenindən servis edir.
- Login həqiqi POST /api/auth/login sorğusu göndərir, rol GET /api/me ilə serverdən alınır, UI yalnız həmin rol üçün menyu seçir. Təhlükəsizlik sərhədi frontend deyil; API hər sorğuda JWT, rol və resursu yoxlayır.
- JWT yalnız JavaScript sessiya yaddaşında saxlanılır; localStorage və sessionStorage istifadə edilmir. 15 dəqiqəlik sessiya vaxtı bitdikdə UI təmizlənir; çıxış API-də jti ləğvini çağırır. Səhifə yenilənməsi sessiyanı lokal olaraq unudur, server tokeni müddəti bitənədək etibarlı qala bilər.
- Daxili dəyərlər HTML-ə əlavə olunarkən escape edilir; UI-nin Content Security Policy başlığı yalnız eyni mənbəli script, CSS və əlaqələrə icazə verir.
- Paneldə metriklər API-nin qaytardığı real siyahılardan hesablanır (son 100 qeyd limiti); uydurma statik göstəricilər yoxdur. Qorunan sahələr frontend tərəfindən ayrıca DB-dən çəkilmir.
- Həkim təyinatının silinməsi, qeyd dəyişiklikləri və digər əlavə biznes funksiyaları mövcud API-də yoxdur, UI də bunları təklif etmir.
- Əvvəlki 20 səhifəlik Word hesabatı backend təhlükəsizliyini izah edir; bu sənəd yeni frontend əlavə izahıdır.
- Tədris prototipi: yalnız sintetik məlumat. Klinik material real xəstələr üçün istifadə edilməməlidir.

## Faktiki test nəticələri
- 16 dekabr 2026: Linux x64 mühitində real PostgreSQL, ASP.NET Core, Chromium headless browser: **14 UI yoxlaması PASS** (desktop, 390px mobil, rol axınları, 401/403, HMAC və brauzer JS/CSP).
- Eyni UI əlavə olunduqdan sonra real API regresiya testləri: **80/80 PASS**, build 0 warning, 0 error.
- Brauzer sınağı lokal development sertifikatına görə Playwright-da sertifikat xətalarına tolerant kontekst istifadə edir; HTTPS sertifikatına etibar ayrıca C# inteqrasiya proqramı ilə yoxlanılıb.
- TestResults/UI ekran görüntüləri test zamanı real sintetik DB nəticələridir.
- Əlavə UI avtomatlaşdırma sınağı üçün Python + Playwright və Chromium lazımdır; bu asılılıqlar normal panel istifadəsi üçün lazım deyil. Təzə demo bazasında serveri başladın, `python Tests/ui_smoke.py` işə salın. Brauzer proqramının yolu lazım olduqda EMR_UI_BROWSER dəyişəni ilə verilir. İlk real sınaq eyni ssenarilərlə Linux-da icra olunub.
