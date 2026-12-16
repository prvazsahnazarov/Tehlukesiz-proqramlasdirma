# Təhlükəsizlik mexanizmlərinin izahı

| Tələb | Müdafiə | Sınaq |
|---|---|---|
| JWT | 15 dəq, HS256, expiry/issuer/audience/signature yoxlaması, DB rolu, jti revoke | 401 invalid/expired/wrong issuer/wrong signature/logout |
| Rol/IDOR | RequireRole və Assignments predicate; birbaşa record ID də yoxlanır | doctor_b, admin, registrar, auditor 403; doctor_a 200 |
| Həssas məlumat | AES-GCM 256 bit, 96 bit nonce, 128 bit tag, row/field AAD | ciphertext DB, decrypt, tamper və cross-field rəddi |
| DTO | RegistrarDto, BasicPatientDto, RecordDto, UserDto; unmapped JSON Disallow | 400 artıq sahə, DTO key set, password/hash yoxdur |
| SQL injection | EF parametrli LINQ və FromSqlInterpolated | əvvəl/sonra yalnız sintetik VALUES, actual login 401 |
| Parollar | ASP.NET PasswordHasher, 5 yanlış cəhd → 15 dəq blok, row lock | düzgün parol da blok müddətində 401 |
| Audit | HMAC SHA256, metadata, append only trigger və ayrı non-superuser DB rolu | audit 403 log, no clinical text, verify, UPDATE/DELETE denied |
| HTTPS | Kestrel TLS və redirect, no-store/nosniff | sertifikat etibarı ilə HTTPS, HTTP 307/308, headers |
| Input/DoS | DataAnnotations, 64KiB, 120/min per IP | 400 / 413 / 429 |
| Xəta emalı | ProblemDetails, 4xx status, stack trace qaytarılmır | malformed JSON 400 |
| Secrets | təsadüfi açarlar, .NET User Secrets, gitignore | repo-da konfiqurasiya dəyəri yoxdur |
| Asılılıqlar | NuGetAudit all, package lock, vulnerability scan | TestResults/dependency-audit.txt |

İzolyasiya olunmuş əvvəl/sonra nümunələri Tests/Program.cs-dədir: ID-only predicate, DTO projection və parametrli SQL. Digər müdafiələr məhz işləyən API üzərində negativ/pozitiv sınaqlarla yoxlanır; bütün mexanizmlərin ayrıca zəif HTTP versiyası yaradılmayıb.

Mənbələr: OWASP API Security Top 10 https://owasp.org/API-Security/ ; Microsoft JWT https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication ; Npgsql EF Core https://www.npgsql.org/efcore/ ; .NET secrets https://learn.microsoft.com/aspnet/core/security/app-secrets ; PostgreSQL https://www.postgresql.org/docs/17/ ; package audit https://learn.microsoft.com/dotnet/core/tools/dotnet-package-list .
