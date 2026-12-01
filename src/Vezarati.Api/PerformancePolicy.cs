static class PerformancePolicy
{
    public sealed record Rules(string Mode,int ResponseWeight,int TimeWeight,int QualityWeight)
    {
        public string Description=>"وزن نسبی میزان پاسخ‌دهی ۳۵، رعایت زمان ۳۰ و کیفیت ۲۵؛ فقط معیارهای انتخاب‌شده و مرتبط محاسبه می‌شوند.";
    }
    public static Rules Standard=>new("standard",35,30,25);
    public static Rules Current=>Standard;
    public static string StatusLabel(double? score)=>score is null?"قابل محاسبه نیست":score>=85?"عملکرد مطلوب":score>=60?"رو به پیشرفت":"نیازمند همراهی";
}
