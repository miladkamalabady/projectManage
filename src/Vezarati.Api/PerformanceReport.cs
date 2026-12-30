using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;

static class PerformanceReport
{
    const string Prefix = "performance-quality:";
    public sealed record Person(string NationalId, string DisplayName, string Title, string Unit, string Province) { public string LastName {get;init;}=""; }
    public sealed record Work(int Id, string Number, DateOnly MeetingDate, DateOnly? StartDate, DateOnly? DueDate, string Status, DateTimeOffset? UpdatedAt,
        bool Periodic, string Frequency, bool RequiresFile, bool PublishToAll, int? GroupId)
    { public string MeetingTitle {get;init;}=""; public DateOnly? SessionDate {get;init;} }
    public sealed record Submission(int? Id, int ResolutionId, string NationalId, string Type, string PeriodKey, DateTimeOffset SubmittedAt, string ApprovalStatus, bool HasFiles)
    {
        public string Key => Id.HasValue ? Prefix + "report:" + Id : Prefix + "legacy:" + ResolutionId + ":" + NationalId + ":" + SubmittedAt.UtcTicks;
    }
    public sealed record Quality(string Grade, string Comment, string ReviewerId, string ReviewerName, DateTimeOffset ReviewedAt);
    public sealed record Obligation(Work Work, string PeriodKey, DateOnly? DueDate, Submission? First, Submission? Latest, int DelayDays, Quality? Review);
    public sealed record Snapshot(Dictionary<string, Person> People, List<Work> Works, Dictionary<int, HashSet<string>> Recipients,
        List<Submission> Reports, Dictionary<string, Quality> Reviews, DateOnly From, DateOnly To, Dictionary<int, List<string>> Members, Dictionary<int,string> Groups)
    {
        public bool AllDates {get;init;}
        public DateOnly DelayThrough => To<ProvincialTrips.CurrentDate?To:ProvincialTrips.CurrentDate;
        public ILookup<string,Work> ByPerson {get;} = Works.SelectMany(work=>Recipients[work.Id].Select(id=>new {id,work})).ToLookup(row=>row.id,row=>row.work);
        public ILookup<(int,string),Submission> ByPair {get;} = Reports.ToLookup(report=>(report.ResolutionId,report.NationalId));
        public ILookup<string,Submission> ByReporter {get;} = Reports.ToLookup(report=>report.NationalId);
    }
    public sealed record Card(string NationalId,string DisplayName,string Title,string Unit,int TaskCount,int Obligations,int ValidReports,int OnTime,
        double Coverage,double OnTimePercent,double AverageDelay,int PendingReviews,double? QualityAverage,int RequiredDocuments,int CompleteDocuments,
        double? Score,bool Provisional,int WithoutDeadline,int DelegatedReports)
    { public string LastName {get;init;}=""; public int ExcludedTasks {get;init;} public List<ExclusionReason> ExclusionReasons {get;init;}=[]; public int AssessedTasks {get;init;} public int RespondedTasks {get;init;} public int RemainingTasks {get;init;} public List<ScorePart> ScoreParts {get;init;}=[]; public int? Rank { get; init; } public int PeriodicReports { get; init; } public int FinalReports { get; init; } }
    public sealed record ScorePart(string Key,string Label,double Value,double Weight,double Points);
    public sealed record ExclusionReason(string Key,string Label,int Count);
    public sealed record ExcludedWork(Work Work,string Key,string Reason);
    public static List<ExcludedWork> Excluded(Snapshot data,string nationalId,IReadOnlyCollection<Obligation>? obligations=null)
    {
        var assessed=(obligations??Obligations(data,nationalId)).Select(row=>row.Work.Id).ToHashSet();
        return data.ByPerson[nationalId].DistinctBy(work=>work.Id).Where(work=>!assessed.Contains(work.Id)).Select(work=>
            !work.Periodic&&!work.DueDate.HasValue?new ExcludedWork(work,"no-deadline","بدون سررسید"):
            work.DueDate<data.From?new ExcludedWork(work,"before-range","سررسید پیش از بازه"):
            work.DueDate>data.To?new ExcludedWork(work,"after-range","سررسید پس از بازه"):
            work.Periodic?new ExcludedWork(work,"no-period","دوره قابل ارزیابی در بازه ندارد"):
            new ExcludedWork(work,"no-obligation","فاقد تعهد قابل ارزیابی")).ToList();
    }
    static string FamilySortKey(Card card) => Normalize(string.IsNullOrWhiteSpace(card.LastName)?Normalize(card.DisplayName).Split(' ',StringSplitOptions.RemoveEmptyEntries).LastOrDefault()??"":card.LastName);
    public static List<Card> RankCards(IEnumerable<Card> cards)
    {
        var persian=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("fa-IR"),true);
        var ordered=cards.OrderByDescending(card=>card.Score).ThenBy(card=>FamilySortKey(card),persian).ThenBy(card=>Normalize(card.DisplayName),persian).ThenBy(card=>card.NationalId,StringComparer.Ordinal).ToList();
        int? rank=null; double? previous=null;
        return ordered.Select(card=>{if(card.Score.HasValue && card.Score!=previous)rank=(rank??0)+1;previous=card.Score;return card with{Rank=card.Score.HasValue?rank:null};}).ToList();
    }
    public static List<Card> TopLeaders(IEnumerable<Card> rankedCards) => rankedCards.Where(card=>card.Score.HasValue && card.Rank is >=1 and <=5).ToList();
    public sealed record ReviewRequest(int ResolutionId,string NationalId,int? ReportId,string Grade,string? Comment,DateTimeOffset? SubmittedAt=null);
    public static bool TryMeetingRange(string? from,string? to,out DateOnly? start,out DateOnly? end)
    {
        start=null;end=null;
        if(!string.IsNullOrWhiteSpace(from)){if(!DateOnly.TryParseExact(from,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var date))return false;start=date;}
        if(!string.IsNullOrWhiteSpace(to)){if(!DateOnly.TryParseExact(to,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var date))return false;end=date;}
        return !start.HasValue||!end.HasValue||start<=end;
    }
    public static DateOnly Day(DateTimeOffset date) => DateOnly.FromDateTime(date.ToOffset(TimeSpan.FromHours(3.5)).DateTime);
    static string Normalize(string value)
    {
        var mapped=new string(value.Normalize(System.Text.NormalizationForm.FormKC).Select(character=>character switch{
            'ي' or 'ى'=>'ی','ك'=>'ک','\u200c' or '\u200d' or '\u200e' or '\u200f'=>' ',
            >= '۰' and <= '۹'=>(char)('0'+character-'۰'),>= '٠' and <= '٩'=>(char)('0'+character-'٠'),_=>character
        }).Where(character=>System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character)!=System.Globalization.UnicodeCategory.NonSpacingMark&&character!='ـ').ToArray());
        return string.Join(" ",mapped.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
    }
    public static bool MatchesSearch(Person person,string? query)
    {
        var terms=Normalize(query??"").Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(terms.Length==0)return true;
        var text=Normalize(person.DisplayName+" "+person.NationalId+" "+person.Title+" "+person.Unit+" "+person.Province);
        var compact=text.Replace(" ","");
        return terms.All(term=>text.Contains(term,StringComparison.OrdinalIgnoreCase)||compact.Contains(term,StringComparison.OrdinalIgnoreCase));
    }

    public static Quality DefaultQuality(DateTimeOffset submittedAt) => new("acceptable","ارزیابی پیش‌فرض هنگام ثبت گزارش","","پیش‌فرض سامانه",submittedAt);
    public static void RegisterInitialQuality(AppDb db, ResolutionReport report, bool pendingReview = false)
    {
        if(report.Id<=0)throw new InvalidOperationException("Save the report before registering its initial quality.");
        var quality=pendingReview ? new Quality("pending", "", "", "", report.SubmittedAt) : DefaultQuality(report.SubmittedAt);
        db.Settings.Add(new AppSetting{Key=Prefix+"report:"+report.Id,Value=JsonSerializer.Serialize(quality)});
    }
    public static async Task<bool> RequiresReevaluation(AppDb db, int resolutionId, string nationalId, CancellationToken ct)
    {
        var last = await db.ResolutionReports.AsNoTracking().Where(row => row.ResolutionId == resolutionId && row.NationalId == nationalId)
            .OrderByDescending(row => row.SubmittedAt).ThenByDescending(row => row.Id).Select(row => new { row.Id, row.ApprovalStatus }).FirstOrDefaultAsync(ct);
        if (last is null) return await db.Progress.AsNoTracking().AnyAsync(row => row.ResolutionId == resolutionId && row.NationalId == nationalId && (row.ApprovalStatus == "rejected" || row.ApprovalStatus == "pending"), ct);
        if (last.ApprovalStatus is "rejected" or "pending") return true;
        var stored = await db.Settings.AsNoTracking().Where(row => row.Key == Prefix + "report:" + last.Id).Select(row => row.Value).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(stored)) return false;
        try { return JsonSerializer.Deserialize<Quality>(stored)?.Grade is "needs-work" or "pending"; }
        catch (JsonException) { return false; }
    }

    public static int QualityScore(string grade) => grade switch { "complete"=>100,"acceptable"=>70,"needs-work"=>30,_=>0 };

    // Resolve open bounds from the visible data, never from an arbitrary recent window.
    public static async Task<Snapshot> ReadRange(AppDb db,ClaimsPrincipal user,DateOnly? from,DateOnly? to,string? type,CancellationToken ct,string? selfId=null,DateOnly? meetingFrom=null,DateOnly? meetingTo=null)
    {
        var data=await Read(db,user,from??DateOnly.MinValue,to??DateOnly.MaxValue,type,ct,selfId,meetingFrom,meetingTo);
        var dates=data.Works.SelectMany(work=>new[]{work.SessionDate??work.MeetingDate,work.StartDate??work.MeetingDate,work.DueDate??work.MeetingDate}).Concat(data.Reports.Select(report=>Day(report.SubmittedAt))).Append(ProvincialTrips.CurrentDate).ToList();
        var start=from??dates.Min();var end=to??dates.Max();
        if(start>end){if(!from.HasValue)start=end;else end=start;}
        return new(data.People,data.Works,data.Recipients,data.Reports,data.Reviews,start,end,data.Members,data.Groups){AllDates=!from.HasValue&&!to.HasValue};
    }

    public static IEnumerable<(string Key,DateOnly Due)> Periods(Work work, DateOnly from,DateOnly to,DateOnly? completedAt)
    {
        if (!work.Periodic) yield break;
        var start=work.StartDate??work.MeetingDate;
        var end=work.DueDate.HasValue&&work.DueDate<to?work.DueDate.Value:to;
        if (completedAt.HasValue&&completedAt<end) end=completedAt.Value;
        if (start>end) yield break;
        if (work.Frequency is "daily" or "weekly")
        {
            var step=work.Frequency=="daily"?1:7;
            var index=Math.Max(work.Frequency=="daily"?0:1,(int)Math.Ceiling((from.DayNumber-start.DayNumber)/(double)step));
            for(var number=start.DayNumber+index*step;number<=end.DayNumber;number+=step)
            { var due=DateOnly.FromDayNumber(number);yield return (work.Frequency+":"+due.ToString("yyyy-MM-dd"),due); }
        }
        else if (work.Frequency=="monthly")
        {
            for(var month=Math.Max(1,(from.Year-start.Year)*12+from.Month-start.Month);;month++)
            {
                DateOnly due;try{due=start.AddMonths(month);}catch(ArgumentOutOfRangeException){yield break;}
                if(due>end)yield break;if(due>=from)yield return ("monthly:"+due.ToString("yyyy-MM-dd"),due);
            }
        }
    }

    public static List<Obligation> Obligations(Snapshot data,string nationalId)
    {
        var result=new List<Obligation>();
        foreach(var work in data.ByPerson[nationalId])
        {
            var submissions=data.ByPair[(work.Id,nationalId)].Where(report=>work.Periodic||report.ApprovalStatus!="rejected"||data.Reviews.GetValueOrDefault(report.Key)?.Grade=="needs-work").ToList();
            var firstPeriod=Periods(work,data.From,data.To,null).Take(1).ToList();
            var periods=new List<(string Key,DateOnly Due)>();
            if(work.Periodic)
            {
                var selected=data.AllDates||firstPeriod.Count>0||work.DueDate>=data.From&&work.DueDate<=data.To;
                if(!selected)continue;
                foreach(var report in submissions.Where(report=>report.Type=="periodic").OrderBy(report=>report.SubmittedAt))
                {
                    var baseKey=PeriodicReportPolicy.BaseKey(report.PeriodKey);
                    var due=DateOnly.TryParse(baseKey.Split(':').LastOrDefault(),out var parsed)?parsed:Day(report.SubmittedAt);
                    result.Add(new(work,report.PeriodKey+":"+report.Key,due,report,report,Math.Max(0,Day(report.SubmittedAt).DayNumber-due.DayNumber),data.Reviews.GetValueOrDefault(report.Key)??DefaultQuality(report.SubmittedAt)));
                }
                var final=submissions.Where(report=>report.Type!="periodic").OrderBy(report=>report.SubmittedAt).ToList();
                if(final.Count>0)
                {
                    var last=final.Last();var due=work.DueDate??Day(final.First().SubmittedAt);
                    result.Add(new(work,"completion",due,final.First(),last,Math.Max(0,Day(final.First().SubmittedAt).DayNumber-due.DayNumber),data.Reviews.GetValueOrDefault(last.Key)??DefaultQuality(last.SubmittedAt)));
                }
                if(submissions.Count==0)
                {
                    var due=work.DueDate??(firstPeriod.Count>0?firstPeriod[0].Due:(DateOnly?)null);
                    result.Add(new(work,"periodic",due,null,null,due.HasValue?Math.Max(0,data.DelayThrough.DayNumber-due.Value.DayNumber):0,null));
                }
                continue;
            }
            if(data.AllDates&&!work.DueDate.HasValue)
            {
                var reports=submissions.Where(report=>report.Type!="periodic").OrderBy(report=>report.SubmittedAt).ToList();
                var latest=reports.LastOrDefault();
                result.Add(new(work,"completion",null,reports.FirstOrDefault(),latest,0,latest is null?null:data.Reviews.GetValueOrDefault(latest.Key)??DefaultQuality(latest.SubmittedAt)));
            }
            if(work.DueDate>=data.From&&work.DueDate<=data.To)periods.Add(("completion",work.DueDate.Value));
            foreach(var (key,due) in periods)
            {
                var reports=submissions.Where(report=>key=="completion"?report.Type!="periodic":report.Type=="periodic"&&PeriodicReportPolicy.BaseKey(report.PeriodKey)==key).OrderBy(report=>report.SubmittedAt).ToList();
                var first=reports.FirstOrDefault();var latest=reports.LastOrDefault();
                result.Add(new(work,key,due,first,latest,Math.Max(0,(first is null?data.DelayThrough:Day(first.SubmittedAt)).DayNumber-due.DayNumber),latest is null?null:(data.Reviews.GetValueOrDefault(latest.Key)??DefaultQuality(latest.SubmittedAt))));
            }
        }
        return result;
    }
    public static Card Evaluate(Snapshot data,Person person,string? metrics=null,PerformancePolicy.Rules? policy=null)
    {
        if(!PerformanceMetrics.TryNormalize(metrics,out var selectedMetrics))throw new ArgumentException("Invalid performance metrics",nameof(metrics));
        policy??=PerformancePolicy.Standard;
        var selected=selectedMetrics.Split(',').ToHashSet();
        var works=data.ByPerson[person.NationalId].DistinctBy(work=>work.Id).ToList();
        var rows=Obligations(data,person.NationalId);var valid=rows.Where(row=>row.Latest is not null).ToList();
        var assessedIds=rows.Select(row=>row.Work.Id).ToHashSet();
        var remainingIds=rows.Where(row=>row.Latest is null).Select(row=>row.Work.Id).ToHashSet();
        var excluded=Excluded(data,person.NationalId,rows);
        var reviewed=valid.Where(row=>row.Review is not null && row.Review.Grade != "pending").ToList();var pending=valid.Count-reviewed.Count;
        double coverage=rows.Count==0?0:valid.Count*100d/rows.Count;
        var timed=rows.Where(row=>row.DueDate.HasValue&&(row.DueDate<=data.DelayThrough||row.First is not null)).ToList();
        var onTime=timed.Count(row=>row.First is not null&&Day(row.First.SubmittedAt)<=row.DueDate);double timely=timed.Count==0?0:onTime*100d/timed.Count;
        var documents=rows.Where(row=>row.Work.RequiresFile).ToList();var completeDocs=documents.Count(row=>row.Latest?.HasFiles==true);
        double? quality=reviewed.Count==0?null:reviewed.Average(row=>QualityScore(row.Review!.Grade));
        double? score=null;
        var components=new List<(string Key,string Label,double Value,int Weight)>();
        if(rows.Count>0)
        {
            if(selected.Contains("response")&&policy.ResponseWeight>0)components.Add(("response","میزان پاسخ‌دهی",coverage,policy.ResponseWeight));
            if(selected.Contains("time")&&timed.Count>0&&policy.TimeWeight>0)components.Add(("time","رعایت زمان",timely,policy.TimeWeight));
            if(selected.Contains("quality")&&quality.HasValue&&policy.QualityWeight>0)components.Add(("quality","کیفیت",quality.Value,policy.QualityWeight));
            var weight=components.Sum(item=>item.Weight);
            if(weight>0)score=Math.Round(components.Sum(item=>item.Value*item.Weight)/weight,1);
        }
        var totalWeight=components.Sum(item=>item.Weight);
        var parts=components.Select(item=>new ScorePart(item.Key,item.Label,Math.Round(item.Value,1),Math.Round(item.Weight*100d/totalWeight,1),Math.Round(item.Value*item.Weight/totalWeight,2))).ToList();
        var delegated=data.ByReporter[person.NationalId].Count(report=>!data.Recipients[report.ResolutionId].Contains(person.NationalId)&&Day(report.SubmittedAt)>=data.From&&Day(report.SubmittedAt)<=data.To);
        return new Card(person.NationalId,person.DisplayName,person.Title,person.Unit,works.Count,rows.Count,valid.Count,onTime,Math.Round(coverage,1),Math.Round(timely,1),timed.Count==0?0:Math.Round(timed.Average(row=>row.DelayDays),1),pending,
            quality.HasValue?Math.Round(quality.Value,1):null,documents.Count,completeDocs,score,pending>0,works.Count(work=>!work.DueDate.HasValue),delegated){LastName=person.LastName,AssessedTasks=assessedIds.Count,RespondedTasks=assessedIds.Except(remainingIds).Count(),RemainingTasks=remainingIds.Count,ExcludedTasks=excluded.Count,ExclusionReasons=excluded.GroupBy(item=>new{item.Key,item.Reason}).Select(group=>new ExclusionReason(group.Key.Key,group.Key.Reason,group.Count())).ToList(),ScoreParts=parts,PeriodicReports=valid.Count(row=>row.Latest!.Type=="periodic"),FinalReports=valid.Count(row=>row.Latest!.Type!="periodic")};
    }

    public static async Task<Snapshot> Read(AppDb db,ClaimsPrincipal user,DateOnly from,DateOnly to,string? type,CancellationToken ct,string? selfId=null,DateOnly? meetingFrom=null,DateOnly? meetingTo=null,string? focusId=null)
    {
        var recipientId=selfId??focusId;
        var query=(selfId is null?AdminAccess.Filter(db.Resolutions.AsNoTracking(),user,db):db.Resolutions.AsNoTracking()).Where(item=>!item.IsForInformation&&!item.IsCommitteeDraft&&item.Status!="cancelled"&&(item.Meeting==null?item.MeetingDate:item.Meeting.Date)<=to);
        query=type switch {"standard"=>query.Where(item=>!item.IsSpecialTracking),"minister"=>query.Where(item=>item.IsSpecialTracking&&item.SpecialTrackingType!="provincial"),"provincial"=>query.Where(item=>item.IsSpecialTracking&&item.SpecialTrackingType=="provincial"),_=>query};
        if(recipientId is not null)query=query.Where(work=>(work.PublishToAll&&!(work.IsSpecialTracking&&work.SpecialTrackingType=="provincial"))||work.Assignments.Any(link=>link.NationalId==recipientId)||db.GroupMembers.Any(member=>member.NationalId==recipientId&&(member.GroupId==work.GroupId||work.GroupAssignments.Any(link=>link.GroupId==member.GroupId))));
        if(meetingFrom.HasValue)query=query.Where(item=>(item.Meeting==null?item.MeetingDate:item.Meeting.Date)>=meetingFrom.Value);
        if(meetingTo.HasValue)query=query.Where(item=>(item.Meeting==null?item.MeetingDate:item.Meeting.Date)<=meetingTo.Value);
        var works=await query.Select(item=>new Work(item.Id,item.Number,item.MeetingDate,item.StartDate,item.DueDate,item.Status,item.UpdatedAt,item.RequiresPeriodicReport,item.ReportFrequency,item.RequiresReportAttachment,item.PublishToAll&&!(item.IsSpecialTracking&&item.SpecialTrackingType=="provincial"),item.GroupId){MeetingTitle=item.Meeting==null?"":item.Meeting.Title,SessionDate=item.Meeting==null?item.MeetingDate:item.Meeting.Date}).ToListAsync(ct);
        var people=await db.Users.AsNoTracking().Where(user=>recipientId==null||user.NationalId==recipientId).Select(user=>new Person(user.NationalId,user.DisplayName,user.Title==null||user.Title==""?user.OrgPositionDesc??"":user.Title,user.OrganizationUnit??"",user.MinisterLiaisonProvince){LastName=user.LastName??""}).ToDictionaryAsync(person=>person.NationalId,ct);
        var members=await db.GroupMembers.AsNoTracking().Select(member=>new {member.GroupId,member.NationalId}).ToListAsync(ct);
        var groups=await db.Groups.AsNoTracking().ToDictionaryAsync(group=>group.Id,group=>group.Name,ct);
        var assignments=await query.SelectMany(item=>item.Assignments.Select(person=>new {ResolutionId=item.Id,person.NationalId})).ToListAsync(ct);
        var links=await query.SelectMany(item=>item.GroupAssignments.Select(group=>new {ResolutionId=item.Id,group.GroupId})).ToListAsync(ct);
        var groupedMembers=members.ToLookup(member=>member.GroupId,member=>member.NationalId);var groupedLinks=links.ToLookup(link=>link.ResolutionId,link=>link.GroupId);var groupedPeople=assignments.ToLookup(person=>person.ResolutionId,person=>person.NationalId);
        var recipients=works.ToDictionary(work=>work.Id,work=>{
            var groupIds=groupedLinks[work.Id].ToHashSet();if(work.GroupId.HasValue)groupIds.Add(work.GroupId.Value);
            var ids=groupedPeople[work.Id].Concat(groupIds.SelectMany(id=>groupedMembers[id])).ToHashSet();if(work.PublishToAll)ids.UnionWith(people.Keys);return ids;
        });
        var ids=query.Select(item=>item.Id);
        var reports=await db.ResolutionReports.AsNoTracking().Where(report=>ids.Contains(report.ResolutionId)&&(recipientId==null||report.NationalId==recipientId)&&report.Text.Trim()!="").Select(report=>new {report.Id,report.ResolutionId,report.NationalId,report.ReportType,report.PeriodKey,report.SubmittedAt,report.ApprovalStatus}).ToListAsync(ct);
        var legacy=await db.Progress.AsNoTracking().Where(progress=>ids.Contains(progress.ResolutionId)&&(recipientId==null||progress.NationalId==recipientId)&&progress.ReportText.Trim()!="").Select(progress=>new {progress.ResolutionId,progress.NationalId,progress.UpdatedAt,progress.ApprovalStatus}).ToListAsync(ct);
        var files=await db.Attachments.AsNoTracking().Where(file=>ids.Contains(file.ResolutionId)).Select(file=>new {file.ResolutionId,file.ResolutionReportId,file.UploadedBy}).ToListAsync(ct);
        var reportFiles=files.Where(file=>file.ResolutionReportId.HasValue).Select(file=>file.ResolutionReportId!.Value).ToHashSet();var legacyFiles=files.Where(file=>!file.ResolutionReportId.HasValue).Select(file=>(file.ResolutionId,file.UploadedBy)).ToHashSet();
        var saved=reports.Select(report=>new Submission(report.Id,report.ResolutionId,report.NationalId,report.ReportType,report.PeriodKey,report.SubmittedAt,report.ApprovalStatus,reportFiles.Contains(report.Id))).ToList();
        var modern=reports.Where(report=>report.ReportType=="completion").Select(report=>(report.ResolutionId,report.NationalId)).ToHashSet();
        saved.AddRange(legacy.Where(progress=>!modern.Contains((progress.ResolutionId,progress.NationalId))).Select(progress=>new Submission(null,progress.ResolutionId,progress.NationalId,"completion","legacy",progress.UpdatedAt,progress.ApprovalStatus,legacyFiles.Contains((progress.ResolutionId,progress.NationalId)))));
        var data=new Snapshot(people,works,recipients,saved,[],from,to,members.GroupBy(member=>member.GroupId).ToDictionary(group=>group.Key,group=>group.Select(member=>member.NationalId).ToList()),groups);
        var reviewKeys=saved.Select(report=>report.Key).Distinct().ToList();
        foreach(var setting in await db.Settings.AsNoTracking().Where(setting=>reviewKeys.Contains(setting.Key)).ToListAsync(ct))
            try{var review=JsonSerializer.Deserialize<Quality>(setting.Value);if(review is not null&&(review.Grade is "complete" or "acceptable" or "needs-work" or "pending")&&review.ReviewedAt!=default)data.Reviews[setting.Key]=review;}catch(JsonException){}
        foreach(var report in saved) data.Reviews.TryAdd(report.Key,DefaultQuality(report.SubmittedAt));
        return data;
    }

    public static void Map(WebApplication app)
    {
        MinisterBrief.Map(app);
        app.MapGet("/api/reports/performance",Get);
        app.MapGet("/api/reports/performance/me",Self);
        app.MapGet("/api/reports/performance/me/needs-work",SelfNeedsWork);
        app.MapGet("/api/reports/performance/me/quality",SelfQuality);
        app.MapGet("/api/reports/performance/me/report-status",SelfReportStatuses);
        app.MapGet("/api/reports/performance/trend",PerformanceTrend.Read);
        app.MapGet("/api/reports/performance/export",Export);
        app.MapGet("/api/reports/performance/resolution-reviews", ResolutionReviews);
        app.MapGet("/api/reports/performance/pending-resolution-reviews", PendingResolutionReviews);
        app.MapGet("/api/reports/performance/needs-work-resolution-reviews", NeedsWorkResolutionReviews);
        app.MapPut("/api/reports/performance/review",Review);
        app.MapPost("/api/reports/performance/send",PerformanceDelivery.Send);
        app.MapGet("/api/reports/performance/evidence",Evidence);
        app.MapGet("/api/reports/performance/options",async(HttpContext context,AppDb db)=>!AdminAccess.IsAdmin(context.User)?Results.Forbid():Results.Ok(await db.Groups.AsNoTracking().OrderBy(group=>group.Name).Select(group=>new{group.Id,group.Name}).ToListAsync(context.RequestAborted)));
    }
    public static Task<IResult> Get(HttpContext context,AppDb db,string? from,string? to,string? type,string? q,string? province,int? unit,string? status,string? person,int page=1,string? meetingFrom=null,string? meetingTo=null,string? cohort=null,string? metrics=null,bool pendingOnly=false,bool excludedOnly=false,int? resolutionId=null) => GetCore(context,db,from,to,type,q,province,unit,status,person,page,meetingFrom:meetingFrom,meetingTo:meetingTo,cohort:cohort,metrics:metrics,pendingOnly:pendingOnly,excludedOnly:excludedOnly,resolutionId:resolutionId);
    public static Task<IResult> Self(HttpContext context,AppDb db,string? from,string? to,int page=1,string? meetingFrom=null,string? meetingTo=null,string? metrics=null,bool pendingOnly=false,bool excludedOnly=false,bool needsWorkOnly=false,int? resolutionId=null) => GetCore(context,db,from,to,"all",null,null,null,null,context.User.FindFirstValue(ClaimTypes.NameIdentifier),page,true,meetingFrom:meetingFrom,meetingTo:meetingTo,metrics:metrics,pendingOnly:pendingOnly,excludedOnly:excludedOnly,needsWorkOnly:needsWorkOnly,resolutionId:resolutionId);
    public static Task<IResult> Export(HttpContext context,AppDb db,string? from,string? to,string? type,string? q,string? province,int? unit,string? status,string? format,string? meetingFrom=null,string? meetingTo=null,string? cohort=null,string? metrics=null) => GetCore(context,db,from,to,type,q,province,unit,status,null,1,false,format=="json"?"json":"xlsx",meetingFrom,meetingTo,cohort,metrics);
    static async Task<IResult> GetCore(HttpContext context,AppDb db,string? from,string? to,string? type,string? q,string? province,int? unit,string? status,string? person,int page=1,bool self=false,string? export=null,string? meetingFrom=null,string? meetingTo=null,string? cohort=null,string? metrics=null,bool pendingOnly=false,bool excludedOnly=false,bool needsWorkOnly=false,int? resolutionId=null)
    {
        var policy=PerformancePolicy.Current;
        if(self?context.User.Identity?.IsAuthenticated!=true:!AdminAccess.IsAdmin(context.User))return Results.Forbid();
        context.Response.Headers.CacheControl="no-store";
        if(!PerformanceMetrics.TryNormalize(metrics,out var selectedMetrics))return Results.BadRequest(new{error="حداقل یک معیار معتبر برای محاسبه انتخاب کنید."});
        if(!PerformanceCohorts.Valid(cohort))return Results.BadRequest(new{error="گروه کاربران معتبر نیست."});
        if(self&&string.IsNullOrWhiteSpace(person))return Results.Unauthorized();
        if(excludedOnly&&(pendingOnly||string.IsNullOrWhiteSpace(person)))return Results.BadRequest(new{error="نمای خارج از محاسبه را برای یک فرد و جدا از باقی‌مانده‌ها انتخاب کنید."});
        if(type is not(null or "" or "all" or "standard" or "minister" or "provincial")||status is not(null or "" or "all" or "pending-review" or "overdue" or "no-data"))return Results.BadRequest();
        if(!TryMeetingRange(from,to,out var start,out var end))return Results.BadRequest(new{error="بازه زمانی معتبر نیست."});
        if(!TryMeetingRange(meetingFrom,meetingTo,out var meetingStart,out var meetingEnd))return Results.BadRequest(new{error="بازهٔ تاریخ جلسه معتبر نیست."});
        var ct=context.RequestAborted;var data=await ReadRange(db,context.User,start,end,type,ct,self?person:null,meetingStart,meetingEnd);
        var cohortMembers=PerformanceCohorts.Members(data,self?null:cohort);
        var candidates=data.People.Values.Where(user=>cohortMembers==null||cohortMembers.Contains(user.NationalId)).Where(user=>data.ByPerson[user.NationalId].Any()).Where(user=>
            (self||AdminAccess.Scope(context.User)==null||data.Recipients.Values.Any(ids=>ids.Contains(user.NationalId))||data.Reports.Any(report=>report.NationalId==user.NationalId))&&
            (string.IsNullOrWhiteSpace(province)||Normalize(user.Title+" "+user.Unit+" "+user.Province).Contains(Normalize(province)))&&
            (!unit.HasValue||data.Members.GetValueOrDefault(unit.Value,[]).Contains(user.NationalId)||Normalize(user.Unit)==Normalize(data.Groups.GetValueOrDefault(unit.Value,"\u0001")))).ToList();
        var matchingPeople=candidates.Where(user=>MatchesSearch(user,q)).ToList();
        var cards=matchingPeople.Select(user=>{ct.ThrowIfCancellationRequested();return Evaluate(data,user,selectedMetrics,policy);}).Where(card=>status!="pending-review"||card.PendingReviews>0).Where(card=>status!="overdue"||card.AverageDelay>0).Where(card=>status!="no-data"||card.Obligations==0).OrderByDescending(card=>card.Score).ThenBy(card=>card.DisplayName).ThenBy(card=>card.NationalId).ToList();
        cards=RankCards(cards);
        var summary=new{users=cards.Count,provisionalUsers=cards.Count(card=>card.Provisional),assessed=cards.Count(card=>card.Score.HasValue),averageScore=cards.Any(card=>card.Score.HasValue)?Math.Round(cards.Where(card=>card.Score.HasValue).Average(card=>card.Score!.Value),1):(double?)null,pendingReviews=cards.Sum(card=>card.PendingReviews),overdueUsers=cards.Count(card=>card.AverageDelay>0),averageCoverage=cards.Count==0?0:Math.Round(cards.Average(card=>card.Coverage),1),scoreBands=new[]{new{label="کمتر از ۵۰",count=cards.Count(card=>card.Score<50)},new{label="۵۰ تا ۶۹",count=cards.Count(card=>card.Score>=50&&card.Score<70)},new{label="۷۰ تا ۸۴",count=cards.Count(card=>card.Score>=70&&card.Score<85)},new{label="۸۵ تا ۱۰۰",count=cards.Count(card=>card.Score>=85)},new{label="بدون امتیاز",count=cards.Count(card=>card.Score==null)}}};
        context.Response.Headers["X-Total-Count"]=cards.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(export=="xlsx")return Results.File(PerformanceSpreadsheet.Create(cards,start,end,meetingStart,meetingEnd,cohort,selectedMetrics,policy),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","performance.xlsx");
        page=Math.Max(1,page);
        if(!string.IsNullOrWhiteSpace(person))
        {
            var user=matchingPeople.FirstOrDefault(user=>user.NationalId==person);if(user is null)return Results.NotFound(new{error="در محدودهٔ انتخاب‌شده مصوبه‌ای برای این فرد ثبت نشده است."});
            if(excludedOnly)
            {
                var omitted=Excluded(data,person).Where(row=>!resolutionId.HasValue||row.Work.Id==resolutionId.Value).ToList();var selectedExcluded=omitted.OrderBy(row=>row.Key).ThenBy(row=>row.Work.DueDate).ThenBy(row=>row.Work.Id).Skip((page-1)*50).Take(50).ToList();
                var excludedIds=selectedExcluded.Select(row=>row.Work.Id).ToList();
                var excludedTitles=await db.Resolutions.AsNoTracking().Where(work=>excludedIds.Contains(work.Id)).ToDictionaryAsync(work=>work.Id,work=>work.Text,ct);
                return Results.Ok(new{from=start?.ToString("yyyy-MM-dd")??"",to=end?.ToString("yyyy-MM-dd")??"",cohort,metrics=selectedMetrics,policy,meetingFrom=meetingStart,meetingTo=meetingEnd,card=cards.FirstOrDefault(card=>card.NationalId==person)??Evaluate(data,user,selectedMetrics,policy),total=omitted.Count,page,excludedOnly=true,
                    items=Array.Empty<object>(),delegated=Array.Empty<object>(),excludedItems=selectedExcluded.Select(row=>new{resolutionId=row.Work.Id,row.Work.Number,text=excludedTitles.GetValueOrDefault(row.Work.Id,""),meetingDate=row.Work.SessionDate??row.Work.MeetingDate,meetingTitle=row.Work.MeetingTitle,row.Work.DueDate,row.Reason,hasReport=data.ByPair[(row.Work.Id,person)].Any()})});
            }
            if(self)
            {
                var allRows=Obligations(data,person);
                var through=data.To<ProvincialTrips.CurrentDate?data.To:ProvincialTrips.CurrentDate;
                var groups=allRows.Where(row=>!resolutionId.HasValue||row.Work.Id==resolutionId.Value).GroupBy(row=>row.Work.Id).Select(group=>{
                    var work=group.First().Work;
                    var reports=group.Where(row=>row.Latest is not null).OrderByDescending(row=>row.Latest!.SubmittedAt).ToList();
                    var submittedKeys=reports.Where(row=>row.Latest!.Type=="periodic").Select(row=>PeriodicReportPolicy.BaseKey(row.Latest!.PeriodKey)).ToHashSet();
                    var missing=work.Periodic?Periods(work,data.From,through,null).Where(period=>!submittedKeys.Contains(period.Key)).ToList():new List<(string Key,DateOnly Due)>();
                    var futureEnd=work.DueDate??ProvincialTrips.CurrentDate.AddYears(1);
                    var upcoming=work.Periodic?Periods(work,ProvincialTrips.CurrentDate.AddDays(1),futureEnd,null).Take(120).ToList():new List<(string Key,DateOnly Due)>();
                    return new { Work=work, Rows=group.ToList(), Reports=reports, Missing=missing, Upcoming=upcoming };
                }).Where(group=>(!pendingOnly||(group.Reports.Count==0||group.Missing.Count>0))&&(!needsWorkOnly||group.Rows.Any(row=>row.Review?.Grade=="needs-work")))
                  .OrderByDescending(group=>group.Missing.Count).ThenBy(group=>group.Work.DueDate).ThenBy(group=>group.Work.Id).ToList();
                var selectedGroups=groups.Skip((page-1)*50).Take(50).ToList();
                var ids=selectedGroups.Select(group=>group.Work.Id).ToList();
                var names=await db.Resolutions.AsNoTracking().Where(work=>ids.Contains(work.Id)).ToDictionaryAsync(work=>work.Id,work=>work.Text,ct);
                var reportIds=selectedGroups.SelectMany(group=>group.Reports).Where(row=>row.Latest!.Id.HasValue).Select(row=>row.Latest!.Id!.Value).ToList();
                var texts=await db.ResolutionReports.AsNoTracking().Where(report=>reportIds.Contains(report.Id)).ToDictionaryAsync(report=>report.Id,report=>report.Text,ct);
                return Results.Ok(new{from=start?.ToString("yyyy-MM-dd")??"",to=end?.ToString("yyyy-MM-dd")??"",cohort,metrics=selectedMetrics,policy,meetingFrom=meetingStart,meetingTo=meetingEnd,card=cards.FirstOrDefault(card=>card.NationalId==person)??Evaluate(data,user,selectedMetrics,policy),total=groups.Count,page,pendingOnly,
                    items=selectedGroups.Select(group=>new{resolutionId=group.Work.Id,group.Work.Number,meetingDate=group.Work.SessionDate??group.Work.MeetingDate,meetingTitle=group.Work.MeetingTitle,text=names.GetValueOrDefault(group.Work.Id,""),group.Work.DueDate,periodic=group.Work.Periodic,
                        hasReport=group.Reports.Count>0,missingPeriods=group.Missing.Select(period=>new{period.Key,dueDate=period.Due}),upcomingPeriods=group.Upcoming.Select(period=>new{period.Key,dueDate=period.Due}),upcomingLimited=group.Work.DueDate is null||group.Upcoming.Count==120,
                        reports=group.Reports.Select(row=>new{periodKey=row.Latest!.PeriodKey,reportType=row.Latest.Type,submittedAt=row.Latest.SubmittedAt,text=row.Latest.Id.HasValue?texts.GetValueOrDefault(row.Latest.Id.Value,""):"",quality=row.Review,approvalStatus=row.Latest.ApprovalStatus})})});
            }
            var rows=Obligations(data,person).Where(row=>(!resolutionId.HasValue||row.Work.Id==resolutionId.Value)&&(!pendingOnly||row.Latest is null)&&(!needsWorkOnly||row.Review?.Grade=="needs-work")).OrderByDescending(row=>row.Latest is not null&&row.Review is null).ThenByDescending(row=>row.DelayDays).ThenBy(row=>row.DueDate).ToList();
            var selected=rows.Skip((page-1)*50).Take(50).ToList();var workIds=selected.Select(row=>row.Work.Id).ToList();
            var titles=await db.Resolutions.AsNoTracking().Where(work=>workIds.Contains(work.Id)).ToDictionaryAsync(work=>work.Id,work=>work.Text,ct);
            var delegated=data.ByReporter[person].Where(report=>(!resolutionId.HasValue||report.ResolutionId==resolutionId.Value)&&!data.Recipients[report.ResolutionId].Contains(person)&&Day(report.SubmittedAt)>=data.From&&Day(report.SubmittedAt)<=data.To).OrderByDescending(report=>report.SubmittedAt).Take(50).Select(report=>new{resolutionId=report.ResolutionId,number=data.Works.First(work=>work.Id==report.ResolutionId).Number,reportId=report.Id,submittedAt=report.SubmittedAt,quality=data.Reviews.GetValueOrDefault(report.Key),canReview=context.User.FindFirstValue(ClaimTypes.NameIdentifier)!=person});
            return Results.Ok(new{from=start?.ToString("yyyy-MM-dd")??"",to=end?.ToString("yyyy-MM-dd")??"",cohort,metrics=selectedMetrics,policy,meetingFrom=meetingStart,meetingTo=meetingEnd,card=cards.FirstOrDefault(card=>card.NationalId==person)??Evaluate(data,user,selectedMetrics,policy),total=rows.Count,page,pendingOnly,delegated,deliveries=self?Array.Empty<object>(): (object)await PerformanceDelivery.History(db,context.User,person,ct),items=selected.Select(row=>new{resolutionId=row.Work.Id,row.Work.Number,meetingDate=row.Work.SessionDate??row.Work.MeetingDate,meetingTitle=row.Work.MeetingTitle,text=titles.GetValueOrDefault(row.Work.Id,""),row.PeriodKey,row.DueDate,row.DelayDays,reportType=row.Latest?.Type,hasReport=row.Latest is not null,onTime=row.First is not null&&Day(row.First.SubmittedAt)<=row.DueDate,reportId=row.Latest?.Id,submittedAt=row.Latest?.SubmittedAt,requiredAttachment=row.Work.RequiresFile,hasFiles=row.Latest?.HasFiles,quality=row.Review,canReview=!self&&row.Latest is not null&&context.User.FindFirstValue(ClaimTypes.NameIdentifier)!=person})});
        }
        return Results.Ok(new{from=start?.ToString("yyyy-MM-dd")??"",to=end?.ToString("yyyy-MM-dd")??"",cohort,metrics=selectedMetrics,policy,meetingFrom=meetingStart,meetingTo=meetingEnd,summary,total=cards.Count,matchingPopulation=status is null or "" or "all"?(int?)candidates.Count:null,page,pageSize=50,topFive=TopLeaders(cards).Select(card=>new{card.NationalId,card.DisplayName,card.LastName,card.Title,card.Unit,card.Score,card.Rank}),items=export=="json"?cards:cards.Skip((page-1)*50).Take(50)});
    }
    public sealed record SelfReportState(string State,string Comment);
    static async Task<Dictionary<int,SelfReportState>> LatestSelfReports(HttpContext context,AppDb db,string person)
    {
        var ct=context.RequestAborted;
        var allowed=AdminAccess.Filter(db.Resolutions.AsNoTracking(),context.User,db).Select(work=>work.Id);
        var reports=await db.ResolutionReports.AsNoTracking().Where(report=>report.NationalId==person&&allowed.Contains(report.ResolutionId))
            .OrderByDescending(report=>report.SubmittedAt).ThenByDescending(report=>report.Id)
            .Select(report=>new{report.Id,report.ResolutionId,report.ApprovalStatus,report.AdminFeedback}).ToListAsync(ct);
        var latest=reports.GroupBy(report=>report.ResolutionId).Select(group=>group.First()).ToList();
        var legacy=await db.Progress.AsNoTracking().Where(row=>row.NationalId==person&&row.ReportText!=""&&allowed.Contains(row.ResolutionId))
            .Select(row=>new{row.ResolutionId,row.UpdatedAt,row.ApprovalStatus,row.AdminFeedback}).ToListAsync(ct);
        var keys=latest.Select(row=>Prefix+"report:"+row.Id)
            .Concat(legacy.Where(row=>latest.All(report=>report.ResolutionId!=row.ResolutionId))
                .Select(row=>Prefix+"legacy:"+row.ResolutionId+":"+person+":"+row.UpdatedAt.UtcTicks)).ToList();
        var settings=await db.Settings.AsNoTracking().Where(setting=>keys.Contains(setting.Key)).ToDictionaryAsync(setting=>setting.Key,setting=>setting.Value,ct);
        SelfReportState Describe(string key,string? approval,string? feedback)
        {
            settings.TryGetValue(key,out var stored);
            var evaluation=ActionEvaluation(stored);
            Quality? quality=null;
            if(!string.IsNullOrWhiteSpace(stored))try{quality=JsonSerializer.Deserialize<Quality>(stored);}catch(JsonException){}
            var needsWork=evaluation=="needs-work"||approval=="rejected";
            return new(needsWork?"needs-work":evaluation=="pending"||approval=="pending"?"pending":"submitted",
                needsWork ? quality?.Comment ?? feedback ?? "" : "");
        }
        var result=latest.ToDictionary(row=>row.ResolutionId,row=>Describe(Prefix+"report:"+row.Id,row.ApprovalStatus,row.AdminFeedback));
        foreach(var row in legacy)
            if(!result.ContainsKey(row.ResolutionId))
                result[row.ResolutionId]=Describe(Prefix+"legacy:"+row.ResolutionId+":"+person+":"+row.UpdatedAt.UtcTicks,row.ApprovalStatus,row.AdminFeedback);
        return result;
    }

    public static async Task<IResult> SelfReportStatuses(HttpContext context,AppDb db)
    {
        if(context.User.Identity?.IsAuthenticated!=true)return Results.Unauthorized();
        var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(string.IsNullOrWhiteSpace(person))return Results.Unauthorized();
        context.Response.Headers.CacheControl="no-store";
        return Results.Ok(await LatestSelfReports(context,db,person));
    }

    public static async Task<IResult> SelfQuality(HttpContext context,AppDb db)
    {
        if(context.User.Identity?.IsAuthenticated!=true)return Results.Unauthorized();
        var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(string.IsNullOrWhiteSpace(person))return Results.Unauthorized();
        var states=await LatestSelfReports(context,db,person);
        context.Response.Headers.CacheControl="no-store";
        return Results.Ok(states.Where(pair=>pair.Value.State=="needs-work").ToDictionary(pair=>pair.Key,pair=>pair.Value.Comment));
    }

    public static async Task<IResult> SelfNeedsWork(HttpContext context,AppDb db)
    {
        if(context.User.Identity?.IsAuthenticated!=true)return Results.Unauthorized();
        var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if(string.IsNullOrWhiteSpace(person))return Results.Unauthorized();
        var states=await LatestSelfReports(context,db,person);
        context.Response.Headers.CacheControl="no-store";
        return Results.Ok(states.Where(pair=>pair.Value.State=="needs-work").Select(pair=>pair.Key).ToArray());
    }

    public static async Task<IResult> Evidence(HttpContext context,AppDb db,int resolutionId,string nationalId,int? reportId)
    {
        if(!AdminAccess.IsAdmin(context.User))return Results.Forbid();var ct=context.RequestAborted;
        if(!await AdminAccess.Filter(db.Resolutions,context.User,db).AnyAsync(work=>work.Id==resolutionId&&!work.IsForInformation&&!work.IsCommitteeDraft&&work.Status!="cancelled",ct))return Results.NotFound();
        string text,approval;DateTimeOffset submittedAt;
        if(reportId.HasValue)
        {
            var report=await db.ResolutionReports.AsNoTracking().Where(report=>report.Id==reportId&&report.ResolutionId==resolutionId&&report.NationalId==nationalId).Select(report=>new{report.Text,report.SubmittedAt,report.ApprovalStatus}).SingleOrDefaultAsync(ct);
            if(report is null)return Results.NotFound();text=report.Text;submittedAt=report.SubmittedAt;approval=report.ApprovalStatus;
        }
        else
        {
            var report=await db.Progress.AsNoTracking().Where(report=>report.ResolutionId==resolutionId&&report.NationalId==nationalId&&report.ReportText!="").Select(report=>new{report.ReportText,report.UpdatedAt,report.ApprovalStatus}).SingleOrDefaultAsync(ct);
            if(report is null)return Results.NotFound();text=report.ReportText;submittedAt=report.UpdatedAt;approval=report.ApprovalStatus;
        }
        var files=await db.Attachments.AsNoTracking().Where(file=>file.ResolutionId==resolutionId&&(reportId.HasValue?file.ResolutionReportId==reportId:file.ResolutionReportId==null&&file.UploadedBy==nationalId)).Select(file=>new{file.Id,file.OriginalName}).ToListAsync(ct);
        return Results.Ok(new{text,submittedAt,approvalStatus=approval,attachments=files});
    }

    public static async Task<IResult> PendingResolutionReviews(HttpContext context, AppDb db)
    {
        if (!AdminAccess.IsAdmin(context.User)) return Results.Forbid();
        var ct = context.RequestAborted;
        var reviewerId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var eligible = AdminAccess.Filter(db.Resolutions.AsNoTracking(), context.User, db)
            .Where(item => !item.IsArchived && !item.IsForInformation && !item.IsCommitteeDraft && item.Status != "cancelled")
            .Select(item => item.Id);
        var reports = db.ResolutionReports.AsNoTracking().Where(report =>
            eligible.Contains(report.ResolutionId) && report.NationalId != reviewerId && report.Text.Trim() != "");
        var latest = await reports.Where(report => !reports.Any(newer =>
                newer.ResolutionId == report.ResolutionId && newer.NationalId == report.NationalId &&
                (newer.SubmittedAt > report.SubmittedAt || (newer.SubmittedAt == report.SubmittedAt && newer.Id > report.Id))))
            .Select(report => new { report.ResolutionId, report.Id }).ToListAsync(ct);
        var legacy = await db.Progress.AsNoTracking()
            .Where(row => eligible.Contains(row.ResolutionId) && row.NationalId != reviewerId && row.ReportText.Trim() != "" &&
                !reports.Any(report => report.ResolutionId == row.ResolutionId && report.NationalId == row.NationalId))
            .Select(row => new { row.ResolutionId, row.NationalId, row.UpdatedAt }).ToListAsync(ct);
        var candidates = latest.Select(row => (row.ResolutionId, Key: Prefix + "report:" + row.Id))
            .Concat(legacy.Select(row => (row.ResolutionId,
                Key: Prefix + "legacy:" + row.ResolutionId + ":" + row.NationalId + ":" + row.UpdatedAt.UtcTicks)))
            .ToList();
        var assessed = new HashSet<string>();
        foreach (var keys in candidates.Select(row => row.Key).Chunk(1000))
        {
            var settings = await db.Settings.AsNoTracking().Where(row => keys.Contains(row.Key)).ToListAsync(ct);
            foreach (var setting in settings)
                if (ReadManualQuality(setting.Value) is not null) assessed.Add(setting.Key);
        }

        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(candidates.Where(row => !assessed.Contains(row.Key))
            .GroupBy(row => row.ResolutionId).ToDictionary(group => group.Key, group => group.Count()));
    }

    public static async Task<IResult> NeedsWorkResolutionReviews(HttpContext context,AppDb db)
    {
        if(!AdminAccess.IsAdmin(context.User))return Results.Forbid();
        var ct=context.RequestAborted;
        var eligible=AdminAccess.Filter(db.Resolutions.AsNoTracking(),context.User,db)
            .Where(item=>!item.IsArchived&&!item.IsForInformation&&!item.IsCommitteeDraft&&item.Status!="cancelled")
            .Select(item=>item.Id);
        var reports=db.ResolutionReports.AsNoTracking().Where(report=>eligible.Contains(report.ResolutionId)&&report.Text.Trim()!="");
        var latest=await reports.Where(report=>!reports.Any(newer=>newer.ResolutionId==report.ResolutionId&&newer.NationalId==report.NationalId&&
            (newer.SubmittedAt>report.SubmittedAt||(newer.SubmittedAt==report.SubmittedAt&&newer.Id>report.Id))))
            .Select(report=>new{report.ResolutionId,report.Id,report.ApprovalStatus}).ToListAsync(ct);
        var legacy=await db.Progress.AsNoTracking().Where(row=>eligible.Contains(row.ResolutionId)&&row.ReportText.Trim()!=""&&
            !reports.Any(report=>report.ResolutionId==row.ResolutionId&&report.NationalId==row.NationalId))
            .Select(row=>new{row.ResolutionId,row.NationalId,row.UpdatedAt,row.ApprovalStatus}).ToListAsync(ct);
        var candidates=latest.Select(row=>(row.ResolutionId,Key:Prefix+"report:"+row.Id,row.ApprovalStatus))
            .Concat(legacy.Select(row=>(row.ResolutionId,Key:Prefix+"legacy:"+row.ResolutionId+":"+row.NationalId+":"+row.UpdatedAt.UtcTicks,row.ApprovalStatus))).ToList();
        var needsWork=new HashSet<string>();
        foreach(var keys in candidates.Select(row=>row.Key).Chunk(1000))
        {
            var settings=await db.Settings.AsNoTracking().Where(row=>keys.Contains(row.Key)).ToListAsync(ct);
            foreach(var setting in settings)if(ReadManualQuality(setting.Value)?.Grade=="needs-work")needsWork.Add(setting.Key);
        }
        context.Response.Headers.CacheControl="no-store";
        return Results.Ok(candidates.Where(row=>row.ApprovalStatus=="rejected"||needsWork.Contains(row.Key))
            .GroupBy(row=>row.ResolutionId).ToDictionary(group=>group.Key,group=>group.Count()));
    }

    // Only an evaluator's saved decision counts as a manual evaluation.
    public static string ActionEvaluation(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unreviewed";
        try
        {
            var quality=JsonSerializer.Deserialize<Quality>(value);
            if (quality?.Grade=="pending") return "pending";
            if (quality is not null && !string.IsNullOrWhiteSpace(quality.ReviewerId))
                return quality.Grade switch { "acceptable"=>"acceptable", "needs-work"=>"needs-work", "complete"=>"legacy", _=>"unreviewed" };
        }
        catch (JsonException) { }
        return "unreviewed";
    }

    private static Quality? ReadManualQuality(string value)
    {
        try
        {
            var quality = JsonSerializer.Deserialize<Quality>(value);
            return quality is not null && !string.IsNullOrWhiteSpace(quality.ReviewerId) ? quality : null;
        }
        catch (JsonException) { return null; }
    }

    public static async Task<IResult> ResolutionReviews(HttpContext context, AppDb db, int resolutionId)
    {
        if (!AdminAccess.IsAdmin(context.User)) return Results.Forbid();
        var ct = context.RequestAborted;
        var work = await AdminAccess.Filter(db.Resolutions, context.User, db)
            .Where(item => item.Id == resolutionId && !item.IsArchived)
            .Select(item => new { item.IsForInformation, item.IsCommitteeDraft, item.Status })
            .SingleOrDefaultAsync(ct);
        if (work is null) return Results.NotFound();
        var canReview = !work.IsForInformation && !work.IsCommitteeDraft && work.Status != "cancelled";
        var reports = await db.ResolutionReports.AsNoTracking().Where(report => report.ResolutionId == resolutionId)
            .Select(report => report.Id).ToListAsync(ct);
        var legacy = await db.Progress.AsNoTracking().Where(row => row.ResolutionId == resolutionId && row.ReportText != "")
            .Select(row => new { row.NationalId, row.UpdatedAt }).ToListAsync(ct);
        var keys = reports.ToDictionary(id => Prefix + "report:" + id, id => "report:" + id);
        foreach (var row in legacy)
            keys[Prefix + "legacy:" + resolutionId + ":" + row.NationalId + ":" + row.UpdatedAt.UtcTicks] = "legacy:" + row.NationalId;
        var storedKeys = keys.Keys.ToList();
        var settings = await db.Settings.AsNoTracking().Where(row => storedKeys.Contains(row.Key)).ToListAsync(ct);
        var reviews = new Dictionary<string, Quality>();
        foreach (var setting in settings)
            if (ReadManualQuality(setting.Value) is { } quality) reviews[keys[setting.Key]] = quality;
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { canReview, reviews });
    }

    public static async Task<IResult> Review(HttpContext context,AppDb db,ReviewRequest request)
    {
        if(!AdminAccess.IsAdmin(context.User))return Results.Forbid();
        if(request.Grade is not("acceptable" or "needs-work")||request.Comment?.Length>2000||request.Grade=="needs-work"&&string.IsNullOrWhiteSpace(request.Comment))return Results.BadRequest(new{error="برای ارزیابی نیازمند اصلاح، توضیح وارد کنید."});
        var ct=context.RequestAborted;
        if(!await AdminAccess.Filter(db.Resolutions,context.User,db).AnyAsync(work=>work.Id==request.ResolutionId&&!work.IsForInformation&&!work.IsCommitteeDraft&&work.Status!="cancelled",ct))return Results.NotFound();
        if(request.NationalId==context.User.FindFirstValue(ClaimTypes.NameIdentifier))return Results.BadRequest(new{error="ارزیابی کیفیت گزارش خودتان توسط ارزیاب دیگری انجام شود."});
        string key;
        if(request.ReportId.HasValue)
        {
            if(!await db.ResolutionReports.AnyAsync(report=>report.Id==request.ReportId&&report.ResolutionId==request.ResolutionId&&report.NationalId==request.NationalId,ct))return Results.NotFound();
            key=Prefix+"report:"+request.ReportId;
        }
        else
        {
            var submittedAt=await db.Progress.Where(progress=>progress.ResolutionId==request.ResolutionId&&progress.NationalId==request.NationalId&&progress.ReportText!="").Select(progress=>(DateTimeOffset?)progress.UpdatedAt).SingleOrDefaultAsync(ct);
            if(!submittedAt.HasValue)return Results.NotFound();
            if(!request.SubmittedAt.HasValue||submittedAt.Value!=request.SubmittedAt.Value)return Results.Conflict(new{error="گزارش تغییر کرده است؛ دوباره آن را دریافت کنید."});
            key=Prefix+"legacy:"+request.ResolutionId+":"+request.NationalId+":"+submittedAt.Value.UtcTicks;
        }
        var quality=new Quality(request.Grade,request.Comment?.Trim()??"",context.User.FindFirstValue(ClaimTypes.NameIdentifier)??"",context.User.Identity?.Name??"ادمین",DateTimeOffset.UtcNow);
        var setting=await db.Settings.FirstOrDefaultAsync(setting=>setting.Key==key,ct);if(setting is null)db.Settings.Add(new AppSetting{Key=key,Value=JsonSerializer.Serialize(quality)});else setting.Value=JsonSerializer.Serialize(quality);
        if(request.ReportId.HasValue)
        {
            var evaluated=await db.ResolutionReports.FirstOrDefaultAsync(report=>report.Id==request.ReportId.Value&&report.ResolutionId==request.ResolutionId&&report.NationalId==request.NationalId,ct);
            if(evaluated is not null)
            {
                evaluated.ApprovalStatus=request.Grade=="acceptable"?"approved":"rejected";
                evaluated.AdminFeedback=request.Grade=="needs-work"?request.Comment?.Trim()??"":"";
                var newest=await db.ResolutionReports.AsNoTracking().Where(report=>report.ResolutionId==request.ResolutionId&&report.NationalId==request.NationalId)
                    .OrderByDescending(report=>report.SubmittedAt).ThenByDescending(report=>report.Id).Select(report=>report.Id).FirstOrDefaultAsync(ct);
                if(newest==evaluated.Id)
                {
                    var progress=await db.Progress.FirstOrDefaultAsync(row=>row.ResolutionId==request.ResolutionId&&row.NationalId==request.NationalId,ct);
                    if(progress is null&&request.Grade=="needs-work")
                    {
                        progress=new ResolutionProgress{ResolutionId=request.ResolutionId,NationalId=request.NationalId};
                        db.Progress.Add(progress);
                    }
                    if(progress is not null)
                    {
                        progress.ApprovalStatus=evaluated.ApprovalStatus;
                        progress.AdminFeedback=evaluated.AdminFeedback;
                        if(request.Grade=="needs-work")progress.Status="in_progress";
                        else if(evaluated.ReportType=="completion")progress.Status="completed";
                    }
                }
            }
        }
        else
        {
            var hasCurrentReport=await db.ResolutionReports.AnyAsync(report=>report.ResolutionId==request.ResolutionId&&report.NationalId==request.NationalId,ct);
            if(!hasCurrentReport)
            {
                var progress=await db.Progress.FirstOrDefaultAsync(row=>row.ResolutionId==request.ResolutionId&&row.NationalId==request.NationalId,ct);
                if(progress is not null)
                {
                    progress.ApprovalStatus=request.Grade=="acceptable"?"approved":"rejected";
                    progress.AdminFeedback=request.Grade=="needs-work"?request.Comment?.Trim()??"":"";
                    progress.Status=request.Grade=="acceptable"?"completed":"in_progress";
                }
            }
        }
        db.Events.Add(new ResolutionEvent{ResolutionId=request.ResolutionId,NationalId=quality.ReviewerId,UserName=quality.ReviewerName,Text="ارزیابی کیفیت ارسال کاربر در کارنامه ثبت شد.",CreatedAt=quality.ReviewedAt});
        await db.SaveChangesAsync(ct);return Results.Ok(quality);
    }
}






