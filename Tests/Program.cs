using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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
Console.WriteLine($"{count} checks passed.");
