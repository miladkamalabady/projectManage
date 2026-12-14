using System.Text.Json;
using System.Security.Claims;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;
public sealed record TripCompanion(string? NationalId,string Name);
static class TripDetails
{
 const string Prefix="provincial-trip-details:";
 public sealed record Metadata(string Description,List<TripCompanion> Companions);
 public static async Task Hydrate(AppDb db,List<ProvincialTrip> trips,CancellationToken ct=default)
 {
  var keys=trips.Select(trip=>Prefix+trip.Id).ToList();var values=await db.Settings.AsNoTracking().Where(row=>keys.Contains(row.Key)).ToDictionaryAsync(row=>row.Key,row=>row.Value,ct);
  foreach(var trip in trips)if(values.TryGetValue(Prefix+trip.Id,out var value))try{var data=JsonSerializer.Deserialize<Metadata>(value);trip.Description=data?.Description??"";trip.Companions=data?.Companions??[];}catch(JsonException){}
 }
 public static async Task<(Metadata? Data,string? Error)> Prepare(AppDb db,string? description,List<string>? ids,List<string>? others)
 {
  description=(description??"").Trim();var people=(ids??[]).Where(id=>!string.IsNullOrWhiteSpace(id)).Select(id=>id.Trim()).Distinct().ToList();var names=(others??[]).Where(name=>!string.IsNullOrWhiteSpace(name)).Select(name=>name.Trim()).Distinct().ToList();
  if(description.Length>5000||people.Count>100||names.Count>50||names.Any(name=>name.Length>200))return(null,"توضیحات حداکثر ۵۰۰۰ نویسه، حداکثر ۱۰۰ همراه کاربر و ۵۰ همراه دیگر مجاز است.");
  var users=await db.Users.AsNoTracking().Where(user=>people.Contains(user.NationalId)).Select(user=>new TripCompanion(user.NationalId,user.DisplayName)).ToListAsync();
  if(users.Count!=people.Count)return(null,"همراهان را از کاربران معتبر انتخاب کنید.");
  return(new Metadata(description,users.Concat(names.Select(name=>new TripCompanion(null,name))).DistinctBy(person=>person.NationalId??person.Name).ToList()),null);
 }
 public static async Task Store(AppDb db,ProvincialTrip trip,Metadata metadata)
 {
  var key=Prefix+trip.Id;var row=await db.Settings.FirstOrDefaultAsync(row=>row.Key==key);if(row is null)db.Settings.Add(new AppSetting{Key=key,Value=JsonSerializer.Serialize(metadata)});else row.Value=JsonSerializer.Serialize(metadata);
  trip.Description=metadata.Description;trip.Companions=metadata.Companions;
 }
 public sealed record FinalizeRequest(DateOnly? DueDate=null);
 public static async Task<IResult> Finalize(int tripId,int id,FinalizeRequest request,HttpContext context,AppDb db)
 {
  if(!context.User.IsInRole(AdminAccess.Full)&&!context.User.IsInRole(AdminAccess.Provincial))return Results.Forbid();
  var ct=context.RequestAborted;await using var transaction=db.Database.IsRelational()?await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct):await db.Database.BeginTransactionAsync(ct);
  var work=await AdminAccess.Filter(db.Resolutions,context.User,db).Include(work=>work.Assignments).Include(work=>work.GroupAssignments).FirstOrDefaultAsync(work=>work.Id==id&&work.ProvincialTripId==tripId&&work.IsSpecialTracking&&work.SpecialTrackingType=="provincial"&&!work.IsArchived,ct);
  if(work is null)return Results.NotFound();if(!work.IsCommitteeDraft)return Results.Ok(new{confirmed=true,duplicate=true,id});
  if(request.DueDate.HasValue&&request.DueDate<work.StartDate)return Results.BadRequest(new{error="سررسید نمی‌تواند پیش از شروع مصوبه باشد."});
  work.IsCommitteeDraft=false;if(request.DueDate.HasValue){work.DueDate=request.DueDate;work.DueDateJalali="";}
  work.Status=ResolutionStatusUpdater.TimeBasedResolutionStatus(work.MeetingDate,work.StartDate??work.MeetingDate,work.DueDate,ProvincialTrips.CurrentDate);work.UpdatedAt=DateTimeOffset.UtcNow;
  var groups=work.GroupAssignments.Select(link=>link.GroupId).Concat(work.GroupId.HasValue?[work.GroupId.Value]:Array.Empty<int>()).Distinct().ToList();
  var recipients=work.Assignments.Select(link=>link.NationalId).ToHashSet();recipients.UnionWith(await db.GroupMembers.Where(member=>groups.Contains(member.GroupId)).Select(member=>member.NationalId).ToListAsync(ct));
  var people=await db.Users.AsNoTracking().Where(user=>recipients.Contains(user.NationalId)).Select(user=>new{user.NationalId,user.DisplayName,user.Title}).ToListAsync(ct);
  foreach(var person in people)db.Notifications.Add(new UserNotification{NationalId=person.NationalId,ResolutionId=id,Type="assigned",DateKey="draft-finalized:"+id,Text=BaleMessageText.ForAssignment(work,person.DisplayName,person.Title),CreatedAt=DateTimeOffset.UtcNow});
  db.Events.Add(new ResolutionEvent{ResolutionId=id,NationalId=context.User.FindFirstValue(ClaimTypes.NameIdentifier)??"",UserName=context.User.Identity?.Name??"ادمین",Text="پیش‌نویس سفر قطعی شد و به مصوبات اجرایی منتقل شد.",CreatedAt=DateTimeOffset.UtcNow});
  await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Results.Ok(new{confirmed=true,duplicate=false,id});
 }
}
