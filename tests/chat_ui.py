"""Exercise the embedded LIME toolbar with a local DSH DOM fixture and no network."""
from pathlib import Path
import shutil
from playwright.sync_api import sync_playwright, expect

toolbar = Path(__file__).resolve().parents[1] / "LocalAIStarterPack/Assets/ChatTools.js"
fixture = """
<style>
  body{margin:0} .test_frame{display:flex;height:100vh}
  .test_sidebarCol{flex:none;width:200px} [data-sidebar-collapsed] .test_sidebarCol{width:48px}
  .test_centerCol{flex:1;min-width:0;box-sizing:border-box;padding-right:var(--lime-hive-space,0px)}
</style>
<div id="root"><div class="test_frame" data-sidebar-collapsed="true">
<div class="test_sidebarCol"><button data-sidebar-toggle>☰</button></div>
<main class="test_centerCol">
<section data-conversation-session="one" data-conversation-content>
  <div data-message-bubble>Review my code</div>
  <div data-chat-flow-kind="assistant-step" data-chat-turn="1">
    <p>Visible answer</p><pre><code>print(123)</code></pre>
    <div data-variant="think" data-state="running"><div class="thinkBody">private</div></div>
    <div id="tools"></div>
  </div>
  <div data-composer-card><textarea></textarea>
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
window.events=[]; window.sent=[]; window.stops=0;
window.receive=data=>bridge.dispatchEvent(new MessageEvent('message',{data}));
bridge.postMessage=m=>{
  events.push(m);
  if(m.type==='lime-studio-ready') setTimeout(()=>receive({type:'lime-library',library:{},local:true}),0);
};
const [stopBtn,sendBtn]=document.querySelectorAll('[data-composer-card] button');
stopBtn.onclick=()=>{window.stops++;stopBtn.hidden=true;};
sendBtn.onclick=()=>{sent.push(document.querySelector('textarea').value);document.querySelector('textarea').value='';};
window.run=text=>{document.querySelector('.thinkBody').textContent=text;stopBtn.hidden=false;};
</script>
"""

with sync_playwright() as p:
    exe = shutil.which("google-chrome") or shutil.which("chromium")
    browser = p.chromium.launch(executable_path=exe)
    page = browser.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.route("**/*", lambda r: r.fulfill(body=fixture, content_type="text/html"))
    page.goto("http://127.0.0.1/")
    page.add_script_tag(path=str(toolbar))
    page.set_default_timeout(4000)
    el = page.locator
    sidebar = el("[data-sidebar-toggle]")
    frame = el(".test_frame")
    sidebar.hover()
    page.wait_for_timeout(700)
    expect(frame).to_have_attribute("data-sidebar-collapsed","true")
    sidebar.click()
    page.wait_for_timeout(500)
    page.mouse.move(700,380)
    page.wait_for_timeout(1100)
    sidebar.hover()
    page.wait_for_timeout(1200)
    assert frame.get_attribute("data-sidebar-collapsed") is None, "returning cancels collapse"
    page.mouse.move(700,380)
    page.wait_for_timeout(1500)
    assert frame.get_attribute("data-sidebar-collapsed") is None
    page.mouse.move(750,390)
    expect(frame).to_have_attribute("data-sidebar-collapsed","true",timeout=1200)
    el("#projectsBtn").click()
    expect(el("#project")).to_have_value("0")
    el("#instructions").fill("Review before editing")
    el("#pin").click()
    pin = page.evaluate("events.filter(m=>m.type==='lime-library-save').at(-1).library.projects[0].pins[0]")
    assert "Visible answer" in pin["text"] and "private" not in pin["text"]
    el("#context").click()
    draft = el("[data-composer-card] textarea")
    assert "Review before editing" in draft.input_value()
    draft.fill("")
    page.evaluate("receive({type:'lime-open',tool:'i2v'})")
    expect(el("#media")).to_have_value("i2v")
    page.evaluate("receive({type:'lime-open',tool:'comfy'})")
    expect(el("#media")).to_have_value("i2v")
    page.evaluate("receive({type:'lime-open',tool:'cutout'})")
    expect(el("#mediaPrompt")).to_be_hidden()
    expect(el("#setup")).to_be_hidden()
    el("#close").click()
    # Simulate DSH's native user/assistant rows and the desktop route callback.
    page.evaluate("""()=>{
      window.routes=[];window.activeModel='A';
      window.catalog=[{id:'A',label:'Loaded A'},{id:'B',label:'Alternate B'}];
      const post=bridge.postMessage;
      bridge.postMessage=m=>{
        post(m);
        if(m.type==='lime-project-models') receive({type:m.type,models:catalog});
        if(m.type!=='lime-swarm-route')return;
        if(!stopBtn.hidden) throw new Error('Switched models mid-turn');
        routes.push(m);
        activeModel=m.model||'A';
        setTimeout(()=>receive({...m,type:'lime-swarm-ready',ok:true,original:'A',current:activeModel,models:catalog}),30);
      };
      let turn=1;
      window.task=text=>{
        const user=document.createElement('div');
        user.dataset.messageBubble='';
        user.dataset.chatTurn=++turn;
        user.textContent=text;
        document.querySelector('section').append(user);
        stopBtn.hidden=false;
      };
      sendBtn.addEventListener('click',()=>{
        if(sent.at(-1).startsWith('Start LIME Swarm') || sent.at(-1).startsWith('Swarm ·')) task(sent.at(-1));
      });
      window.reply=text=>{
        const answer=document.createElement('div');
        answer.dataset.chatFlowKind='assistant-step';
        answer.dataset.chatTurn=turn;
        answer.dataset.chatGroupPart='response';
        const p=document.createElement('p');
        p.textContent=text;
        answer.append(p);
        document.querySelector('section').append(answer);
        stopBtn.hidden=true;
      };
    }""")
    el("#swarm").click()
    page.wait_for_function("sent.length===1")
    assert "Start LIME Swarm" in page.evaluate("sent[0]")
    expect(el("#hive")).to_be_visible()
    expect(el("#swarmGraph .worker")).to_have_count(2)
    expect(el(".worker.active")).to_have_count(1)
    expect(el(".worker.active")).to_contain_text("Coordinator")
    draft.click()
    expect(el("#hive")).to_be_visible()
    el("#swarm").click()
    assert page.evaluate("sent.length===1"), "opening a busy swarm must not send a second request"
    el("#pickModels").check()
    page.evaluate("reply('What would you like to change?')")
    expect(el("#activity")).to_have_text("Waiting for your reply")
    page.evaluate("task('Improve the editor buttons.')")
    page.wait_for_timeout(550)
    page.evaluate("reply('LIME TEAM: UI Editor | Button Programmer')")
    expect(el("#activity")).to_have_text("Your team is ready")
    expect(el("#swarmGraph .worker")).to_have_count(4)
    assert page.evaluate("sent.length===1"), "model assignment pause"
    el('select[aria-label="UI Editor model"]').select_option("B")
    el("#pickModels").uncheck()
    el("#resumeSwarm").click()
    expect(el("#activity")).to_have_text("UI Editor is working")
    expect(el(".transfer.active")).to_have_attribute("data-handoff","0-2")
    assert page.evaluate("activeModel==='B'")
    def handoff(report,name):
        old = page.evaluate("sent.length")
        page.evaluate("reply",report)
        page.wait_for_function("n=>sent.length===n+1",arg=old)
        expect(el("#activity")).to_have_text(name+" is working")
        expect(el(".worker.active")).to_have_count(1)
        assert page.evaluate("activeModel==='A'")
    handoff("LIME REPORT","Coordinator")
    expect(el(".transfer.active")).to_have_attribute("data-handoff","2-0")
    handoff("LIME RECEIVED","Button Programmer")
    handoff("LIME REPORT","Coordinator")
    handoff("LIME RECEIVED","Reviewer")
    handoff("LIME REVISE","Coordinator")
    handoff("LIME ASSIGN: Accessibility","Accessibility")
    handoff("LIME REPORT","Coordinator")
    handoff("LIME RECEIVED","Reviewer")
    handoff("LIME APPROVED","Coordinator")
    assert "final answer" in page.evaluate("sent.at(-1)")
    page.evaluate("reply('Verified changes and reviewed the results.')")
    expect(el("#activity")).to_have_text("Review passed")
    expect(el(".worker.active")).to_have_count(0)
    expect(el("#handoffs li")).to_have_count(12)
    assert page.evaluate("routes.map(r=>r.model).filter(Boolean)") == ["B"]
    assert el("#swarmGraph .worker").evaluate_all("nodes=>new Set(nodes.map(n=>n.style.getPropertyValue('--bee'))).size") == 5
    page.set_viewport_size({"width":600,"height":650})
    expect(el("#hive")).to_have_class("floating")
    draft.click(position={"x":5,"y":5})
    expect(el("#hiveRibbon")).to_be_visible()
    el("#hiveRibbon").click()
    el("#closeHive").click()
    expect(el("#hive")).to_be_hidden()
    page.set_viewport_size({"width":1280,"height":800})
    el("#swarmMenu").click()
    el("#swarmMode").select_option("plan")
    expect(el("#swarmGraph .worker")).to_have_count(2)
    page.wait_for_timeout(450)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Read-only" in page.evaluate("sent.at(-1)")
    page.evaluate("reply('LIME TEAM: UI <script> | Reviewer')")
    expect(el("#activity")).to_have_text("Swarm ended")
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    draft.fill('Private draft')
    page.evaluate("reply('LIME TEAM: UI Editor')")
    expect(el("#activity")).to_have_text("Swarm ended")
    expect(draft).to_have_value("Private draft")
    draft.fill("")
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    page.evaluate("""()=>{
      reply("Planning was interrupted");
      const fake=document.querySelector('[data-chat-group-part="response"]:last-child').cloneNode(true);
      fake.dataset.chatGroupPart='reasoning';
      fake.textContent='LIME TEAM: Extra';
      document.querySelector('section').append(fake);
    }""")
    expect(el("#activity")).to_have_text("Swarm ended")
    expect(el("#swarmGraph .worker")).to_have_count(2)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    el("#cancelSwarm").click()
    expect(el("#activity")).to_have_text("Swarm ended")
    assert page.evaluate("stops===1 && stopBtn.hidden")
    page.evaluate("stops=0")
    page.wait_for_timeout(400)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    page.evaluate("document.querySelector('section').dataset.conversationSession='other';reply('LIME TEAM: Extra')")
    expect(el("#swarmHint")).to_contain_text("Chat changed")
    page.evaluate("document.querySelector('section').dataset.conversationSession='one'")
    page.wait_for_timeout(400)
    el("#closeHive").click()
    # Return to the initial fixture so the reasoning row belongs to the current turn.
    page.evaluate("""()=>{
      document.querySelectorAll('[data-chat-turn]:not([data-chat-turn="1"])').forEach(row=>row.remove());
      sent.splice(1);
    }""")
    page.evaluate("receive({type:'lime-open',tool:'guided'})")
    page.wait_for_function("sent.length===2")
    assert "Start LIME ComfyUI" in page.evaluate("sent[1]")
    phrase = "I should check the result again before deciding on the best way forward. "
    page.evaluate("run", phrase * 2 + "Now the result has changed.")
    page.wait_for_timeout(1200)
    assert page.evaluate("stops===0")
    page.evaluate("run", phrase * 3)
    page.wait_for_function("sent.length===3")
    assert "short final answer" in page.evaluate("sent[2]")
    page.evaluate("run", phrase * 4)
    page.wait_for_function("stops===2")
    page.wait_for_timeout(650)
    assert page.evaluate("sent.length===3"), "retry limit"
    page.evaluate("document.querySelector('section').dataset.conversationSession='two'")
    draft.fill("preserve this")
    page.evaluate("run", phrase * 4)
    page.wait_for_function("stops===3")
    page.wait_for_timeout(600)
    expect(draft).to_have_value("preserve this")
    draft.fill("")
    page.evaluate("run", phrase * 3)
    page.wait_for_function("stops===4")
    page.evaluate("document.querySelector('section').dataset.conversationSession='three'")
    page.wait_for_timeout(600)
    assert page.evaluate("sent.length===3"), "session switched"
    page.evaluate("""document.getElementById('tools').innerHTML='<div data-tool="fetch" data-state="error">error</div>'.repeat(3); run('ok')""")
    page.wait_for_function("stops===5")
    page.wait_for_timeout(600)
    assert page.evaluate("sent.length===3"), "tool errors must stop without retry"
    page.evaluate("document.getElementById('tools').replaceChildren();receive({type:'lime-route',local:false})")
    page.evaluate("run", phrase * 4)
    page.wait_for_function("stops===6")
    page.wait_for_timeout(600)
    assert page.evaluate("sent.length===3"), "no automatic retry for manual providers"
    assert not errors, errors
    browser.close()
    print("Projects, Create, Swarm, repetition, retry limits, draft, session and provider checks passed.")
