using Fenix.Application;
using Fenix.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
var b=WebApplication.CreateBuilder(args);
var connection=b.Configuration["SQL_CONNECTION"];
var demo=b.Configuration["DATABASE_PROVIDER"]=="SQLite";
if(!demo && string.IsNullOrWhiteSpace(connection))throw new InvalidOperationException("SQL_CONNECTION required");
var key=b.Configuration["ADMIN_KEY"]??"";
if(key.Length<32)throw new InvalidOperationException("ADMIN_KEY must be at least 32 characters");
b.Services.AddDbContext<Store>(o=>{if(demo)o.UseSqlite(b.Configuration["SQLITE_CONNECTION"]??"Data Source=/tmp/fenixerp.db");else o.UseSqlServer(connection!);});
b.Services.AddScoped<ITenantRepository>(s=>s.GetRequiredService<Store>());
b.Services.AddScoped<IUnitOfWork>(s=>s.GetRequiredService<Store>());
b.Services.AddScoped<TenantCommands>();b.Services.AddScoped<TenantQueries>();
b.Services.AddProblemDetails();
var app=b.Build();app.UseExceptionHandler();
app.UseDefaultFiles();app.UseStaticFiles();
app.Use(async(ctx,next)=>{
 if(ctx.Request.Path.StartsWithSegments("/api")){
 var provided=ctx.Request.Headers["X-Admin-Key"].ToString();
 if(!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key),Encoding.UTF8.GetBytes(provided))){ctx.Response.StatusCode=401;return;}
 }
 try{await next();}catch(DbUpdateException e) when((e.InnerException is SqlException sql && sql.Number is 2601 or 2627) || (e.InnerException is SqliteException sq && sq.SqliteExtendedErrorCode is 2067 or 1555)){ctx.Response.StatusCode=409;await ctx.Response.WriteAsJsonAsync(new {error="Tenant code already exists"});}
});
using(var scope=app.Services.CreateScope()){await scope.ServiceProvider.GetRequiredService<Store>().Database.EnsureCreatedAsync();}
app.MapGet("/health",async(Store db,CancellationToken ct)=>await db.Database.CanConnectAsync(ct)?Results.Ok():Results.StatusCode(503));
var g=app.MapGroup("/api/tenants");
g.MapGet("/",async(TenantQueries q,CancellationToken ct,int skip=0,int take=50)=>Results.Ok(await q.List(Math.Max(0,skip),Math.Clamp(take,1,100),ct)));
g.MapGet("/{id:guid}",async(Guid id,TenantQueries q,CancellationToken ct)=>await q.Find(id,ct) is {} t?Results.Ok(t):Results.NotFound());
g.MapPost("/",async(TenantInput input,TenantCommands c,CancellationToken ct)=>{if(!TenantCommands.Valid(input))return Results.BadRequest();var t=await c.Create(input,ct);return Results.Created($"/api/tenants/{t.Id}",t);});
g.MapPut("/{id:guid}",async(Guid id,TenantInput input,TenantCommands c,CancellationToken ct)=>!TenantCommands.Valid(input)?Results.BadRequest():await c.Update(id,input,ct) is {} t?Results.Ok(t):Results.NotFound());
g.MapDelete("/{id:guid}",async(Guid id,TenantCommands c,CancellationToken ct)=>await c.Delete(id,ct)?Results.NoContent():Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();