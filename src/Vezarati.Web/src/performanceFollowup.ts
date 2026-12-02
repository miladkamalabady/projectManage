export function performanceFollowupTarget(pathname:string,search:string):number|null{
 if(pathname.replace(/\/$/,'')!=='/my-performance')return null;
 const value=new URLSearchParams(search).get('resolution')||'';
 if(!/^[1-9]\d{0,9}$/.test(value))return null;
 const id=Number(value);return id<=2147483647?id:null;
}
export function performanceFollowupHref(id:number,filters:Record<string,string>={}):string{
 const query=new URLSearchParams();
 for(const key of ['from','to','meetingFrom','meetingTo','metrics'])if(filters[key])query.set(key,filters[key]);
 query.set('resolution',String(id));query.set('respond','1');
 return '/my-performance?'+query;
}
export function preparePerformanceResponse(container:HTMLElement|null,periodic:boolean):boolean{
 if(!container)return false;
 const details=container.querySelector<HTMLDetailsElement>('.resolution-card-details');
 if(details)details.open=true;
 const editor=container.querySelector<HTMLTextAreaElement>(periodic?'.periodic-report-box textarea:not(:disabled)':'.completion-report textarea:not(:disabled)');
 if(!editor)return false;
 editor.closest('.completion-report')?.scrollIntoView({block:'center',behavior:'smooth'});
 editor.focus({preventScroll:true});return true;
}
