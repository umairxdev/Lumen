import fs from "node:fs";
import vm from "node:vm";
import assert from "node:assert/strict";
const hook={addListener(){}};
let permitted=true, activated=false;
const chrome={runtime:{onMessage:hook,onStartup:hook,onInstalled:hook},
 permissions:{onRemoved:hook, contains:async()=>permitted},
 tabs:{query:async()=>[
 {title:"Test normal",url:"https://example.org",id:1},
 {title:"Test private",url:"https://example.org/private",incognito:true,id:2},
 {title:"Test unsafe",url:"javascript:void(0)",id:3}],
 get:async()=>({id:1,url:"https://example.org",windowId:4}),update:async()=>{activated=true;}},
 windows:{update:async()=>{}}};
const context={chrome,URL,crypto};
vm.runInNewContext(fs.readFileSync("browser/worker.js","utf8"),context);
const {items}=await context.handle({id:"fixture",scope:"tab",query:"Test"});
assert.equal(items.length,1);
await context.handle({id:"fixture",scope:"tab",open:items[0].key});
assert.equal(activated,true);
activated=false;
permitted=false;
assert.ok((await context.handle({id:"fixture",scope:"tab",open:items[0].key})).error);
assert.equal(activated,false);
console.log("PASS browser permission revocation, tab activation, private and unsafe exclusion");
