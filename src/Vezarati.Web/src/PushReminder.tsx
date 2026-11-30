import {useState} from 'react';
export default function PushReminder({checked,permission,enabled,busy,onEnable}:{checked:boolean;permission:NotificationPermission|'';enabled:boolean;busy:boolean;onEnable:()=>void}){
 const [dismissed,setDismissed]=useState(false);
 if(!checked||enabled||dismissed)return null;
 const supported=typeof window!=='undefined'&&'Notification' in window&&'PushManager' in window&&'serviceWorker' in navigator&&window.isSecureContext;
 const denied=supported&&permission==='denied';
 return <aside className="push-login-reminder" role="alert" aria-label="فعال‌سازی اعلان مرورگر"><div><b>اعلان مرورگر شما فعال نیست</b><p>{!supported?'برای دریافت اعلان‌ها، سامانه را با HTTPS در مرورگر پشتیبان اعلان باز کنید.':denied?'مجوز اعلان این سایت مسدود است. از تنظیمات سایت در مرورگر، Notifications را روی Allow بگذارید و به سامانه برگردید.':'برای دریافت هشدار مصوبات و آماده‌شدن کارنامه، اعلان مرورگر را فعال کنید.'}</p></div><div>{supported&&!denied&&<button type="button" className="primary" disabled={busy} onClick={onEnable}>{busy?'در حال فعال‌سازی…':'فعال‌سازی اعلان'}</button>}<button type="button" className="secondary" disabled={busy} onClick={()=>setDismissed(true)}>فعلاً نه</button></div></aside>;
}
