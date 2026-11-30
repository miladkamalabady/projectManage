using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Vezarati.Api.Models;
sealed class ReportWarnings
{
 public sealed record Request(string NationalId);
 public sealed class Row {public int Id{get;init;}public string Number{get;init;}="";public string Text{get;init;}="";public string Status{get;init;}="";public bool IsConfidential{get;init;}public DateOnly? DueDate{get;init;}public string DueDateJalali{get;init;}="";}
 public static IQueryable<Row> Query(AppDb db,ClaimsPrincipal user,string person,DateOnly today)=>AdminAccess.Filter(db.Resolutions.AsNoTracking(),user,db)
  .Where(work=>!work.IsArchived&&!work.IsCommitteeDraft&&!work.IsForInformation&&work.Status!="cancelled"&&work.Status!="completed")
  .Where(work=>work.PublishToAll||work.Assignments.Any(link=>link.NationalId==person)||db.GroupMembers.Any(member=>member.NationalId==person&&(member.GroupId==work.GroupId||work.GroupAssignments.Any(link=>link.GroupId==member.GroupId))))
  .Where(work=>!work.Progress.Any(progress=>progress.NationalId==person&&(progress.Status=="completed"||progress.Status=="rejected")))
  .Where(work=>(work.Progress.Where(progress=>progress.NationalId==person).Select(progress=>progress.Status).FirstOrDefault()??work.Status)=="in_progress"||(work.Progress.Where(progress=>progress.NationalId==person).Select(progress=>progress.Status).FirstOrDefault()??work.Status)=="delayed"||work.DueDate<today)
  .Select(work=>new Row{Id=work.Id,Number=work.Number,Text=work.IsConfidential?"":work.Text.Length>150?work.Text.Substring(0,150):work.Text,Status=work.Progress.Where(progress=>progress.NationalId==person).Select(progress=>progress.Status).FirstOrDefault()??work.Status,IsConfidential=work.IsConfidential,DueDate=work.DueDate,DueDateJalali=work.DueDateJalali});
 public static async Task<IResult> Send(string nationalId,AppDb db,HttpContext context,ILogger<ReportWarnings> logger)
 {
  if(!AdminAccess.IsAdmin(context.User))return Results.Forbid();
  var person=string.Concat((nationalId??"").Trim().Select(c=>c>='۰'&&c<='۹'?(char)('0'+c-'۰'):c>='٠'&&c<='٩'?(char)('0'+c-'٠'):c));
  if(person.Length is <8 or >11||!person.All(c=>c>='0'&&c<='9'))return Results.BadRequest(new{error="کد ملی معتبر نیست."});
  using var timeout=CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);timeout.CancelAfter(TimeSpan.FromSeconds(25));var ct=timeout.Token;
  try
  {
   var account=await db.Users.AsNoTracking().Where(user=>user.NationalId==person).Select(user=>new{user.DisplayName,user.Mobile,user.Title,user.OrgPositionDesc}).SingleOrDefaultAsync(ct);
   if(account is null)return Results.NotFound(new{error="کاربر پیدا نشد."});
   var query=Query(db,context.User,person,ProvincialTrips.CurrentDate);var count=await query.CountAsync(ct);
   if(count==0)return Results.Conflict(new{error="برای این شخص مصوبهٔ نیازمند پیگیری در محدودهٔ دسترسی شما پیدا نشد."});
   var rows=await query.OrderBy(work=>work.DueDate).ThenBy(work=>work.Id).Take(8).ToListAsync(ct);
   if(rows.Count==0)return Results.Conflict(new{error="مصوبات این شخص تغییر کرده‌اند؛ فهرست را به‌روز کنید."});
   var works=rows.Select(row=>new Resolution{Id=row.Id,Number=row.Number,Text=row.Text,Status=row.Status,IsConfidential=row.IsConfidential,DueDate=row.DueDate,DueDateJalali=row.DueDateJalali}).ToList();
   var text=BaleMessageText.ForOverdueWarnings(account.DisplayName,works,person,string.IsNullOrWhiteSpace(account.Title)?account.OrgPositionDesc:account.Title,count);
   var now=DateTimeOffset.UtcNow;var queued=!string.IsNullOrWhiteSpace(account.Mobile);
   db.Notifications.Add(new UserNotification{NationalId=person,Type="bale-warning",DateKey="bale-warning:"+Guid.NewGuid().ToString("N"),Text=text,CreatedAt=now});
   if(queued)db.BaleMessageQueue.Add(new BaleQueuedMessage{NationalId=person,Mobile=account.Mobile!,Text=text,Status="pending",CreatedAtUnixMs=now.ToUnixTimeMilliseconds(),NextAttemptAtUnixMs=now.ToUnixTimeMilliseconds()});
   var browserPushQueued=await db.BrowserPushSubscriptions.AsNoTracking().AnyAsync(sub=>sub.NationalId==person,ct);
   if(browserPushQueued)db.BrowserPushQueue.Add(new BrowserPushQueueItem{NationalId=person,Title="یادآوری پیگیری مصوبه",Text="مصوبه‌های نیازمند پیگیری دارید. لطفاً کارتابل خود را بررسی کنید.",Url="/?resolution="+rows[0].Id,Status="pending",CreatedAtUnixMs=now.ToUnixTimeMilliseconds(),NextAttemptAtUnixMs=now.ToUnixTimeMilliseconds()});
   await db.SaveChangesAsync(ct);
   return Results.Ok(new{inApp=true,queued,browserPushQueued,count,reason=queued?"":"اعلان داخل سامانه ثبت شد؛ شمارهٔ موبایل این کاربر ثبت نشده است."});
  }
  catch(OperationCanceledException exception)when(!context.RequestAborted.IsCancellationRequested){logger.LogWarning(exception,"Report warning queue request timed out.");return Timeout();}
  catch(SqlException exception)when(exception.Number==-2){logger.LogWarning(exception,"Report warning database query timed out.");return Timeout();}
 }
 static IResult Timeout()=>Results.Json(new{error="ثبت هشدار در زمان مجاز انجام نشد. وضعیت اتصال دیتابیس را بررسی و دوباره تلاش کنید."},statusCode:504);
}
