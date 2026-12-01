static class PerformanceCohorts
{
 public static bool Valid(string? cohort)=>cohort is null or "" or "council" or "provinces";
 public static string Label(string? cohort)=>cohort switch{"council"=>"شورای معاونین","provinces"=>"استان‌ها",_=>""};
 static string Normalize(string value)=>string.Concat(value.Where(c=>!char.IsWhiteSpace(c)&&c!='‌'&&c!='،'&&c!=','&&c!='؛')).Replace('ي','ی').Replace('ى','ی').Replace('ك','ک');
 public static HashSet<string>? Members(PerformanceReport.Snapshot data,string? cohort)
 {
  if(string.IsNullOrEmpty(cohort))return null;
  HashSet<string> GroupMembers(params string[] names)=>data.Groups.Where(group=>names.Select(Normalize).Contains(Normalize(group.Value))).SelectMany(group=>data.Members.GetValueOrDefault(group.Key,[])).ToHashSet(StringComparer.Ordinal);
  var provinces=GroupMembers("مدیران کل","مدیران کل استان‌ها","مسئولان استان‌ها");
  if(cohort=="provinces")return provinces;
  var council=GroupMembers("شورای معاونان","شورای معاونین");
  council.ExceptWith(provinces); // Shared members belong to the provincial cohort only.
  return council;
 }
}
