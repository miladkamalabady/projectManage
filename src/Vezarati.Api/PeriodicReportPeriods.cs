using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
namespace Vezarati.Api.Models;
internal static class PeriodicReportPeriods
{
    public static List<(string Key, DateOnly Due)> Due(Resolution work) => PerformanceReport.Periods(
        new(work.Id,work.Number,work.MeetingDate,work.StartDate,work.DueDate,work.Status,work.UpdatedAt,true,work.ReportFrequency,work.RequiresReportAttachment,work.PublishToAll,work.GroupId),
        work.StartDate??work.MeetingDate,ProvincialTrips.CurrentDate,null).ToList();
    public static async Task<IResult> Read(int id,HttpContext context,AppDb db)
    {
        var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var work=await db.Resolutions.AsNoTracking().FirstOrDefaultAsync(work=>work.Id==id&&!work.IsArchived,context.RequestAborted);
        if(work is null)return Results.NotFound();
        var direct=await db.Assignments.AnyAsync(link=>link.ResolutionId==id&&link.NationalId==person);
        var member=await db.GroupMembers.AnyAsync(member=>member.NationalId==person&&
            (member.GroupId==work.GroupId||db.ResolutionGroups.Any(link=>link.ResolutionId==id&&link.GroupId==member.GroupId)));
        if(!work.PublishToAll&&!direct&&!member&&!await MinisterLiaisonAccess.CanRespond(db,context.User,id))return Results.Forbid();
        if(!work.RequiresPeriodicReport||work.IsForInformation||work.IsCommitteeDraft)return Results.BadRequest();
        var reports=await db.ResolutionReports.AsNoTracking().Where(report=>report.ResolutionId==id&&report.NationalId==person&&report.ReportType=="periodic")
            .OrderByDescending(report=>report.SubmittedAt).Select(report=>new{report.PeriodKey,report.SubmittedAt,report.ApprovalStatus,report.Text}).ToListAsync(context.RequestAborted);
        var due=Due(work);var available=due.Select(period=>period.Key).ToHashSet();
        var keys=due.Select(period=>period.Key).Concat(reports.Select(report=>PeriodicReportPolicy.BaseKey(report.PeriodKey))).Distinct();
        return Results.Ok(keys.Select(key=>new{key,available=available.Contains(key),
            dueDate=DateOnly.TryParse(key.Split(':').LastOrDefault(),out var date)?(DateOnly?)date:null,
            submissions=reports.Where(report=>PeriodicReportPolicy.BaseKey(report.PeriodKey)==key).Select(report=>new{report.SubmittedAt,report.ApprovalStatus,report.Text})}));
    }
}
