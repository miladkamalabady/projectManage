static class PerformanceMetrics
{
 public const string Default="response,time,quality";
 public static bool TryNormalize(string? value,out string normalized)
 {
  normalized=Default;if(value is null)return true;
  var selected=value.Split(',',StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
  if(selected.Count==0||selected.Any(key=>key is not("response" or "time" or "quality")))return false;
  normalized=string.Join(',',new[]{"response","time","quality"}.Where(selected.Contains));return normalized.Length>0;
 }
 public static string Label(string? metrics){TryNormalize(metrics,out var normalized);return string.Join("، ",normalized.Split(',').Select(key=>key switch{"response"=>"میزان پاسخ‌دهی","time"=>"رعایت زمان",_=>"کیفیت"}));}
}
