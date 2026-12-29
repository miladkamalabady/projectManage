using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;

static class ReportWithdrawal
{
    public static bool IsDeleteRequest(HttpRequest request)
    {
        var parts=(request.Path.Value??"").Split('/',StringSplitOptions.RemoveEmptyEntries);
        return HttpMethods.IsDelete(request.Method)&&parts.Length==5&&parts[0].Equals("api",StringComparison.OrdinalIgnoreCase)&&parts[1].Equals("resolutions",StringComparison.OrdinalIgnoreCase)&&int.TryParse(parts[2],out var id)&&id>0&&parts[3].Equals("my-reports",StringComparison.OrdinalIgnoreCase)&&int.TryParse(parts[4],out var reportId)&&reportId>0;
    }

    public static bool CanDelete(string owner,DateTimeOffset submittedAt,string? person,DateTimeOffset now) =>
        !string.IsNullOrEmpty(person)&&owner==person&&now>=submittedAt&&now<submittedAt.AddMinutes(30);

    public static async Task<IResult> Read(int id,HttpContext context,AppDb db,int page=1)
    {
        var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(context.User.Identity?.IsAuthenticated!=true||string.IsNullOrEmpty(person))return Results.Unauthorized();
        var ct=context.RequestAborted;var now=DateTimeOffset.UtcNow;
        context.Response.Headers.CacheControl="no-store";
        var query=db.ResolutionReports.AsNoTracking().Where(report=>report.ResolutionId==id&&report.NationalId==person);
        var total=await query.CountAsync(ct);page=Math.Max(1,page);
        var reports=await query.OrderByDescending(report=>report.SubmittedAt).ThenByDescending(report=>report.Id).Skip((page-1)*20).Take(20).ToListAsync(ct);
        return Results.Ok(new{serverTime=now,total,page,items=reports.Select(report=>new{report.Id,report.Text,report.ReportType,report.PeriodKey,report.SubmittedAt,report.ApprovalStatus,report.AdminFeedback,deleteUntil=report.SubmittedAt.AddMinutes(30),canDelete=CanDelete(report.NationalId,report.SubmittedAt,person,now)})});
    }

    public static async Task<IResult> Delete(int id,int reportId,HttpContext context,AppDb db,string contentRoot,ILogger logger)
    {
        var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(context.User.Identity?.IsAuthenticated!=true||string.IsNullOrEmpty(person))return Results.Unauthorized();
        var ct=context.RequestAborted;
        await using var transaction=db.Database.IsRelational()?await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct):await db.Database.BeginTransactionAsync(ct);
        // Ownership is part of the query: no role, including admin, can withdraw another person's report.
        var report=await db.ResolutionReports.FirstOrDefaultAsync(report=>report.Id==reportId&&report.ResolutionId==id&&report.NationalId==person,ct);
        if(report is null)return Results.NotFound();
        if(!CanDelete(report.NationalId,report.SubmittedAt,person,DateTimeOffset.UtcNow))return Results.Conflict(new{error="مهلت ۳۰ دقیقه‌ای حذف گزارش به پایان رسیده است؛ دیگر امکان حذف ندارید."});
        var files=await db.Attachments.Where(file=>file.ResolutionReportId==reportId).ToListAsync(ct);
        if(report.ReportType!="periodic")
        {
            var latestId=await db.ResolutionReports.Where(row=>row.ResolutionId==id&&row.NationalId==person&&row.ReportType!="periodic").OrderByDescending(row=>row.SubmittedAt).ThenByDescending(row=>row.Id).Select(row=>row.Id).FirstOrDefaultAsync(ct);
            if(latestId==reportId)
            {
                var previous=await db.ResolutionReports.Where(row=>row.ResolutionId==id&&row.NationalId==person&&row.ReportType!="periodic"&&row.Id!=reportId).OrderByDescending(row=>row.SubmittedAt).ThenByDescending(row=>row.Id).FirstOrDefaultAsync(ct);
                var progress=await db.Progress.FirstOrDefaultAsync(row=>row.ResolutionId==id&&row.NationalId==person,ct);
                if(progress is not null)
                {
                    progress.ReportText=previous?.Text??"";progress.ApprovalStatus=previous?.ApprovalStatus??"none";progress.AdminFeedback=previous?.AdminFeedback??"";
                    if(progress.Status!="rejected")
                    {
                        var work=await db.Resolutions.FirstAsync(work=>work.Id==id,ct);
                        progress.Status=previous is null?ResolutionStatusUpdater.TimeBasedResolutionStatus(work.MeetingDate,work.StartDate??work.MeetingDate,work.DueDate,ProvincialTrips.CurrentDate):previous.ApprovalStatus=="rejected"?"in_progress":"completed";
                    }
                    progress.UpdatedAt=previous?.SubmittedAt??DateTimeOffset.UtcNow;
                }
            }
        }
        if(!CanDelete(report.NationalId,report.SubmittedAt,person,DateTimeOffset.UtcNow))return Results.Conflict(new{error="مهلت ۳۰ دقیقه‌ای حذف گزارش به پایان رسیده است؛ دیگر امکان حذف ندارید."});
        var qualityKey="performance-quality:report:"+reportId;
        db.Settings.RemoveRange(await db.Settings.Where(setting=>setting.Key==qualityKey).ToListAsync(ct));
        db.Attachments.RemoveRange(files);db.ResolutionReports.Remove(report);
        db.Events.Add(new ResolutionEvent{ResolutionId=id,NationalId=person,UserName=report.UserName,CreatedAt=DateTimeOffset.UtcNow,Text=$"گزارش {(report.ReportType=="periodic"?"دوره‌ای":"اقدام")} با شناسه {reportId} توسط ارسال‌کننده در مهلت ۳۰ دقیقه حذف شد."});
        await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
        // Remove disk files only after commit, and keep any file still referenced by another attachment.
        foreach(var name in files.Select(file=>file.StoredName).Distinct().Where(name=>!string.IsNullOrWhiteSpace(name)&&Path.GetFileName(name)==name))
        {
            try
            {
                if(!await db.Attachments.AnyAsync(file=>file.StoredName==name,CancellationToken.None))File.Delete(Path.Combine(contentRoot,"data","uploads",name));
            }
            catch(Exception exception){logger.LogWarning(exception,"Could not remove withdrawn report attachment {StoredName}",name);}
        }
        return Results.Ok(new{deleted=true,reportId});
    }
}
