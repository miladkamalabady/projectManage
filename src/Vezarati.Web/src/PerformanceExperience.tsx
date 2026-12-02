import ScoreBar from './ScoreBar';
export type PerformancePolicy={mode:string;description:string};
export type ScorePart={key:string;label:string;value:number;weight:number;points:number};
export type ResponseCounts={taskCount?:number;assessedTasks?:number;respondedTasks?:number;remainingTasks?:number;excludedTasks?:number;exclusionReasons?:{key:string;label:string;count:number}[]};
export type ExcludedTask={resolutionId:number;number:string;text:string;meetingDate:string;meetingTitle:string;dueDate:string|null;reason:string;hasReport:boolean};
const number=(value:number)=>value.toLocaleString('fa-IR',{maximumFractionDigits:1});
export function PolicyNotice({policy}:{policy?:PerformancePolicy;formatDate:(date:string)=>string}){
 if(!policy)return null;
 return <aside className="performance-policy standard"><b>روش محاسبه کارنامه</b><p>{policy.description}</p><small>کیفیت گزارش بدون ارزیابی، «قابل قبول» (۷۰) محسوب می‌شود؛ حداقل امتیاز مصنوعی در نظر گرفته نشده است.</small></aside>;
}
export function PerformanceSummary({card,onRemaining,onExcluded}:{card:ResponseCounts;onRemaining?:()=>void;onExcluded?:()=>void}){
 const assessed=card.assessedTasks??0,total=card.taskCount??assessed,excluded=card.excludedTasks??Math.max(0,total-assessed);
 return <div className="performance-response-summary"><b>{number(total)} مصوبه ارجاعی</b><span>{number(assessed)} قابل ارزیابی + {number(excluded)} خارج از محاسبه</span><small>در موارد قابل ارزیابی: {number(card.respondedTasks??0)} پاسخ‌داده + {number(card.remainingTasks??0)} بدون پاسخ</small>{Boolean(card.exclusionReasons?.length)&&<details className="performance-exclusion-reasons"><summary>علت خارج بودن از محاسبه</summary>{card.exclusionReasons?.map(reason=><div key={reason.key}>{reason.label}: {number(reason.count)}</div>)}</details>}{onRemaining&&<button type="button" className="secondary" disabled={!card.remainingTasks} onClick={onRemaining}>موارد باقی‌مانده ({number(card.remainingTasks??0)})</button>}{onExcluded&&<button type="button" className="secondary" disabled={!excluded} onClick={onExcluded}>مشاهده خارج از محاسبه ({number(excluded)})</button>}</div>;
}
export function ExcludedTasksTable({items,formatDate}:{items:ExcludedTask[];formatDate:(value:string)=>string}){
 return <div className="table-wrap"><table className="performance-detail-table"><thead><tr><th>مصوبه</th><th>جلسه</th><th>تاریخ جلسه</th><th>سررسید</th><th>علت خارج بودن از محاسبه</th><th>سابقه ارسال</th></tr></thead><tbody>{items.map(item=><tr key={item.resolutionId}><td><b>{item.number} · شناسه {item.resolutionId}</b><p>{item.text}</p></td><td>{item.meetingTitle||'—'}</td><td>{formatDate(item.meetingDate)}</td><td>{item.dueDate?formatDate(item.dueDate):'تعیین نشده'}</td><td>{item.reason}</td><td>{item.hasReport?'گزارش ثبت‌شده دارد':'گزارشی ثبت نشده'}</td></tr>)}</tbody></table><small>این موارد در امتیاز و تعداد پاسخ‌های قابل ارزیابی این بازه وارد نشده‌اند؛ سابقه ارسال گزارش آن‌ها حذف نشده است.</small></div>;
}
export function PerformanceScore({score,parts=[]}:{score:number|null;parts?:ScorePart[]}){
 return <details className="performance-score-explanation"><summary aria-label="نمایش سهم معیارها در امتیاز"><ScoreBar score={score}/><small>جزئیات امتیاز</small></summary><div>{parts.length?parts.map(part=><p key={part.key}><b>{part.label}</b><span>مقدار {number(part.value)} از ۱۰۰ · وزن مؤثر {number(part.weight)}٪</span><strong>{number(part.points)} امتیاز از امتیاز کل</strong></p>):<p>با معیارهای انتخاب‌شده، داده کافی برای امتیاز وجود ندارد.</p>}</div></details>;
}

