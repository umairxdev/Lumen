const statusLine=document.querySelector('[role=status]');
async function sync(){
 for(const toggle of document.querySelectorAll('input')){
  toggle.checked=await chrome.permissions.contains({permissions:[toggle.value]});
 }
 statusLine.textContent=await chrome.runtime.sendMessage('connect');
}
for(const toggle of document.querySelectorAll('input')){
 toggle.onchange=async()=>{
  const permissions=[toggle.value];
  if(toggle.checked) await chrome.permissions.request({permissions});
  else await chrome.permissions.remove({permissions});
  await sync();
 };
}
document.querySelector('button').onclick=sync;
sync();
