const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../..'),ts=require(path.join(root,'src/Vezarati.Web/node_modules/typescript'));
const jsx=(tag,props)=>({tag,props:props||{}}),out={};
new Function('exports','require',ts.transpileModule(fs.readFileSync(path.join(root,'src/Vezarati.Web/src/PerformanceLeaders.tsx'),'utf8'),{compilerOptions:{jsx:ts.JsxEmit.ReactJSX,module:ts.ModuleKind.CommonJS,target:ts.ScriptTarget.ES2022}}).outputText)(out,()=>({jsx,jsxs:jsx}));
function nodes(n){return Array.isArray(n)?n.flatMap(nodes):!n||typeof n!=='object'?[]:[n,...nodes(n.props?.children)];}
const person=(id,score,rank)=>({nationalId:id,displayName:'کاربر '+id,title:'مدیر',unit:'',rank,score});
// Five score levels with three tied people at rank five: nobody at the cutoff may disappear.
const items=[person('a',100,1),person('b',90,2),person('c',80,3),person('d',70,4),person('e',60,5),person('f',60,5),person('g',60,5)];
let tree=nodes(out.default({items}));
assert.equal(tree.filter(n=>n.props.className==='performance-podium-place').length,5);
assert.equal(tree.filter(n=>n.tag==='b').length,7,'Ties at fifth place were cut off');
const fifth=tree.find(n=>n.props.className==='performance-podium-place'&&n.props.children[1].props.children[0].props.children[0]==='۶۰');
assert.equal(nodes(fifth).filter(n=>n.tag==='b').length,3,'Equal-score names must share one platform');
assert(!tree.some(n=>['meter','progressbar'].includes(n.props.role)||n.tag==='progress'),'Podium must not have progress bars');
const equal=Array.from({length:12},(_,i)=>person(String(i),100,1));
tree=nodes(out.default({items:equal}));assert.equal(tree.filter(n=>n.props.className==='performance-podium-place').length,1);assert.equal(tree.filter(n=>n.tag==='b').length,12);
assert.deepEqual(out.groupLeaders([person('b',80,2),person('a',90,1),person('c',90,1)]).map(g=>[g.score,g.people.length,g.rank]),[[90,2,1],[80,1,2]]);
assert.deepEqual(out.groupLeaders([person('a',100),person('b',100),person('c',100),person('d',100),person('e',90),person('f',80)]).map(g=>g.rank),[1,2,3],'Fallback ranks skip tied places');
assert.equal(out.groupLeaders([person('none',null,null),person('nan',NaN,null)]).length,0);
assert(!nodes(out.default({items:[]})).some(n=>n.props.className==='performance-podium'));
console.log('PASS: shared podium for all equal scores, no fifth-place cutoff, score order, empty states and no progress bars.');

