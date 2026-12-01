export const metricOptions=[{key:'response',label:'میزان پاسخ‌دهی'},{key:'time',label:'رعایت زمان'},{key:'quality',label:'کیفیت'}];
export const defaultMetrics='response,time,quality';
export const metricsLabel=(metrics?:string)=>metricOptions.filter(option=>(metrics??defaultMetrics).split(',').includes(option.key)).map(option=>option.label).join('، ');
