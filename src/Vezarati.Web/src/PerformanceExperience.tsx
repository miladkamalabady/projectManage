import ScoreBar from './ScoreBar';
export type PerformancePolicy={mode:string;onboarding:boolean;start:string;end:string;description:string};
export type ScorePart={key:string;label:string;value:number;weight:number;points:number};
export type ResponseCounts={assessedTasks?:number;respondedTasks?:number;remainingTasks?:number};
const number=(value:number)=>value.toLocaleString('fa-IR',{maximumFractionDigits:1});
export function PolicyNotice({policy,formatDate}:{policy?:PerformancePolicy;formatDate:(date:string)=>string}){
 if(!policy)return null;
 return <aside className={'performance-policy '+(policy.onboarding?'onboarding':'standard')}><b>{policy.onboarding?'دوره آشنایی با سامانه':'روش محاسبه کارنامه'}</b><p>{policy.description}</p>{policy.onboarding&&<small>از {formatDate(policy.start)} تا پیش از {formatDate(policy.end)} · پس از پایان دوره، معیار رعایت زمان نیز قابل انتخاب و در امتیاز مؤثر خواهد بود.</small>}<small>کیفیت گزارش بدون ارزیابی، «قابل قبول» (۷۰) محسوب می‌شود؛ حداقل امتیاز مصنوعی در نظر گرفته نشده است.</small></aside>;
}
export function PerformanceSummary({card,onRemaining}:{card:ResponseCounts;onRemaining?:()=>void}){
 return <div className="performance-response-summary"><b>{number(card.assessedTasks??0)} مصوبه در بازه</b><span>{number(card.respondedTasks??0)} پاسخ‌داده · {number(card.remainingTasks??0)} بدون پاسخ</span>{onRemaining&&<button type="button" className="secondary" disabled={!card.remainingTasks} onClick={onRemaining}>موارد باقی‌مانده ({number(card.remainingTasks??0)})</button>}</div>;
}
export function PerformanceScore({score,parts=[]}:{score:number|null;parts?:ScorePart[]}){
 return <details className="performance-score-explanation"><summary aria-label="نمایش سهم معیارها در امتیاز"><ScoreBar score={score}/><small>جزئیات امتیاز</small></summary><div>{parts.length?parts.map(part=><p key={part.key}><b>{part.label}</b><span>مقدار {number(part.value)} از ۱۰۰ · وزن مؤثر {number(part.weight)}٪</span><strong>{number(part.points)} امتیاز از امتیاز کل</strong></p>):<p>با معیارهای انتخاب‌شده، داده کافی برای امتیاز وجود ندارد.</p>}</div></details>;
}
