export default function ResolutionIdField({value,onChange}:{value:string;onChange:(value:string)=>void}) {
  const change=(input:string)=>onChange(input.replace(/[۰-۹٠-٩]/g,digit=>String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)>=0?"۰۱۲۳۴۵۶۷۸۹".indexOf(digit):"٠١٢٣٤٥٦٧٨٩".indexOf(digit))).replace(/[^0-9]/g,"").slice(0,10));
  return <label>شناسه یکتای مصوبه<input inputMode="numeric" value={value} onChange={event=>change(event.target.value)} placeholder="شناسه دقیق مصوبه"/></label>;
}
