using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vezarati.Api.Models;

static class ResolutionSubjects
{
    const string Key = "ResolutionSubjects";
    public sealed record Request(List<string>? Subjects);
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/settings/resolution-subjects", Read);
        app.MapPut("/api/settings/resolution-subjects", Save);
    }
    public static async Task<List<string>> Values(AppDb db, CancellationToken ct=default)
    {
        var value=await db.Settings.AsNoTracking().Where(item=>item.Key==Key).Select(item=>item.Value).SingleOrDefaultAsync(ct);
        if (value is null) return [];
        try { return JsonSerializer.Deserialize<List<string>>(value)??[]; }
        catch(JsonException) { return []; }
    }
    public static async Task<IResult> Read(HttpContext context, AppDb db) =>
        !AdminAccess.IsAdmin(context.User)?Results.Forbid():Results.Ok(await Values(db,context.RequestAborted));
    public static async Task<IResult> Save(Request request, HttpContext context, AppDb db)
    {
        if(!AdminAccess.IsAdmin(context.User)) return Results.Forbid();
        if(request.Subjects is null || request.Subjects.Count>200 || request.Subjects.Any(item=>!Valid(item)))
            return Results.BadRequest(new{error="حداکثر ۲۰۰ موضوع با عنوان غیرخالی و حداکثر ۱۲۰ نویسه وارد کنید."});
        var subjects=request.Subjects.Select(item=>item.Trim()).ToList();
        if(subjects.Select(Normalize).Distinct().Count()!=subjects.Count)
            return Results.BadRequest(new{error="عنوان موضوع تکراری است."});
        var setting=await db.Settings.SingleOrDefaultAsync(item=>item.Key==Key,context.RequestAborted);
        var value=JsonSerializer.Serialize(subjects);
        if(setting is null) db.Settings.Add(new AppSetting{Key=Key,Value=value}); else setting.Value=value;
        await db.SaveChangesAsync(context.RequestAborted);
        return Results.Ok(subjects);
    }
    static string Normalize(string value)=>value.Replace('ي','ی').Replace('ك','ک').Trim();
    static bool Valid(string? value)=>!string.IsNullOrWhiteSpace(value)&&value.Trim().Length<=120&&!value.Any(char.IsControl);
    public static async Task<bool> IsAllowed(AppDb db,string? subject,string? current,CancellationToken ct=default)
    {
        if(string.IsNullOrWhiteSpace(subject))return true;
        if(!Valid(subject))return false;
        var selected=subject.Trim();
        return selected==current || (await Values(db,ct)).Contains(selected);
    }
}
