export default function ScoreBar({score}:{score:number|null}){
 if(score===null||!Number.isFinite(score))return <span className="score-bar-empty">قابل محاسبه نیست</span>;
 const value=Math.max(0,Math.min(100,score));const color=`hsl(${value*1.2} 65% 38%)`;
 return <span className="score-bar"><span className="score-bar-value">{value.toLocaleString('fa-IR',{maximumFractionDigits:1})} از ۱۰۰</span><span className="score-bar-track" role="progressbar" aria-label="امتیاز عملکرد" aria-valuemin={0} aria-valuemax={100} aria-valuenow={value}><span style={{width:`${value}%`,backgroundColor:color}}/></span></span>;
}
