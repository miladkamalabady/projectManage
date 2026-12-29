using System.Security.Claims;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;
static class ResolutionWorksheet
{
 public sealed record Request(List<int>? Ids);
 public sealed record Row(int Id,string Meeting,string MeetingDate,string Text,string Number,string Department,string ExecutionReport,string ExecutionDate,string Status);
 public static async Task<IResult> Read(Request request,HttpContext context,AppDb db,string? format=null)
 {
  var person=context.User.FindFirstValue(ClaimTypes.NameIdentifier);
  if(context.User.Identity?.IsAuthenticated!=true||string.IsNullOrWhiteSpace(person))return Results.Unauthorized();
  var ids=(request.Ids??[]).Distinct().ToArray();
  if(ids.Length is 0 or >5000||ids.Any(id=>id<=0))return Results.BadRequest(new{error="بین ۱ تا ۵۰۰۰ مصوبه انتخاب کنید."});
  var data=await db.Resolutions.AsNoTracking().Where(work=>ids.Contains(work.Id)&&!work.IsArchived&&work.Status!="cancelled"&&
    (work.PublishToAll||work.Assignments.Any(link=>link.NationalId==person)||db.GroupMembers.Any(member=>member.NationalId==person&&(member.GroupId==work.GroupId||work.GroupAssignments.Any(link=>link.GroupId==member.GroupId)))))
   .Select(work=>new{work.Id,Meeting=work.Meeting==null?"":work.Meeting.Title,Date=work.Meeting==null?work.MeetingDate:work.Meeting.Date,work.Text,work.Number}).OrderByDescending(work=>work.Date).ThenBy(work=>work.Id).ToListAsync(context.RequestAborted);
  if(data.Count!=ids.Length)return Results.Json(new{error="برخی مصوبات قابل دسترسی نیستند؛ فهرست را به‌روز کنید."},statusCode:403);
  context.Response.Headers.CacheControl="no-store";
  var reports=await db.ResolutionReports.AsNoTracking().Where(report=>ids.Contains(report.ResolutionId)&&report.NationalId==person)
    .OrderBy(report=>report.SubmittedAt).ThenBy(report=>report.Id)
    .Select(report=>new{report.ResolutionId,report.Text,report.SubmittedAt}).ToListAsync(context.RequestAborted);
  var progress=await db.Progress.AsNoTracking().Where(row=>ids.Contains(row.ResolutionId)&&row.NationalId==person)
    .Select(row=>new{row.ResolutionId,row.ReportText,row.Status,row.UpdatedAt}).ToListAsync(context.RequestAborted);
  var rows=data.Select(work=>{
    var submitted=reports.Where(report=>report.ResolutionId==work.Id).ToList();
    var own=progress.FirstOrDefault(row=>row.ResolutionId==work.Id);
    var texts=submitted.Count>0?string.Join("\\n\\n",submitted.Select(report=>JalaliDate.FromGregorian(DateOnly.FromDateTime(report.SubmittedAt.ToOffset(TimeSpan.FromHours(3.5)).DateTime))+" - "+report.Text)):own?.ReportText??"";
    var date=submitted.Count>0?JalaliDate.FromGregorian(DateOnly.FromDateTime(submitted.Last().SubmittedAt.ToOffset(TimeSpan.FromHours(3.5)).DateTime)):own is not null&&!string.IsNullOrWhiteSpace(own.ReportText)?JalaliDate.FromGregorian(DateOnly.FromDateTime(own.UpdatedAt.ToOffset(TimeSpan.FromHours(3.5)).DateTime)):"";
    var status=(own?.Status??"before") switch {"completed"=>"انجام‌شده","in_progress"=>"در حال پیگیری","delayed"=>"با تأخیر","rejected"=>"رد شده",_=>"قبل از اجرا"};
    return new Row(work.Id,work.Meeting,JalaliDate.FromGregorian(work.Date),work.Text,work.Number,"",texts,date,status);
  }).ToList();
  if(format!="xlsx")return Results.Ok(rows);
  XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  XElement Cell(string value,int style)=>new(ns+"c",new XAttribute("t","inlineStr"),new XAttribute("s",style),new XElement(ns+"is",new XElement(ns+"t",value)));
  var sheetRows=new List<XElement>{new(ns+"row",new XAttribute("ht",28),new XAttribute("customHeight",1),new[]{"شناسه مصوبه","جلسه","تاریخ جلسه","عنوان مصوبه","شماره مصوبه","اداره/مسئول پیگیری","وضعیت شخصی","پاسخ‌های ثبت‌شده","تاریخ آخرین پاسخ"}.Select(value=>Cell(value,2)))};
  sheetRows.AddRange(rows.Select(row=>new XElement(ns+"row",new XAttribute("ht",85),new XAttribute("customHeight",1),new[]{row.Id.ToString(),row.Meeting,row.MeetingDate,row.Text,row.Number,row.Department,row.Status,row.ExecutionReport,row.ExecutionDate}.Select(value=>Cell(value,1)))));
  var widths=new[]{16,28,18,65,16,30,20,50,20};
  var sheet=new XElement(ns+"worksheet",new XElement(ns+"sheetPr",new XElement(ns+"pageSetUpPr",new XAttribute("fitToPage",1))),new XElement(ns+"sheetViews",new XElement(ns+"sheetView",new XAttribute("workbookViewId",0),new XAttribute("rightToLeft",1))),new XElement(ns+"cols",widths.Select((width,index)=>new XElement(ns+"col",new XAttribute("min",index+1),new XAttribute("max",index+1),new XAttribute("width",width),new XAttribute("customWidth",1)))),new XElement(ns+"sheetData",sheetRows),new XElement(ns+"pageSetup",new XAttribute("orientation","landscape"),new XAttribute("paperSize",9),new XAttribute("fitToWidth",1),new XAttribute("fitToHeight",0)));
  return Results.File(SpreadsheetPackage.Create(sheet,"مصوبات",Styles),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","resolutions-worksheet.xlsx");
 }
 const string Styles="""
 <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Arial"/></font><font><b/><sz val="11"/><name val="Arial"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFE8F1EB"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style="thin"/><right style="thin"/><top style="thin"/><bottom style="thin"/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment horizontal="right" vertical="top" wrapText="1"/></xf><xf numFmtId="0" fontId="1" fillId="2" borderId="1" xfId="0" applyBorder="1" applyFill="1" applyFont="1" applyAlignment="1"><alignment horizontal="right" vertical="center" wrapText="1"/></xf></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
 """;
}
