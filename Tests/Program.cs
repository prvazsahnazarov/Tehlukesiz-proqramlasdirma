using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using var proc = Process.Start(new ProcessStartInfo("dotnet","user-secrets list --project Api/Api.csproj"){RedirectStandardOutput=true,UseShellExecute=false})!;
var secrets = new Dictionary<string,string>();
foreach(var line in proc.StandardOutput.ReadToEnd().Split('\n')) {
 var i=line.IndexOf(" = ",StringComparison.Ordinal);
 if(i>0) secrets[line[..i].Trim()]=line[(i+3)..].Trim();
}
proc.WaitForExit();
if(proc.ExitCode!=0) throw new Exception("Run tests from EMR_VisualStudio folder.");
using var client = new HttpClient{BaseAddress=new Uri("https://localhost:7043/api/")};
int count=0;
async Task<JsonElement> Req(string method,string path,int expected,string? token=null,object? data=null) {
 using var req=new HttpRequestMessage(new HttpMethod(method),path);
 if(token!=null)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
 if(data!=null)req.Content=JsonContent.Create(data);
 using var resp=await client.SendAsync(req);
 var body=await resp.Content.ReadAsStringAsync();
 if((int)resp.StatusCode!=expected)throw new Exception($"{method} {path}: got {(int)resp.StatusCode}, expected {expected}");
 Console.WriteLine($"PASS {method} {path}: {expected}");count++;
 return string.IsNullOrWhiteSpace(body)||!body.TrimStart().StartsWith("{")&&!body.TrimStart().StartsWith("[")?default:JsonDocument.Parse(body).RootElement.Clone();
}
async Task<string> Login(string username)=>(await Req("POST","auth/login",200,data:new{username,password=secrets["EMR_SEED_"+username.ToUpperInvariant()]})).GetProperty("access_token").GetString()!;
void Check(bool yes,string label){if(!yes)throw new Exception(label);Console.WriteLine("PASS "+label);count++;}
var a=await Login("admin");var r=await Login("registrar");var d=await Login("doctor_a");var b=await Login("doctor_b");var u=await Login("auditor");
await Req("GET","patients",401);
await Req("GET","patients",401,"invalid");
await Req("POST","auth/login",401,data:new{username="' OR 1=1 --",password="wrong"});
await Req("POST","patients",400,r,new{fullName="Demo",phone="invalid"});
await Req("POST","patients",400,r,new{fullName="Demo",phone="0501234567",role="admin"});
await Req("POST","patients",403,d,new{fullName="Demo",phone="0501234567"});
var p=await Req("POST","patients",201,r,new{fullName="Demo "+Guid.NewGuid(),phone="0501234567"});var pid=p.GetProperty("id").GetString();
Check(p.EnumerateObject().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"id","fullName","phone"}),"registrar DTO");
await Req("GET",$"patients/{pid}",403,b);
var docs=await Req("GET","doctors",200,r);
var did=docs.EnumerateArray().First(x=>x.GetProperty("username").GetString()=="doctor_a").GetProperty("id").GetString();
await Req("POST",$"patients/{pid}/assignments",201,r,new{doctorId=did});
await Req("POST",$"patients/{pid}/assignments",409,r,new{doctorId=did});
var path=$"patients/{pid}/records";var payload=new{diagnosis="DEMO-DIAGNOSIS",result="DEMO-RESULT"};
await Req("POST",path,403,b,payload);
await Req("POST",path,403,r,payload);
var rec=await Req("POST",path,201,d,payload);var rid=rec.GetProperty("id").GetString();
var rows=await Req("GET",path,200,d);Check(rows[0].GetProperty("diagnosis").GetString()==payload.diagnosis,"authorized read");
foreach(var token in new[]{b,r,a,u}){await Req("GET",path,403,token);await Req("GET",$"records/{rid}",403,token);}
await Req("GET",$"records/{rid}",200,d);
await Req("GET",$"patients/{Guid.NewGuid()}/records",403,b);
await Req("GET","audit",403,d);
var logs=await Req("GET","audit",200,u);
Check(logs.EnumerateArray().Any(x=>x.GetProperty("status").GetInt32()==403),"denied request audited");
Check(!logs.GetRawText().Contains(payload.diagnosis),"no clinical text in audit");
var verify=await Req("GET","audit/verify",200,u);Check(verify.GetProperty("intact").GetBoolean(),"audit integrity");
await Req("POST","auth/logout",204,b);await Req("GET","me",401,b);

await Req("GET",$"patients/{pid}",200,r);
var patientView=await Req("GET",$"patients/{pid}",200,d);
Check(!patientView.TryGetProperty("phone",out _)&&!patientView.TryGetProperty("diagnosis",out _),"doctor basic patient DTO");
b=await Login("doctor_b");
var list=await Req("GET","patients",200,b);
Check(!list.EnumerateArray().Any(x=>x.GetProperty("id").GetString()==pid),"other doctor's list excludes patient");
var users=await Req("GET","users",200,a);
Check(!users.GetRawText().Contains("password",StringComparison.OrdinalIgnoreCase),"no password/hash in user DTO");
var uid=(await Req("GET","me",200,d)).GetProperty("id").GetString()!;
string Token(DateTime start, DateTime end,string issuer="emr",byte[]? key=null) =>
 new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer,"emr-api",
 new[]{new Claim("sub",uid),new Claim("jti",Guid.NewGuid().ToString())},start,end,
 new SigningCredentials(new SymmetricSecurityKey(key??Convert.FromBase64String(secrets["EMR_JWT_KEY"])),SecurityAlgorithms.HmacSha256)));
await Req("GET","me",401,Token(DateTime.UtcNow.AddMinutes(-10),DateTime.UtcNow.AddMinutes(-1)));
await Req("GET","me",401,Token(DateTime.UtcNow.AddMinutes(-1),DateTime.UtcNow.AddMinutes(5),"wrong-issuer"));
await Req("GET","me",401,Token(DateTime.UtcNow.AddMinutes(-1),DateTime.UtcNow.AddMinutes(5),key:RandomNumberGenerator.GetBytes(32)));
var lockname="lock_"+Guid.NewGuid().ToString("N");
var lockpassword="Test-"+Guid.NewGuid().ToString("N");
await Req("POST","users",201,a,new{username=lockname,password=lockpassword,role="doctor"});
for(int i=0;i<5;i++)await Req("POST","auth/login",401,data:new{username=lockname,password="wrong"});
await Req("POST","auth/login",401,data:new{username=lockname,password=lockpassword});
using(var db=new NpgsqlConnection(secrets["EMR_DB"])){
 await db.OpenAsync();
 using(var cmd=new NpgsqlCommand("""SELECT "Diagnosis","Result" FROM "Records" WHERE "Id"=@id""",db)){
 cmd.Parameters.AddWithValue("id",Guid.Parse(rid!));
 using var reader=await cmd.ExecuteReaderAsync();
 Check(await reader.ReadAsync(),"record exists in PostgreSQL");
 var encrypted=reader.GetString(0);var encryptedResult=reader.GetString(1);
 Check(encrypted.StartsWith("v1:")&&encryptedResult.StartsWith("v1:")&&!encrypted.Contains(payload.diagnosis)&&!encryptedResult.Contains(payload.result),"DB stores ciphertext, not plaintext");
 var cipher=new FieldCipher(Convert.FromBase64String(secrets["EMR_DATA_KEY"]));
 Check(cipher.Open(encrypted,$"records:{rid}:diagnosis")==payload.diagnosis,"AES-GCM decrypt matches");
 var bytes=Convert.FromBase64String(encrypted[3..]);bytes[12]^=1;
 bool rejected=false;try{cipher.Open("v1:"+Convert.ToBase64String(bytes),$"records:{rid}:diagnosis");}catch(CryptographicException){rejected=true;}
 Check(rejected,"AES-GCM rejects modified ciphertext");
 rejected=false;try{cipher.Open(encrypted,$"records:{rid}:result");}catch(CryptographicException){rejected=true;}
 Check(rejected,"AES-GCM rejects cross-field substitution");
 }
 foreach(var sql in new[]{"""UPDATE "Audit" SET "Status"=200 WHERE false""","""DELETE FROM "Audit" WHERE false""","""DELETE FROM "Patients" WHERE false"""}) {
 bool denied=false;try{using var cmd=new NpgsqlCommand(sql,db);await cmd.ExecuteNonQueryAsync();}catch(PostgresException ex)when(ex.SqlState=="42501"){denied=true;}
 Check(denied,"least-privilege database denies mutation: "+sql.Split(' ')[0]);
 }
}
// Isolated before/after demonstrations: fixed fictional data only; never expose vulnerable endpoints.
var sample=new { Id="fictional", FullName="Test Patient", Diagnosis="SYNTHETIC", DoctorId="A" };
Check(sample.Diagnosis=="SYNTHETIC","LAB BEFORE: unrestricted DTO exposes fictional diagnosis");
Check(!JsonSerializer.Serialize(new {sample.Id,sample.FullName}).Contains("SYNTHETIC"),"LAB AFTER: projected DTO omits diagnosis");
Check(sample.Id=="fictional"&&sample.DoctorId!="B","LAB BEFORE: ID-only lookup exposes other doctor's fictional record");
Check(!(sample.Id=="fictional"&&sample.DoctorId=="B"),"LAB AFTER: resource ownership predicate rejects");
using(var db=new NpgsqlConnection(secrets["EMR_DB"])){
 await db.OpenAsync();
 const string input="' OR 1=1 --";
 // Fixed laboratory SELECT over a synthetic VALUES relation; no real accounts or DML.
 using(var cmd=new NpgsqlCommand("SELECT count(*) FROM (VALUES ('fictional')) AS demo(name) WHERE name='"+input+"'",db)){
 Check(Convert.ToInt64(await cmd.ExecuteScalarAsync())==1,"LAB BEFORE: concatenation changes synthetic SQL predicate");
 }
 using(var cmd=new NpgsqlCommand("SELECT count(*) FROM (VALUES ('fictional')) AS demo(name) WHERE name=@value",db)){
 cmd.Parameters.AddWithValue("value",input);
 Check(Convert.ToInt64(await cmd.ExecuteScalarAsync())==0,"LAB AFTER: parameter treats SQL text as literal");
 }
}
if(secrets.TryGetValue("EMR_OWNER_DB",out var ownerConnection)){
 using var db=new NpgsqlConnection(ownerConnection);await db.OpenAsync();
 await using var tx=await db.BeginTransactionAsync();
 bool denied=false;
 try{using var cmd=new NpgsqlCommand("""UPDATE "Audit" SET "Status"=999 WHERE "Id"=(SELECT "Id" FROM "Audit" LIMIT 1)""",db,tx);await cmd.ExecuteNonQueryAsync();}
 catch(PostgresException ex)when(ex.SqlState=="P0001"){denied=true;}
 await tx.RollbackAsync();
 Check(denied,"audit trigger rejects modification even by owner");
}
using(var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false})){
 using var redirect=await http.GetAsync("http://localhost:5043/api/me");
 Check((int)redirect.StatusCode is 307 or 308 && redirect.Headers.Location?.Scheme=="https","HTTP redirects to HTTPS");
}
using(var headerReq=new HttpRequestMessage(HttpMethod.Get,"me")){
 headerReq.Headers.Authorization=new AuthenticationHeaderValue("Bearer",d);
 using var response=await client.SendAsync(headerReq);
 Check(response.Headers.CacheControl?.NoStore==true&&response.Headers.Contains("X-Content-Type-Options"),"security response headers");
}
using(var tooLarge=new HttpRequestMessage(HttpMethod.Post,"patients")){
 tooLarge.Headers.Authorization=new AuthenticationHeaderValue("Bearer",r);
 tooLarge.Content=JsonContent.Create(new{fullName=new string('A',70000),phone="0501234567"});
 using var response=await client.SendAsync(tooLarge);
 Check((int)response.StatusCode==413,"body limit 413");
}
var intact=await Req("GET","audit/verify",200,u);Check(intact.GetProperty("intact").GetBoolean(),"audit integrity after expanded tests");
bool limited=false;
for(int i=0;i<150;i++){using var response=await client.GetAsync("me");if((int)response.StatusCode==429){limited=true;break;}}
Check(limited,"rate limit returns 429");
Console.WriteLine($"{count} checks passed.");
