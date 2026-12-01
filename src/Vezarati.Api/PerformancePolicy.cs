static class PerformancePolicy
{
    // A fixed release date keeps the two-month period from restarting on every request or restart.
    public static readonly DateOnly OnboardingStart=new(2026,12,2);
    public static DateOnly OnboardingEnd=>OnboardingStart.AddMonths(2);
    public sealed record Rules(string Mode,DateOnly Start,DateOnly End,int ResponseWeight,int TimeWeight,int QualityWeight)
    {
        public bool Onboarding=>Mode=="onboarding";
        public string Description=>Onboarding
            ? "دوره آشنایی: میزان پاسخ‌دهی ۶۰٪، کیفیت ۴۰٪؛ تأخیر فقط نمایش داده می‌شود و از امتیاز کم نمی‌کند."
            : "محاسبه عادی: وزن نسبی میزان پاسخ‌دهی ۳۵، رعایت زمان ۳۰ و کیفیت ۲۵.";
    }
    public static Rules Standard=>new("standard",OnboardingStart,OnboardingEnd,35,30,25);
    public static Rules ForDate(DateOnly date)=>date>=OnboardingStart&&date<OnboardingEnd
        ? new("onboarding",OnboardingStart,OnboardingEnd,60,0,40):Standard;
    public static Rules Current=>ForDate(ProvincialTrips.CurrentDate);
}
