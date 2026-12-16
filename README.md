# Secure EMR – Visual Studio / LocalDB
C# / ASP.NET Core 8 / EF Core SQL Server / Windows SQL Server Express LocalDB. Only fictional patient data.
1. Visual Studio Installer: ASP.NET and web development, Data storage and processing, .NET 8 SDK, SQL Server Express LocalDB.
2. Open Api/Api.csproj in Visual Studio. View > Terminal, set current directory to EMR_VisualStudio (the folder containing Setup.ps1).
3. Run: sqllocaldb start MSSQLLocalDB
4. Run: powershell -NoProfile -ExecutionPolicy Bypass -File .\Setup.ps1
5. Choose EMR HTTPS profile and press F5, or run: dotnet run --project Api --launch-profile "EMR HTTPS"
6. Open https://localhost:7043/swagger. Find demo passwords: dotnet user-secrets list --project Api. Do not share passwords/keys/screenshots of this output.
7. With API running, open a separate terminal at project root: dotnet run --project Tests
8. Dependency audit: dotnet list Api/Api.csproj package --vulnerable --include-transitive
See docs/API.md and docs/STRIDE.md.

DB tables: Accounts, Patients, Assignments, Records, Revoked, Audit. View > SQL Server Object Explorer > (localdb)\MSSQLLocalDB > Databases > SecureEmrDemo. SELECT TOP 10 [Diagnosis], [Result] FROM dbo.Records; shows ciphertext, not clinical text.

Demo limitation: LocalDB works only on Windows. Connection uses Windows integrated security with a trusted local certificate exception for the DB, not for HTTP. Secrets stored in .NET user secrets, not encrypted; appropriate for local development only. Audit HMAC detects changes, not deletion; owner can change trigger. The code has not been built/run in the current environment, no claimed test results. Original PostgreSQL-based Word and slides must be updated after the actual test results. Full before/after API demonstrations are not yet implemented. Role-based business and resource checks are not a substitute for a separately least-privileged production DB account. Audit failure is logged but not fail-closed. Rate limiting and lockout are demo-grade.
