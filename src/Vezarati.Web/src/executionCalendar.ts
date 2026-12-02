export type ExecutionCalendarBasis='due'|'meeting';
type CalendarItem={id:number;number:string;meetingDate:string;sessionDate?:string;meetingId?:number|null;meetingTitle?:string;dueDate?:string|null;status:string;isArchived?:boolean};
export function executionDate(item:CalendarItem,basis:ExecutionCalendarBasis):string{
 return (basis==='meeting'?(item.sessionDate||item.meetingDate):item.dueDate||'').slice(0,10);
}
export function executionItems<T extends CalendarItem>(items:T[],basis:ExecutionCalendarBasis,from:string,to:string):T[]{
 return items.filter(item=>{const date=executionDate(item,basis);return !item.isArchived&&item.status!=='cancelled'&&/^\d{4}-\d{2}-\d{2}$/.test(date)&&date>=from&&date<=to;})
  .sort((left,right)=>executionDate(left,basis).localeCompare(executionDate(right,basis))||left.number.localeCompare(right.number,'fa',{numeric:true})||left.id-right.id);
}
export function executionMeetingGroups<T extends CalendarItem>(items:T[]){
 const groups=new Map<string,{key:string;title:string;items:T[]}>();
 for(const item of items){
  const key=item.meetingId?'meeting:'+item.meetingId:'legacy:'+executionDate(item,'meeting')+'|'+(item.meetingTitle||'');
  const group=groups.get(key)??{key,title:item.meetingTitle||(item.meetingId?'جلسه '+item.meetingId:'مصوبات این تاریخ؛ جلسه مشخص نشده'),items:[]};
  group.items.push(item);groups.set(key,group);
 }
 return [...groups.values()];
}
export function nearestExecutionDate<T extends CalendarItem>(items:T[],basis:ExecutionCalendarBasis,target:string):string|null{
 const dates=[...new Set(items.map(item=>executionDate(item,basis)))];
 const distance=(date:string)=>Math.abs(Date.parse(date+'T12:00:00Z')-Date.parse(target+'T12:00:00Z'));
 return dates.sort((a,b)=>distance(a)-distance(b)||a.localeCompare(b))[0]??null;
}
