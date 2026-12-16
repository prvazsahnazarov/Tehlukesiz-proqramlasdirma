using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
public record Login([property:Required,StringLength(80)] string Username,[property:Required,StringLength(128)] string Password);
public record NewUser([property:Required,StringLength(80)] string Username,[property:Required,StringLength(128,MinimumLength=12)] string Password,[property:Required] string Role);
public record NewPatient([property:Required,StringLength(120)] string FullName,[property:Required,RegularExpression(@"^\+?[0-9]{7,15}$")] string Phone);
public record AssignmentInput(Guid DoctorId);
public record NewRecord([property:Required,StringLength(2000)] string Diagnosis,[property:Required,StringLength(8000)] string Result);
public record RegistrarDto(Guid Id,string FullName,string Phone);
public record BasicPatientDto(Guid Id,string FullName);
public record UserDto(Guid Id,string Username,string Role);
public record RecordDto(Guid Id,Guid PatientId,Guid DoctorId,string Diagnosis,string Result,DateTime At);
public class Account {public Guid Id{get;set;} public string Username{get;set;}="";public string Role{get;set;}="";public string PasswordHash{get;set;}="";public bool Active{get;set;}=true;public int Failures{get;set;} public DateTime? LockedUntil{get;set;}}
public class Patient {public Guid Id{get;set;}public string Name{get;set;}="";public string Phone{get;set;}="";}
public class Assignment {public Guid PatientId{get;set;}public Guid DoctorId{get;set;}}
public class MedicalRecord {public Guid Id{get;set;}public Guid PatientId{get;set;}public Guid DoctorId{get;set;}public string Diagnosis{get;set;}="";public string Result{get;set;}="";public DateTime At{get;set;}}
public class Revoked {public Guid Id{get;set;}}
public class AuditRow {public Guid Id{get;set;}public DateTime At{get;set;}public string Actor{get;set;}="";public string Role{get;set;}="";public string Action{get;set;}="";public string Resource{get;set;}="";public int Status{get;set;}public string RequestId{get;set;}="";public string Tag{get;set;}="";}
public class EmrDb(DbContextOptions<EmrDb> options):DbContext(options){public DbSet<Account> Accounts=>Set<Account>();public DbSet<Patient> Patients=>Set<Patient>();public DbSet<Assignment> Assignments=>Set<Assignment>();public DbSet<MedicalRecord> Records=>Set<MedicalRecord>();public DbSet<Revoked> Revoked=>Set<Revoked>();public DbSet<AuditRow> Audit=>Set<AuditRow>();protected override void OnModelCreating(ModelBuilder m){m.Entity<Account>().Property(x=>x.Username).HasMaxLength(80);m.Entity<Account>().HasIndex(x=>x.Username).IsUnique();m.Entity<Assignment>().HasKey(x=>new{x.PatientId,x.DoctorId});m.Entity<Assignment>().HasOne<Patient>().WithMany().HasForeignKey(x=>x.PatientId).OnDelete(DeleteBehavior.Restrict);m.Entity<Assignment>().HasOne<Account>().WithMany().HasForeignKey(x=>x.DoctorId).OnDelete(DeleteBehavior.Restrict);m.Entity<MedicalRecord>().HasOne<Patient>().WithMany().HasForeignKey(x=>x.PatientId).OnDelete(DeleteBehavior.Restrict);m.Entity<MedicalRecord>().HasOne<Account>().WithMany().HasForeignKey(x=>x.DoctorId).OnDelete(DeleteBehavior.Restrict);m.Entity<AuditRow>().ToTable("Audit");m.Entity<AuditRow>().HasIndex(x=>x.At);m.Entity<MedicalRecord>().HasIndex(x=>new{x.PatientId,x.At});}}
public class FieldCipher(byte[] key){public string Seal(string value,string aad){var n=RandomNumberGenerator.GetBytes(12);var p=Encoding.UTF8.GetBytes(value);var c=new byte[p.Length];var t=new byte[16];using var aes=new AesGcm(key,16);aes.Encrypt(n,p,c,t,Encoding.UTF8.GetBytes(aad));return "v1:"+Convert.ToBase64String(n.Concat(t).Concat(c).ToArray());}public string Open(string value,string aad){if(!value.StartsWith("v1:"))throw new CryptographicException();var v=Convert.FromBase64String(value[3..]);if(v.Length<28)throw new CryptographicException("Invalid ciphertext");var p=new byte[v.Length-28];using var aes=new AesGcm(key,16);aes.Decrypt(v.AsSpan(0,12),v.AsSpan(28),v.AsSpan(12,16),p,Encoding.UTF8.GetBytes(aad));return Encoding.UTF8.GetString(p);}}
