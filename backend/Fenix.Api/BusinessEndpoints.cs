using Fenix.Domain;
using Fenix.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;

public static class BusinessEndpoints {
 static readonly HashSet<string> Kinds = ["companies","branches","categories","products","customers","suppliers","warehouses","units","payment-methods","tax-categories"];
 static async Task<bool> Allowed(Store db, ClaimsPrincipal user, Guid tenantId, string kind, CancellationToken ct) =>
   Kinds.Contains(kind) && Guid.TryParse(user.FindFirstValue("sub"),out var owner) &&
   await db.Tenants.AnyAsync(t=>t.Id==tenantId && t.OwnerUserId==owner && t.IsActive,ct);
 static bool Valid(Input x) => !string.IsNullOrWhiteSpace(x.Name) && x.Name.Trim().Length<=120 &&
   !string.IsNullOrWhiteSpace(x.Code) && x.Code.Trim().Length<=40 && (x.Details?.Length??0)<=500;
 static void Apply(BusinessRecord r,Input x) {r.Name=x.Name.Trim();r.Code=x.Code.Trim().ToUpperInvariant();r.Details=x.Details??"";r.IsActive=x.IsActive;}
 static bool Duplicate(DbUpdateException e) => e.InnerException is SqliteException s && s.SqliteExtendedErrorCode is 2067 or 1555 || e.InnerException is SqlException q && q.Number is 2601 or 2627;
 public record Input(string Name,string Code,string? Details,bool IsActive);
 public static void Map(WebApplication app) {
 var g=app.MapGroup("/api/tenants/{tenantId:guid}/business/{kind}").RequireAuthorization();
 g.MapGet("/",async Task<IResult>(Guid tenantId,string kind,Store db,ClaimsPrincipal user,CancellationToken ct,int skip=0,int take=100)=>{
 if(!await Allowed(db,user,tenantId,kind,ct))return Results.NotFound();
 return Results.Ok(await db.BusinessRecords.AsNoTracking().Where(x=>x.TenantId==tenantId&&x.Kind==kind).OrderBy(x=>x.Code).Skip(Math.Max(0,skip)).Take(Math.Clamp(take,1,100)).ToListAsync(ct));});
 g.MapPost("/",async Task<IResult>(Guid tenantId,string kind,Input input,Store db,ClaimsPrincipal user,CancellationToken ct)=>{
 if(!await Allowed(db,user,tenantId,kind,ct))return Results.NotFound();
 if(!Valid(input))return Results.BadRequest(new {error="Name and code required; check field lengths."});
 var row=new BusinessRecord{TenantId=tenantId,Kind=kind};Apply(row,input);db.BusinessRecords.Add(row);
 try{await db.SaveChangesAsync(ct);}catch(DbUpdateException e) when(Duplicate(e)){return Results.Conflict(new {error="Duplicate code."});}
 return Results.Created($"/api/tenants/{tenantId}/business/{kind}/{row.Id}",row);});
 g.MapGet("/{id:guid}",async Task<IResult>(Guid tenantId,string kind,Guid id,Store db,ClaimsPrincipal user,CancellationToken ct)=>{
 if(!await Allowed(db,user,tenantId,kind,ct))return Results.NotFound();
 var row=await db.BusinessRecords.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id&&x.TenantId==tenantId&&x.Kind==kind,ct);
 return row==null?Results.NotFound():Results.Ok(row);});
 g.MapPut("/{id:guid}",async Task<IResult>(Guid tenantId,string kind,Guid id,Input input,Store db,ClaimsPrincipal user,CancellationToken ct)=>{
 if(!await Allowed(db,user,tenantId,kind,ct))return Results.NotFound();
 if(!Valid(input))return Results.BadRequest(new {error="Invalid fields."});
 var row=await db.BusinessRecords.SingleOrDefaultAsync(x=>x.Id==id&&x.TenantId==tenantId&&x.Kind==kind,ct);if(row==null)return Results.NotFound();
 Apply(row,input);try{await db.SaveChangesAsync(ct);}catch(DbUpdateException e) when(Duplicate(e)){return Results.Conflict(new {error="Duplicate code."});}return Results.Ok(row);});
 g.MapDelete("/{id:guid}",async Task<IResult>(Guid tenantId,string kind,Guid id,Store db,ClaimsPrincipal user,CancellationToken ct)=>{
 if(!await Allowed(db,user,tenantId,kind,ct))return Results.NotFound();
 var row=await db.BusinessRecords.SingleOrDefaultAsync(x=>x.Id==id&&x.TenantId==tenantId&&x.Kind==kind,ct);if(row==null)return Results.NotFound();
 db.BusinessRecords.Remove(row);await db.SaveChangesAsync(ct);return Results.NoContent();});
 }
}