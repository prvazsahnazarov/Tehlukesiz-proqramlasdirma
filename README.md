# Təhlükəsiz EMR API — son PostgreSQL variantı

Mövzu 5 | ASP.NET Core Web API, C#, .NET 10 LTS, Entity Framework Core, PostgreSQL 17.12. Yalnız sintetik tədris məlumatları.

## MedLedger — yeni vizual panel

Bu buraxılış əvvəlki API-ni saxlayır və ona responsive HTML/CSS/JavaScript paneli əlavə edir. Brauzer ünvanı: **https://localhost:7043/**. Swagger: **https://localhost:7043/swagger**.

Əvvəlki variant artıq kompüterinizdə işləyirsə, API terminalını Ctrl+C ilə dayandırın. Yeni ZIP-in içindəki EMR_Final qovluğunun fayllarını mövcud layihə qovluğuna kopyalayıb üstündən yazın. **.local qovluğunu və User Secrets-i silməyin**; mövcud DB və parollar orada saxlanılır. Sonra START.cmd açın. Directory.Build.props ilə portativ DLL rejimi layihəyə daxil edilib. Bu, Windows-un Application Control siyasətini dəyişmir. Siyasət icranı rədd edərsə, administrator ilə yoxlayın.

Panelin giriş ekranında demo hesabı seçib onun lokal parolunu daxil edin. Parolları yalnız öz terminalınızda `dotnet user-secrets list --project Api` ilə əldə edin. Ekran paylaşmazdan əvvəl secret çıxışını bağlayın. Panel tokeni yalnız yaddaşda saxlayır; səhifə yenilənəndə giriş yenidən tələb olunur.

Müəllim üçün addım-addım canlı nümayiş: docs/UI.md. Real brauzer sınağının çıxışı TestResults/ui-tests.txt, ekran görüntüləri TestResults/UI qovluğunda.

## Windows-da işə sal (SQL Server lazım deyil)

1. ZIP-i tam çıxart, məsələn `C:\EMR_Final`. İçində Api, Tests, docs, START.cmd və Setup.ps1 olmalıdır.
2. **Administrator olmayan** adi Windows istifadəçisi ilə START.cmd faylını iki dəfə kliklə. Alternativ: qovluğu VS Code-da File > Open Folder ilə aç, Terminal > New Terminal seç və aşağıdakı əmri işə sal:
   `powershell -NoProfile -ExecutionPolicy Bypass -File .\Start.ps1`
3. İlk dəfə .NET paketləri və 17.12 x64 portativ PostgreSQL test binariləri yüklənir (internet lazımdır). PostgreSQL arxivinin SHA-256 heşi yoxlanılır; DB yalnız 127.0.0.1:55432 ünvanında açılır, SCRAM parolları avtomatik yaradılır. PostgreSQL ayrıca installer, Docker, SQL Server, GitHub Copilot və SSMS tələb etmir. Windows x64, .NET 10 ASP.NET Core runtime, .NET SDK 10 və ya 11, Windows tar.exe tələb olunur. Portativ binarilərin Windows-da işə düşməsi bu sənədi yaradan Linux mühitində ayrıca yoxlanmayıb.
4. HTTPS sertifikatının etibar edilməsini soruşarsa, lokal developer sertifikatı üçün təsdiq et. Sonra terminalda `Now listening on https://localhost:7043` görünməlidir.
5. Brauzerdə https://localhost:7043/ aç (vizual panel). Swagger ayrıca /swagger ünvanındadır. Terminalı bağlama.
6. Demo hesablarının parolları yalnız lokal User Secrets-də saxlanılır. Digər terminalda həmin qovluqdan `dotnet user-secrets list --project Api` əmri ilə lokal parollara bax. Bu çıxışı paylaşma; JWT/AES/audit və DB parolları da içindədir. Hesablar admin, registrar, doctor_a, doctor_b, auditor; uyğun parol EMR_SEED_ prefiksi ilə saxlanır.
7. API işləyərkən TEST.cmd aç, yaxud ikinci terminalda `powershell -NoProfile -ExecutionPolicy Bypass -File .\Test.ps1` yaz. Test sonundakı rate-limit səbəbindən təkrar sınaqdan əvvəl 60 saniyə gözlə və ya API-ni yenidən başlat.
8. Dayandırmaq üçün API terminalında Ctrl+C bas, sonra STOP-DATABASE.cmd aç.

## Əgər START işləmir

- `dotnet --list-sdks` və `dotnet --list-runtimes` yoxla. .NET 10 SDK / ASP.NET Core 10 Runtime: https://dotnet.microsoft.com/download/dotnet/10.0
- PostgreSQL qovluğu: .local/postgres, DB logu: .local/postgres.log. Boş disk sahəsi və internet bağlantısını yoxla. Port 55432 doludursa digər həmin portu istifadə edən proqramı dayandır və ya konfiqurasiyanı şüurlu dəyiş.
- Windows portativ binariləri açılmırsa (məsələn, Visual C++ runtime problemi), rəsmi PostgreSQL Windows quraşdırıcısı alternativdir: https://www.postgresql.org/download/windows/. Bu halda EMR_OWNER_DB və EMR_DB bağlantılarını quraşdırılmış DB-yə uyğun konfiqurasiya etmək, emr_app və secure_emr yaratmaq üçün --bootstrap, owner ilə --init işə salmaq tələb olunur.
- Setup-un çıxışındakı dəqiq xətanı göndər; DB qovluğunu və ya secret-ləri səbəbsiz silmə. Açarlar itərsə ciphertext bərpa edilə bilməz.
- İkinci START paralel açma. Testlər yalnız bir lokal API prosesində işlədilməlidir.

## Swagger ilə müdafiə

1. POST /api/auth/login registrar; access_token-i Authorize sahəsinə əlavə et (yalnız token).
2. POST /api/patients: {"fullName":"Demo Pasiyent","phone":"0501234567"}. ID-ni yadda saxla.
3. GET /api/doctors: doctor_a ID-ni götür. POST /api/patients/{id}/assignments: {"doctorId":"..."}.
4. doctor_a kimi login → Authorize. POST /api/patients/{id}/records: {"diagnosis":"DEMO-DIAGNOSIS","result":"DEMO-RESULT"}. 201.
5. doctor_a GET .../records: 200. doctor_b kimi eyni ID: 403. registrar da klinik endpoint: 403, amma GET /api/patients/{id}: 200 və yalnız ad/telefon.
6. auditor GET /api/audit və /api/audit/verify: metadata, intact true. Digər rollara 403.
7. Token olmadan 401; yanlış telefon 400; artıq JSON sahəsi 400; logout tokeni təkrar istifadə: 401.

## Arxitektura və təhlükəsizlik

- Api/Program.cs: Minimal API endpoint-ləri, JWT (HS256, issuer/audience/expiry), rol və resurs yoxlaması, login üçün parametrli SQL və row lock, audit, məhdudiyyətlər, PostgreSQL bootstrap.
- Api/Models.cs: EF Core modelləri, explicit DTO, AES-256-GCM random nonce və AAD.
- Tests/Program.cs: HTTPS inteqrasiya sınaqları, PostgreSQL ciphertext və imtiyaz yoxlaması, ayrı sintetik əvvəl/sonra laboratoriya müqayisələri.
- docs/API.md, docs/STRIDE.md, docs/DFD.md və docs/SECURITY.md: müəllim üçün izah.
- TestResults: faktiki Linux/.NET 10/PostgreSQL sınaq çıxışları (ZIP-də təqdim olunur; gitignore lokal təkrar nəticələri gizlədir).
- .git: lokal Git deposu; heç bir xarici GitHub hesabına push edilməyib.

## Məhdudiyyətlər

Tədris prototipidir, real tibbi məlumatlarla istifadə etmə. DB localhost SCRAM, DB TLS development üçün söndürülüb; API HTTPS istifadə edir. User Secrets development üçün nəzərdə tutulub və diskdə şifrələnmir. DB runtime rolu superuser deyil, audit UPDATE/DELETE qadağandır; owner bootstrap üçündür və API onunla işləmir. Audit səhvi loglanır, request artıq göndərilibsə fail-closed deyil; HMAC sətir dəyişikliyini aşkar edir, sahibin bütün jurnalı silməsini aşkar etmir. Bir prosesli IP limiti, revocation retention və təyinatın ləğvi gələcək inkişafdır. Təhlükəsiz olmayan müqayisə endpoint-ləri yayılmır; testlərdə sabit sintetik nümunələr ayrılıqda göstərilir.
