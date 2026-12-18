import json
from pathlib import Path

toolbar = Path(__file__).resolve().parents[1] / "LocalAIStarterPack/Assets/ChatTools.js"
fixture = """
<style>
  body{margin:0} .test_frame{display:flex;height:100vh}
  .test_sidebarCol{flex:none;width:200px} [data-sidebar-collapsed] .test_sidebarCol{width:48px}
  .test_centerCol{flex:1;min-width:0;box-sizing:border-box;padding-right:var(--lime-hive-space,0px)}
</style>
<div id="root"><div class="test_frame" data-sidebar-collapsed="true">
<div class="test_sidebarCol"><button data-sidebar-toggle>☰</button><button aria-label="Add workspace" onclick="window.folderOpened=true">Add</button></div>
<main class="test_centerCol">
<section data-conversation-session="one" data-conversation-content>
  <div data-message-bubble>Review my code</div>
  <div data-chat-flow-kind="assistant-step" data-chat-turn="1">
    <p>Visible answer</p><pre><code>print(123)</code></pre>
    <div data-variant="think" data-state="running"><div class="thinkBody">private</div></div>
    <div id="tools"></div>
  </div>
  <div data-composer-card><textarea></textarea>
    <button id="access" aria-label="Access mode, current: Workspace Write">Workspace Write</button>
    <button aria-label="Stop generating" hidden>Stop</button>
    <button aria-label="Send message">Send</button>
  </div>
</section></main></div></div>
<script>
const frame=document.querySelector('.test_frame');
document.querySelector('[data-sidebar-toggle]').onclick=()=>{
  if(frame.hasAttribute('data-sidebar-collapsed')) frame.removeAttribute('data-sidebar-collapsed');
  else frame.setAttribute('data-sidebar-collapsed','true');
};
window.chrome ??= {};
const bridge=chrome.webview=new EventTarget();
window.events=[]; window.sent=[]; window.visible=[]; window.stops=0;
window.receive=data=>bridge.dispatchEvent(new MessageEvent('message',{data}));
bridge.postMessage=m=>{
  events.push(m);
  if(m.type==='lime-context'){
    window.staged=m.cancel?null:m;
    if(!m.cancel)setTimeout(()=>receive({type:'lime-context-ready',ticket:m.ticket,ok:!window.failStage}),10);
  }
  if(m.type==='lime-studio-ready') setTimeout(()=>receive({type:'lime-library',library:{},local:true}),0);
};
const stopBtn=document.querySelector('button[aria-label="Stop generating"]');
const sendBtn=document.querySelector('button[aria-label="Send message"]');
stopBtn.onclick=()=>{window.stops++;stopBtn.hidden=true;};
sendBtn.onclick=()=>{const value=document.querySelector('textarea').value;
  visible.push(value);
  sent.push((window.staged?.context||'')+' '+value);
  window.staged=null;document.querySelector('textarea').value='';};
window.run=text=>{document.querySelector('.thinkBody').textContent=text;stopBtn.hidden=false;};
</script>
"""

modules=["ChatLab","ChatGuides","PromptEnhancer","SwarmMemory","GpuQueue","Citrus","ChatContext"]
source=toolbar.read_text().replace("/* LIME_MODULES */","\n".join((toolbar.parent/(m+".js")).read_text() for m in modules))
guides={file.stem.removeprefix("lime-"):file.read_text() for file in (toolbar.parent/"Knowledge").glob("lime-*.md")}
source=source.replace("/* LIME_GUIDES */ {}",json.dumps(guides))


def verified(*results):
    return "\n".join(f"CHECK {i}: {result}" for i,result in enumerate(results))+"\nLIME APPROVED"
