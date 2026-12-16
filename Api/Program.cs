using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var b = WebApplication.CreateBuilder(args.Where(a=>a!="--init"&&a!="--bootstrap").ToArray());
string Secret(string name) => b.Configuration[name] ?? throw new InvalidOperationException($"Missing {name}");
byte[] Key(string name) { var k = Convert.FromBase64String(Secret(name)); if(k.Length != 32) throw new InvalidOperationException("Key must be 32 bytes"); return k; }
// Bootstrap is a local maintenance command, never an HTTP endpoint.
if(args.Contains("--bootstrap"))
{
    if(!b.Environment.IsDevelopment()) throw new InvalidOperationException("Bootstrap requires Development");
    var admin = new Npgsql.NpgsqlConnectionStringBuilder(Secret("EMR_OWNER_DB")) { Database = "postgres" };
    var runtime = new Npgsql.NpgsqlConnectionStringBuilder(Secret("EMR_DB"));
    var password = runtime.Password ?? "";
    if(runtime.Username!="emr_app" || runtime.Database!="secure_emr" || password.Length!=64 || !password.All(Uri.IsHexDigit))
        throw new InvalidOperationException("Invalid demo database configuration");
    await using var connection = new Npgsql.NpgsqlConnection(admin.ConnectionString);
    await connection.OpenAsync();
    async Task<object?> Execute(string sql){await using var command=new Npgsql.NpgsqlCommand(sql,connection);return await command.ExecuteScalarAsync();}
    if(await Execute("SELECT 1 FROM pg_roles WHERE rolname='emr_app'") is null)
        await Execute($"CREATE ROLE emr_app LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE");
    if(await Execute("SELECT 1 FROM pg_database WHERE datname='secure_emr'") is null)
        await Execute("CREATE DATABASE secure_emr");
    await Execute("REVOKE CONNECT ON DATABASE secure_emr FROM PUBLIC");
    await Execute("GRANT CONNECT ON DATABASE secure_emr TO emr_app");
    return;
}
var jwtKey = new SymmetricSecurityKey(Key("EMR_JWT_KEY"));
var cipher = new FieldCipher(Key("EMR_DATA_KEY"));
var auditKey = Key("EMR_AUDIT_KEY");
b.Services.AddSingleton(cipher);
b.Services.AddDbContext<EmrDb>(o => o.UseNpgsql(Secret("EMR_DB")));
b.Services.AddSingleton<PasswordHasher<Account>>();
b.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
b.Services.AddProblemDetails();
b.Services.Configure<RouteHandlerOptions>(o=>o.ThrowOnBadRequest=false);
b.Services.AddHttpsRedirection(o=>o.HttpsPort=7043);
b.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 65536);
b.Services.AddRateLimiter(o => { o.RejectionStatusCode=429; o.GlobalLimiter=PartitionedRateLimiter.Create<HttpContext,string>(c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit=120, Window=TimeSpan.FromMinutes(1), QueueLimit=0 })); });
b.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => {
 o.MapInboundClaims=false; o.TokenValidationParameters=new TokenValidationParameters { ValidateIssuer=true, ValidIssuer="emr", ValidateAudience=true, ValidAudience="emr-api", ValidateLifetime=true, RequireExpirationTime=true, RequireSignedTokens=true, ValidateIssuerSigningKey=true, IssuerSigningKey=jwtKey, ValidAlgorithms=new[]{SecurityAlgorithms.HmacSha256}, ClockSkew=TimeSpan.Zero, NameClaimType="sub", RoleClaimType="role" };
 o.Events=new JwtBearerEvents { OnTokenValidated=async c => { var db=c.HttpContext.RequestServices.GetRequiredService<EmrDb>(); var p=c.Principal!; if(!Guid.TryParse(p.FindFirstValue("sub"),out var id) || !Guid.TryParse(p.FindFirstValue("jti"),out var jti)){c.Fail("Invalid token");return;} var u=await db.Accounts.FindAsync(id); if(u is null || !u.Active || await db.Revoked.AnyAsync(x=>x.Id==jti)){c.Fail("Invalid token");return;} c.Principal=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim("sub",id.ToString()),new Claim("jti",jti.ToString()),new Claim("role",u.Role)},"Bearer","sub","role")); } };
});
b.Services.AddAuthorization();
b.Services.AddEndpointsApiExplorer(); b.Services.AddSwaggerGen(o=> {o.SwaggerDoc("v1",new OpenApiInfo{Title="Secure EMR API",Version="v1"}); o.AddSecurityDefinition("Bearer",new OpenApiSecurityScheme{Type=SecuritySchemeType.Http,Scheme="bearer",BearerFormat="JWT"}); o.AddSecurityRequirement(new OpenApiSecurityRequirement{{new OpenApiSecurityScheme{Reference=new OpenApiReference{Type=ReferenceType.SecurityScheme,Id="Bearer"}},Array.Empty<string>()}});});
var app=b.Build();
app.UseExceptionHandler();
app.UseHsts(); app.UseHttpsRedirection();
app.Use(async (c,next)=>{c.Response.Headers["Cache-Control"]="no-store";c.Response.Headers["X-Content-Type-Options"]="nosniff";c.Response.Headers["X-Frame-Options"]="DENY";await next();});
// Public UI assets contain no credentials or medical data; API remains authenticated.
app.Use(async (c,next)=>{
    if(!c.Request.Path.StartsWithSegments("/api") && !c.Request.Path.StartsWithSegments("/swagger"))
        c.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
// Audit metadata only; never log bodies, tokens or clinical text.
app.Use(async (c,next)=> { if(!c.Request.Path.StartsWithSegments("/api")){await next();return;} try{await next();} catch {c.Response.StatusCode=500;throw;} finally {try{var db=c.RequestServices.GetRequiredService<EmrDb>(); db.ChangeTracker.Clear(); var path=(c.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint)?.RoutePattern.RawText ?? "unmatched"; var resource=string.Join(",",c.Request.RouteValues.Values.Select(v=>Guid.TryParse(v?.ToString(),out var g)?g.ToString():"")); var a=new AuditRow{Id=Guid.NewGuid(),At=UtcMicroseconds(),Actor=c.User.FindFirstValue("sub")??"anonymous",Role=c.User.FindFirstValue("role")??"none",Action=c.Request.Method+" "+path,Resource=resource,Status=c.Response.StatusCode,RequestId=c.TraceIdentifier}; a.Tag=AuditTag(a,auditKey); db.Audit.Add(a);await db.SaveChangesAsync();}catch(Exception){app.Logger.LogError("Audit write failed: {RequestId}",c.TraceIdentifier);}} });
app.Use(async (c,next)=>{try{await next();}catch(Microsoft.AspNetCore.Http.BadHttpRequestException ex) when(!c.Response.HasStarted){c.Response.StatusCode=ex.StatusCode;}});
app.UseRateLimiter(); app.UseAuthorization();
app.Use(async (c,next)=>{try{await next();}catch(DbUpdateException ex) when(ex.InnerException is Npgsql.PostgresException { SqlState: "23505" } && !c.Response.HasStarted){c.Response.StatusCode=409;}});
if(app.Environment.IsDevelopment()){app.UseSwagger();app.UseSwaggerUI();}
// Explicit initialization only; use a separate migration identity in production.
if(args.Contains("--init")) { if(!app.Environment.IsDevelopment()) throw new InvalidOperationException("Initialization requires Development"); using var scope=app.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<EmrDb>();await db.Database.EnsureCreatedAsync();await db.Database.ExecuteSqlRawAsync("""
CREATE OR REPLACE FUNCTION emr_audit_immutable() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'audit is append-only'; END; $$;
DROP TRIGGER IF EXISTS audit_immutable ON "Audit";
CREATE TRIGGER audit_immutable BEFORE UPDATE OR DELETE ON "Audit" FOR EACH ROW EXECUTE FUNCTION emr_audit_immutable();
"""); var h=scope.ServiceProvider.GetRequiredService<PasswordHasher<Account>>(); if(!await db.Accounts.AnyAsync()){foreach(var (name,role) in new[]{("admin","admin"),("registrar","registrar"),("doctor_a","doctor"),("doctor_b","doctor"),("auditor","auditor")}){var password=Secret("EMR_SEED_"+name.ToUpperInvariant());if(password.Length<12)throw new InvalidOperationException("Seed password too short");var u=new Account{Id=Guid.NewGuid(),Username=name,Role=role};u.PasswordHash=h.HashPassword(u,password);db.Accounts.Add(u);}await db.SaveChangesAsync();} if(b.Configuration["EMR_GRANT_APP"]=="1"){await db.Database.ExecuteSqlRawAsync("""
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO emr_app;
GRANT SELECT ON ALL TABLES IN SCHEMA public TO emr_app;
GRANT INSERT, UPDATE ON "Accounts" TO emr_app;
GRANT INSERT ON "Patients", "Assignments", "Records", "Revoked", "Audit" TO emr_app;
""");} return; }
var api=app.MapGroup("/api").RequireAuthorization();
api.MapPost("/auth/login",async (Login x,EmrDb db,PasswordHasher<Account> h)=>{if(!Valid(x))return Results.BadRequest();await using var tx=await db.Database.BeginTransactionAsync();var u=(await db.Accounts.FromSqlInterpolated($"""SELECT * FROM "Accounts" WHERE "Username" = {x.Username.Trim().ToLowerInvariant()} FOR UPDATE""").ToListAsync()).SingleOrDefault();if(u is null || !u.Active || (u.LockedUntil.HasValue && u.LockedUntil.Value>DateTime.UtcNow))return Results.Unauthorized();if(h.VerifyHashedPassword(u,u.PasswordHash,x.Password)==PasswordVerificationResult.Failed){u.Failures++;if(u.Failures>=5){u.LockedUntil=DateTime.UtcNow.AddMinutes(15);u.Failures=0;}await db.SaveChangesAsync();await tx.CommitAsync();return Results.Unauthorized();}u.Failures=0;u.LockedUntil=null;await db.SaveChangesAsync();await tx.CommitAsync();var token=new JwtSecurityToken("emr","emr-api",new[]{new Claim("sub",u.Id.ToString()),new Claim("jti",Guid.NewGuid().ToString())},DateTime.UtcNow,DateTime.UtcNow.AddMinutes(15),new SigningCredentials(jwtKey,SecurityAlgorithms.HmacSha256));return Results.Ok(new{access_token=new JwtSecurityTokenHandler().WriteToken(token),expires_in=900});}).AllowAnonymous();
api.MapPost("/auth/logout",async (ClaimsPrincipal p,EmrDb db)=>{db.Revoked.Add(new Revoked{Id=Guid.Parse(p.FindFirstValue("jti")!)});await db.SaveChangesAsync();return Results.NoContent();});
api.MapGet("/me",(ClaimsPrincipal p)=>Results.Ok(new{id=Uid(p),role=p.FindFirstValue("role")}));
api.MapPost("/users",async (NewUser x,EmrDb db,PasswordHasher<Account> h)=>{if(!Valid(x)||!new[]{"admin","registrar","doctor","auditor"}.Contains(x.Role))return Results.BadRequest();if(await db.Accounts.AnyAsync(a=>a.Username==x.Username.Trim().ToLowerInvariant()))return Results.Conflict();var u=new Account{Id=Guid.NewGuid(),Username=x.Username.Trim().ToLowerInvariant(),Role=x.Role};u.PasswordHash=h.HashPassword(u,x.Password);db.Accounts.Add(u);await db.SaveChangesAsync();return Results.Created($"/api/users/{u.Id}",new UserDto(u.Id,u.Username,u.Role));}).RequireAuthorization(p=>p.RequireRole("admin"));
api.MapGet("/users",async (EmrDb db)=>await db.Accounts.OrderBy(x=>x.Username).Take(100).Select(x=>new UserDto(x.Id,x.Username,x.Role)).ToListAsync()).RequireAuthorization(p=>p.RequireRole("admin"));
api.MapGet("/doctors",async (EmrDb db)=>await db.Accounts.Where(x=>x.Role=="doctor"&&x.Active).Select(x=>new {x.Id,x.Username}).ToListAsync()).RequireAuthorization(p=>p.RequireRole("admin","registrar"));
api.MapPost("/patients",async (NewPatient x,EmrDb db)=>{if(!Valid(x))return Results.BadRequest();var id=Guid.NewGuid();var p=new Patient{Id=id,Name=cipher.Seal(x.FullName,$"patients:{id}:name"),Phone=cipher.Seal(x.Phone,$"patients:{id}:phone")};db.Patients.Add(p);await db.SaveChangesAsync();return Results.Created($"/api/patients/{id}",new RegistrarDto(id,x.FullName,x.Phone));}).RequireAuthorization(p=>p.RequireRole("registrar"));
api.MapGet("/patients",async (ClaimsPrincipal u,EmrDb db)=>{var doctor=Uid(u);var q=db.Patients.AsNoTracking();if(u.IsInRole("doctor"))q=q.Where(p=>db.Assignments.Any(a=>a.PatientId==p.Id&&a.DoctorId==doctor));var rows=await q.OrderBy(p=>p.Id).Take(100).ToListAsync();return Results.Ok(rows.Select(p=>PatientView(p,u,cipher)));}).RequireAuthorization(p=>p.RequireRole("registrar","doctor","admin"));
api.MapGet("/patients/{id:guid}",async (Guid id,ClaimsPrincipal u,EmrDb db)=>{if(u.IsInRole("doctor")&&!await Assigned(db,id,Uid(u)))return Results.Forbid();var p=await db.Patients.FindAsync(id);return p is null?Results.NotFound():Results.Ok(PatientView(p,u,cipher));}).RequireAuthorization(p=>p.RequireRole("registrar","doctor","admin"));
api.MapPost("/patients/{id:guid}/assignments",async (Guid id,AssignmentInput x,EmrDb db)=>{if(x.DoctorId==Guid.Empty)return Results.BadRequest();if(!await db.Patients.AnyAsync(p=>p.Id==id)||!await db.Accounts.AnyAsync(u=>u.Id==x.DoctorId&&u.Role=="doctor"&&u.Active))return Results.BadRequest();if(await Assigned(db,id,x.DoctorId))return Results.Conflict();db.Assignments.Add(new Assignment{PatientId=id,DoctorId=x.DoctorId});await db.SaveChangesAsync();return Results.StatusCode(201);}).RequireAuthorization(p=>p.RequireRole("registrar","admin"));
api.MapPost("/patients/{id:guid}/records",async (Guid id,NewRecord x,ClaimsPrincipal u,EmrDb db)=>{if(!await Assigned(db,id,Uid(u)))return Results.Forbid();if(!Valid(x))return Results.BadRequest();var rid=Guid.NewGuid();var r=new MedicalRecord{Id=rid,PatientId=id,DoctorId=Uid(u),Diagnosis=cipher.Seal(x.Diagnosis,$"records:{rid}:diagnosis"),Result=cipher.Seal(x.Result,$"records:{rid}:result"),At=DateTime.UtcNow};db.Records.Add(r);await db.SaveChangesAsync();return Results.Created($"/api/records/{rid}",RecordView(r,cipher));}).RequireAuthorization(p=>p.RequireRole("doctor"));
api.MapGet("/patients/{id:guid}/records",async (Guid id,ClaimsPrincipal u,EmrDb db)=>{if(!await Assigned(db,id,Uid(u)))return Results.Forbid();var rows=await db.Records.Where(r=>r.PatientId==id).OrderByDescending(r=>r.At).Take(100).ToListAsync();return Results.Ok(rows.Select(r=>RecordView(r,cipher)));}).RequireAuthorization(p=>p.RequireRole("doctor"));
api.MapGet("/records/{id:guid}",async (Guid id,ClaimsPrincipal u,EmrDb db)=>{var doctor=Uid(u);var r=await db.Records.SingleOrDefaultAsync(r=>r.Id==id&&db.Assignments.Any(a=>a.PatientId==r.PatientId&&a.DoctorId==doctor));return r is null?Results.Forbid():Results.Ok(RecordView(r,cipher));}).RequireAuthorization(p=>p.RequireRole("doctor"));
api.MapGet("/audit",async (EmrDb db)=>await db.Audit.AsNoTracking().OrderByDescending(a=>a.At).Take(100).Select(a=>new{a.Id,a.At,a.Actor,a.Role,a.Action,a.Resource,a.Status,a.RequestId}).ToListAsync()).RequireAuthorization(p=>p.RequireRole("auditor"));
api.MapGet("/audit/verify",async (EmrDb db)=>{var rows=await db.Audit.AsNoTracking().ToListAsync();return Results.Ok(new{intact=rows.All(a=>CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a.Tag),Encoding.ASCII.GetBytes(AuditTag(a,auditKey)))),count=rows.Count});}).RequireAuthorization(p=>p.RequireRole("auditor"));
app.Run();
static DateTime UtcMicroseconds(){var now=DateTime.UtcNow;return new DateTime(now.Ticks-now.Ticks%10,DateTimeKind.Utc);}
static bool Valid(object x)=>Validator.TryValidateObject(x,new ValidationContext(x),null,true);
static Guid Uid(ClaimsPrincipal p)=>Guid.Parse(p.FindFirstValue("sub")!);
static Task<bool> Assigned(EmrDb db,Guid id,Guid doctor)=>db.Assignments.AnyAsync(a=>a.PatientId==id&&a.DoctorId==doctor);
static object PatientView(Patient p,ClaimsPrincipal u,FieldCipher c)=>u.IsInRole("registrar")?new RegistrarDto(p.Id,c.Open(p.Name,$"patients:{p.Id}:name"),c.Open(p.Phone,$"patients:{p.Id}:phone")):new BasicPatientDto(p.Id,c.Open(p.Name,$"patients:{p.Id}:name"));
static RecordDto RecordView(MedicalRecord r,FieldCipher c)=>new(r.Id,r.PatientId,r.DoctorId,c.Open(r.Diagnosis,$"records:{r.Id}:diagnosis"),c.Open(r.Result,$"records:{r.Id}:result"),r.At);
static string AuditTag(AuditRow a,byte[] key)=>Convert.ToHexString(HMACSHA256.HashData(key,Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new{a.Id,At=a.At.Ticks,a.Actor,a.Role,a.Action,a.Resource,a.Status,a.RequestId}))));
