let port;
const scopes={tab:'tabs', bookmark:'bookmarks', history:'history'};
const allowed=async scope=>Object.hasOwn(scopes,scope) && await chrome.permissions.contains({permissions:[scopes[scope]]});
function urlAllowed(url){
 try { const u=new URL(url); return ['http:','https:'].includes(u.protocol) && !u.username && !u.password; }
 catch {return false;}
}
let active=new Map();
async function handle({id,scope,query,open}){
 if(!(await allowed(scope))) return {id,error:'Access is disabled in the browser.'};
 if(open){
  const item=active.get(open);
  if(!item || item.scope!==scope) return {id,error:'Search again before opening.'};
  if(scope==='tab'){
   const tab=await chrome.tabs.get(item.tab);
   if(tab.incognito || tab.url!==item.url) return {id,error:'Tab changed.'};
   await chrome.tabs.update(tab.id,{active:true});
   await chrome.windows.update(tab.windowId,{focused:true});
  } else if(urlAllowed(item.url)) await chrome.tabs.create({url:item.url});
  return {id,items:[]};
 }
 if(typeof query!=='string'||query.length>512)return {id,error:'Invalid query.'};
 let matches;
 if(scope==='tab')matches=(await chrome.tabs.query({})).filter(t=>!t.incognito && (t.title+' '+t.url).toLowerCase().includes(query.toLowerCase()));
 if(scope==='bookmark')matches=await chrome.bookmarks.search(query);
 if(scope==='history')matches=await chrome.history.search({text:query,startTime:0,maxResults:100});
 if(!await allowed(scope))return {id,error:'Permission revoked.'};
 const items=matches.filter(t=>urlAllowed(t.url) && t.url.length<=2048).slice(0,48).map(t=>{
  const key=crypto.randomUUID();
  active.set(key,{scope,tab:t.id,url:t.url});
  return {key,title:(t.title||t.url).slice(0,200),url:t.url};
 });
 while(active.size>144)active.delete(active.keys().next().value);
 return {id,items};
}
let reconnectTimer;
async function connect(){
 if(!Object.values(scopes).some(p=>granted.includes(p))){
  if(reconnectTimer){clearTimeout(reconnectTimer);reconnectTimer=null;}
  port?.disconnect();port=null;active.clear();return 'Access is off.';
 }
 if(port)return 'Host connected.';
 const current=chrome.runtime.connectNative('org.lumen.companion');
 port=current;
 current.onMessage.addListener(async request=>{
  try {current.postMessage(await handle(request));}
  catch {try {current.postMessage({id:request.id,error:'Browser action unavailable.'});} catch {}}
 });
 current.onDisconnect.addListener(()=>{
  void chrome.runtime.lastError;
  if(port===current){
   active.clear();port=null;
   if(!reconnectTimer && Object.values(scopes).some(p=>granted.includes(p)) && typeof setTimeout==='function'){
    reconnectTimer=setTimeout(()=>{reconnectTimer=null;refresh().catch(()=>{});},3000);
   }
  }
 });
 await new Promise(resolve=>setTimeout(resolve,300));
 return port?'Host connected.':'Register the local host and reconnect.';
}
let granted=[];
async function refresh(){
 if(typeof chrome.permissions?.getAll!=='function')return 'Access is off.';
 granted=(await chrome.permissions.getAll()).permissions||[];
 return connect();
}
chrome.runtime.onMessage.addListener((message,sender,respond)=>{
 if(message==='connect'){refresh().then(respond);return true;}
});
chrome.permissions.onRemoved.addListener(()=>{active.clear();refresh();});
if(chrome.permissions.onAdded)chrome.permissions.onAdded.addListener(()=>{refresh();});
chrome.runtime.onStartup.addListener(refresh);
chrome.runtime.onInstalled.addListener(refresh);
if(typeof chrome.runtime.connectNative==='function')refresh().catch(()=>{});
