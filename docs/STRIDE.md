# STRIDE — səviyyə 1 DFD
| ID | Element | Təhdid və nəticə | Risk | Müdafiə | Test / sübut |
|---|---|---|---|---|---|
| S1 | JWT | Saxta token, hesabın ələ keçirilməsi | Yüksək | HS256, issuer/audience/expiry, DB rol | invalid token 401 |
| S2 | Login | Parol təxmini | Yüksək | PBKDF2 PasswordHasher, 5 cəhd, 15 dəq blok, IP limit | yanlış parol 401; bloklama ayrıca yoxlanmalıdır |
| T1 | DB | Şifrəli mətn dəyişməsi | Yüksək | AES-GCM tag, AAD | DB-də ciphertext dəyişmə sınağı planı |
| T2 | Giriş | SQL injection, mass assignment | Yüksək | EF LINQ, DTO, unknown JSON rəddi | manual SQLi, HTTP SQLi/extra field |
| R1 | Audit | Əməliyyatın inkarı, izlərin dəyişməsi | Yüksək | Metadata, HMAC, UPDATE/DELETE trigger | manual HMAC; audit verify |
| I1 | Records | IDOR, başqa həkimin pasiyenti | Kritik | Rol + assignment, birbaşa record ID yoxlaması | manual IDOR; HTTP 403 |
| I2 | DTO | Qeydiyyatçı diaqnozu görür | Kritik | Explicit DTO, ayrı endpoint icazəsi | manual DTO; HTTP key set, 403 |
| I3 | DB / TLS | Tibbi məlumat sızması | Kritik | AES-256-GCM, HTTPS | DB dump və TLS yoxlama planı |
| I4 | Error | Stack trace və token sızması | Yüksək | ProblemDetails, metadata audit, no-store | manual response headers |
| D1 | API | Böyük və çoxlu sorğu | Orta | 64 KiB, 120/min IP | 413/429 manual |
| E1 | RBAC | Admin və qeydiyyatçı klinik məlumat oxuyur | Kritik | RequireRole, deny-by-default group | HTTP 403 |
| E2 | JWT | Logout tokeninin təkrarı | Yüksək | jti revoked DB | HTTP 401 after logout |
