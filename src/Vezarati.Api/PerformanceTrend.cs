using System.Security.Claims;
using Vezarati.Api.Models;

static class PerformanceTrend
{
    public static PerformanceReport.Snapshot AtPeriodEnd(PerformanceReport.Snapshot data,DateOnly from,DateOnly to)
    {
        var works=data.Works.Where(work=>(work.SessionDate??work.MeetingDate)<=to).ToList();
        var ids=works.Select(work=>work.Id).ToHashSet();
        var reports=data.Reports.Where(report=>ids.Contains(report.ResolutionId)&&PerformanceReport.Day(report.SubmittedAt)<=to).ToList();
        var reviews=data.Reviews.Where(item=>PerformanceReport.Day(item.Value.ReviewedAt)<=to).ToDictionary(item=>item.Key,item=>item.Value);
        return new(data.People,works,data.Recipients.Where(item=>ids.Contains(item.Key)).ToDictionary(item=>item.Key,item=>item.Value),reports,reviews,from,to,data.Members,data.Groups);
    }
    public static async Task<IResult> Read(HttpContext context,AppDb db,string? person,string? from,string? to,string? type,string? metrics,string? cohort,string? meetingFrom,string? meetingTo)
    {
        if(context.User.Identity?.IsAuthenticated!=true)return Results.Forbid();
        var self=!AdminAccess.IsAdmin(context.User);var ownId=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(self&&person is not null&&person!=ownId)return Results.Forbid();
        person=self?ownId:person;
        if(string.IsNullOrWhiteSpace(person))return Results.BadRequest();
        if(!PerformanceMetrics.TryNormalize(metrics,out var selected)||!PerformanceCohorts.Valid(cohort)||type is not(null or "" or "all" or "standard" or "minister" or "provincial"))return Results.BadRequest();
        if(!PerformanceReport.TryMeetingRange(from,to,out var start,out var end)||!start.HasValue||!end.HasValue||!PerformanceReport.TryMeetingRange(meetingFrom,meetingTo,out var meetingStart,out var meetingEnd))return Results.BadRequest();
        var currentEnd=end.Value<ProvincialTrips.CurrentDate?end.Value:ProvincialTrips.CurrentDate;
        if(start>currentEnd)return Results.BadRequest();
        var days=currentEnd.DayNumber-start.Value.DayNumber+1;
        if(start.Value.DayNumber<days)return Results.BadRequest(new{error="بازه قبلی خارج از محدوده تاریخ قابل محاسبه است."});
        var previousTo=start.Value.AddDays(-1);var previousFrom=start.Value.AddDays(-days);
        context.Response.Headers.CacheControl="no-store";
        var data=await PerformanceReport.Read(db,context.User,previousFrom,currentEnd,type,context.RequestAborted,self?person:null,meetingStart,meetingEnd,self?null:person);
        var members=PerformanceCohorts.Members(data,self?null:cohort);
        if(!data.People.TryGetValue(person,out var user)||!data.ByPerson[person].Any()||(members is not null&&!members.Contains(person)))return Results.NotFound();
        var policy=PerformancePolicy.Current;
        var current=PerformanceReport.Evaluate(AtPeriodEnd(data,start.Value,currentEnd),user,selected,policy);
        var previous=PerformanceReport.Evaluate(AtPeriodEnd(data,previousFrom,previousTo),user,selected,policy);
        double? delta=current.Score.HasValue&&previous.Score.HasValue?Math.Round(current.Score.Value-previous.Score.Value,1):null;
        return Results.Ok(new{policy,metrics=selected,from=start.Value,to=currentEnd,previousFrom,previousTo,current,previous,delta});
    }
}
