using System.Xml.Linq;
using System.Text.RegularExpressions;
static class MinisterStatusSpreadsheet
{
 public static byte[] Create(IReadOnlyCollection<string[]> values,int total,bool allPages)
 {
  XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  XElement Text(string? value,int style)=>new(ns+"c",new XAttribute("t","inlineStr"),new XAttribute("s",style),new XElement(ns+"is",new XElement(ns+"t",new XAttribute(XNamespace.Xml+"space","preserve"),Regex.Replace(value??"",@"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]",""))));
  var headers=new[]{"شناسه","شماره دستور","متن دستور","تاریخ درخواست","دسته‌بندی","اولویت","توضیحات","ارجاع","وضعیت","سررسید","مهلت باقی‌مانده (روز)","تأخیر (روز)","تعداد پیگیری","آخرین پیگیری","تعداد گزارش","نوع ارجاع"};
  var rows=new List<XElement>{new(ns+"row",Text("گزارش دستورات ویژه وزیر · "+(allPages?"همه صفحات":"صفحه انتخاب‌شده")+" · خروجی: "+values.Count+" از "+total+" دستور مطابق فیلترها",2)),new(ns+"row",headers.Select(value=>Text(value,2)))};
  foreach(var row in values)rows.Add(new(ns+"row",row.Select((value,index)=>new[]{0,10,11,12,14}.Contains(index)&&int.TryParse(value,out var number)?new XElement(ns+"c",new XAttribute("s",1),new XElement(ns+"v",number)):Text(value,1))));
  const string styles="""
  <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Tahoma"/></font><font><b/><sz val="11"/><name val="Tahoma"/><color rgb="FFFFFFFF"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF146C67"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="right" vertical="top" wrapText="1"/></xf><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="right" vertical="center" wrapText="1"/></xf></cellXfs></styleSheet>
  """;
  var cols=new XElement(ns+"cols",Enumerable.Range(1,16).Select(index=>new XElement(ns+"col",new XAttribute("min",index),new XAttribute("max",index),new XAttribute("width",index==3?65:index is 7 or 8?40:20),new XAttribute("customWidth",1))));
  return SpreadsheetPackage.Create(new XElement(ns+"worksheet",new XElement(ns+"sheetViews",new XElement(ns+"sheetView",new XAttribute("workbookViewId",0),new XAttribute("rightToLeft",1),new XElement(ns+"pane",new XAttribute("ySplit",2),new XAttribute("topLeftCell","A3"),new XAttribute("state","frozen")))),cols,new XElement(ns+"sheetData",rows),new XElement(ns+"autoFilter",new XAttribute("ref","A2:P"+(values.Count+2)))),"دستورات ویژه وزیر",styles);
 }
}
