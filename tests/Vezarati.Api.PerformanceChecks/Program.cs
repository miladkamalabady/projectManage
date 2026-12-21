using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Vezarati.Api.Models;

static void Check(bool value,string message){if(!value)throw new Exception(message);}
static JsonElement Value(IResult result)=>JsonSerializer.SerializeToElement(result.GetType().GetProperty("Value")!.GetValue(result),new JsonSerializerOptions(JsonSerializerDefaults.Web));
static HttpContext Context(string role="ادمین",string id="admin")=>new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role),new Claim(ClaimTypes.NameIdentifier,id),new Claim(ClaimTypes.Name,"ارزیاب")],"test"))};
static DateTimeOffset At(int day)=>new(2026,1,day,9,0,0,TimeSpan.FromHours(3.5));
using var db=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance){IncludeInformationOnly=true};
db.Users.AddRange(new AppUser{NationalId="a",DisplayName="کاربر اول"},new AppUser{NationalId="b",DisplayName="کاربر دوم"},new AppUser{NationalId="c",DisplayName="رابط",Role=AdminAccess.MinisterLiaison,MinisterLiaisonProvince="فارس"},new AppUser{NationalId="admin",DisplayName="ارزیاب",Role="ادمین"});
db.Groups.Add(new ResolutionGroup{Id=1,Name="معاونت آزمون"});db.GroupMembers.AddRange(new GroupMember{GroupId=1,NationalId="a"},new GroupMember{GroupId=1,NationalId="b"});
Resolution Work(int id,int? due)=>new(){Id=id,SourceKey="test-"+id,Number=id.ToString(),MeetingDate=new(2026,1,1),StartDate=new(2026,1,1),DueDate=due.HasValue?new(2026,1,due.Value):null,Assignments=[new ResolutionAssignment{NationalId="a"}]};
var first=Work(1,10);first.GroupId=1;first.GroupAssignments=[new ResolutionGroupAssignment{GroupId=1}];first.RequiresReportAttachment=true;
var second=Work(2,11);second.PublishToAll=true;
var info=Work(3,2);info.IsForInformation=true;var cancelled=Work(4,2);cancelled.Status="cancelled";var draft=Work(5,2);draft.IsCommitteeDraft=true;
var future=Work(6,null);future.DueDate=new(2026,2,10);var noDue=Work(7,null);
var minister=Work(8,15);minister.IsSpecialTracking=true;minister.Assignments=[new ResolutionAssignment{NationalId="b"}];
db.Resolutions.AddRange(first,second,info,cancelled,draft,future,noDue,minister);
ResolutionReport Report(int id,int resolutionId,string person,int day)=>new(){Id=id,ResolutionId=resolutionId,NationalId=person,ReportType="completion",PeriodKey="completion:"+id,Text="PRIVATE BODY "+id,ApprovalStatus="approved",SubmittedAt=At(day)};
db.ResolutionReports.AddRange(Report(1,1,"a",8),Report(2,1,"a",9),Report(3,2,"a",12),Report(4,8,"c",16));var rejected=Report(5,1,"a",10);rejected.ApprovalStatus="rejected";db.ResolutionReports.Add(rejected);
db.Attachments.Add(new ResolutionAttachment{ResolutionId=1,ResolutionReportId=2,UploadedBy="a",OriginalName="proof.jpg"});await db.SaveChangesAsync();
var start=new DateOnly(2026,1,1);var end=new DateOnly(2026,1,31);
var snapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);
Check(snapshot.Works.Count==5,"Information/cancelled/committee exclusion");Check(!JsonSerializer.Serialize(snapshot).Contains("PRIVATE BODY"),"Body text loaded into summary");
var card=PerformanceReport.Evaluate(snapshot,snapshot.People["a"]);
Check(card.TaskCount==4&&card.Obligations==2,"Assignments counted more than once or unexpired tasks penalized");Check(card.ValidReports==2&&card.Coverage==100&&card.OnTimePercent==50,"Duplicate/rejected report handling");Check(card.PendingReviews==0&&!card.Provisional&&card.QualityAverage==70&&card.Score==75,"Pending quality treated as zero");Check(card.AverageDelay==0.5&&card.CompleteDocuments==1,"Timeliness or attachment coverage");
var narrowSnapshot=await PerformanceReport.Read(db,Context().User,start,new DateOnly(2026,1,11),null,CancellationToken.None);
var narrowCard=PerformanceReport.Evaluate(narrowSnapshot,narrowSnapshot.People["a"]);
var lateRow=PerformanceReport.Obligations(narrowSnapshot,"a").Single(row=>row.Work.Id==2);
Check(narrowCard.Obligations==2&&narrowCard.ValidReports==2&&lateRow.Latest?.Id==3&&lateRow.DelayDays==1,"A report after the selected end date must remain submitted with its actual delay");
var narrowDetail=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-11",null,null,null,null,null,"a"));
Check(narrowDetail.GetProperty("items").EnumerateArray().Single(row=>row.GetProperty("resolutionId").GetInt32()==2).GetProperty("hasReport").GetBoolean(),"Filtered detail incorrectly labels late report as not sent");
Check(PerformanceReport.Evaluate(snapshot,snapshot.People["a"],"response").Score==100&&PerformanceReport.Evaluate(snapshot,snapshot.People["a"],"time").Score==50&&PerformanceReport.Evaluate(snapshot,snapshot.People["a"],"quality").Score==70,"Selected metrics must exclusively determine score");
var selectedDetail=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,"a",metrics:"response"));Check(selectedDetail.GetProperty("card").GetProperty("score").GetDouble()==100&&selectedDetail.GetProperty("metrics").GetString()=="response","Detail ignores selected scoring metric");
var selectedExport=Value(await PerformanceReport.Export(Context(),db,"2026-01-01","2026-01-31",null,"کاربر اول",null,null,null,"json",metrics:"quality"));Check(selectedExport.GetProperty("items")[0].GetProperty("score").GetDouble()==70,"Export ignores selected quality metric");
Check(PerformanceReport.Evaluate(snapshot,snapshot.People["b"],"quality").Score==null,"Quality without any report must not invent a score");
var changedFiles=new PerformanceReport.Snapshot(snapshot.People,snapshot.Works.Select(work=>work with{RequiresFile=!work.RequiresFile}).ToList(),snapshot.Recipients,snapshot.Reports.Select(report=>report with{HasFiles=!report.HasFiles}).ToList(),snapshot.Reviews,snapshot.From,snapshot.To,snapshot.Members,snapshot.Groups);
Check(PerformanceReport.Evaluate(changedFiles,snapshot.People["a"]).Score==card.Score,"Documents must never affect score");
Check((await PerformanceReport.Get(Context(),db,null,null,null,null,null,null,null,null,metrics:"")).GetType().Name.StartsWith("BadRequest"),"Empty scoring metrics accepted");
Check((await PerformanceReport.Export(Context(),db,null,null,null,null,null,null,null,"json",metrics:"documents")).GetType().Name.StartsWith("BadRequest"),"Removed document metric accepted");
var invalid=await PerformanceReport.Review(Context(),db,new(1,"a",2,"needs-work",""));Check(invalid.GetType().Name.StartsWith("BadRequest"),"Missing review explanation accepted");Check((await PerformanceReport.Review(Context("ادمین","a"),db,new(1,"a",2,"complete",""))).GetType().Name.StartsWith("BadRequest"),"Self review accepted");
Check((await PerformanceReport.Review(Context("ادمین دستورات ویژه وزیر"),db,new(1,"a",2,"complete",""))).GetType().Name=="NotFound","Review scope bypass");
await PerformanceReport.Review(Context(),db,new(1,"a",2,"complete","مستندات کافی است"));await PerformanceReport.Review(Context(),db,new(2,"a",3,"acceptable",""));
snapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);card=PerformanceReport.Evaluate(snapshot,snapshot.People["a"]);
Check(!card.Provisional&&card.QualityAverage==85&&card.Score==79.2,"Final weighted score");Check(await db.Events.CountAsync()==2&&await db.BaleMessageQueue.CountAsync()==0,"Missing audit or unintended messages");
var delegated=PerformanceReport.Evaluate(snapshot,snapshot.People["c"]);Check(delegated.DelegatedReports==1&&delegated.ValidReports==0&&delegated.Score==0,"Delegated report creates duplicate completion credit");
var detail=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,"a"));Check(detail.GetProperty("total").GetInt32()==2,"Detail/summary obligation mismatch");
var evidence=Value(await PerformanceReport.Evidence(Context(),db,1,"a",2));Check(evidence.GetProperty("text").GetString()=="PRIVATE BODY 2"&&evidence.GetProperty("attachments").GetArrayLength()==1,"Evidence/report files lost");Check((await PerformanceReport.Evidence(Context(),db,1,"b",2)).GetType().Name=="NotFound","Evidence identity spoof");Check((await PerformanceReport.Get(Context("کاربر","a"),db,null,null,null,null,null,null,null,null)).GetType().Name=="ForbidHttpResult","Non-admin access");
var legacy=new ResolutionProgress{ResolutionId=1,NationalId="b",ReportText="legacy",UpdatedAt=At(9),ApprovalStatus="approved"};db.Progress.Add(legacy);await db.SaveChangesAsync();await PerformanceReport.Review(Context(),db,new(1,"b",null,"complete","",At(9)));legacy.ReportText="changed";legacy.UpdatedAt=At(10);await db.SaveChangesAsync();snapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);Check(PerformanceReport.Obligations(snapshot,"b").Single(row=>row.Work.Id==1).Review?.Grade=="acceptable","Legacy review reused after report changed");Check((await PerformanceReport.Review(Context(),db,new(1,"b",null,"complete","",At(9)))).GetType().Name.StartsWith("Conflict"),"Stale legacy review accepted");
var periodic=new PerformanceReport.Work(20,"20",start,start,end,"in_progress",null,true,"weekly",false,false,null);Check(PerformanceReport.Periods(periodic,start,end,null).Count()==4,"Weekly obligations");Check(PerformanceReport.Periods(periodic,start,end,new DateOnly(2026,1,10)).Count()==1,"Periods after completion");var monthly=periodic with{StartDate=new DateOnly(2026,1,31),Frequency="monthly",DueDate=new DateOnly(2026,3,31)};Check(PerformanceReport.Periods(monthly,start,new DateOnly(2026,3,31),null).Select(row=>row.Due).SequenceEqual([new DateOnly(2026,2,28),new DateOnly(2026,3,31)]),"Month-end periods");
var defaultRange=Value(await PerformanceReport.Get(Context(),db,null,"2026-01-31",null,null,null,null,null,null));Check(defaultRange.GetProperty("from").GetString()==""&&defaultRange.GetProperty("to").GetString()=="2026-01-31","Missing start must remain unbounded");
for(var index=0;index<60;index++)db.Users.Add(new AppUser{NationalId="extra-"+index,DisplayName="کاربر اضافی "+index});await db.SaveChangesAsync();var firstPage=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,null));var secondPage=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,null,2));Check(firstPage.GetProperty("items").GetArrayLength()==50&&secondPage.GetProperty("items").GetArrayLength()==14,"User pagination");
var orderedCards=firstPage.GetProperty("items").EnumerateArray().Concat(secondPage.GetProperty("items").EnumerateArray()).ToList();
var orderedScores=orderedCards.Select(card=>card.GetProperty("score").ValueKind==JsonValueKind.Null?(double?)null:card.GetProperty("score").GetDouble()).ToList();
Check(orderedScores.Distinct().Count()>1,"Score ordering fixture needs distinct scores");
Check(orderedScores.SequenceEqual(orderedScores.OrderByDescending(score=>score)),"Scorecards must sort by score descending across pages");
var deliveryId=Guid.NewGuid().ToString();var delivery=new PerformanceDelivery.SendRequest("a",deliveryId,"2026-01-01","2026-01-31","all");
Check((await PerformanceDelivery.Send(Context("کاربر","a"),db,delivery)).GetType().Name=="ForbidHttpResult","Non-admin can send scorecards");
Check((await PerformanceDelivery.Send(Context(),db,delivery)).GetType().Name.StartsWith("Conflict"),"Disabled Bale accepted");db.Settings.Add(new AppSetting{Key="BaleNotificationsEnabled",Value="true"});await db.SaveChangesAsync();
Check((await PerformanceDelivery.Send(Context(),db,delivery)).GetType().Name.StartsWith("BadRequest"),"Missing mobile accepted");var recipient=await db.Users.SingleAsync(user=>user.NationalId=="a");recipient.Mobile="09120000000";await db.SaveChangesAsync();
Check((await PerformanceDelivery.Send(Context("ادمین دستورات ویژه وزیر","scoped-admin"),db,delivery)).GetType().Name.StartsWith("NotFound"),"Scoped sender sees another department's scorecard");
db.BrowserPushSubscriptions.Add(new BrowserPushSubscription{NationalId="a",Endpoint="https://push.example.test/a",P256dh="test",Auth="test",CreatedAt=At(1)});await db.SaveChangesAsync();
var sent=Value(await PerformanceDelivery.Send(Context(),db,delivery));Check(sent.GetProperty("queued").GetBoolean()&&!sent.GetProperty("duplicate").GetBoolean(),"Not queued");Check(await db.BaleMessageQueue.CountAsync()==1,"Automatic notification generated duplicate Bale message");var message=await db.BaleMessageQueue.SingleAsync();Check(message.NationalId=="a"&&message.Mobile=="09120000000"&&!message.Text.Contains("PRIVATE BODY")&&message.Text.Contains("همه انواع مصوبات"),"Wrong recipient, scope or private report leak");
Check(sent.GetProperty("browserPushQueued").GetBoolean()&&await db.BrowserPushQueue.CountAsync()==1,"Scorecard did not enqueue browser notification");var scorePush=await db.BrowserPushQueue.SingleAsync();Check(scorePush.NationalId=="a"&&scorePush.Url=="/my-performance?from=2026-01-01&to=2026-01-31&metrics=response%2Ctime%2Cquality"&&!scorePush.Text.Contains("PRIVATE BODY"),"Wrong scorecard push target, range or privacy");
Check(Value(await PerformanceDelivery.Send(Context(),db,delivery)).GetProperty("duplicate").GetBoolean()&&await db.BaleMessageQueue.CountAsync()==1,"Retry queued a duplicate scorecard");Check((await PerformanceDelivery.Send(Context(),db,delivery with{From="2026-01-02"})).GetType().Name.StartsWith("Conflict"),"Idempotency key reused for another period");
Check(await db.BrowserPushQueue.CountAsync()==1,"Retry created duplicate browser notification");
var history=JsonSerializer.SerializeToElement(await PerformanceDelivery.History(db,Context().User,"a",CancellationToken.None),new JsonSerializerOptions(JsonSerializerDefaults.Web));Check(history.GetArrayLength()==1&&history[0].GetProperty("status").GetString()=="pending","Delivery audit/status missing");message.Status="sent";message.SentAtUnixMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();await db.SaveChangesAsync();history=JsonSerializer.SerializeToElement(await PerformanceDelivery.History(db,Context().User,"a",CancellationToken.None),new JsonSerializerOptions(JsonSerializerDefaults.Web));Check(history[0].GetProperty("status").GetString()=="sent","Actual send status not reflected");
var userB=await db.Users.SingleAsync(user=>user.NationalId=="b");userB.Mobile="09120000001";await db.SaveChangesAsync();await PerformanceDelivery.Send(Context(),db,new("b",Guid.NewGuid().ToString(),"2026-01-01","2026-01-31","all"));Check((await db.BaleMessageQueue.OrderByDescending(queue=>queue.Id).FirstAsync()) .Text.Contains("پیش‌فرض قابل قبول"),"Provisional scorecard presented as final");
Check(await db.BrowserPushQueue.CountAsync()==1,"Browser push queued for user without a subscription");
var hiddenHistory=JsonSerializer.SerializeToElement(await PerformanceDelivery.History(db,Context("ادمین دستورات ویژه وزیر","scoped-admin").User,"a",CancellationToken.None));Check(hiddenHistory.GetArrayLength()==0,"Scoped sender can read another sender's delivery history");
var repeatNow=new DateTimeOffset(2026,3,31,10,0,0,TimeSpan.Zero);
Check(PeriodicReportPolicy.IsRecent(repeatNow.AddDays(-5),repeatNow)&&!PeriodicReportPolicy.IsRecent(repeatNow.AddMonths(-1),repeatNow),"Recent-report warning boundary");
var repeatedKey=PeriodicReportPolicy.RepeatKey("weekly:2026-01-08");
Check(PeriodicReportPolicy.BaseKey(repeatedKey)=="weekly:2026-01-08"&&repeatedKey!=PeriodicReportPolicy.RepeatKey("weekly:2026-01-08"),"Repeat keys must preserve period and uniqueness");
var repeatedWork=periodic with{Id=900};
var firstPeriodic=new PerformanceReport.Submission(900,900,"a","periodic","weekly:2026-01-08",At(8),"approved",false);
var latestPeriodic=firstPeriodic with{Id=901,PeriodKey=repeatedKey,SubmittedAt=At(9)};
var repeatSnapshot=new PerformanceReport.Snapshot(new(){["a"]=snapshot.People["a"]},[repeatedWork],new(){[900]=["a"]},[firstPeriodic,latestPeriodic],new(),start,end,new(),new());
var repeatedRows=PerformanceReport.Obligations(repeatSnapshot,"a");
Check(repeatedRows.Count==2&&repeatedRows.Select(row=>row.Latest?.Id).Order().SequenceEqual(new int?[]{900,901}),"Each periodic submission must be counted");
var newDefaultReport=new ResolutionReport{ResolutionId=1,NationalId="a",ReportType="completion",PeriodKey="default-quality-test",Text="گزارش جدید",SubmittedAt=At(12),ApprovalStatus="approved"};
db.ResolutionReports.Add(newDefaultReport);await db.SaveChangesAsync();
PerformanceReport.RegisterInitialQuality(db,newDefaultReport);await db.SaveChangesAsync();
var defaultSnapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);
var defaultSubmission=defaultSnapshot.Reports.Single(report=>report.Id==newDefaultReport.Id);
Check(defaultSnapshot.Reviews[defaultSubmission.Key].Grade=="acceptable"&&PerformanceReport.QualityScore(defaultSnapshot.Reviews[defaultSubmission.Key].Grade)==70,"New reports must have persisted acceptable quality");
var defaultReviewKey = "report:" + newDefaultReport.Id;
var resolutionReviews = Value(await PerformanceReport.ResolutionReviews(Context(), db, 1));
Check(!resolutionReviews.GetProperty("reviews").TryGetProperty(defaultReviewKey, out _),
    "Default quality must not count as a manual review");
Check(!resolutionReviews.GetProperty("reviews").TryGetProperty("legacy:b", out _),
    "A review of a previous legacy submission must not count for the current response");
Check((await PerformanceReport.ResolutionReviews(Context(AdminAccess.Minister), db, 1)).GetType().Name == "NotFound",
    "Resolution reviews bypassed administrator scope");
var pendingResolutions = Value(await PerformanceReport.PendingResolutionReviews(Context(), db));
Check(pendingResolutions.GetProperty("1").GetInt32() == 2, "Pending list must count unreviewed latest modern and legacy reports");
Check(pendingResolutions.TryGetProperty("8", out _) && !pendingResolutions.TryGetProperty("2", out _) && !pendingResolutions.TryGetProperty("7", out _),
    "Pending list must include other resolutions with reports and omit resolutions without a report");
var scopedPending = Value(await PerformanceReport.PendingResolutionReviews(Context(AdminAccess.Minister), db));
Check(!scopedPending.TryGetProperty("1", out _), "Pending list bypassed administrator scope");
await PerformanceReport.Review(Context(),db,new(1,"a",newDefaultReport.Id,"complete","تغییر توسط ادمین"));
var currentLegacy = await db.Progress.SingleAsync(row => row.ResolutionId == 1 && row.NationalId == "b");
await PerformanceReport.Review(Context(),db,new(1,"b",null,"acceptable","",currentLegacy.UpdatedAt));
pendingResolutions = Value(await PerformanceReport.PendingResolutionReviews(Context(), db));
Check(!pendingResolutions.TryGetProperty("1", out _), "Resolution with all latest responses reviewed remained in the pending list");

resolutionReviews = Value(await PerformanceReport.ResolutionReviews(Context(), db, 1));
Check(resolutionReviews.GetProperty("reviews").GetProperty(defaultReviewKey).GetProperty("grade").GetString() == "complete",
    "Manual review did not appear in resolution status");
defaultSnapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);
Check(defaultSnapshot.Reviews[defaultSubmission.Key].Grade=="complete","Admin must be able to override default quality");
var recurring=Work(910,22);recurring.RequiresPeriodicReport=true;recurring.ReportFrequency="weekly";recurring.Status="completed";
db.Resolutions.Add(recurring);db.ResolutionReports.Add(new ResolutionReport{Id=910,ResolutionId=910,NationalId="a",ReportType="periodic",PeriodKey="weekly:2026-01-08",SubmittedAt=At(8),Text="گزارش دوره اول",ApprovalStatus="approved"});await db.SaveChangesAsync();
var recurringSnapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);
var recurringRows=PerformanceReport.Obligations(recurringSnapshot,"a").Where(row=>row.Work.Id==910).ToList();
Check(recurringRows.Count==1&&recurringRows.Count(row=>row.Latest is not null)==1&&!recurringRows.Any(row=>row.PeriodKey=="completion"),"Periodic report must count only against its own period, without a fictitious completion obligation or blocking later periods");
var periodsResponse=Value(await PeriodicReportPeriods.Read(910,Context("کاربر","a"),db));
Check(periodsResponse.GetArrayLength()==3&&periodsResponse[0].GetProperty("submissions").GetArrayLength()==1&&periodsResponse[1].GetProperty("submissions").GetArrayLength()==0,"Period picker history must match scorecard periods");
Check((await PeriodicReportPeriods.Read(910,Context("کاربر","b"),db)).GetType().Name=="ForbidHttpResult","Other user's period history exposed");
db.ResolutionReports.AddRange(new ResolutionReport{Id=911,ResolutionId=910,NationalId="a",ReportType="completion",PeriodKey="completion:911",SubmittedAt=At(21),Text="نهایی",ApprovalStatus="approved"},new ResolutionReport{Id=912,ResolutionId=910,NationalId="a",ReportType="completion",PeriodKey="completion:912",SubmittedAt=At(22),Text="نهایی اصلاح‌شده",ApprovalStatus="approved"});await db.SaveChangesAsync();
recurringSnapshot=await PerformanceReport.Read(db,Context().User,start,end,null,CancellationToken.None);
recurringRows=PerformanceReport.Obligations(recurringSnapshot,"a").Where(row=>row.Work.Id==910).ToList();
Check(recurringRows.Count==2&&recurringRows.Count(row=>row.PeriodKey=="completion")==1&&recurringRows.Single(row=>row.PeriodKey=="completion").Latest?.Id==912,"Final reports must count exactly once, keeping latest evidence");
var recurringCard=PerformanceReport.Evaluate(recurringSnapshot,recurringSnapshot.People["a"]);
Check(recurringCard.PeriodicReports>=1&&recurringCard.FinalReports>=1,"Report counts missing from scorecard");
Check(periodsResponse[0].GetProperty("submissions")[0].GetProperty("text").GetString()=="گزارش دوره اول","User history must contain previous report text");
using(var sqlDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseSqlServer("Server=localhost;Database=sql-shape-check;Integrated Security=true;TrustServerCertificate=true").Options,NullLogger<AppDb>.Instance))
{
    var splitQuery=ResolutionReadQueries.Full(sqlDb,Context().User,true);
    var splitSql=splitQuery.ToQueryString();var joinedSql=splitQuery.AsSingleQuery().ToQueryString();
    Check(joinedSql.Contains("[ResolutionEvents]")&&joinedSql.Contains("[ResolutionAttachments]"),"Fixture must include the full resolution collections");
    Check(!splitSql.Contains("[ResolutionEvents]")&&!splitSql.Contains("[ResolutionAttachments]"),"Full list query must not multiply events and attachments in its root SQL");
}
var ownResult=Value(await PerformanceReport.Self(Context("کاربر","a"),db,"2026-01-01","2026-01-31"));
Check(ownResult.GetProperty("card").GetProperty("nationalId").GetString()=="a"&&!ownResult.TryGetProperty("summary",out _),"Self scorecard must expose only authenticated user detail");
Check(ownResult.GetProperty("items").EnumerateArray().All(row=>!row.GetProperty("canReview").GetBoolean()),"Self scorecard must be read only");
Check((await PerformanceReport.Self(new DefaultHttpContext(),db,null,null)).GetType().Name=="ForbidHttpResult","Anonymous self scorecard exposed");
var missingClaimContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,"کاربر")],"test"))};
Check((await PerformanceReport.Self(missingClaimContext,db,null,null)).GetType().Name=="UnauthorizedHttpResult","Self endpoint without identifier exposes all users");
Check(ownResult.GetProperty("items").EnumerateArray().All(row=>row.GetProperty("resolutionId").GetInt32()!=8),"Personal scorecard exposes another user's minister directive");
var scopedExport=Value(await PerformanceReport.Export(Context("ادمین دستورات ویژه وزیر"),db,"2026-01-01","2026-01-31",null,null,null,null,null,"json"));
Check(scopedExport.GetProperty("items").EnumerateArray().All(card=>card.GetProperty("nationalId").GetString()!="a"),"Scoped admin export exposes unrelated council scorecards");
var currentAdminCard=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,"a"));
Check(ownResult.GetProperty("card").GetProperty("score").GetDouble()==currentAdminCard.GetProperty("card").GetProperty("score").GetDouble(),"Personal and admin score calculations differ");
Check((await PerformanceReport.Export(Context("کاربر","a"),db,null,null,null,null,null,null,null,"json")).GetType().Name=="ForbidHttpResult","User can export everyone else's scorecards");
var allScorecards=Value(await PerformanceReport.Export(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,"json"));
Check(allScorecards.GetProperty("items").GetArrayLength()==allScorecards.GetProperty("total").GetInt32()&&allScorecards.GetProperty("items").GetArrayLength()>50,"Export/print omitted other pages");
Check(allScorecards.GetProperty("summary").GetProperty("scoreBands").EnumerateArray().Sum(band=>band.GetProperty("count").GetInt32())==allScorecards.GetProperty("total").GetInt32(),"Charts must cover all filtered users");
var filteredScorecards=Value(await PerformanceReport.Export(Context(),db,"2026-01-01","2026-01-31",null,"کاربر اول",null,null,null,"json"));Check(filteredScorecards.GetProperty("total").GetInt32()==1,"Export ignores search filter");
var spreadsheet=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)await PerformanceReport.Export(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,"xlsx");
if(Environment.GetEnvironmentVariable("PERFORMANCE_TEST_XLSX") is {Length:>0} outputPath)File.WriteAllBytes(outputPath,spreadsheet.FileContents.ToArray());
using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(spreadsheet.FileContents.ToArray())))
{
 Check(archive.GetEntry("[Content_Types].xml")!=null&&archive.GetEntry("xl/workbook.xml")!=null,"Invalid XLSX package");
 using var sheetStream=archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();var sheet=System.Xml.Linq.XDocument.Load(sheetStream);System.Xml.Linq.XNamespace xmlNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
 Check(sheet.Descendants(xmlNs+"row").Count()==allScorecards.GetProperty("total").GetInt32()+2,"XLSX rows lost");
 Check(sheet.Descendants(xmlNs+"c").First().Attribute("t")?.Value=="inlineStr","Excel text cells must not be executable formulas");
}
using(var assignmentDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 assignmentDb.Users.AddRange(new AppUser{NationalId="assigned",DisplayName="دارای مصوبه"},new AppUser{NationalId="empty",DisplayName="بدون مصوبه"},new AppUser{NationalId="undated",DisplayName="مصوبه بدون موعد"});
 assignmentDb.Resolutions.AddRange(new Resolution{Id=1,SourceKey="assigned",Number="1",MeetingDate=start,DueDate=start.AddDays(10),Assignments=[new ResolutionAssignment{NationalId="assigned"}]},new Resolution{Id=2,SourceKey="undated",Number="2",MeetingDate=start,Assignments=[new ResolutionAssignment{NationalId="undated"}]});await assignmentDb.SaveChangesAsync();
 var assignedList=Value(await PerformanceReport.Get(Context(),assignmentDb,"2026-01-01","2026-01-31",null,null,null,null,null,null));
 Check(assignedList.GetProperty("total").GetInt32()==2&&assignedList.GetProperty("items").EnumerateArray().All(card=>card.GetProperty("taskCount").GetInt32()>0),"Unassigned users must be excluded while users with undated assignments remain");
 Check(assignedList.GetProperty("summary").GetProperty("scoreBands").EnumerateArray().Sum(band=>band.GetProperty("count").GetInt32())==2,"Charts include unassigned users");
 var assignedExport=Value(await PerformanceReport.Export(Context(),assignmentDb,"2026-01-01","2026-01-31",null,null,null,null,null,"json"));Check(assignedExport.GetProperty("total").GetInt32()==2,"Bulk print includes unassigned users");
 var assignedExcel=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)await PerformanceReport.Export(Context(),assignmentDb,"2026-01-01","2026-01-31",null,null,null,null,null,"xlsx");
 using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(assignedExcel.FileContents.ToArray())))using(var reader=new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open()))Check(!reader.ReadToEnd().Contains("بدون مصوبه"),"Excel includes unassigned user");
 Check((await PerformanceReport.Get(Context(),assignmentDb,"2026-01-01","2026-01-31",null,null,null,null,null,"empty")).GetType().Name.StartsWith("NotFound"),"Unassigned detail can still be printed");
 Check((await PerformanceDelivery.Send(Context(),assignmentDb,new("empty",Guid.NewGuid().ToString(),"2026-01-01","2026-01-31","all"))).GetType().Name.StartsWith("NotFound"),"Unassigned user can still receive a scorecard");
}
using(var warningDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 const string warningId="0123456789";warningDb.Users.Add(new AppUser{NationalId=warningId,DisplayName="گیرنده هشدار",Mobile="09120000000"});warningDb.Groups.Add(new ResolutionGroup{Id=1,Name="گروه هشدار"});warningDb.GroupMembers.Add(new GroupMember{GroupId=1,NationalId=warningId});
 for(var i=1;i<=12;i++)warningDb.Resolutions.Add(new Resolution{Id=i,SourceKey="warning-"+i,Number=i.ToString(),Text=i==1?"PRIVATE WARNING BODY":new string('x',1000),IsConfidential=i==1,MeetingDate=start,DueDate=start,Status="delayed",Assignments=[new ResolutionAssignment{NationalId=warningId}]});
 warningDb.Resolutions.AddRange(new Resolution{Id=13,SourceKey="warning-group",Number="13",MeetingDate=start,DueDate=start,Status="delayed",GroupId=1},new Resolution{Id=14,SourceKey="warning-all",Number="14",MeetingDate=start,DueDate=start,Status="delayed",PublishToAll=true},new Resolution{Id=15,SourceKey="warning-done",Number="15",MeetingDate=start,DueDate=start,Status="delayed",Assignments=[new ResolutionAssignment{NationalId=warningId}],Progress=[new ResolutionProgress{NationalId=warningId,Status="completed"}]});
 warningDb.BrowserPushSubscriptions.Add(new BrowserPushSubscription{NationalId=warningId,Endpoint="https://push.example.test/warnings",P256dh="test",Auth="test",CreatedAt=At(1)});await warningDb.SaveChangesAsync();
 var query=ReportWarnings.Query(warningDb,Context().User,warningId,ProvincialTrips.CurrentDate);Check(await query.CountAsync()==14,"Recipient filter must include direct/group/all assignments and exclude personally completed work");
 var warningResponse=Value(await ReportWarnings.Send(warningId,warningDb,Context(),NullLogger<ReportWarnings>.Instance));Check(warningResponse.GetProperty("count").GetInt32()==14&&warningResponse.GetProperty("queued").GetBoolean(),"Warning queue count mismatch");
 Check(await warningDb.BaleMessageQueue.CountAsync()==1&&await warningDb.BrowserPushQueue.CountAsync()==1,"Warning queues missing or duplicated");var warningText=(await warningDb.BaleMessageQueue.SingleAsync()).Text;Check(!warningText.Contains("PRIVATE WARNING BODY")&&warningText.Contains("6 مصوبه")&&warningText.Length<3500,"Warning payload must redact confidential text and preserve full count with bounded detail");
 Check((await ReportWarnings.Send(warningId,warningDb,Context("کاربر",warningId),NullLogger<ReportWarnings>.Instance)).GetType().Name=="ForbidHttpResult","Non-admin warning send allowed");
 Check((await ReportWarnings.Send(warningId,warningDb,Context(AdminAccess.Minister),NullLogger<ReportWarnings>.Instance)).GetType().Name.StartsWith("Conflict"),"Scoped admin warned unrelated council work");
 using var warningSqlDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseSqlServer("Server=localhost;Database=sql-shape-check;Integrated Security=true;TrustServerCertificate=true").Options,NullLogger<AppDb>.Instance);
 var warningSql=ReportWarnings.Query(warningSqlDb,Context().User,warningId,ProvincialTrips.CurrentDate).OrderBy(row=>row.DueDate).ThenBy(row=>row.Id).Take(8).ToQueryString();Check(warningSql.Contains("TOP(")&&!warningSql.Contains("[ReportText]")&&!warningSql.Contains("[ResolutionAttachments]"),"Warning query loads unbounded or unnecessary report data");
}
using(var meetingDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance))
{
 const string memberId="0123456789";meetingDb.Users.AddRange(new AppUser{NationalId=memberId,DisplayName="کاربر جلسات",Mobile="09120000000"},new AppUser{NationalId="old-member",DisplayName="جلسه قدیمی"});
 meetingDb.Meetings.AddRange(new Meeting{Id=1,Date=start,Title="جلسه اول"},new Meeting{Id=2,Date=start.AddDays(14),Title="جلسه میانی"},new Meeting{Id=3,Date=end,Title="جلسه آخر"});
 for(var i=1;i<=3;i++)meetingDb.Resolutions.Add(new Resolution{Id=i,SourceKey="meeting-filter-"+i,Number=i.ToString(),MeetingId=i,MeetingDate=i==1?start:i==2?start.AddDays(14):end,DueDate=end,Assignments=i==1?[new ResolutionAssignment{NationalId=memberId},new ResolutionAssignment{NationalId="old-member"}]:[new ResolutionAssignment{NationalId=memberId}]});
 meetingDb.Resolutions.Add(new Resolution{Id=4,SourceKey="legacy-meeting",Number="4",MeetingDate=start.AddDays(14),DueDate=end,Assignments=[new ResolutionAssignment{NationalId=memberId}]});
 meetingDb.ResolutionReports.Add(new ResolutionReport{Id=1,ResolutionId=2,NationalId=memberId,Text="گزارش جلسه میانی",ReportType="completion",PeriodKey="completion:1",SubmittedAt=At(25),ApprovalStatus="approved"});meetingDb.Settings.Add(new AppSetting{Key="BaleNotificationsEnabled",Value="true"});meetingDb.BrowserPushSubscriptions.Add(new BrowserPushSubscription{NationalId=memberId,Endpoint="https://push.example.test/meetings",P256dh="test",Auth="test",CreatedAt=At(1)});await meetingDb.SaveChangesAsync();
 var filteredMeetings=Value(await PerformanceReport.Get(Context(),meetingDb,"2026-01-01","2026-01-31",null,null,null,null,null,null,meetingFrom:"2026-01-15",meetingTo:"2026-01-15"));
 Check(filteredMeetings.GetProperty("total").GetInt32()==1&&filteredMeetings.GetProperty("items")[0].GetProperty("taskCount").GetInt32()==2,"Meeting range must apply before aggregation and exclude users without matching work");
 var meetingDetail=Value(await PerformanceReport.Get(Context(),meetingDb,"2026-01-01","2026-01-31",null,null,null,null,null,memberId,meetingFrom:"2026-01-15",meetingTo:"2026-01-15"));
 var middleRow=meetingDetail.GetProperty("items").EnumerateArray().Single(row=>row.GetProperty("resolutionId").GetInt32()==2);
 Check(middleRow.GetProperty("meetingDate").GetString()=="2026-01-15"&&middleRow.GetProperty("meetingTitle").GetString()=="جلسه میانی"&&middleRow.GetProperty("hasReport").GetBoolean(),"Meeting columns must be supplied without filtering by report submission date");
 Check(meetingDetail.GetProperty("items").EnumerateArray().Single(row=>row.GetProperty("resolutionId").GetInt32()==4).GetProperty("meetingTitle").GetString()=="","Unlinked legacy meetings must not invent a title");
 var meetingSelf=Value(await PerformanceReport.Self(Context("کاربر",memberId),meetingDb,"2026-01-01","2026-01-31",meetingFrom:"2026-01-15",meetingTo:"2026-01-15"));Check(meetingSelf.GetProperty("card").GetProperty("score").GetDouble()==meetingDetail.GetProperty("card").GetProperty("score").GetDouble(),"Self meeting filter differs from admin calculation");
 var meetingPrint=Value(await PerformanceReport.Export(Context(),meetingDb,"2026-01-01","2026-01-31",null,null,null,null,null,"json","2026-01-15","2026-01-15"));Check(meetingPrint.GetProperty("total").GetInt32()==1&&meetingPrint.GetProperty("meetingFrom").GetString()=="2026-01-15","Print ignores meeting filter");
 var meetingExcel=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)await PerformanceReport.Export(Context(),meetingDb,"2026-01-01","2026-01-31",null,null,null,null,null,"xlsx","2026-01-15","2026-01-15");
 using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(meetingExcel.FileContents.ToArray())))using(var reader=new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open())){var xml=reader.ReadToEnd();Check(xml.Contains("از تاریخ جلسه")&&xml.Contains("2026-01-15")&&!xml.Contains("جلسه قدیمی"),"Excel does not reflect meeting filter");}
 Check((await PerformanceReport.Get(Context(),meetingDb,null,null,null,null,null,null,null,null,meetingFrom:"2026-02-01",meetingTo:"2026-01-01")).GetType().Name.StartsWith("BadRequest"),"Reversed meeting dates accepted");
 Check((await PerformanceReport.Self(Context("کاربر",memberId),meetingDb,null,null,meetingFrom:"invalid")).GetType().Name.StartsWith("BadRequest"),"Malformed meeting dates accepted");
 var lowerBound=Value(await PerformanceReport.Get(Context(),meetingDb,"2026-01-01","2026-01-31",null,null,null,null,null,null,meetingFrom:"2026-01-31"));Check(lowerBound.GetProperty("items")[0].GetProperty("taskCount").GetInt32()==1,"Meeting lower bound is not inclusive or one-sided");
 var meetingRequest=new PerformanceDelivery.SendRequest(memberId,Guid.NewGuid().ToString(),"2026-01-01","2026-01-31","all","2026-01-15","2026-01-15");await PerformanceDelivery.Send(Context(),meetingDb,meetingRequest);
 Check((await meetingDb.BaleMessageQueue.SingleAsync()).Text.Contains("تاریخ جلسه:")&&(await meetingDb.BrowserPushQueue.SingleAsync()).Url.Contains("meetingFrom=2026-01-15&meetingTo=2026-01-15"),"Delivery omitted meeting scope or deep link range");
 Check((await PerformanceDelivery.Send(Context(),meetingDb,meetingRequest with{MeetingFrom="2026-01-31",MeetingTo="2026-01-31"})).GetType().Name.StartsWith("Conflict"),"Idempotency key reused for a different meeting range");
 var editedSession=await meetingDb.Meetings.SingleAsync(meeting=>meeting.Id==1);editedSession.Date=start.AddDays(19);editedSession.Title="جلسه ویرایش‌شده";await meetingDb.SaveChangesAsync();
 var editedDetail=Value(await PerformanceReport.Get(Context(),meetingDb,"2026-01-01","2026-01-31",null,null,null,null,null,memberId,meetingFrom:"2026-01-20",meetingTo:"2026-01-20"));
 Check(editedDetail.GetProperty("total").GetInt32()==1&&editedDetail.GetProperty("items")[0].GetProperty("meetingDate").GetString()=="2026-01-20"&&editedDetail.GetProperty("items")[0].GetProperty("meetingTitle").GetString()=="جلسه ویرایش‌شده","Meeting filter and detail must use current related meeting date/title after edits");
}
using(var cohortDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance))
{
 cohortDb.Users.AddRange(new AppUser{NationalId="council-person",DisplayName="شخص شورا",Mobile="09120000000"},new AppUser{NationalId="province-person",DisplayName="شخص استان",Mobile="09120000001"},new AppUser{NationalId="shared-person",DisplayName="عضو مشترک"},new AppUser{NationalId="unclassified-person",DisplayName="فرد بدون گروه"});
 cohortDb.Groups.AddRange(new ResolutionGroup{Id=1,Name="شوراي معاونين"},new ResolutionGroup{Id=2,Name="مدیران‌کل"});cohortDb.GroupMembers.AddRange(new GroupMember{GroupId=1,NationalId="council-person"},new GroupMember{GroupId=1,NationalId="shared-person"},new GroupMember{GroupId=2,NationalId="province-person"},new GroupMember{GroupId=2,NationalId="shared-person"});
 cohortDb.Resolutions.AddRange(new Resolution{Id=1,SourceKey="cohort-standard",Number="1",MeetingDate=start,DueDate=end,PublishToAll=true},new Resolution{Id=2,SourceKey="cohort-minister",Number="2",MeetingDate=start,DueDate=end,IsSpecialTracking=true,SpecialTrackingType="minister",Assignments=[new ResolutionAssignment{NationalId="province-person"}]});cohortDb.Settings.Add(new AppSetting{Key="BaleNotificationsEnabled",Value="true"});cohortDb.ResolutionReports.Add(new ResolutionReport{ResolutionId=1,NationalId="unclassified-person",Text="گزارش فرد خارج از گروه",ReportType="completion",PeriodKey="completion:unclassified",SubmittedAt=At(20),ApprovalStatus="approved"});await cohortDb.SaveChangesAsync();
 var councilCards=Value(await PerformanceReport.Get(Context(),cohortDb,"2026-01-01","2026-01-31",null,null,null,null,null,null,cohort:"council"));
 var provinceCards=Value(await PerformanceReport.Get(Context(),cohortDb,"2026-01-01","2026-01-31",null,null,null,null,null,null,cohort:"provinces"));
 Check(councilCards.GetProperty("total").GetInt32()==1&&councilCards.GetProperty("items")[0].GetProperty("nationalId").GetString()=="council-person","Council cohort includes provincial/shared/unclassified users");
 Check(provinceCards.GetProperty("total").GetInt32()==2&&provinceCards.GetProperty("items").EnumerateArray().Select(card=>card.GetProperty("nationalId").GetString()).ToHashSet().SetEquals(["province-person","shared-person"]),"Provincial cohort does not follow authoritative group membership");
 Check(councilCards.GetProperty("summary").GetProperty("averageScore").GetDouble()==0&&provinceCards.GetProperty("summary").GetProperty("averageScore").GetDouble()==0,"Average score includes a user outside the selected cohort");
 Check(provinceCards.GetProperty("summary").GetProperty("scoreBands").EnumerateArray().Sum(band=>band.GetProperty("count").GetInt32())==2,"Charts combine cohorts");
 var provinceStandard=Value(await PerformanceReport.Get(Context(),cohortDb,"2026-01-01","2026-01-31","standard",null,null,null,null,null,cohort:"provinces"));Check(provinceStandard.GetProperty("total").GetInt32()==2,"People cohort was confused with provincial-trip resolution type");
 Check((await PerformanceReport.Get(Context(),cohortDb,"2026-01-01","2026-01-31",null,null,null,null,null,"shared-person",cohort:"council")).GetType().Name.StartsWith("NotFound"),"Cross-cohort detail access allowed");
 Check((await PerformanceReport.Get(Context(),cohortDb,null,null,null,null,null,null,null,null,cohort:"all")).GetType().Name.StartsWith("BadRequest"),"Invalid mixed cohort accepted");
 var provincePrint=Value(await PerformanceReport.Export(Context(),cohortDb,"2026-01-01","2026-01-31",null,null,null,null,null,"json",cohort:"provinces"));Check(provincePrint.GetProperty("total").GetInt32()==2&&provincePrint.GetProperty("cohort").GetString()=="provinces","Print ignored cohort");
 var provinceExcel=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)await PerformanceReport.Export(Context(),cohortDb,"2026-01-01","2026-01-31",null,null,null,null,null,"xlsx",cohort:"provinces");using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(provinceExcel.FileContents.ToArray())))using(var reader=new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open())){var xml=reader.ReadToEnd();Check(xml.Contains("استان‌ها")&&!xml.Contains("شخص شورا")&&!xml.Contains("فرد بدون گروه"),"Excel combines cohorts");}
 Check((await PerformanceDelivery.Send(Context(),cohortDb,new("province-person",Guid.NewGuid().ToString(),"2026-01-01","2026-01-31","all",Cohort:"council"))).GetType().Name.StartsWith("NotFound"),"Sent a scorecard to the wrong cohort");
 await PerformanceDelivery.Send(Context(),cohortDb,new("province-person",Guid.NewGuid().ToString(),"2026-01-01","2026-01-31","all",Cohort:"provinces"));Check((await cohortDb.BaleMessageQueue.SingleAsync()).Text.Contains("گروه کاربران: استان‌ها"),"Delivery omitted cohort label");
}
using(var worksheetDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 worksheetDb.Users.AddRange(new AppUser{NationalId="owner",DisplayName="مدیر"},new AppUser{NationalId="other",DisplayName="فرد دیگر"});worksheetDb.Meetings.Add(new Meeting{Id=1,Date=start,Title="جلسه فرم"});worksheetDb.Resolutions.AddRange(new Resolution{Id=1,SourceKey="worksheet-owned",Number="001",Text="عنوان مصوبه فرم",MeetingDate=start,MeetingId=1,Assignments=[new ResolutionAssignment{NationalId="owner"}]},new Resolution{Id=2,SourceKey="worksheet-other",Number="002",Text="متن خصوصی فرد دیگر",MeetingDate=start,Assignments=[new ResolutionAssignment{NationalId="other"}]});await worksheetDb.SaveChangesAsync();
 var worksheet=Value(await ResolutionWorksheet.Read(new([1]),Context("کاربر","owner"),worksheetDb));Check(worksheet.GetArrayLength()==1&&worksheet[0].GetProperty("meeting").GetString()=="جلسه فرم"&&worksheet[0].GetProperty("number").GetString()=="001","Worksheet must contain owned meeting data and preserve resolution number");
 Check(worksheet[0].GetProperty("department").GetString()==""&&worksheet[0].GetProperty("executionReport").GetString()==""&&worksheet[0].GetProperty("executionDate").GetString()=="","Hand-off fields must be blank");
 Check(((IStatusCodeHttpResult)await ResolutionWorksheet.Read(new([2]),Context("کاربر","owner"),worksheetDb)).StatusCode==403,"Worksheet exposes another user's resolution");
 Check(((IStatusCodeHttpResult)await ResolutionWorksheet.Read(new([1,2]),Context("کاربر","owner"),worksheetDb)).StatusCode==403,"Worksheet partially exports unauthorized selection");
 var worksheetFile=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)await ResolutionWorksheet.Read(new([1]),Context("کاربر","owner"),worksheetDb,"xlsx");
 if(Environment.GetEnvironmentVariable("WORKSHEET_TEST_XLSX") is {Length:>0} worksheetOutput)File.WriteAllBytes(worksheetOutput,worksheetFile.FileContents.ToArray());
 using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(worksheetFile.FileContents.ToArray())))
 {
  using var reader=new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());var xml=System.Xml.Linq.XDocument.Parse(reader.ReadToEnd());System.Xml.Linq.XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  var cells=xml.Descendants(ns+"row").Last().Elements(ns+"c").ToList();Check(cells.Count==7&&cells.Skip(4).All(cell=>cell.Value==""),"Excel worksheet must contain seven columns and three blank hand-off fields");Check(archive.GetEntry("xl/styles.xml")!=null,"Worksheet lacks printable border styles");
 }
}
// Ranking uses rounded displayed scores, dense ties, null scores unranked.
var rankFixture=PerformanceReport.RankCards(new[]{card with{NationalId="r4",Score=null},card with{NationalId="r3",Score=70},card with{NationalId="r1",Score=90},card with{NationalId="r2",Score=90}});
Check(rankFixture.Select(item=>item.Rank).SequenceEqual(new int?[]{1,1,2,null}),"Tied ranks or unscored rank incorrect");
var cutoffFixture=PerformanceReport.RankCards(new double?[]{100,90,80,70,60,60,60,50,null}.Select((score,index)=>card with{NationalId="cutoff-"+index,Score=score}));
var cutoffLeaders=PerformanceReport.TopLeaders(cutoffFixture);
Check(cutoffLeaders.Count==7&&cutoffLeaders.Count(item=>item.Rank==5)==3&&!cutoffLeaders.Any(item=>item.Score==50||item.Score==null),"Fifth-place ties were truncated or lower scores included");
var equalLeaders=PerformanceReport.TopLeaders(PerformanceReport.RankCards(Enumerable.Range(1,12).Select(index=>card with{NationalId="equal-"+index,Score=100})));
Check(equalLeaders.Count==12&&equalLeaders.All(item=>item.Rank==1),"Large shared first place was truncated");
Check(PerformanceReport.TopLeaders([]).Count==0,"Empty podium returned people");
var denseTies=PerformanceReport.RankCards(new double?[]{100,100,100,100,90,90,80,70,60,50,null}.Select((score,index)=>card with{NationalId="dense-"+index,Score=score}));
Check(denseTies.Select(item=>item.Rank).SequenceEqual(new int?[]{1,1,1,1,2,2,3,4,5,6,null}),"Ranks skip after shared places");
Check(PerformanceReport.TopLeaders(denseTies).Count==9,"Top five dense ranks were truncated by number of people");
var firstRankPage=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,null,page:1));
var secondRankPage=Value(await PerformanceReport.Get(Context(),db,"2026-01-01","2026-01-31",null,null,null,null,null,null,page:2));
Check(firstRankPage.GetProperty("topFive").GetRawText()==secondRankPage.GetProperty("topFive").GetRawText(),"Leaders change with pagination");
foreach(var ranked in allScorecards.GetProperty("items").EnumerateArray())if(ranked.GetProperty("score").ValueKind!=JsonValueKind.Null){var score=ranked.GetProperty("score").GetDouble();Check(ranked.GetProperty("rank").GetInt32()==1+allScorecards.GetProperty("items").EnumerateArray().Where(other=>other.GetProperty("score").ValueKind!=JsonValueKind.Null&&other.GetProperty("score").GetDouble()>score).Select(other=>other.GetProperty("score").GetDouble()).Distinct().Count(),"Rank resets across pages or ties");}
using(var notificationDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 notificationDb.Settings.Add(new AppSetting{Key="BaleNotificationsEnabled",Value="true"});notificationDb.Users.Add(new AppUser{NationalId="admin",Mobile="09121111111"});await notificationDb.SaveChangesAsync();
 notificationDb.Notifications.Add(new UserNotification{NationalId="admin",Type="periodic-report",Text="گزارش دوره‌ای",DateKey="periodic-test"});await notificationDb.SaveChangesAsync();
 Check(await notificationDb.Notifications.CountAsync()==1&&await notificationDb.BaleMessageQueue.CountAsync()==0&&await notificationDb.BrowserPushQueue.CountAsync()==1,"Periodic submission should preserve in-app/browser notification without Bale");
 notificationDb.Notifications.Add(new UserNotification{NationalId="admin",Type="event",Text="رویداد",DateKey="event-test"});await notificationDb.SaveChangesAsync();Check(await notificationDb.BaleMessageQueue.CountAsync()==1,"Other Bale notifications were suppressed");
}
using(var subjectDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 Check((await ResolutionSubjects.Save(new(["منابع انسانی"]),Context("کاربر","ordinary"),subjectDb)).GetType().Name=="ForbidHttpResult","Non-admin changed resolution subjects");
 Check((await ResolutionSubjects.Read(Context("کاربر","ordinary"),subjectDb)).GetType().Name=="ForbidHttpResult","Non-admin read subject management");
 Check((await ResolutionSubjects.Save(new(["کیفیت","كيفيت"]),Context(),subjectDb)).GetType().Name.StartsWith("BadRequest"),"Equivalent Persian subject duplicates accepted");
 Check((await ResolutionSubjects.Save(new([new string('x',121)]),Context(),subjectDb)).GetType().Name.StartsWith("BadRequest"),"Overlong subject accepted");
 await ResolutionSubjects.Save(new(["منابع انسانی","برنامه‌ریزی"]),Context(),subjectDb);
 Check(await ResolutionSubjects.IsAllowed(subjectDb,null,null)&&await ResolutionSubjects.IsAllowed(subjectDb,"",null),"Subject became mandatory");
 Check(await ResolutionSubjects.IsAllowed(subjectDb,"منابع انسانی",null)&&!await ResolutionSubjects.IsAllowed(subjectDb,"تعریف نشده",null),"Unconfigured subject accepted");
 var subjectWork=new Resolution{Id=1,SourceKey="subject-test",Number="1",Notes="یادداشت اصلی",Province="فارس",MinisterCategory="سایر",Priority="فوری",Subject="منابع انسانی"};subjectDb.Resolutions.Add(subjectWork);await subjectDb.SaveChangesAsync();subjectDb.ChangeTracker.Clear();
 var raw=await subjectDb.Resolutions.Select(item=>item.Notes).SingleAsync();var parsed=Resolution.FromStoredNotes(raw);
 Check(parsed.Subject=="منابع انسانی"&&parsed.Notes=="یادداشت اصلی"&&parsed.Priority=="فوری"&&parsed.Province=="فارس"&&parsed.MinisterCategory=="سایر","Subject metadata broke roundtrip or other metadata");
 subjectWork=await subjectDb.Resolutions.SingleAsync();subjectWork.Notes="یادداشت ویرایش شده";subjectWork.Priority="آنی";await subjectDb.SaveChangesAsync();subjectDb.ChangeTracker.Clear();subjectWork=await subjectDb.Resolutions.SingleAsync();Check(subjectWork.Subject=="منابع انسانی"&&subjectWork.Notes=="یادداشت ویرایش شده","Editing notes erased subject");
 await ResolutionSubjects.Save(new(["برنامه‌ریزی"]),Context(),subjectDb);Check(subjectWork.Subject=="منابع انسانی"&&await ResolutionSubjects.IsAllowed(subjectDb,"منابع انسانی",subjectWork.Subject)&&!await ResolutionSubjects.IsAllowed(subjectDb,"منابع انسانی",null),"Retiring subject altered history or allowed new use");
 subjectWork.Subject="";await subjectDb.SaveChangesAsync();subjectDb.ChangeTracker.Clear();subjectWork=await subjectDb.Resolutions.SingleAsync();Check(subjectWork.Subject==""&&subjectWork.Priority=="آنی"&&subjectWork.Province=="فارس","Clearing optional subject damaged metadata");
 Check((await AdminAccess.CanRequest(new DefaultHttpContext{Request={Path="/api/settings/resolution-subjects",Method="GET"},User=Context(AdminAccess.Council).User},subjectDb)),"Scoped admin cannot load subjects");
}
var restored=PerformancePolicy.Current;
Check(restored.Mode=="standard"&&restored.ResponseWeight==35&&restored.TimeWeight==30&&restored.QualityWeight==25,"Previous scoring weights were not restored");
var regular=PerformanceReport.Evaluate(snapshot,snapshot.People["a"],policy:restored);
Check(regular.Score==PerformanceReport.Evaluate(snapshot,snapshot.People["a"]).Score&&regular.ScoreParts.Any(part=>part.Key=="time"&&part.Weight>0),"Time criterion was not restored");
Check(Math.Abs(regular.ScoreParts.Sum(part=>part.Weight)-100)<0.2&&Math.Abs(regular.ScoreParts.Sum(part=>part.Points)-regular.Score!.Value)<0.11,"Score breakdown disagrees with score");
Check(PerformancePolicy.StatusLabel(85)=="عملکرد مطلوب"&&PerformancePolicy.StatusLabel(60)=="رو به پیشرفت"&&PerformancePolicy.StatusLabel(0)=="نیازمند همراهی"&&PerformancePolicy.StatusLabel(null)=="قابل محاسبه نیست","Gentle score labels incorrect");
var noResponseSnapshot=new PerformanceReport.Snapshot(snapshot.People,snapshot.Works,snapshot.Recipients,[],[],snapshot.From,snapshot.To,snapshot.Members,snapshot.Groups);
Check(PerformanceReport.Evaluate(noResponseSnapshot,snapshot.People["a"],policy:restored).Score==0,"Scoring invents points without a response");
using(var trendDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 trendDb.Users.AddRange(new AppUser{NationalId="a",DisplayName="الف"},new AppUser{NationalId="other",DisplayName="دیگری"});
 trendDb.Resolutions.AddRange(new Resolution{Id=1,SourceKey="trend-before",Number="1",MeetingDate=new(2026,1,1),DueDate=new(2026,1,10),Assignments=[new ResolutionAssignment{NationalId="a"}]},new Resolution{Id=2,SourceKey="trend-current",Number="2",MeetingDate=new(2026,1,16),DueDate=new(2026,1,25),Assignments=[new ResolutionAssignment{NationalId="a"}]});
 trendDb.ResolutionReports.AddRange(new ResolutionReport{ResolutionId=1,NationalId="a",Text="پاسخ دیرتر",SubmittedAt=At(20),ReportType="completion",PeriodKey="completion:1",ApprovalStatus="approved"},new ResolutionReport{ResolutionId=2,NationalId="a",Text="پاسخ به‌موقع",SubmittedAt=At(25),ReportType="completion",PeriodKey="completion:2",ApprovalStatus="approved"});await trendDb.SaveChangesAsync();
 var trend=Value(await PerformanceTrend.Read(Context(),trendDb,"a","2026-01-16","2026-01-30",null,"response",null,null,null));
 Check(trend.GetProperty("previousFrom").GetString()=="2026-01-01"&&trend.GetProperty("previousTo").GetString()=="2026-01-15","Comparison windows overlap or differ in length");
 Check(trend.GetProperty("previous").GetProperty("score").GetDouble()==0&&trend.GetProperty("current").GetProperty("score").GetDouble()==100&&trend.GetProperty("delta").GetDouble()==100,"Late submissions leaked into prior-period score");
 Check((await PerformanceTrend.Read(Context("کاربر","other"),trendDb,"a","2026-01-16","2026-01-30",null,null,null,null,null)).GetType().Name=="ForbidHttpResult","User can read another user's trend");
 Check((await PerformanceTrend.Read(Context(AdminAccess.Minister,"scoped-admin"),trendDb,"a","2026-01-16","2026-01-30",null,null,null,null,null)).GetType().Name.StartsWith("NotFound"),"Scoped admin trend bypassed scope");
 var missingBaseline=Value(await PerformanceTrend.Read(Context(),trendDb,"a","2026-01-01","2026-01-15",null,null,null,null,null));Check(missingBaseline.GetProperty("delta").ValueKind==JsonValueKind.Null,"Missing baseline treated as zero");
 var ownPending=Value(await PerformanceReport.Self(Context("کاربر","a"),trendDb,"2026-01-01","2026-01-30",pendingOnly:true));Check(ownPending.GetProperty("total").GetInt32()==0,"Personal pending filter includes answered resolutions");
 trendDb.Resolutions.Add(new Resolution{Id=3,SourceKey="trend-pending",Number="3",MeetingDate=new(2026,1,16),DueDate=new(2026,1,26),Assignments=[new ResolutionAssignment{NationalId="a"}]});await trendDb.SaveChangesAsync();
 var pendingDetail=Value(await PerformanceReport.Get(Context(),trendDb,"2026-01-01","2026-01-31",null,null,null,null,null,"a",pendingOnly:true));
 Check(pendingDetail.GetProperty("total").GetInt32()==1&&pendingDetail.GetProperty("items").EnumerateArray().All(item=>!item.GetProperty("hasReport").GetBoolean()),"Pending drilldown contains reported work or omits pending tasks");
 Check(pendingDetail.GetProperty("card").GetProperty("remainingTasks").GetInt32()==1,"Pending task count missing");
}
using(var briefDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 briefDb.Users.AddRange(new AppUser{NationalId="c1",DisplayName="مسئول شورا"},new AppUser{NationalId="c2",DisplayName="مسئول دوم شورا"},new AppUser{NationalId="p1",DisplayName="مسئول استان"});
 briefDb.Groups.AddRange(new ResolutionGroup{Id=1,Name="شورای معاونین"},new ResolutionGroup{Id=2,Name="مدیران کل استان‌ها"});
 briefDb.GroupMembers.AddRange(new GroupMember{GroupId=1,NationalId="c1"},new GroupMember{GroupId=1,NationalId="c2"},new GroupMember{GroupId=2,NationalId="p1"});
 Resolution BriefWork(int id,string[] people,string status="before")=>new(){Id=id,SourceKey="brief-"+id,Number="B"+id,Text="مصوبه آزمایشی "+id,MeetingDate=new(2026,1,1),DueDate=new(2026,1,10),Status=status,Assignments=people.Select(person=>new ResolutionAssignment{NationalId=person}).ToList()};
 briefDb.Resolutions.AddRange(BriefWork(1,["c1","c2"]),BriefWork(2,["c1"],"completed"),BriefWork(3,["p1"]),BriefWork(4,["c1","p1"]));
 var futureBrief=BriefWork(5,["c1"]);futureBrief.DueDate=new(2027,1,10);briefDb.Resolutions.Add(futureBrief);
 var ministerBrief=BriefWork(6,["c1"]);ministerBrief.IsSpecialTracking=true;ministerBrief.SpecialTrackingType="minister";briefDb.Resolutions.Add(ministerBrief);
 briefDb.ResolutionReports.Add(new ResolutionReport{ResolutionId=1,NationalId="c1",Text="PRIVATE FULL REPORT",ReportType="completion",PeriodKey="completion:brief",ApprovalStatus="approved",SubmittedAt=At(10)});await briefDb.SaveChangesAsync();
 var options=Value(await MinisterBrief.Options(Context(),briefDb,"2026-01-01","2026-01-31","council","standard",null));
 Check(options.GetProperty("summary").GetProperty("total").GetInt32()==3&&options.GetProperty("summary").GetProperty("responded").GetInt32()==1&&options.GetProperty("summary").GetProperty("completed").GetInt32()==1,"Brief conflates responses with completed execution or double-counts recipients");
 Check(!options.GetRawText().Contains("PRIVATE FULL REPORT")&&options.GetProperty("items").EnumerateArray().All(item=>!item.GetProperty("routing").GetString()!.Contains("مسئول استان")),"Brief leaks report bodies or mixes cohorts");
 var provincial=Value(await MinisterBrief.Options(Context(),briefDb,"2026-01-01","2026-01-31","provinces","all",null));Check(provincial.GetProperty("summary").GetProperty("total").GetInt32()==2&&provincial.GetProperty("items").EnumerateArray().All(item=>!item.GetProperty("routing").GetString()!.Contains("مسئول شورا")),"Provincial brief includes council people");
 var scoped=Value(await MinisterBrief.Options(Context(AdminAccess.Minister),briefDb,"2026-01-01","2026-01-31","council","all",null));Check(scoped.GetProperty("total").GetInt32()==1&&scoped.GetProperty("items")[0].GetProperty("id").GetInt32()==6,"Brief bypasses admin scope");
 Check((await MinisterBrief.Options(Context("کاربر","c1"),briefDb,null,null,"council","all",null)).GetType().Name=="ForbidHttpResult","Non-admin read minister brief");
 var forbiddenBrief=await MinisterBrief.Preview(new("2026-01-01","2026-01-31","council","standard",[new(3,"","")]),Context(),briefDb);Check(forbiddenBrief.GetType().GetProperty("StatusCode")?.GetValue(forbiddenBrief) is 403,"Preview accepts out-of-cohort selection");
 var tooMany=await MinisterBrief.Preview(new(null,null,"council","all",Enumerable.Range(1,6).Select(id=>new MinisterBrief.Selection(id,"","")).ToList()),Context(),briefDb);Check(tooMany.GetType().Name.StartsWith("BadRequest"),"More than five brief selections accepted");
 Check((await MinisterBrief.Preview(new(null,null,"council","all",[new(1,new string('x',141),"")]),Context(),briefDb)).GetType().Name.StartsWith("BadRequest"),"Overlong brief notes accepted");
 Check((await MinisterBrief.Preview(new(null,null,"council","all",[new(1,"",""),new(1,"","")]),Context(),briefDb)).GetType().Name.StartsWith("BadRequest"),"Duplicate selections accepted");
 Check((await MinisterBrief.Options(Context(),briefDb,"2026-01-31","2026-01-01","council","all",null)).GetType().Name.StartsWith("BadRequest"),"Reversed brief range accepted");
 var preview=Value(await MinisterBrief.Preview(new("2026-01-01","2026-01-31","council","standard",[new(4,"مانع دوم","تصمیم دوم"),new(1,"مانع اول","تصمیم اول")]),Context(),briefDb));
 Check(preview.GetProperty("selected")[0].GetProperty("id").GetInt32()==4&&preview.GetProperty("selected")[0].GetProperty("obstacle").GetString()=="مانع دوم"&&preview.GetProperty("summary").GetProperty("total").GetInt32()==3,"Preview loses selection order, notes or all-population summary");
 Check(await briefDb.Events.CountAsync()==0&&await briefDb.Settings.CountAsync()==0&&await briefDb.BaleMessageQueue.CountAsync()==0,"Preparing brief wrote data or sent messages");
 var requestContext=Context(AdminAccess.Council);requestContext.Request.Path="/api/reports/performance/minister-brief/preview";requestContext.Request.Method="POST";Check(await AdminAccess.CanRequest(requestContext,briefDb),"Scoped admin middleware blocks brief preview");
}
using(var searchDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 searchDb.Groups.AddRange(new ResolutionGroup{Id=1,Name="شورای معاونین"},new ResolutionGroup{Id=2,Name="مدیران کل استان‌ها"});
 for(var index=0;index<70;index++){
  var nationalId="004420"+index.ToString("D4");searchDb.Users.Add(new AppUser{NationalId=nationalId,DisplayName=index==69?"ياسر   كريمي":"A"+index.ToString("D3"),Title="مدیر واحد کرمانی",LastName="خانوادگی "+index.ToString("D3")});searchDb.GroupMembers.Add(new GroupMember{GroupId=1,NationalId=nationalId});
 }
 for(var index=0;index<10;index++){var id="province-"+index;searchDb.Users.Add(new AppUser{NationalId=id,DisplayName="استانی "+index});searchDb.GroupMembers.Add(new GroupMember{GroupId=2,NationalId=id});}
 searchDb.Resolutions.AddRange(new Resolution{Id=1,SourceKey="search-council",Number="1",MeetingDate=start,DueDate=end,GroupId=1},new Resolution{Id=2,SourceKey="search-province",Number="2",MeetingDate=start,DueDate=end,GroupId=2});await searchDb.SaveChangesAsync();
 var firstSearchPage=Value(await PerformanceReport.Get(Context(),searchDb,"2026-01-01","2026-01-31",null,null,null,null,null,null,cohort:"council"));
 var nextSearchPage=Value(await PerformanceReport.Get(Context(),searchDb,"2026-01-01","2026-01-31",null,null,null,null,null,null,page:2,cohort:"council"));
 Check(firstSearchPage.GetProperty("total").GetInt32()==70&&firstSearchPage.GetProperty("items").GetArrayLength()==50&&nextSearchPage.GetProperty("items").GetArrayLength()==20,"Cohort pagination fixture lost people");
 Check(!firstSearchPage.GetProperty("items").EnumerateArray().Any(item=>item.GetProperty("nationalId").GetString()=="0044200069"),"Search fixture must be outside first page");
 var searchContext=Context();var located=Value(await PerformanceReport.Get(searchContext,searchDb,"2026-01-01","2026-01-31",null,"کریمی یاسر",null,null,null,null,cohort:"council"));
 Check(located.GetProperty("total").GetInt32()==1&&located.GetProperty("items")[0].GetProperty("nationalId").GetString()=="0044200069","Search fails outside first page or for reverse-name / Arabic-letter variants");
 Check(located.GetProperty("matchingPopulation").GetInt32()==70&&searchContext.Response.Headers["X-Total-Count"]=="1","Search metadata reports page count instead of population");
 var digitsLocated=Value(await PerformanceReport.Get(Context(),searchDb,"2026-01-01","2026-01-31",null,"٠٠٤٤٢٠٠٠٦٩",null,null,null,null,cohort:"council"));Check(digitsLocated.GetProperty("total").GetInt32()==1,"Arabic digits in national ID search fail");
 var wrongCohort=Value(await PerformanceReport.Get(Context(),searchDb,"2026-01-01","2026-01-31",null,"استانی",null,null,null,null,cohort:"council"));Check(wrongCohort.GetProperty("total").GetInt32()==0,"Global search mixed cohorts");
 var exportContext=Context();var completeXlsx=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)await PerformanceReport.Export(exportContext,searchDb,"2026-01-01","2026-01-31",null,null,null,null,null,"xlsx",cohort:"council");
 using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(completeXlsx.FileContents.ToArray())))
 {
  using var sheetStream=archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();var sheet=System.Xml.Linq.XDocument.Load(sheetStream);System.Xml.Linq.XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  Check(sheet.Descendants(ns+"row").Count()==72&&sheet.Descendants(ns+"t").Any(item=>item.Value=="0044200069")&&exportContext.Response.Headers["X-Total-Count"]=="70","Excel does not contain every cohort member across pages");
 }
 var filteredExport=Value(await PerformanceReport.Export(Context(),searchDb,"2026-01-01","2026-01-31",null,"کریمی یاسر",null,null,null,"json",cohort:"council"));Check(filteredExport.GetProperty("total").GetInt32()==1&&filteredExport.GetProperty("items").GetArrayLength()==1,"Filtered all-page export ignores normalized search");
}
var calendarResolution=new Resolution{MeetingDate=new(2026,1,1),Meeting=new Meeting{Date=new(2026,2,5)}};
Check(calendarResolution.SessionDate==new DateOnly(2026,2,5),"Execution calendar uses stale resolution date after meeting date changed");
calendarResolution.Meeting=null;Check(calendarResolution.SessionDate==calendarResolution.MeetingDate,"Legacy resolution meeting date fallback missing");
Check(db.Model.FindEntityType(typeof(Resolution))!.FindProperty(nameof(Resolution.SessionDate)) is null,"Calendar session date unexpectedly requires a schema change");
using(var reconcileDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 reconcileDb.Users.Add(new AppUser{NationalId="a",DisplayName="کاربر شمارش"});
 Resolution CountWork(int id,DateOnly? due)=>new(){Id=id,SourceKey="reconcile-"+id,Number=id.ToString(),MeetingDate=new(2025,12,1),StartDate=new(2026,1,1),DueDate=due,Assignments=[new ResolutionAssignment{NationalId="a"}]};
 var reconcileMonthly=CountWork(6,null);reconcileMonthly.RequiresPeriodicReport=true;reconcileMonthly.ReportFrequency="monthly";
 var weekly=CountWork(7,null);weekly.RequiresPeriodicReport=true;weekly.ReportFrequency="weekly";
 reconcileDb.Resolutions.AddRange(CountWork(1,new(2026,1,10)),CountWork(2,new(2026,1,20)),CountWork(3,null),CountWork(4,new(2026,2,10)),CountWork(5,new(2025,12,20)),reconcileMonthly,weekly);
 reconcileDb.ResolutionReports.AddRange(new ResolutionReport{ResolutionId=1,NationalId="a",Text="پاسخ در بازه",ReportType="completion",PeriodKey="completion:1",SubmittedAt=At(10),ApprovalStatus="approved"},new ResolutionReport{ResolutionId=3,NationalId="a",Text="پاسخ بدون سررسید",ReportType="completion",PeriodKey="completion:3",SubmittedAt=At(12),ApprovalStatus="approved"},new ResolutionReport{ResolutionId=7,NationalId="a",Text="پاسخ دوره‌ای",ReportType="periodic",PeriodKey="weekly:2026-01-08",SubmittedAt=At(8),ApprovalStatus="approved"});await reconcileDb.SaveChangesAsync();
 var narrow=await PerformanceReport.Read(reconcileDb,Context().User,new(2026,1,1),new(2026,1,31),null,CancellationToken.None);var narrowCounts=PerformanceReport.Evaluate(narrow,narrow.People["a"]);
 Check(narrowCounts.TaskCount==7&&narrowCounts.AssessedTasks==3&&narrowCounts.ExcludedTasks==4&&narrowCounts.RespondedTasks==2&&narrowCounts.RemainingTasks==1,"Assignment/assessed/excluded partitions disagree");
 Check(narrowCounts.ExclusionReasons.Sum(reason=>reason.Count)==4&&narrowCounts.ExclusionReasons.Single(reason=>reason.Key=="no-deadline").Count==1,"Undated periodic work was wrongly excluded or reason counts overlap");
 var broad=await PerformanceReport.Read(reconcileDb,Context().User,new(2025,12,1),new(2026,3,31),null,CancellationToken.None);var broadCounts=PerformanceReport.Evaluate(broad,broad.People["a"]);
 Check(broadCounts.TaskCount==7&&broadCounts.AssessedTasks==6&&broadCounts.ExcludedTasks==1,"Widening dates should include dated work but not undated nonperiodic work");
 foreach(var counts in new[]{narrowCounts,broadCounts})Check(counts.TaskCount==counts.AssessedTasks+counts.ExcludedTasks&&counts.AssessedTasks==counts.RespondedTasks+counts.RemainingTasks,"Summary arithmetic does not reconcile with assignments");
 var omitted=Value(await PerformanceReport.Get(Context(),reconcileDb,"2026-01-01","2026-01-31",null,null,null,null,null,"a",excludedOnly:true));
 Check(omitted.GetProperty("total").GetInt32()==4&&omitted.GetProperty("excludedItems").GetArrayLength()==4,"Excluded detail count differs from summary");
 var undated=omitted.GetProperty("excludedItems").EnumerateArray().Single(item=>item.GetProperty("resolutionId").GetInt32()==3);Check(undated.GetProperty("reason").GetString()=="بدون سررسید"&&undated.GetProperty("hasReport").GetBoolean(),"Previously submitted report shown as missing in excluded work");
 var ownExcluded=Value(await PerformanceReport.Self(Context("کاربر","a"),reconcileDb,"2026-01-01","2026-01-31",excludedOnly:true));Check(ownExcluded.GetProperty("total").GetInt32()==4,"Own excluded list differs from admin");
 Check((await PerformanceReport.Get(Context(AdminAccess.Minister),reconcileDb,"2026-01-01","2026-01-31",null,null,null,null,null,"a",excludedOnly:true)).GetType().Name.StartsWith("NotFound"),"Excluded detail bypasses admin scope");
 Check((await PerformanceReport.Self(Context("کاربر","a"),reconcileDb,"2026-01-01","2026-01-31",pendingOnly:true,excludedOnly:true)).GetType().Name.StartsWith("BadRequest"),"Contradictory task views accepted");
 for(var index=10;index<65;index++)reconcileDb.Resolutions.Add(CountWork(index,null));await reconcileDb.SaveChangesAsync();
 var excludedPage2=Value(await PerformanceReport.Get(Context(),reconcileDb,"2026-01-01","2026-01-31",null,null,null,null,null,"a",page:2,excludedOnly:true));Check(excludedPage2.GetProperty("total").GetInt32()==59&&excludedPage2.GetProperty("excludedItems").GetArrayLength()==9,"Excluded drilldown lost pages");
}
using(var allDatesDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance))
{
 var todayAll=ProvincialTrips.CurrentDate;var futureAll=todayAll.AddDays(60);var ancientAll=new DateOnly(2018,1,1);
 allDatesDb.Users.Add(new AppUser{NationalId="range-user",DisplayName="کاربر همه تاریخ‌ها",Mobile="09120000000"});
 Resolution RangeWork(int id,DateOnly? due)=>new(){Id=id,SourceKey="all-range-"+id,Number=id.ToString(),MeetingDate=ancientAll,StartDate=ancientAll,DueDate=due,Assignments=[new ResolutionAssignment{NationalId="range-user"}]};
 var futureSessionAll=RangeWork(4,futureAll);futureSessionAll.MeetingDate=todayAll.AddDays(10);futureSessionAll.StartDate=todayAll.AddDays(10);
 var futurePeriodicAll=RangeWork(5,null);futurePeriodicAll.RequiresPeriodicReport=true;futurePeriodicAll.ReportFrequency="monthly";futurePeriodicAll.StartDate=todayAll.AddDays(100);
 allDatesDb.Resolutions.AddRange(RangeWork(1,ancientAll),RangeWork(2,futureAll),RangeWork(3,null),futureSessionAll,futurePeriodicAll);
 allDatesDb.ResolutionReports.Add(new ResolutionReport{ResolutionId=3,NationalId="range-user",Text="پاسخ بدون سررسید",ReportType="completion",PeriodKey="completion:3",SubmittedAt=DateTimeOffset.UtcNow,ApprovalStatus="approved"});
 allDatesDb.Settings.Add(new AppSetting{Key="BaleNotificationsEnabled",Value="true"});await allDatesDb.SaveChangesAsync();
 var allRange=Value(await PerformanceReport.Get(Context(),allDatesDb,null,null,null,null,null,null,null,"range-user"));var allCard=allRange.GetProperty("card");
 Check(allCard.GetProperty("taskCount").GetInt32()==5&&allCard.GetProperty("assessedTasks").GetInt32()==5&&allCard.GetProperty("excludedTasks").GetInt32()==0,"Unfiltered scorecard drops old, future, undated or not-yet-started periodic assignments");
 Check(allRange.GetProperty("from").GetString()==""&&allRange.GetProperty("to").GetString()=="","Unfiltered response invents date bounds");
 Check(allRange.GetProperty("items").EnumerateArray().Single(row=>row.GetProperty("resolutionId").GetInt32()==3).GetProperty("dueDate").ValueKind==System.Text.Json.JsonValueKind.Null,"Undated task has invented deadline");
 Check(allCard.GetProperty("respondedTasks").GetInt32()==1&&allCard.GetProperty("remainingTasks").GetInt32()==4,"Undated report not credited in all-date scorecard");
 var ownAll=Value(await PerformanceReport.Self(Context("کاربر","range-user"),allDatesDb,null,null));Check(ownAll.GetProperty("card").GetProperty("assessedTasks").GetInt32()==5,"Own scorecard differs from admin without dates");
 var futureRangeAll=Value(await PerformanceReport.Get(Context(),allDatesDb,todayAll.AddDays(1).ToString("yyyy-MM-dd"),futureAll.ToString("yyyy-MM-dd"),null,null,null,null,null,"range-user"));
 Check(futureRangeAll.GetProperty("to").GetString()==futureAll.ToString("yyyy-MM-dd")&&futureRangeAll.GetProperty("card").GetProperty("assessedTasks").GetInt32()==2,"Future end clamped to today or future meeting omitted");
 Check(futureRangeAll.GetProperty("items").EnumerateArray().All(row=>row.GetProperty("delayDays").GetInt32()==0),"Future unsubmitted tasks falsely overdue");
 var noUpperAll=Value(await PerformanceReport.Get(Context(),allDatesDb,todayAll.AddDays(1).ToString("yyyy-MM-dd"),null,null,null,null,null,null,"range-user"));Check(noUpperAll.GetProperty("card").GetProperty("assessedTasks").GetInt32()>=2,"Missing end excludes future tasks");
 var exportAll=Value(await PerformanceReport.Export(Context(),allDatesDb,null,null,null,null,null,null,null,"json"));Check(exportAll.GetProperty("items")[0].GetProperty("assessedTasks").GetInt32()==5,"All-date export differs from displayed scorecard");
 var sentAll=Value(await PerformanceDelivery.Send(Context(),allDatesDb,new("range-user",Guid.NewGuid().ToString())));Check(sentAll.GetProperty("queued").GetBoolean()&&(await allDatesDb.BaleMessageQueue.SingleAsync()).Text.Contains("مصوبات ارجاعی: 5"),"All-date delivery still uses a recent window");
 var deliveredFutureAll=Value(await PerformanceDelivery.Send(Context(),allDatesDb,new("range-user",Guid.NewGuid().ToString(),todayAll.AddDays(1).ToString("yyyy-MM-dd"),futureAll.ToString("yyyy-MM-dd"))));Check(deliveredFutureAll.GetProperty("queued").GetBoolean(),"Future delivery range rejected");
 var trendFutureAll=Value(await PerformanceTrend.Read(Context(),allDatesDb,"range-user",todayAll.AddDays(1).ToString("yyyy-MM-dd"),futureAll.ToString("yyyy-MM-dd"),null,null,null,null,null));Check(trendFutureAll.GetProperty("to").GetString()==futureAll.ToString("yyyy-MM-dd"),"Trend clips selected future range");
}
using(var withdrawalDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance))
{
 var withdrawalRequest=new DefaultHttpContext();withdrawalRequest.Request.Method="DELETE";withdrawalRequest.Request.Path="/api/resolutions/1/my-reports/2";Check(ReportWithdrawal.IsDeleteRequest(withdrawalRequest.Request),"Own report deletion still requires admin role");withdrawalRequest.Request.Path="/api/resolutions/1";Check(!ReportWithdrawal.IsDeleteRequest(withdrawalRequest.Request),"Resolution deletion bypasses admin role");withdrawalRequest.Request.Path="/api/resolutions/1/my-reports/2/other";Check(!ReportWithdrawal.IsDeleteRequest(withdrawalRequest.Request),"Overbroad user delete route exemption");
 var withdrawNow=DateTimeOffset.UtcNow;var withdrawRoot=Path.Combine("/workspace/scratch/cb1071b72490/.verify-tmp",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(withdrawRoot,"data","uploads"));
 Check(ReportWithdrawal.CanDelete("owner",withdrawNow.AddMinutes(-30).AddSeconds(1),"owner",withdrawNow),"Withdrawal blocked before 30 minutes");
 Check(!ReportWithdrawal.CanDelete("owner",withdrawNow.AddMinutes(-30),"owner",withdrawNow)&&!ReportWithdrawal.CanDelete("owner",withdrawNow,"other",withdrawNow)&&!ReportWithdrawal.CanDelete("owner",withdrawNow.AddSeconds(1),"owner",withdrawNow),"Withdrawal boundary, ownership or future timestamp invalid");
 withdrawalDb.Users.AddRange(new AppUser{NationalId="owner",DisplayName="ارسال‌کننده"},new AppUser{NationalId="other",DisplayName="دیگری"});
 withdrawalDb.Resolutions.Add(new Resolution{Id=1,SourceKey="withdraw",Number="1",MeetingDate=ProvincialTrips.CurrentDate.AddDays(-20),StartDate=ProvincialTrips.CurrentDate.AddDays(-20),DueDate=ProvincialTrips.CurrentDate.AddDays(-1),Assignments=[new ResolutionAssignment{NationalId="owner"}]});
 ResolutionReport WithdrawReport(int id,string type,int minutes)=>new(){Id=id,ResolutionId=1,NationalId="owner",UserName="ارسال‌کننده",Text="متن "+id,ReportType=type,PeriodKey=type+":"+id,SubmittedAt=withdrawNow.AddMinutes(-minutes),ApprovalStatus="approved"};
 withdrawalDb.ResolutionReports.AddRange(WithdrawReport(1,"periodic",5),WithdrawReport(2,"completion",20),WithdrawReport(3,"completion",2),WithdrawReport(4,"periodic",31));
 withdrawalDb.Progress.Add(new ResolutionProgress{ResolutionId=1,NationalId="owner",ReportText="متن 3",Status="completed",ApprovalStatus="approved",UpdatedAt=withdrawNow.AddMinutes(-2)});
 withdrawalDb.Attachments.AddRange(new ResolutionAttachment{Id=1,ResolutionId=1,ResolutionReportId=1,StoredName="delete.jpg",UploadedBy="owner"},new ResolutionAttachment{Id=2,ResolutionId=1,ResolutionReportId=4,StoredName="keep.jpg",UploadedBy="owner"});
 withdrawalDb.Settings.Add(new AppSetting{Key="performance-quality:report:1",Value="quality"});await withdrawalDb.SaveChangesAsync();await File.WriteAllTextAsync(Path.Combine(withdrawRoot,"data","uploads","delete.jpg"),"test");
 var ownBefore=Value(await ReportWithdrawal.Read(1,Context("کاربر","owner"),withdrawalDb));Check(ownBefore.GetProperty("total").GetInt32()==4&&ownBefore.GetProperty("items").EnumerateArray().Single(row=>row.GetProperty("id").GetInt32()==4).GetProperty("canDelete").GetBoolean()==false,"Own report history omits reports or allows expired deletion");
 Check(Value(await ReportWithdrawal.Read(1,Context("کاربر","other"),withdrawalDb)).GetProperty("total").GetInt32()==0,"Own report history leaks other users");
 Check((await ReportWithdrawal.Delete(1,1,new DefaultHttpContext(),withdrawalDb,withdrawRoot,NullLogger.Instance)).GetType().Name=="UnauthorizedHttpResult","Anonymous deletion accepted");
 Check((await ReportWithdrawal.Delete(1,1,Context("ادمین","other"),withdrawalDb,withdrawRoot,NullLogger.Instance)).GetType().Name=="NotFound","Admin can delete someone else's report");
 Check((await ReportWithdrawal.Delete(2,1,Context("کاربر","owner"),withdrawalDb,withdrawRoot,NullLogger.Instance)).GetType().Name=="NotFound","Mismatched resolution/report accepted");
 Check((await ReportWithdrawal.Delete(1,4,Context("کاربر","owner"),withdrawalDb,withdrawRoot,NullLogger.Instance)).GetType().Name.StartsWith("Conflict"),"Expired report deleted");
 Check(Value(await ReportWithdrawal.Delete(1,1,Context("کاربر","owner"),withdrawalDb,withdrawRoot,NullLogger.Instance)).GetProperty("deleted").GetBoolean(),"Timely periodic withdrawal failed");
 Check(!await withdrawalDb.Attachments.AnyAsync(file=>file.Id==1)&&await withdrawalDb.Attachments.AnyAsync(file=>file.Id==2)&&!File.Exists(Path.Combine(withdrawRoot,"data","uploads","delete.jpg"))&&!await withdrawalDb.Settings.AnyAsync(setting=>setting.Key=="performance-quality:report:1"),"Report files or quality remain, or unrelated attachment was removed");
 Check((await withdrawalDb.Progress.SingleAsync()).ReportText=="متن 3","Periodic withdrawal overwrote completion");
 await ReportWithdrawal.Delete(1,3,Context("کاربر","owner"),withdrawalDb,withdrawRoot,NullLogger.Instance);Check((await withdrawalDb.Progress.SingleAsync()).ReportText=="متن 2"&&(await withdrawalDb.Progress.SingleAsync()).Status=="completed","Previous completion not restored");
 await ReportWithdrawal.Delete(1,2,Context("کاربر","owner"),withdrawalDb,withdrawRoot,NullLogger.Instance);var afterWithdraw=await withdrawalDb.Progress.SingleAsync();Check(afterWithdraw.ReportText==""&&afterWithdraw.ApprovalStatus=="none"&&afterWithdraw.Status=="delayed","Last completion left ghost report or completed progress");
 Check(await withdrawalDb.Events.CountAsync()==3&&await withdrawalDb.ResolutionReports.CountAsync()==1,"Withdrawal audit missing or expired report removed");
 Check((await ReportWithdrawal.Delete(1,1,Context("کاربر","owner"),withdrawalDb,withdrawRoot,NullLogger.Instance)).GetType().Name=="NotFound","Repeated delete succeeded");
 Directory.Delete(withdrawRoot,true);
}
using(var surnameDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 surnameDb.Users.AddRange(new AppUser{NationalId="surname-y",DisplayName="آرش یوسفی",LastName="یوسفی"},new AppUser{NationalId="surname-a",DisplayName="یاسر احمدی",LastName="احمدی"},new AppUser{NationalId="surname-fallback",DisplayName="مهدی اکبری"},new AppUser{NationalId="surname-compound",DisplayName="آرش پور احمد",LastName="پور احمد"});
 surnameDb.Resolutions.Add(new Resolution{Id=1,SourceKey="surname",Number="1",MeetingDate=new(2026,1,1),DueDate=new(2026,1,10),Assignments=[new ResolutionAssignment{NationalId="surname-y"},new ResolutionAssignment{NationalId="surname-a"},new ResolutionAssignment{NationalId="surname-fallback"},new ResolutionAssignment{NationalId="surname-compound"}]});await surnameDb.SaveChangesAsync();
 var surnames=Value(await PerformanceReport.Get(Context(),surnameDb,"2026-01-01","2026-01-31",null,null,null,null,null,null));
 var expectedSurnameOrder=new[]{"surname-a","surname-fallback","surname-compound","surname-y"};
 Check(surnames.GetProperty("items").EnumerateArray().Select(row=>row.GetProperty("nationalId").GetString()).SequenceEqual(expectedSurnameOrder),"Tied people sorted by given name instead of Persian surname");
 Check(surnames.GetProperty("items").EnumerateArray().All(row=>row.GetProperty("rank").GetInt32()==1),"Surname sorting changes shared rank");
 Check(surnames.GetProperty("topFive").EnumerateArray().Select(row=>row.GetProperty("nationalId").GetString()).SequenceEqual(expectedSurnameOrder),"Podium disagrees with surname order");
 var surnameExport=Value(await PerformanceReport.Export(Context(),surnameDb,"2026-01-01","2026-01-31",null,null,null,null,null,"json"));Check(surnameExport.GetProperty("items").EnumerateArray().Select(row=>row.GetProperty("nationalId").GetString()).SequenceEqual(expectedSurnameOrder),"Print/export surname order differs from list");
 var surnamePriority=PerformanceReport.RankCards(new[]{card with{NationalId="high",Score=100,DisplayName="یاسر یوسفی",LastName="یوسفی"},card with{NationalId="low",Score=90,DisplayName="آرش احمدی",LastName="احمدی"}});Check(surnamePriority[0].NationalId=="high"&&surnamePriority[1].Rank==2,"Surname sorting overrides score order");
}
using(var ministerXlsxDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,NullLogger<AppDb>.Instance))
{
 for(var index=1;index<=65;index++)ministerXlsxDb.Resolutions.Add(new Resolution{Id=index,SourceKey="minister-export-"+index,Number=index.ToString("D4"),Text=index==1?"=SUM(1,2)\u0001":"متن دستور "+index,MeetingDate=new(2026,1,1),DueDate=new(2026,2,1),IsSpecialTracking=true,SpecialTrackingType="minister",MinisterCategory=index<=5?"آموزشی":"عمرانی"});
 ministerXlsxDb.Resolutions.AddRange(new Resolution{Id=100,SourceKey="export-council",Number="100",Text="خارج از محدوده شورا",MeetingDate=new(2026,1,1)},new Resolution{Id=101,SourceKey="export-provincial",Number="101",Text="خارج از محدوده سفر",MeetingDate=new(2026,1,1),IsSpecialTracking=true,SpecialTrackingType="provincial"});await ministerXlsxDb.SaveChangesAsync();
 System.Xml.Linq.XDocument MinisterSheet(IResult result){var file=(Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult)result;Check(file.ContentType=="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"&&file.FileDownloadName!.EndsWith(".xlsx"),"Invalid Excel file format");using var zip=new System.IO.Compression.ZipArchive(new MemoryStream(file.FileContents.ToArray()));Check(zip.GetEntry("[Content_Types].xml") is not null,"Export is not a real XLSX package");using var entry=zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();return System.Xml.Linq.XDocument.Load(entry);}
 System.Xml.Linq.XNamespace excelNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
 var pageXlsxContext=Context();var pageSheet=MinisterSheet(await MinisterFollowups.Report(pageXlsxContext,ministerXlsxDb,null,null,null,null,page:2,format:"xlsx"));Check(pageSheet.Descendants(excelNs+"row").Count()==17&&pageXlsxContext.Response.Headers["X-Exported-Count"]=="15","Current-page minister XLSX ignores pagination");
 var allXlsxContext=Context();var allSheet=MinisterSheet(await MinisterFollowups.Report(allXlsxContext,ministerXlsxDb,null,null,null,null,page:2,format:"xlsx",allPages:true));Check(allSheet.Descendants(excelNs+"row").Count()==67&&allXlsxContext.Response.Headers["X-Total-Count"]=="65"&&allXlsxContext.Response.Headers["X-Exported-Count"]=="65","All-page minister export truncates results or mixes resolution types");
 Check(allSheet.Descendants(excelNs+"t").Any(item=>item.Value=="0001")&&allSheet.Descendants(excelNs+"t").Any(item=>item.Value=="=SUM(1,2)")&&!allSheet.Descendants(excelNs+"f").Any(),"Leading zeros, invalid XML controls or formula text corrupt Excel");
 var filteredSheet=MinisterSheet(await MinisterFollowups.Report(Context(),ministerXlsxDb,null,null,null,null,category:"آموزشی",format:"xlsx",allPages:true));Check(filteredSheet.Descendants(excelNs+"row").Count()==7,"All-page export ignores category filter");
 var searchSheet=MinisterSheet(await MinisterFollowups.Report(Context(),ministerXlsxDb,"0001",null,null,null,format:"xlsx",allPages:true));Check(searchSheet.Descendants(excelNs+"row").Count()==3,"Export ignores text search");
 var scopedSheet=MinisterSheet(await MinisterFollowups.Report(Context(AdminAccess.Council),ministerXlsxDb,null,null,null,null,format:"xlsx",allPages:true));Check(scopedSheet.Descendants(excelNs+"row").Count()==2,"Minister Excel bypasses admin scope");
 Check((await MinisterFollowups.Report(Context("کاربر","a"),ministerXlsxDb,null,null,null,null,format:"xlsx",allPages:true)).GetType().Name=="ForbidHttpResult","Non-admin exports minister report");
}
using(var agendaDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance))
{
 var nextMeeting=ProvincialTrips.CurrentDate.AddDays(5).ToString("yyyy-MM-dd");var writeAgenda=new CouncilAgendas.WriteRequest("جلسه آینده",nextMeeting,"09:30","۱. بررسی آموزش\n۲. تصمیم بودجه");
 foreach(var role in new[]{"کاربر",AdminAccess.Minister,AdminAccess.Provincial,AdminAccess.MinisterLiaison})Check((await CouncilAgendas.Save(null,writeAgenda,Context(role,"actor"),agendaDb)).GetType().Name=="ForbidHttpResult","Wrong role edits council agenda");
 Check((await CouncilAgendas.Save(null,writeAgenda with{Date="invalid"},Context(),agendaDb)).GetType().Name.StartsWith("BadRequest"),"Invalid agenda date accepted");
 Check((await CouncilAgendas.Save(null,writeAgenda with{Date=ProvincialTrips.CurrentDate.AddDays(-1).ToString("yyyy-MM-dd")},Context(),agendaDb)).GetType().Name.StartsWith("BadRequest"),"Past meeting agenda created");
 var savedAgenda=Value(await CouncilAgendas.Save(null,writeAgenda,Context(AdminAccess.Council,"council"),agendaDb));var agendaId=savedAgenda.GetProperty("id").GetGuid();
 Check(savedAgenda.GetProperty("version").GetInt32()==1&&await agendaDb.BaleMessageQueue.CountAsync()==0,"Saving agenda sends messages without explicit send");
 Check((await CouncilAgendas.Save(agendaId,writeAgenda with{ExpectedVersion=0},Context(),agendaDb)).GetType().Name.StartsWith("Conflict"),"Stale agenda edit overwrites latest version");
 var versionTwo=Value(await CouncilAgendas.Save(agendaId,writeAgenda with{ExpectedVersion=1,Text="متن اصلاح‌شده"},Context(),agendaDb));Check(versionTwo.GetProperty("version").GetInt32()==2,"Agenda version not incremented");
 agendaDb.Users.AddRange(new AppUser{NationalId="recipient-one",DisplayName="گیرنده اول",Mobile="09120000000"},new AppUser{NationalId="recipient-two",DisplayName="گیرنده دوم",Mobile=""});agendaDb.Groups.AddRange(new ResolutionGroup{Id=1,Name="گروه اول"},new ResolutionGroup{Id=2,Name="گروه دوم"});agendaDb.GroupMembers.AddRange(new GroupMember{GroupId=1,NationalId="recipient-one"},new GroupMember{GroupId=2,NationalId="recipient-one"},new GroupMember{GroupId=2,NationalId="recipient-two"});await agendaDb.SaveChangesAsync();
 var agendaSend=new CouncilAgendas.SendRequest(Guid.NewGuid().ToString(),2,["recipient-one"],[1,2]);
 Check((await CouncilAgendas.Send(agendaId,agendaSend,Context(),agendaDb)).GetType().Name.StartsWith("Conflict"),"Disabled Bale sends agenda");agendaDb.Settings.Add(new AppSetting{Key="BaleNotificationsEnabled",Value="true"});await agendaDb.SaveChangesAsync();
 Check((await CouncilAgendas.Send(agendaId,agendaSend with{Version=1},Context(),agendaDb)).GetType().Name.StartsWith("Conflict"),"Stale agenda version sent");
 Check((await CouncilAgendas.Send(agendaId,agendaSend with{Groups=[99]},Context(),agendaDb)).GetType().Name.StartsWith("BadRequest"),"Nonexistent group accepted");
 Check((await CouncilAgendas.Send(agendaId,agendaSend with{People=[],Groups=[]},Context(),agendaDb)).GetType().Name.StartsWith("BadRequest"),"Empty recipients accepted");
 var sentAgenda=Value(await CouncilAgendas.Send(agendaId,agendaSend,Context(),agendaDb));Check(sentAgenda.GetProperty("queued").GetInt32()==1&&sentAgenda.GetProperty("missingMobile").GetArrayLength()==1&&await agendaDb.BaleMessageQueue.CountAsync()==1,"Overlapping groups duplicate messages or missing mobile is hidden");
 var queuedAgenda=await agendaDb.BaleMessageQueue.SingleAsync();Check(queuedAgenda.NationalId=="recipient-one"&&queuedAgenda.Text.Contains("متن اصلاح‌شده")&&queuedAgenda.Text.Contains("09:30"),"Wrong recipient or stale agenda content queued");
 Check(Value(await CouncilAgendas.Send(agendaId,agendaSend,Context(),agendaDb)).GetProperty("duplicate").GetBoolean()&&await agendaDb.BaleMessageQueue.CountAsync()==1,"Retry duplicates agenda messages");
 Check((await CouncilAgendas.Send(agendaId,agendaSend with{People=[]},Context(),agendaDb)).GetType().Name.StartsWith("Conflict"),"Idempotency key reused for different recipients");
 var agendaList=Value(await CouncilAgendas.List(Context(AdminAccess.Council),agendaDb));Check(agendaList.GetProperty("total").GetInt32()==1&&agendaList.GetProperty("items")[0].GetProperty("text").GetString()=="متن اصلاح‌شده","Saved agenda cannot be reopened");
 var agendaOptions=Value(await CouncilAgendas.Options(Context(AdminAccess.Council),agendaDb,"گیرنده اول"));Check(agendaOptions.GetProperty("people").GetArrayLength()==1&&agendaOptions.GetProperty("groups").GetArrayLength()==2,"Recipient search or group options fail");
 var agendaRoute=Context(AdminAccess.Council);agendaRoute.Request.Path="/api/meetings/agendas/"+agendaId+"/send";agendaRoute.Request.Method="POST";Check(await AdminAccess.CanRequest(agendaRoute,agendaDb),"Council role blocked by agenda middleware");
}
using(var tripChangesDb=new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w=>w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,NullLogger<AppDb>.Instance))
{
 Check(ProvincialTrips.IsProvince("شهرستان‌های تهران"),"Tehran counties missing from province validation");
 tripChangesDb.Users.AddRange(new AppUser{NationalId="trip-a",DisplayName="همراه اول",Mobile="09120000000"},new AppUser{NationalId="trip-b",DisplayName="مسئول دوم"});
 tripChangesDb.Groups.Add(new ResolutionGroup{Id=1,Name="گروه سفر"});tripChangesDb.GroupMembers.AddRange(new GroupMember{GroupId=1,NationalId="trip-a"},new GroupMember{GroupId=1,NationalId="trip-b"});
 var tripChange=new ProvincialTrip{Id=1,Title="سفر تهران",Province="شهرستان‌های تهران",StartDate=ProvincialTrips.CurrentDate.AddDays(-4),EndDate=ProvincialTrips.CurrentDate.AddDays(-1),TripType="internal"};tripChangesDb.ProvincialTrips.Add(tripChange);
 tripChangesDb.Resolutions.AddRange(new Resolution{Id=1,SourceKey="trip-draft-final",Number="P1",Text="متن پیش‌نویس",IsSpecialTracking=true,SpecialTrackingType="provincial",ProvincialTripId=1,IsCommitteeDraft=true,Status="closed",MeetingDate=tripChange.StartDate,StartDate=tripChange.StartDate,DueDate=tripChange.EndDate,GroupId=1,Assignments=[new ResolutionAssignment{NationalId="trip-a"}]},new Resolution{Id=2,SourceKey="trip-minister-scope",Number="M1",IsSpecialTracking=true,SpecialTrackingType="minister"},new Resolution{Id=3,SourceKey="trip-council-scope",Number="C1"});
 tripChangesDb.Attachments.Add(new ResolutionAttachment{Id=1,ResolutionId=1,OriginalName="پیش‌نویس.pdf",StoredName="keep.pdf"});await tripChangesDb.SaveChangesAsync();
 var preparedTrip=await TripDetails.Prepare(tripChangesDb,"توضیحات برنامه سفر",["trip-a","trip-a"],["همراه مهمان","همراه مهمان"]);Check(preparedTrip.Error is null&&preparedTrip.Data!.Companions.Count==2,"Trip companions not validated or deduplicated");
 Check((await TripDetails.Prepare(tripChangesDb,"",["unknown"],[])).Error is not null,"Unknown registered companion accepted");
 await TripDetails.Store(tripChangesDb,tripChange,preparedTrip.Data!);await tripChangesDb.SaveChangesAsync();var loadedTrip=new ProvincialTrip{Id=1};await TripDetails.Hydrate(tripChangesDb,[loadedTrip]);Check(loadedTrip.Description=="توضیحات برنامه سفر"&&loadedTrip.Companions.Any(person=>person.NationalId=="trip-a")&&loadedTrip.Companions.Any(person=>person.NationalId is null&&person.Name=="همراه مهمان"),"Trip metadata cannot be reopened");
 Check(tripChangesDb.Model.FindEntityType(typeof(ProvincialTrip))!.FindProperty(nameof(ProvincialTrip.Description)) is null&&tripChangesDb.Model.FindEntityType(typeof(ProvincialTrip))!.FindProperty(nameof(ProvincialTrip.Companions)) is null,"Trip update unexpectedly requires schema permissions");
 Check(!await ResolutionReadQueries.Full(tripChangesDb,Context("کاربر","trip-a").User,false).AnyAsync(work=>work.Id==1),"Unconfirmed draft exposed as user resolution");
 foreach(var role in new[]{"کاربر",AdminAccess.Minister,AdminAccess.Council})Check((await TripDetails.Finalize(1,1,new(),Context(role,"actor"),tripChangesDb)).GetType().Name=="ForbidHttpResult","Wrong role confirms provincial draft");
 Check((await TripDetails.Finalize(2,1,new(),Context(AdminAccess.Provincial),tripChangesDb)).GetType().Name=="NotFound","Draft from another trip confirmed");
 var confirmedTrip=Value(await TripDetails.Finalize(1,1,new(ProvincialTrips.CurrentDate.AddDays(5)),Context(AdminAccess.Provincial),tripChangesDb));var confirmedWork=await tripChangesDb.Resolutions.Include(work=>work.Assignments).SingleAsync(work=>work.Id==1);
 Check(confirmedTrip.GetProperty("confirmed").GetBoolean()&&!confirmedWork.IsCommitteeDraft&&confirmedWork.Status=="in_progress"&&confirmedWork.Text=="متن پیش‌نویس"&&confirmedWork.Assignments.Single().NationalId=="trip-a"&&await tripChangesDb.Attachments.AnyAsync(file=>file.Id==1),"Confirmation loses content, routing, file or execution state");
 Check(await ResolutionReadQueries.Full(tripChangesDb,Context("کاربر","trip-a").User,false).AnyAsync(work=>work.Id==1)&&await tripChangesDb.Notifications.CountAsync()==2,"Confirmed draft absent from user tasks or group recipients duplicated");
 Check(Value(await TripDetails.Finalize(1,1,new(),Context(AdminAccess.Provincial),tripChangesDb)).GetProperty("duplicate").GetBoolean()&&await tripChangesDb.Events.CountAsync()==1&&await tripChangesDb.Notifications.CountAsync()==2,"Repeated confirmation creates duplicate work or notifications");
 foreach(var pair in new[]{(AdminAccess.Provincial,1),(AdminAccess.Minister,2),(AdminAccess.Council,3)})Check((await AdminAccess.Filter(tripChangesDb.Resolutions,Context(pair.Item1).User,tripChangesDb).Select(work=>work.Id).ToListAsync()).SequenceEqual([pair.Item2]),"Resolution scope mixed across admin types");
 foreach(var role in new[]{AdminAccess.Provincial,AdminAccess.Minister})
 {
  var directoryContext=Context(role);directoryContext.Request.Method="POST";directoryContext.Request.Path="/api/users";Check(await AdminAccess.CanRequest(directoryContext,tripChangesDb),"Scoped admin cannot add users");directoryContext.Request.Path="/api/groups";Check(await AdminAccess.CanRequest(directoryContext,tripChangesDb),"Scoped admin cannot add groups");directoryContext.Request.Path="/api/groups/1/members/lookup";Check(await AdminAccess.CanRequest(directoryContext,tripChangesDb),"Scoped admin cannot add members");directoryContext.Request.Method="PATCH";directoryContext.Request.Path="/api/users/trip-a/role";Check(!await AdminAccess.CanRequest(directoryContext,tripChangesDb),"Scoped admin can escalate roles");
 }
 Check(BaleMessageText.ForAssignment(confirmedWork,"همراه اول").Contains("بخش: مصوبات استانی"),"Provincial Bale source missing");Check(BaleMessageText.ForAssignment(new Resolution{IsSpecialTracking=true,SpecialTrackingType="minister"},"نام").Contains("بخش: دستورات ویژه وزیر"),"Minister Bale source missing");Check(BaleMessageText.ForAssignment(new Resolution(),"نام").Contains("بخش: مصوبات شورای معاونین"),"Council Bale source missing");
}
Console.WriteLine("PASS: score calculations, quality/scope protection, Bale delivery, self-only scorecards, all-page XLSX/print exports and chart totals.");








