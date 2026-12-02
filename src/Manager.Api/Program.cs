using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Globalization;
var b = WebApplication.CreateBuilder(args);
var connection = b.Configuration.GetConnectionString("Manager");
if (string.IsNullOrWhiteSpace(connection)) throw new InvalidOperationException("Set ConnectionStrings__Manager.");
var sql = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection);
if (!string.Equals(sql.InitialCatalog, "ManagerStandalone", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(sql.AttachDBFilename))
    throw new InvalidOperationException("The Manager API requires the dedicated ManagerStandalone database.");
var adminGroup = b.Configuration["Manager:AdminGroup"];
if (string.IsNullOrWhiteSpace(adminGroup)) throw new InvalidOperationException("Set Manager__AdminGroup.");
b.Services.AddDbContext<ManagerDb>(o => o.UseSqlServer(connection));
b.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
b.Services.AddAuthorization(o => { o.AddPolicy("Admin", p => p.RequireRole(adminGroup)); });
var app = b.Build();
app.UseAuthentication();
app.UseAuthorization();
// Require a non-simple custom header on state-changing requests to prevent browser CSRF.
app.Use(async (ctx,next) => {
 if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && ctx.Request.Headers["X-Manager-Request"] != "1") { ctx.Response.StatusCode=400; return; }
 await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
var api = app.MapGroup("/api").RequireAuthorization();
bool Admin(ClaimsPrincipal u) => u.IsInRole(adminGroup);
string UserCode(ClaimsPrincipal u) => u.Identity?.Name ?? "";
api.MapGet("/me",(ClaimsPrincipal u)=> new { name=UserCode(u), admin=Admin(u) });
api.MapGet("/projects", async (ManagerDb db, ClaimsPrincipal u) => {
 var user=UserCode(u); var admin=Admin(u);
 return await db.Projects.AsNoTracking().Where(p=>admin || p.Owner==user || db.Tasks.Any(t=>t.ProjectId==p.Id && t.Owner==user)).OrderBy(p=>p.Name).ToListAsync();
});
api.MapPost("/projects", async (ProjectInput input, ManagerDb db) => {
 if(string.IsNullOrWhiteSpace(input.Name)||string.IsNullOrWhiteSpace(input.Owner)) return Results.BadRequest("Name and owner required");
 var p=new Project {Name=input.Name.Trim(),Owner=input.Owner.Trim(),Department=input.Department??"",Domain=input.Domain??""}; db.Projects.Add(p); await db.SaveChangesAsync(); return Results.Ok(p);
}).RequireAuthorization("Admin");
api.MapGet("/tasks", async (ManagerDb db, ClaimsPrincipal u) => {
 var user=UserCode(u); var admin=Admin(u);
 return await db.Tasks.AsNoTracking().Where(t=>admin||t.Owner==user||db.Projects.Any(p=>p.Id==t.ProjectId&&p.Owner==user)).OrderBy(t=>t.Deadline).ToListAsync();
});
api.MapPost("/tasks", async (TaskInput input, ManagerDb db) => {
 if(!Valid(input)||!await db.Projects.AnyAsync(p=>p.Id==input.ProjectId)) return Results.BadRequest("Invalid task");
 var t=new WorkTask {ProjectId=input.ProjectId}; Apply(t,input); db.Tasks.Add(t); await db.SaveChangesAsync(); return Results.Ok(t);
}).RequireAuthorization("Admin");
api.MapPut("/tasks/{id:int}",async (int id, TaskInput input, ManagerDb db, ClaimsPrincipal u) => {
 var t=await db.Tasks.FindAsync(id); if(t==null)return Results.NotFound();
 if(!Admin(u))return Results.Forbid();
 if(!Valid(input)||!await db.Projects.AnyAsync(p=>p.Id==input.ProjectId))return Results.BadRequest("Invalid task");
 Apply(t,input);t.ProjectId=input.ProjectId;await db.SaveChangesAsync();return Results.Ok(t);
});
api.MapPost("/tasks/{id:int}/progress",async (int id, ProgressInput input, ManagerDb db, ClaimsPrincipal u) => {
 var t=await db.Tasks.FindAsync(id); if(t==null)return Results.NotFound();
 if(!Admin(u)&&t.Owner!=UserCode(u))return Results.Forbid();
 if(input.Progress<0||input.Progress>100||string.IsNullOrWhiteSpace(input.Note))return Results.BadRequest("Progress and note required");
 t.Progress=input.Progress;t.ExecutionDate=input.Progress==100?DateTime.UtcNow.Date:null;
 db.Activities.Add(new Activity{TaskId=id,User=UserCode(u),Note=input.Note,Progress=input.Progress,CreatedAt=DateTime.UtcNow});
 await db.SaveChangesAsync();return Results.Ok(t);
});
api.MapGet("/tasks/{id:int}/activities",async(int id,ManagerDb db,ClaimsPrincipal u)=>{
 var t=await db.Tasks.FindAsync(id);if(t==null)return Results.NotFound();
 if(!Admin(u)&&t.Owner!=UserCode(u)&&!await db.Projects.AnyAsync(p=>p.Id==t.ProjectId&&p.Owner==UserCode(u)))return Results.Forbid();
 return Results.Ok(await db.Activities.AsNoTracking().Where(a=>a.TaskId==id).OrderByDescending(a=>a.CreatedAt).ToListAsync());
});
api.MapDelete("/tasks/{id:int}",async(int id,ManagerDb db)=>{
 var t=await db.Tasks.FindAsync(id);if(t==null)return Results.NotFound();
 db.Activities.RemoveRange(db.Activities.Where(a=>a.TaskId==id));db.Tasks.Remove(t);await db.SaveChangesAsync();return Results.NoContent();
}).RequireAuthorization("Admin");
api.MapGet("/meetings",async(ManagerDb db)=>await db.Meetings.AsNoTracking().OrderBy(m=>m.Date).ToListAsync()).RequireAuthorization("Admin");
api.MapPost("/meetings",async(MeetingInput i,ManagerDb db)=>{
 if(string.IsNullOrWhiteSpace(i.Title))return Results.BadRequest("Title required");
 var m=new Meeting{Title=i.Title,Date=i.Date,Resolution=i.Resolution??""};db.Meetings.Add(m);await db.SaveChangesAsync();return Results.Ok(m);
}).RequireAuthorization("Admin");
app.MapFallbackToFile("index.html").RequireAuthorization();
if(args.Contains("--init-db")) { using var scope=app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<ManagerDb>();
 if (!await db.Database.EnsureCreatedAsync()) {
   await db.Projects.AsNoTracking().Take(1).ToListAsync();
   await db.Tasks.AsNoTracking().Take(1).ToListAsync();
   await db.Activities.AsNoTracking().Take(1).ToListAsync();
   await db.Meetings.AsNoTracking().Take(1).ToListAsync();
 }
 Console.WriteLine("ManagerStandalone database ready.");
 return; }
app.Run();
static bool Valid(TaskInput i)=> !string.IsNullOrWhiteSpace(i.Title)&&!string.IsNullOrWhiteSpace(i.Owner)&&i.Progress>=0&&i.Progress<=100&&(!i.StartDate.HasValue||!i.Deadline.HasValue||i.StartDate<=i.Deadline)&&(!i.ExecutionDate.HasValue||i.ExecutionDate.Value.Date<=DateTime.UtcNow.Date);
static void Apply(WorkTask t,TaskInput i){t.Title=i.Title.Trim();t.Owner=i.Owner.Trim();t.Description=i.Description??"";t.StartDate=i.StartDate;t.Deadline=i.Deadline;t.ExecutionDate=i.ExecutionDate;t.Progress=i.Progress;}
record ProjectInput(string Name,string Owner,string? Department,string? Domain);
record TaskInput(int ProjectId,string Title,string Owner,string? Description,DateTime? StartDate,DateTime? Deadline,DateTime? ExecutionDate,int Progress);
record ProgressInput(int Progress,string Note);
record MeetingInput(string Title,DateTime Date,string? Resolution);
class Project {public int Id{get;set;} public string Name{get;set;}="";public string Owner{get;set;}="";public string Department{get;set;}="";public string Domain{get;set;}="";}
class WorkTask {public int Id{get;set;} public int ProjectId{get;set;} public string Title{get;set;}="";public string Owner{get;set;}="";public string Description{get;set;}="";public DateTime? StartDate{get;set;} public DateTime? Deadline{get;set;} public DateTime? ExecutionDate{get;set;} public int Progress{get;set;}}
class Activity {public int Id{get;set;}public int TaskId{get;set;}public string User{get;set;}="";public string Note{get;set;}="";public int Progress{get;set;}public DateTime CreatedAt{get;set;}}
class Meeting {public int Id{get;set;}public string Title{get;set;}="";public DateTime Date{get;set;}public string Resolution{get;set;}="";}
class ManagerDb(DbContextOptions<ManagerDb> o):DbContext(o){public DbSet<Project> Projects=>Set<Project>();public DbSet<WorkTask> Tasks=>Set<WorkTask>();public DbSet<Activity> Activities=>Set<Activity>();public DbSet<Meeting> Meetings=>Set<Meeting>();protected override void OnModelCreating(ModelBuilder b){b.Entity<WorkTask>().HasOne<Project>().WithMany().HasForeignKey(t=>t.ProjectId).OnDelete(DeleteBehavior.Restrict);b.Entity<Activity>().HasOne<WorkTask>().WithMany().HasForeignKey(a=>a.TaskId);}}
