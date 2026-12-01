import { useRef, useState } from 'react';
function newRequestId(){
 if(typeof globalThis.crypto?.randomUUID==='function')return crypto.randomUUID();
 if(typeof globalThis.crypto?.getRandomValues!=='function')throw Error('مرورگر امکان ثبت درخواست امن را ندارد.');
 const bytes=crypto.getRandomValues(new Uint8Array(16));bytes[6]=(bytes[6]&15)|64;bytes[8]=(bytes[8]&63)|128;
 const hex=Array.from(bytes,value=>value.toString(16).padStart(2,'0')).join('');return `${hex.slice(0,8)}-${hex.slice(8,12)}-${hex.slice(12,16)}-${hex.slice(16,20)}-${hex.slice(20)}`;
}
export default function PerformanceSendButton({api,nationalId,name,from,to,type,meetingFrom,meetingTo,cohort,metrics,onSent}:{api:typeof fetch;nationalId:string;name:string;from:string;to:string;type:string;meetingFrom?:string;meetingTo?:string;cohort?:string;metrics?:string;onSent?:()=>void}){
 const [busy,setBusy]=useState(false),[notice,setNotice]=useState(''),[failed,setFailed]=useState(false);const requestId=useRef<string|null>(null);
 async function send(){
  if(busy)return;setBusy(true);setNotice('');setFailed(false);
  try{
   requestId.current??=newRequestId();
   const response=await api('/api/reports/performance/send',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({nationalId,requestId:requestId.current,from,to,type,meetingFrom,meetingTo,cohort,metrics})});
   const data=await response.json();
   if(!response.ok){if(response.status>=400&&response.status<500)requestId.current=null;throw Error(data.error||'ثبت ارسال کارنامه ناموفق بود.');}
   setNotice(data.duplicate?'این درخواست قبلاً ثبت شده است.':data.browserPushQueued?'کارنامه در صف بله و اعلان مرورگر قرار گرفت.':`کارنامه در صف ارسال بله قرار گرفت.${data.browserPushNotice?' '+data.browserPushNotice:''}`);requestId.current=null;onSent?.();
  }catch(error){setFailed(true);setNotice(error instanceof Error?error.message:'ثبت ارسال کارنامه ناموفق بود.');}finally{setBusy(false);}
 }
 return <span className="performance-send-control"><button type="button" className="secondary" aria-label={`ارسال کارنامه ${name} در بله`} disabled={busy} onClick={()=>void send()}>{busy?'در حال ثبت ارسال…':'ارسال کارنامه در بله'}</button>{notice&&<small role={failed?'alert':'status'}>{notice}</small>}</span>;
}
