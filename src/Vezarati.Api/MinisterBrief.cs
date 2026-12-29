using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;

static class MinisterBrief
{
    public sealed record Selection(int Id,string? Obstacle,string? Decision);
    public sealed record Request(string? From,string? To,string? Cohort,string? Type,List<Selection>? Selected);
    sealed record Population(PerformanceReport.Snapshot Data,HashSet<string> People,Dictionary<int,List<(string Person,PerformanceReport.Obligation Row)>> Rows,DateOnly From,DateOnly To);
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/reports/performance/minister-brief",Options);
        app.MapPost("/api/reports/performance/minister-brief/preview",Preview);
    }
    static async Task<(Population? Data,IResult? Error)> Load(HttpContext context,AppDb db,string? from,string? to,string? cohort,string? type)
    {
        if(!AdminAccess.IsAdmin(context.User))return(null,Results.Forbid());
        context.Response.Headers.CacheControl="no-store";
        if(cohort is not("council" or "provinces")||type is not(null or "" or "all" or "standard" or "minister" or "provincial"))return(null,Results.BadRequest(new{error="گروه کاربران یا نوع مصوبه معتبر نیست."}));
        if(!PerformanceReport.TryMeetingRange(from,to,out var requestedFrom,out var requestedTo))return(null,Results.BadRequest(new{error="بازه تاریخ معتبر نیست."}));
        var end=requestedTo.HasValue&&requestedTo<ProvincialTrips.CurrentDate?requestedTo.Value:ProvincialTrips.CurrentDate;
        var start=requestedFrom??(end.Year>1||end.Month>3?end.AddMonths(-3):DateOnly.MinValue);
        if(start>end)return(null,Results.BadRequest(new{error="تاریخ شروع باید پیش از پایان بازه باشد."}));
        var data=await PerformanceReport.Read(db,context.User,start,end,type,context.RequestAborted);
        var people=PerformanceCohorts.Members(data,cohort)??[];
        people.IntersectWith(data.People.Keys);
        if(AdminAccess.Scope(context.User)=="minister-liaison")
            people.IntersectWith(await MinisterLiaisonAccess.People(db,context.User.FindFirstValue("minister-province")??"").ToListAsync(context.RequestAborted));
        var rows=people.SelectMany(person=>PerformanceReport.Obligations(data,person).Select(row=>(Person:person,Row:row)))
            .GroupBy(item=>item.Row.Work.Id).ToDictionary(group=>group.Key,group=>group.ToList());
        return(new(data,people,rows,start,end),null);
    }
    static object Summary(Population population)
    {
        var rows=population.Rows.Values.ToList();
        var responded=rows.Count(items=>items.Any(item=>item.Row.Latest is not null));
        var works=rows.Select(items=>items[0].Row.Work).ToList();
        return new{total=rows.Count,responded,withoutResponse=rows.Count-responded,completed=works.Count(work=>work.Status=="completed"),
            overdue=works.Count(work=>work.Status!="completed"&&work.DueDate<ProvincialTrips.CurrentDate),responsePercent=rows.Count==0?0:Math.Round(responded*100d/rows.Count,1),
            people=population.Rows.Values.SelectMany(items=>items.Select(item=>item.Person)).Distinct().Count()};
    }
    public static string Clip(string value,int length)
    {
        if(value.Length<=length)return value;
        if(length>0&&char.IsHighSurrogate(value[length-1]))length--;
        return value[..length]+"…";
    }
    static async Task<List<object>> Items(Population population,AppDb db,IEnumerable<int> selected,CancellationToken ct)
    {
        var ids=selected.ToList();
        var items=await db.Resolutions.AsNoTracking().Where(item=>ids.Contains(item.Id))
            .Select(item=>new{item.Id,item.Number,item.Text,item.Notes,item.Status,item.DueDate,item.IsConfidential}).ToListAsync(ct);
        return items.OrderBy(item=>ids.IndexOf(item.Id)).Select(item=>{
            var people=population.Rows[item.Id].Select(row=>row.Person).Distinct().Select(id=>population.Data.People[id]).ToList();
            var routing=string.Join("، ",people.Take(2).Select(person=>person.DisplayName))+(people.Count>2?$" و {people.Count-2} نفر دیگر":"");
            var metadata=Resolution.FromStoredNotes(item.Notes);
            return (object)new{item.Id,item.Number,title=Clip(string.Join(" ",item.Text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)),110),subject=metadata.Subject,item.Status,item.DueDate,item.IsConfidential,
                routing=Clip(routing,100),reportsReceived=population.Rows[item.Id].Any(row=>row.Row.Latest is not null),
                overdueDays=item.Status=="completed"||!item.DueDate.HasValue?0:Math.Max(0,ProvincialTrips.CurrentDate.DayNumber-item.DueDate.Value.DayNumber)};
        }).ToList();
    }
    public static async Task<IResult> Options(HttpContext context,AppDb db,string? from,string? to,string? cohort,string? type,string? q,int page=1,int? resolutionId=null)
    {
        var loaded=await Load(context,db,from,to,cohort,type);if(loaded.Error is not null)return loaded.Error;
        var population=loaded.Data!;var ids=population.Rows.Keys.ToList();
        var query=db.Resolutions.AsNoTracking().Where(item=>ids.Contains(item.Id));
        if(resolutionId.HasValue)query=query.Where(item=>item.Id==resolutionId.Value);
        if(!string.IsNullOrWhiteSpace(q)){var term=q.Trim();query=query.Where(item=>item.Number.Contains(term)||item.Text.Contains(term)||item.Id.ToString()==term);}
        var total=await query.CountAsync(context.RequestAborted);page=Math.Max(1,page);
        var chosen=await query.OrderBy(item=>item.Status=="completed").ThenBy(item=>item.DueDate).ThenBy(item=>item.Id).Skip((page-1)*20).Take(20).Select(item=>item.Id).ToListAsync(context.RequestAborted);
        var items=await Items(population,db,chosen,context.RequestAborted);
        return Results.Ok(new{from=population.From,to=population.To,cohort,type=type??"all",summary=Summary(population),total,page,items});
    }
    public static async Task<IResult> Preview(Request request,HttpContext context,AppDb db)
    {
        if(!AdminAccess.IsAdmin(context.User))return Results.Forbid();
        if(request.Selected is null||request.Selected.Count>5||request.Selected.Any(item=>item is null||item.Id<=0||!ValidNote(item.Obstacle)||!ValidNote(item.Decision))||request.Selected.Select(item=>item.Id).Distinct().Count()!=request.Selected.Count)
            return Results.BadRequest(new{error="حداکثر ۵ مصوبه یکتا انتخاب کنید؛ هر توضیح حداکثر ۱۴۰ نویسه باشد."});
        var loaded=await Load(context,db,request.From,request.To,request.Cohort,request.Type);if(loaded.Error is not null)return loaded.Error;
        var population=loaded.Data!;
        if(request.Selected.Any(item=>!population.Rows.ContainsKey(item.Id)))return Results.Json(new{error="یکی از مصوبات در بازه یا محدوده انتخاب‌شده قابل گزارش نیست؛ فهرست را به‌روز کنید."},statusCode:403);
        var items=await Items(population,db,request.Selected.Select(item=>item.Id),context.RequestAborted);
        if(items.Count!=request.Selected.Count)return Results.Conflict(new{error="فهرست مصوبات تغییر کرده است؛ پیش از چاپ دوباره انتخاب کنید."});
        // A read-only snapshot: preparing/printing a brief never modifies resolutions or sends messages.
        return Results.Ok(new{from=population.From,to=population.To,cohort=request.Cohort,type=request.Type??"all",generatedAt=DateTimeOffset.UtcNow,preparedBy=Clip(context.User.Identity?.Name??"ادمین",80),
            scope=PerformanceDelivery.ScopeLabel(context.User,request.Type),summary=Summary(population),items,
            selected=request.Selected.Select(item=>new{item.Id,obstacle=item.Obstacle?.Trim()??"",decision=item.Decision?.Trim()??""})});
    }
    static bool ValidNote(string? value)=>value is null||value.Length<=140&&!value.Any(character=>char.IsControl(character)&&character is not('\n' or '\r' or '\t'));
}
