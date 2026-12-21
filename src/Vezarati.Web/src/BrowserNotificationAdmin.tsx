import { useEffect, useMemo, useState } from "react";

type Recipient={nationalId:string;displayName:string;title:string;organizationUnit:string;role:string};
export default function BrowserNotificationAdmin({api}:{api:typeof fetch}) {
  const [recipients,setRecipients]=useState<Recipient[]>([]);
  const [selected,setSelected]=useState<string[]>([]);
  const [query,setQuery]=useState("");
  const [title,setTitle]=useState("");
  const [text,setText]=useState("");
  const [loading,setLoading]=useState(false);
  const [sending,setSending]=useState(false);
  const [message,setMessage]=useState("");
  const [error,setError]=useState("");
  const [revision,setRevision]=useState(0);
  useEffect(()=>{const controller=new AbortController();setLoading(true);setError("");api("/api/admin/browser-notifications/recipients",{cache:"no-store",signal:controller.signal}).then(async response=>{const data=await response.json();if(!response.ok)throw Error(data.error||"دریافت گیرندگان ناموفق بود.");if(!controller.signal.aborted){setRecipients(data);setSelected(current=>current.filter(id=>data.some((user:Recipient)=>user.nationalId===id)));}}).catch(cause=>{if(cause.name!=="AbortError")setError(cause.message||"دریافت گیرندگان ناموفق بود.");}).finally(()=>{if(!controller.signal.aborted)setLoading(false);});return()=>controller.abort();},[revision]);
  const normalized=(value:string)=>value.toLocaleLowerCase("fa").replace(/‌/g," ").trim();
  const visible=useMemo(()=>{const term=normalized(query);return recipients.filter(user=>!term||normalized(user.displayName+" "+user.nationalId+" "+user.title+" "+user.organizationUnit+" "+user.role).includes(term));},[recipients,query]);
  function toggle(id:string){setSelected(current=>current.includes(id)?current.filter(item=>item!==id):[...current,id]);}
  async function send(){setSending(true);setError("");setMessage("");try{const response=await api("/api/admin/browser-notifications",{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify({title,text,nationalIds:selected})});const data=await response.json();if(!response.ok)throw Error(data.error||"ثبت اعلان ناموفق بود.");setMessage(`اعلان برای ${data.queued.toLocaleString("fa-IR")} کاربر در صف ارسال قرار گرفت.${data.withoutSubscription?` ${data.withoutSubscription.toLocaleString("fa-IR")} انتخاب دیگر اشتراک فعال نداشتند.`:""}`);setTitle("");setText("");setSelected([]);}catch(cause){setError(cause instanceof Error?cause.message:"ثبت اعلان ناموفق بود.");}finally{setSending(false);}}
  return <section className="panel browser-notification-admin"><header className="section-head"><div><span className="report-kicker">مدیریت اعلان‌ها</span><h2>ارسال اعلان مرورگر</h2><p>اعلان برای اشتراک‌های فعال مرورگر در صف ارسال قرار می‌گیرد.</p></div><button type="button" className="secondary" disabled={loading} onClick={()=>setRevision(value=>value+1)}>به‌روزرسانی فهرست</button></header>
    <div className="status-toolbar"><label>عنوان اعلان<input maxLength={100} value={title} onChange={event=>setTitle(event.target.value)} placeholder="عنوان کوتاه"/></label><label>جستجوی کاربران<input value={query} onChange={event=>setQuery(event.target.value)} placeholder="نام، کد ملی، سمت یا واحد"/></label></div>
    <label>متن اعلان<textarea rows={4} maxLength={2000} value={text} onChange={event=>setText(event.target.value)} placeholder="متن اعلان را وارد کنید"/></label>
    <div className="status-toolbar"><span>{selected.length.toLocaleString("fa-IR")} نفر انتخاب شده · {recipients.length.toLocaleString("fa-IR")} کاربر دارای اشتراک</span><button type="button" className="secondary" disabled={!visible.length} onClick={()=>setSelected(current=>Array.from(new Set([...current,...visible.map(user=>user.nationalId)])))}>انتخاب نتایج</button><button type="button" className="secondary" disabled={!selected.length} onClick={()=>setSelected([])}>پاک‌کردن انتخاب</button><button type="button" className="primary" disabled={sending||!title.trim()||!text.trim()||!selected.length} onClick={()=>void send()}>{sending?"در حال ثبت…":"ارسال اعلان"}</button></div>
    {message&&<p role="status">{message}</p>}{error&&<p role="alert">{error}<button type="button" className="secondary" onClick={()=>setRevision(value=>value+1)}>تلاش دوباره</button></p>}
    {loading?<p role="status">در حال دریافت کاربران…</p>:<div className="table-wrap"><table><thead><tr><th>انتخاب</th><th>نام</th><th>کد ملی</th><th>سمت</th><th>واحد</th><th>نقش</th></tr></thead><tbody>{visible.map(user=><tr key={user.nationalId}><td><input type="checkbox" aria-label={"انتخاب "+user.displayName} checked={selected.includes(user.nationalId)} onChange={()=>toggle(user.nationalId)}/></td><td>{user.displayName}</td><td>{user.nationalId}</td><td>{user.title||"—"}</td><td>{user.organizationUnit||"—"}</td><td>{user.role||"—"}</td></tr>)}</tbody></table>{!visible.length&&<p>کاربر دارای اشتراک با این جست‌وجو پیدا نشد.</p>}</div>}
  </section>;
}
