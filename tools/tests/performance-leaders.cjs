const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../..'),ts=require(path.join(root,'src/Vezarati.Web/node_modules/typescript'));
const jsx=(tag,props)=>({tag,props:props||{}}),out={};
new Function('exports','require',ts.transpileModule(fs.readFileSync(path.join(root,'src/Vezarati.Web/src/PerformanceLeaders.tsx'),'utf8'),{compilerOptions:{jsx:ts.JsxEmit.ReactJSX,module:ts.ModuleKind.CommonJS}}).outputText)(out,()=>({jsx,jsxs:jsx}));
function nodes(n){return Array.isArray(n)?n.flatMap(nodes):!n||typeof n!=='object'?[]:[n,...nodes(n.props?.children)];}
const items=Array.from({length:6},(_,i)=>({nationalId:String(i),displayName:'کاربر '+i,title:'مدیر',unit:'',rank:i<2?1:i+1,score:i<2?90:80-i}));
const tree=nodes(out.default({items}));assert.equal(tree.filter(n=>n.tag==='li').length,5);
assert.deepEqual(tree.filter(n=>n.props.className==='performance-leader-rank').map(n=>n.props.children),['۱','۱','۳','۴','۵']);
assert.equal(tree.find(n=>n.props.role==='meter').props['aria-valuenow'],90);
assert(!nodes(out.default({items:[{...items[0],score:null}]})).some(n=>n.tag==='li'));
console.log('PASS: five leaders, shared ranks, accessible score meters and no false ranking for missing scores.');
