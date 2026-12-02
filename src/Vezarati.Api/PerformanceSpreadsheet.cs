using System.IO.Compression;
using System.Xml.Linq;
using System.Globalization;
internal static class PerformanceSpreadsheet
{
 public static byte[] Create(IEnumerable<PerformanceReport.Card> cards,DateOnly? from,DateOnly? to,DateOnly? meetingFrom=null,DateOnly? meetingTo=null,string? cohort=null,string? metrics=null,PerformancePolicy.Rules? policy=null)
 {
  XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  XElement Text(string value)=>new(ns+"c",new XAttribute("t","inlineStr"),new XElement(ns+"is",new XElement(ns+"t",value)));
  XElement Num(double? value)=>value.HasValue?new(ns+"c",new XElement(ns+"v",value.Value.ToString(CultureInfo.InvariantCulture))):Text("—");
  var rows=new List<XElement>{new(ns+"row",Text("کارنامه عملکرد"),Text(PerformanceCohorts.Label(cohort)),Text("معیارها: "+PerformanceMetrics.Label(metrics)),Text((policy??PerformancePolicy.Standard).Description),Text(from?.ToString("yyyy-MM-dd")??"بدون محدودیت شروع"),Text(to?.ToString("yyyy-MM-dd")??"بدون محدودیت پایان"),Text("از تاریخ جلسه"),Text(meetingFrom?.ToString("yyyy-MM-dd")??"همه"),Text("تا تاریخ جلسه"),Text(meetingTo?.ToString("yyyy-MM-dd")??"همه")),new(ns+"row",new[]{"رتبه","کد ملی","نام","سمت","واحد","مصوبات","موارد محاسبه","ارسال دوره‌ای","نهایی","میزان پاسخ‌دهی درصد","به‌موقع درصد","تأخیر روز","کیفیت","امتیاز","وضعیت","مصوبات پاسخ‌داده در محاسبه","مصوبات بدون پاسخ در محاسبه","مصوبات قابل ارزیابی","مصوبات خارج از محاسبه","علت خارج بودن از محاسبه"}.Select(Text))};
  rows.AddRange(cards.Select(c=>new XElement(ns+"row",Num(c.Rank),Text(c.NationalId),Text(c.DisplayName),Text(c.Title),Text(c.Unit),Num(c.TaskCount),Num(c.Obligations),Num(c.PeriodicReports),Num(c.FinalReports),Num(c.Coverage),Num(c.OnTimePercent),Num(c.AverageDelay),Num(c.QualityAverage),Num(c.Score),Text(PerformancePolicy.StatusLabel(c.Score)),Num(c.RespondedTasks),Num(c.RemainingTasks),Num(c.AssessedTasks),Num(c.ExcludedTasks),Text(string.Join("؛ ",c.ExclusionReasons.Select(reason=>reason.Label+": "+reason.Count))))));
  return SpreadsheetPackage.Create(new XElement(ns+"worksheet",new XElement(ns+"sheetViews",new XElement(ns+"sheetView",new XAttribute("workbookViewId",0),new XAttribute("rightToLeft",1))),new XElement(ns+"cols",new XElement(ns+"col",new XAttribute("min",1),new XAttribute("max",20),new XAttribute("width",20),new XAttribute("customWidth",1))),new XElement(ns+"sheetData",rows)),"کارنامه");
 }
}



