# Məlumat axını diaqramı

Səviyyə 0: Registrar, doktor, admin və auditor HTTPS ilə EMR API-yə müraciət edir. API nəticəni rola görə qaytarır.

Səviyyə 1: docs/dfd.png (mənbə: dfd.dot). Swagger müştərisi JWT alır; autentifikasiya tokeni yoxlayır və Accounts/Revoked cədvəllərinə müraciət edir. Avtorizasiya rol və Assignments əlaqəsini yoxlayır. Pasiyent və tibbi qeyd prosesi AES-GCM vasitəsilə şifrəli məlumatı PostgreSQL-ə yazır. DTO yalnız icazəli sahələri çıxarır. Audit metadata-nı imzalayıb yazır.

Etibar sərhədləri: müştəri/API (HTTPS, JWT), API/DB (lokal TCP, SCRAM, runtime DB rolu), API/User Secrets (açarlar mənbə kodundan kənar, development). Production üçün DB TLS və ayrıca secrets vault tələb olunur.

## ERD
- Accounts (Id PK, Username unique, Role, Active, PasswordHash, Failures, LockedUntil)
- Patients (Id PK, Name, Phone — ciphertext)
- Assignments (PatientId FK, DoctorId FK; composite PK)
- Records (Id PK, PatientId FK, DoctorId FK, Diagnosis, Result ciphertext, At)
- Revoked (Id PK, JWT jti)
- Audit (Id PK, At, Actor, Role, Action, Resource, Status, RequestId, Tag)
Accounts və Patients arasında çoxdan-çoxa əlaqə Assignments ilə. Records hər pasiyent və həkimə istinad edir. Audit metadata saxlayır.
