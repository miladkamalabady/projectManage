import type {CSSProperties} from 'react';
type Leader={nationalId:string;displayName:string;title:string;unit:string;score:number|null;rank?:number|null};
const number=(value:number)=>value.toLocaleString('fa-IR',{maximumFractionDigits:1});
export function groupLeaders(items:Leader[]){
 const scores=new Map<number,Leader[]>();
 for(const person of items){
  if(person.score===null||!Number.isFinite(person.score))continue;
  const people=scores.get(person.score)??[];
  people.push(person);scores.set(person.score,people);
 }
 let preceding=0;
 return [...scores].sort(([a],[b])=>b-a).map(([score,people])=>{
  const rank=people[0].rank??preceding+1;preceding+=people.length;
  return {score,rank,people};
 });
}
export default function PerformanceLeaders({items}:{items:Leader[]}){
 const groups=groupLeaders(items);
 const arrangement=groups.length>=4?[3,1,0,2,4]:groups.length===3?[1,0,2]:[0,1];
 return <section className="performance-leaders" aria-labelledby="performance-leaders-title">
  <header><div><span className="report-kicker">برترین‌های عملکرد</span><h3 id="performance-leaders-title">سکوی برترین‌های کارنامه</h3></div><span className="performance-leaders-icon" aria-hidden="true"><svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round"><path d="M8 3h8v5a4 4 0 0 1-8 0V3ZM8 5H4v2a4 4 0 0 0 4 4m8-6h4v2a4 4 0 0 1-4 4M12 12v6m-4 3h8m-7-3h6v3H9z"/></svg></span></header>
  <p>پنج نفر اول، با احتساب همه افراد هم‌امتیاز · مطابق فیلترها و معیارهای انتخاب‌شده</p>
  {groups.length?<ol className="performance-podium" style={{'--podium-count':groups.length} as CSSProperties} aria-label="سکوی رتبه‌های برتر">
   {groups.map((group,index)=><li className="performance-podium-place" data-tier={index} key={group.score} style={{order:arrangement.indexOf(index),'--podium-height':`${120-index*18}px`} as CSSProperties}>
    <div className="performance-podium-people">
     <h4>رتبه {number(group.rank)}{group.people.length>1&&<small>مشترک · {number(group.people.length)} نفر</small>}</h4>
     <ul className="performance-podium-names">{group.people.map(person=><li key={person.nationalId}><b>{person.displayName}</b>{(person.title||person.unit)&&<small>{person.title||person.unit}</small>}</li>)}</ul>
    </div>
    <div className="performance-podium-platform"><strong>{number(group.score)}<small>امتیاز از ۱۰۰</small></strong><span aria-hidden="true">{number(group.rank)}</span></div>
   </li>)}
  </ol>:<p>با فیلترهای فعلی کاربر دارای امتیاز وجود ندارد.</p>}
  <small className="performance-podium-note">نام‌های روی هر سکو هم‌امتیاز و هم‌رتبه‌اند. همه افراد هم‌امتیاز با نفر پنجم نیز نمایش داده می‌شوند.</small>
 </section>;
}
