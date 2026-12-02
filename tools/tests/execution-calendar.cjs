const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../..'),ts=require(path.join(root,'src/Vezarati.Web/node_modules/typescript')),out={};
new Function('exports',ts.transpileModule(fs.readFileSync(path.join(root,'src/Vezarati.Web/src/executionCalendar.ts'),'utf8'),{compilerOptions:{module:ts.ModuleKind.CommonJS,target:ts.ScriptTarget.ES2022}}).outputText)(out);
const items=[
 {id:1,number:'10',meetingId:1,meetingTitle:'جلسه مشترک',meetingDate:'2026-01-01',sessionDate:'2026-02-05',dueDate:'2026-03-10',status:'before'},
 {id:2,number:'2',meetingId:2,meetingTitle:'جلسه مشترک',meetingDate:'2026-02-05',dueDate:null,status:'in_progress'},
 {id:3,number:'3',meetingId:2,meetingTitle:'جلسه مشترک',meetingDate:'2026-02-05',dueDate:'2026-02-21',status:'completed'},
 {id:4,number:'4',meetingDate:'2026-02-10',dueDate:'2026-02-20',status:'before',isArchived:true},
 {id:5,number:'5',meetingDate:'2026-02-10',dueDate:'2026-02-20',status:'cancelled'},
 {id:6,number:'6',meetingDate:'2026-02-06',dueDate:'2026-02-28T00:00:00',status:'before'}
];
const original=items.map(item=>item.id);
const due=out.executionItems(items,'due','2026-02-01','2026-02-28');assert.deepEqual(due.map(item=>item.id),[3,6]);
const meetings=out.executionItems(items,'meeting','2026-02-01','2026-02-28');assert.deepEqual(meetings.map(item=>item.id),[2,3,1,6]);assert.deepEqual(items.map(item=>item.id),original,'Calendar sorting mutated source tasks');
const sameDay=meetings.filter(item=>out.executionDate(item,'meeting')==='2026-02-05'),groups=out.executionMeetingGroups(sameDay);assert.equal(groups.length,2,'Distinct meetings on one date were merged');assert.equal(groups.find(group=>group.key==='meeting:2').items.length,2);assert.equal(out.executionDate(items[0],'meeting'),'2026-02-05','Updated actual meeting date not used');
assert.equal(out.nearestExecutionDate(due,'due','2026-02-20'),'2026-02-21');assert.equal(out.nearestExecutionDate(meetings,'meeting','2026-02-20'),'2026-02-06');assert.equal(out.nearestExecutionDate([],'meeting','2026-02-20'),null);
assert.equal(out.executionItems(items,'meeting','2026-02-05','2026-02-05').length,3,'Meeting range is not inclusive');assert.equal(out.executionMeetingGroups([items[5]])[0].title,'مصوبات این تاریخ؛ جلسه مشخص نشده');
console.log('PASS: deadline/meeting mode, no-deadline tasks, actual session dates, distinct meetings per day, inclusive ranges and nearest populated day.');
