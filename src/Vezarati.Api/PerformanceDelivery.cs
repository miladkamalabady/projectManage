using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;

static class PerformanceDelivery
{
    const string Prefix="performance-delivery:";
    public sealed record SendRequest(string NationalId,string RequestId,string? From=null,string? To=null,string? Type=null,string? MeetingFrom=null,string? MeetingTo=null,string? Cohort=null,string? Metrics=null);
    public sealed record Audit(string RecipientId,string SenderId,string SenderName,DateOnly From,DateOnly To,string Scope,DateTimeOffset QueuedAt,long QueueId,double? Score,bool Provisional,DateOnly? MeetingFrom=null,DateOnly? MeetingTo=null,string? Cohort=null,string? Metrics=null,string? PolicyMode=null);
    public static string ScopeLabel(ClaimsPrincipal user,string? type)=>AdminAccess.Scope(user) switch {
        "council"=>"مصوبات شورای معاونین","provincial"=>"مصوبات سفرهای استانی","minister"=>"دستورات ویژه وزیر",
        "minister-liaison"=>"دستورات ویژه وزیر استان "+user.FindFirstValue("minister-province"),
        _=>type switch{"standard"=>"مصوبات شورای معاونین","provincial"=>"مصوبات سفرهای استانی","minister"=>"دستورات ویژه وزیر",_=>"همه انواع مصوبات"}
    };
    static string Number(double? number)=>number.HasValue?number.Value.ToString("0.#",CultureInfo.InvariantCulture):"قابل محاسبه نیست";
    public static string Message(PerformanceReport.Card card,DateOnly from,DateOnly to,string scope)
    {
        var text="📋 کارنامه عملکرد\n"+card.DisplayName+" گرامی\nبازه موعدها: "+JalaliDate.FromGregorian(from)+" تا "+JalaliDate.FromGregorian(to)+"\nمحدوده: "+scope+
            "\nوضعیت گزارش‌ها تا زمان تهیه کارنامه؛ شامل ارسال‌های پس از پایان بازه\nمصوبات ارجاعی: "+card.TaskCount+"\nتعهدهای سررسیدشده: "+card.Obligations+"\nگزارش ارسال‌شده: "+card.ValidReports;
        text+="\nگزارش دوره‌ای: "+card.PeriodicReports+" · گزارش نهایی: "+card.FinalReports;
        if(card.Score.HasValue)
            text+="\nمیزان پاسخ‌دهی: "+Number(card.Coverage)+"٪\nارسال به‌موقع: "+Number(card.OnTimePercent)+"٪\nمیانگین تأخیر: "+Number(card.AverageDelay)+" روز\nامتیاز: "+Number(card.Score)+" از ۱۰۰";
        else text+="\nامتیاز با معیارهای انتخاب‌شده قابل محاسبه نیست.";
        if(card.Score.HasValue)text+="\nوضعیت: "+PerformancePolicy.StatusLabel(card.Score)+"؛ بر اساس ارزیابی‌های ثبت‌شده و پیش‌فرض قابل قبول";
        if(card.QualityAverage.HasValue)text+="\nمیانگین کیفیت: "+Number(card.QualityAverage)+" از ۱۰۰";
        if(card.DelegatedReports>0)text+="\nگزارش‌های نمایندگی: "+card.DelegatedReports+" (جدا از امتیاز تکمیل)";
        return text+"\nمبنای محاسبه، ارجاع‌ها و وضعیت فعلی سامانه است. برای توضیحات ارزیابی با دفتر وزارتی تماس بگیرید.";
    }
    public static async Task<IResult> Send(HttpContext context,AppDb db,SendRequest request)
    {
        if(!AdminAccess.IsAdmin(context.User))return Results.Forbid();
        if(string.IsNullOrWhiteSpace(request.NationalId)||!Guid.TryParse(request.RequestId,out var requestId)||request.Type is not(null or "" or "all" or "standard" or "minister" or "provincial"))return Results.BadRequest();
        if(!PerformanceMetrics.TryNormalize(request.Metrics,out var metrics))return Results.BadRequest(new{error="حداقل یک معیار معتبر برای محاسبه انتخاب کنید."});
        if(!PerformanceCohorts.Valid(request.Cohort))return Results.BadRequest(new{error="گروه کاربران معتبر نیست."});
        var ct=context.RequestAborted;var end=ProvincialTrips.CurrentDate;
        if(!string.IsNullOrWhiteSpace(request.To)){if(!DateOnly.TryParseExact(request.To,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var parsed))return Results.BadRequest();end=parsed<end?parsed:end;}
        var start=end.Year>1||end.Month>3?end.AddMonths(-3):DateOnly.MinValue;
        if(!string.IsNullOrWhiteSpace(request.From)){if(!DateOnly.TryParseExact(request.From,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var parsed))return Results.BadRequest();start=parsed;}
        if(start>end)return Results.BadRequest(new{error="بازه زمانی معتبر نیست."});
        if(!PerformanceReport.TryMeetingRange(request.MeetingFrom,request.MeetingTo,out var meetingStart,out var meetingEnd))return Results.BadRequest(new{error="بازهٔ تاریخ جلسه معتبر نیست."});
        var data=await PerformanceReport.Read(db,context.User,start,end,request.Type,ct,meetingFrom:meetingStart,meetingTo:meetingEnd);
        if(!data.People.TryGetValue(request.NationalId,out var person)||!data.ByPerson[request.NationalId].Any())return Results.NotFound(new{error="این کاربر در محدودهٔ انتخاب‌شده مصوبه‌ای ندارد."});
        var cohortMembers=PerformanceCohorts.Members(data,request.Cohort);
        if(cohortMembers is not null&&!cohortMembers.Contains(request.NationalId))return Results.NotFound(new{error="این کاربر عضو گروه انتخاب‌شدهٔ کارنامه نیست."});
        if(AdminAccess.Scope(context.User)!=null&&!data.ByPerson[request.NationalId].Any()&&!data.ByReporter[request.NationalId].Any())return Results.NotFound();
        var senderId=context.User.FindFirstValue(ClaimTypes.NameIdentifier)??"";var scope=ScopeLabel(context.User,request.Type);
        var key=Prefix+request.NationalId+":"+requestId.ToString("N");
        var previous=await db.Settings.AsNoTracking().Where(setting=>setting.Key==key).Select(setting=>setting.Value).SingleOrDefaultAsync(ct);
        if(previous is not null)
        {
            var audit=JsonSerializer.Deserialize<Audit>(previous);
            if(audit is null||audit.SenderId!=senderId||audit.From!=start||audit.To!=end||audit.Scope!=scope||audit.MeetingFrom!=meetingStart||audit.MeetingTo!=meetingEnd||(audit.Cohort??"")!=(request.Cohort??"")||!PerformanceMetrics.TryNormalize(audit.Metrics,out var previousMetrics)||previousMetrics!=metrics)return Results.Conflict(new{error="شناسه درخواست با ارسال قبلی مطابقت ندارد."});
            return Results.Ok(new{queued=true,duplicate=true,audit.QueueId,audit.QueuedAt});
        }
        if(!await db.Settings.AsNoTracking().AnyAsync(setting=>setting.Key=="BaleNotificationsEnabled"&&setting.Value=="true",ct))return Results.Conflict(new{error="ارسال بله در تنظیمات سامانه غیرفعال است."});
        var mobile=await db.Users.AsNoTracking().Where(user=>user.NationalId==request.NationalId).Select(user=>user.Mobile).SingleOrDefaultAsync(ct);
        if(string.IsNullOrWhiteSpace(mobile))return Results.BadRequest(new{error="برای این کاربر شماره موبایل ثبت نشده است."});
        var policy=PerformancePolicy.Current;var card=PerformanceReport.Evaluate(data,person,metrics,policy);var now=DateTimeOffset.UtcNow;var text=Message(card,start,end,scope);
        if(meetingStart.HasValue||meetingEnd.HasValue)text+="\nتاریخ جلسه: "+(meetingStart.HasValue?JalaliDate.FromGregorian(meetingStart.Value):"بدون محدودیت شروع")+" تا "+(meetingEnd.HasValue?JalaliDate.FromGregorian(meetingEnd.Value):"بدون محدودیت پایان");
        if(!string.IsNullOrEmpty(request.Cohort))text+="\nگروه کاربران: "+PerformanceCohorts.Label(request.Cohort);
        text+="\nمعیارهای محاسبه: "+PerformanceMetrics.Label(metrics)+"\n"+policy.Description;
        text+="\nقابل ارزیابی: "+card.AssessedTasks+" · خارج از محاسبه: "+card.ExcludedTasks;
        if(card.ExclusionReasons.Count>0)text+="\nعلت خروج: "+string.Join("؛ ",card.ExclusionReasons.Select(reason=>reason.Label+": "+reason.Count));
        text+="\nمصوبات دارای تعهد: "+card.AssessedTasks+" · پاسخ‌داده: "+card.RespondedTasks+" · بدون پاسخ: "+card.RemainingTasks;
        var queue=new BaleQueuedMessage{NationalId=request.NationalId,Mobile=mobile,Text=text,Status="pending",CreatedAtUnixMs=now.ToUnixTimeMilliseconds(),NextAttemptAtUnixMs=now.ToUnixTimeMilliseconds()};
        var browserPushQueued=await db.BrowserPushSubscriptions.AsNoTracking().AnyAsync(sub=>sub.NationalId==request.NationalId,ct);
        await using var transaction=await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.BaleMessageQueue.Add(queue);
            if(browserPushQueued)db.BrowserPushQueue.Add(new BrowserPushQueueItem{NationalId=request.NationalId,Title="کارنامه عملکرد شما آماده است",Text="ادمین کارنامه عملکرد شما را ارسال کرده است. برای مشاهده وارد سامانه شوید.",Url="/my-performance?from="+start.ToString("yyyy-MM-dd")+"&to="+end.ToString("yyyy-MM-dd")+(meetingStart.HasValue?"&meetingFrom="+meetingStart.Value.ToString("yyyy-MM-dd"):"")+(meetingEnd.HasValue?"&meetingTo="+meetingEnd.Value.ToString("yyyy-MM-dd"):"")+"&metrics="+Uri.EscapeDataString(metrics),Status="pending",CreatedAtUnixMs=now.ToUnixTimeMilliseconds(),NextAttemptAtUnixMs=now.ToUnixTimeMilliseconds()});
            db.Notifications.Add(new UserNotification{NationalId=request.NationalId,Type="performance-card",DateKey=key,Text=text,CreatedAt=now});
            await db.SaveChangesAsync(ct);
            var audit=new Audit(request.NationalId,senderId,context.User.Identity?.Name??"ادمین",start,end,scope,now,queue.Id,card.Score,card.Provisional,meetingStart,meetingEnd,request.Cohort,metrics,policy.Mode);
            db.Settings.Add(new AppSetting{Key=key,Value=JsonSerializer.Serialize(audit)});await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
        }
        catch(DbUpdateException exception) when(exception.InnerException is SqlException{Number:2601 or 2627})
        {
            await transaction.RollbackAsync(ct);await transaction.DisposeAsync();db.ChangeTracker.Clear();
            var existing=await db.Settings.AsNoTracking().Where(setting=>setting.Key==key).Select(setting=>setting.Value).SingleOrDefaultAsync(ct);
            if(existing is not null){var audit=JsonSerializer.Deserialize<Audit>(existing)!;if(audit.SenderId!=senderId||audit.From!=start||audit.To!=end||audit.Scope!=scope||audit.MeetingFrom!=meetingStart||audit.MeetingTo!=meetingEnd||(audit.Cohort??"")!=(request.Cohort??"")||!PerformanceMetrics.TryNormalize(audit.Metrics,out var previousMetrics)||previousMetrics!=metrics)return Results.Conflict(new{error="شناسه درخواست با ارسال قبلی مطابقت ندارد."});return Results.Ok(new{queued=true,duplicate=true,audit.QueueId,audit.QueuedAt});}
            throw;
        }
        return Results.Ok(new{queued=true,duplicate=false,queueId=queue.Id,queuedAt=now,browserPushQueued,browserPushNotice=browserPushQueued?"":"کاربر اشتراک فعال اعلان مرورگر ندارد."});
    }
    public static async Task<object> History(AppDb db,ClaimsPrincipal user,string nationalId,CancellationToken ct)
    {
        var prefix=Prefix+nationalId+":";var audits=new List<Audit>();
        foreach(var value in await db.Settings.AsNoTracking().Where(setting=>setting.Key.StartsWith(prefix)).Select(setting=>setting.Value).ToListAsync(ct))
            try{var audit=JsonSerializer.Deserialize<Audit>(value);if(audit is not null&&(user.IsInRole(AdminAccess.Full)||audit.SenderId==user.FindFirstValue(ClaimTypes.NameIdentifier)))audits.Add(audit);}catch(JsonException){}
        var recent=audits.OrderByDescending(audit=>audit.QueuedAt).Take(5).ToList();var ids=recent.Select(audit=>audit.QueueId).ToList();
        var queues=await db.BaleMessageQueue.AsNoTracking().Where(queue=>ids.Contains(queue.Id)&&queue.NationalId==nationalId).Select(queue=>new{queue.Id,queue.Status,queue.SentAtUnixMs}).ToDictionaryAsync(queue=>queue.Id,ct);
        return recent.Select(audit=>new{audit.SenderName,audit.QueuedAt,audit.Scope,audit.From,audit.To,audit.MeetingFrom,audit.MeetingTo,audit.Cohort,audit.Metrics,status=queues.GetValueOrDefault(audit.QueueId)?.Status??"unknown",sentAtUnixMs=queues.GetValueOrDefault(audit.QueueId)?.SentAtUnixMs}).ToList();
    }
}


