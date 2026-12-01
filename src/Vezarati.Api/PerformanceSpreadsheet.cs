using System.IO.Compression;
using System.Xml.Linq;
using System.Globalization;
internal static class PerformanceSpreadsheet
{
 public static byte[] Create(IEnumerable<PerformanceReport.Card> cards,DateOnly from,DateOnly to,DateOnly? meetingFrom=null,DateOnly? meetingTo=null,string? cohort=null)
 {
  XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  XElement Text(string value)=>new(ns+"c",new XAttribute("t","inlineStr"),new XElement(ns+"is",new XElement(ns+"t",value)));
  XElement Num(double? value)=>value.HasValue?new(ns+"c",new XElement(ns+"v",value.Value.ToString(CultureInfo.InvariantCulture))):Text("—");
  var rows=new List<XElement>{new(ns+"row",Text("کارنامه عملکرد"),Text(PerformanceCohorts.Label(cohort)),Text(from.ToString("yyyy-MM-dd")),Text(to.ToString("yyyy-MM-dd")),Text("از تاریخ جلسه"),Text(meetingFrom?.ToString("yyyy-MM-dd")??"همه"),Text("تا تاریخ جلسه"),Text(meetingTo?.ToString("yyyy-MM-dd")??"همه")),new(ns+"row",new[]{"کد ملی","نام","سمت","واحد","مصوبات","موارد محاسبه","ارسال دوره‌ای","نهایی","پوشش درصد","به‌موقع درصد","تأخیر روز","کیفیت","امتیاز","وضعیت"}.Select(Text))};
  rows.AddRange(cards.Select(c=>new XElement(ns+"row",Text(c.NationalId),Text(c.DisplayName),Text(c.Title),Text(c.Unit),Num(c.TaskCount),Num(c.Obligations),Num(c.PeriodicReports),Num(c.FinalReports),Num(c.Coverage),Num(c.OnTimePercent),Num(c.AverageDelay),Num(c.QualityAverage),Num(c.Score),Text(c.Score.HasValue?"محاسبه شده":"فاقد موعد قابل ارزیابی"))));
  using var stream=new MemoryStream();using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
  {
   void Write(string path,string body){using var writer=new StreamWriter(zip.CreateEntry(path).Open());writer.Write(body);}
   Write("[Content_Types].xml","<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
   Write("_rels/.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
   Write("xl/workbook.xml","<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"کارنامه\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
   Write("xl/_rels/workbook.xml.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
   Write("xl/worksheets/sheet1.xml",new XElement(ns+"worksheet",new XElement(ns+"sheetViews",new XElement(ns+"sheetView",new XAttribute("workbookViewId",0),new XAttribute("rightToLeft",1))),new XElement(ns+"cols",new XElement(ns+"col",new XAttribute("min",1),new XAttribute("max",14),new XAttribute("width",20),new XAttribute("customWidth",1))),new XElement(ns+"sheetData",rows)).ToString());
  }
  return stream.ToArray();
 }
}
