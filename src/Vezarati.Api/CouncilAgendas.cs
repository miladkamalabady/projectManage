using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;

static class CouncilAgendas
{
 const string Prefix="council-agenda:";
 public sealed record Agenda(Guid Id,string Title,DateOnly Date,string Time,string Text,int Version,string AuthorId,string AuthorName,DateTimeOffset UpdatedAt);
 public sealed record WriteRequest(string? Title,string? Date,string? Time,string? Text,int? ExpectedVersion=null);
 public sealed record SendRequest(string RequestId,int Version,List<string>? People,List<int>? Groups);
 public sealed record SendAudit(string SenderId,int Version,string Selection,int Queued,List<string> MissingMobile,DateTimeOffset QueuedAt);
 public static bool CanManage(ClaimsPrincipal user)=>user.Identity?.IsAuthenticated==true&&(user.IsInRole(AdminAccess.Full)||user.IsInRole(AdminAccess.Council));
 static Agenda? Parse(string? value){try{return value is null?null:JsonSerializer.Deserialize<Agenda>(value);}catch(JsonException){return null;}}
 static async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> Transaction(AppDb db,CancellationToken ct)=>db.Database.IsRelational()?await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct):await db.Database.BeginTransactionAsync(ct);
 public static void Map(WebApplication app)
 {
  app.MapGet("/api/meetings/agendas",List);
  app.MapGet("/api/meetings/agendas/recipients",Options);
  app.MapPost("/api/meetings/agendas",(WriteRequest request,HttpContext context,AppDb db)=>Save(null,request,context,db));
  app.MapPut("/api/meetings/agendas/{id:guid}",(Guid id,WriteRequest request,HttpContext context,AppDb db)=>Save(id,request,context,db));
  app.MapPost("/api/meetings/agendas/{id:guid}/send",Send);
 }
 public static async Task<IResult> List(HttpContext context,AppDb db,int page=1)
 {
  if(!CanManage(context.User))return Results.Forbid();context.Response.Headers.CacheControl="no-store";
  var values=await db.Settings.AsNoTracking().Where(row=>row.Key.StartsWith(Prefix)).Select(row=>row.Value).ToListAsync(context.RequestAborted);
  var items=values.Select(Parse).Where(row=>row is not null).Select(row=>row!).OrderByDescending(row=>row.Date).ThenByDescending(row=>row.UpdatedAt).ToList();
  page=Math.Max(1,page);return Results.Ok(new{total=items.Count,page,items=items.Skip((page-1)*20).Take(20)});
 }
 public static async Task<IResult> Options(HttpContext context,AppDb db,string? q)
 {
  if(!CanManage(context.User))return Results.Forbid();var ct=context.RequestAborted;context.Response.Headers.CacheControl="no-store";
  var term=(q??"").Trim().Replace("ي","ی").Replace("ك","ک");if(term.Length>100)return Results.BadRequest();
  var query=db.Users.AsNoTracking();if(term.Length>0)query=query.Where(user=>user.NationalId.Contains(term)||user.DisplayName.Replace("ي","ی").Replace("ك","ک").Contains(term)||(user.Title??"").Contains(term));
  var people=await query.OrderBy(user=>user.DisplayName).ThenBy(user=>user.NationalId).Take(20).Select(user=>new{user.NationalId,user.DisplayName,user.Title}).ToListAsync(ct);
  var groups=await db.Groups.AsNoTracking().OrderBy(group=>group.Name).Select(group=>new{group.Id,group.Name,count=db.GroupMembers.Count(member=>member.GroupId==group.Id)}).ToListAsync(ct);
  return Results.Ok(new{people,groups});
 }
 public static async Task<IResult> Save(Guid? id,WriteRequest request,HttpContext context,AppDb db)
 {
  if(!CanManage(context.User))return Results.Forbid();
  var title=(request.Title??"").Trim();var text=(request.Text??"").Trim();var time=(request.Time??"").Trim();
  if(title.Length is 0 or >200||text.Length is 0 or >3000)return Results.BadRequest(new{error="عنوان (حداکثر ۲۰۰ نویسه) و متن دستورکار (حداکثر ۳۰۰۰ نویسه) را وارد کنید."});
  if(!DateOnly.TryParseExact(request.Date,"yyyy-MM-dd",out var date)||date<ProvincialTrips.CurrentDate)return Results.BadRequest(new{error="تاریخ جلسه باید امروز یا پس از امروز باشد."});
  if(time!=""&&!TimeOnly.TryParseExact(time,"HH:mm",out _))return Results.BadRequest(new{error="ساعت جلسه معتبر نیست."});
  var ct=context.RequestAborted;await using var transaction=await Transaction(db,ct);var agendaId=id??Guid.NewGuid();var key=Prefix+agendaId.ToString("N");
  var row=await db.Settings.SingleOrDefaultAsync(row=>row.Key==key,ct);var old=Parse(row?.Value);
  if(id.HasValue&&old is null)return Results.NotFound();
  if(id.HasValue&&request.ExpectedVersion!=old!.Version)return Results.Conflict(new{error="این دستورکار تغییر کرده است؛ فهرست را به‌روز کنید."});
  var agenda=new Agenda(agendaId,title,date,time,text,(old?.Version??0)+1,context.User.FindFirstValue(ClaimTypes.NameIdentifier)??"",context.User.Identity?.Name??"ادمین",DateTimeOffset.UtcNow);
  if(row is null)db.Settings.Add(new AppSetting{Key=key,Value=JsonSerializer.Serialize(agenda)});else row.Value=JsonSerializer.Serialize(agenda);
  await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Results.Ok(agenda);
 }
 public static async Task<IResult> Send(Guid id,SendRequest request,HttpContext context,AppDb db)
 {
  if(!CanManage(context.User))return Results.Forbid();if(!Guid.TryParse(request.RequestId,out var requestId))return Results.BadRequest();
  var people=(request.People??[]).Where(value=>!string.IsNullOrWhiteSpace(value)).Select(value=>value.Trim()).Distinct().OrderBy(value=>value,StringComparer.Ordinal).ToList();
  var groups=(request.Groups??[]).Distinct().Order().ToList();
  if(people.Count+groups.Count==0||people.Count>1000||groups.Count>200||groups.Any(value=>value<=0))return Results.BadRequest(new{error="حداقل یک فرد یا گروه معتبر انتخاب کنید."});
  var ct=context.RequestAborted;var sender=context.User.FindFirstValue(ClaimTypes.NameIdentifier)??"";var selection=JsonSerializer.Serialize(new{people,groups});var key="council-agenda-send:"+id.ToString("N")+":"+requestId.ToString("N");
  await using var transaction=await Transaction(db,ct);
  var previous=await db.Settings.AsNoTracking().Where(row=>row.Key==key).Select(row=>row.Value).SingleOrDefaultAsync(ct);
  if(previous is not null)
  {
   var audit=JsonSerializer.Deserialize<SendAudit>(previous)!;
   if(audit.SenderId!=sender||audit.Version!=request.Version||audit.Selection!=selection)return Results.Conflict(new{error="شناسه ارسال با درخواست قبلی مطابقت ندارد."});
   return Results.Ok(new{duplicate=true,audit.Queued,audit.MissingMobile,audit.QueuedAt});
  }
  var agenda=Parse(await db.Settings.AsNoTracking().Where(row=>row.Key==Prefix+id.ToString("N")).Select(row=>row.Value).SingleOrDefaultAsync(ct));
  if(agenda is null)return Results.NotFound();if(agenda.Version!=request.Version)return Results.Conflict(new{error="دستورکار تغییر کرده است؛ نسخه جدید را باز کنید."});
  if(agenda.Date<ProvincialTrips.CurrentDate)return Results.Conflict(new{error="تاریخ این جلسه گذشته است؛ برای ارسال، تاریخ دستورکار را اصلاح کنید."});
  if(!await db.Settings.AnyAsync(row=>row.Key=="BaleNotificationsEnabled"&&row.Value=="true",ct))return Results.Conflict(new{error="ارسال بله در تنظیمات سامانه غیرفعال است."});
  if(await db.Groups.CountAsync(group=>groups.Contains(group.Id),ct)!=groups.Count||await db.Users.CountAsync(user=>people.Contains(user.NationalId),ct)!=people.Count)return Results.BadRequest(new{error="برخی گیرندگان یا گروه‌ها معتبر نیستند؛ دوباره انتخاب کنید."});
  var ids=people.ToHashSet();ids.UnionWith(await db.GroupMembers.Where(member=>groups.Contains(member.GroupId)).Select(member=>member.NationalId).ToListAsync(ct));
  var recipients=await db.Users.AsNoTracking().Where(user=>ids.Contains(user.NationalId)).Select(user=>new{user.NationalId,user.DisplayName,user.Mobile}).ToListAsync(ct);
  if(recipients.Count==0)return Results.BadRequest(new{error="گروه‌های انتخاب‌شده عضوی ندارند."});
  var now=DateTimeOffset.UtcNow;var missing=new List<string>();var queued=0;
  foreach(var person in recipients)
  {
   if(string.IsNullOrWhiteSpace(person.Mobile)){missing.Add(person.DisplayName);continue;}
   var text="📋 دستورکار جلسه آتی شورای معاونین\n"+agenda.Title+"\nتاریخ: "+JalaliDate.FromGregorian(agenda.Date)+(agenda.Time!=""?" · ساعت: "+agenda.Time:"")+"\n\n"+agenda.Text;
   db.BaleMessageQueue.Add(new BaleQueuedMessage{NationalId=person.NationalId,Mobile=person.Mobile,Text=text,Status="pending",CreatedAtUnixMs=now.ToUnixTimeMilliseconds(),NextAttemptAtUnixMs=now.ToUnixTimeMilliseconds()});queued++;
  }
  if(queued==0)return Results.BadRequest(new{error="هیچ‌یک از گیرندگان شماره موبایل ثبت‌شده ندارند.",missingMobile=missing});
  db.Settings.Add(new AppSetting{Key=key,Value=JsonSerializer.Serialize(new SendAudit(sender,agenda.Version,selection,queued,missing,now))});
  try{await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);}
  catch(DbUpdateException error) when(error.InnerException is SqlException{Number:2601 or 2627}){await transaction.RollbackAsync(ct);return Results.Conflict(new{error="این ارسال هم‌زمان ثبت شده است؛ برای بررسی نتیجه فهرست را به‌روز کنید."});}
  return Results.Ok(new{duplicate=false,queued,missingMobile=missing,queuedAt=now});
 }
}
