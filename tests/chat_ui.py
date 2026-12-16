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
    expect(el('nav[aria-label="LIME tools"] #projectsBtn, nav[aria-label="LIME tools"] #folder')).to_have_count(0)
    expect(el("#projectsBtn")).to_be_hidden()
    el("#more").click()
    el("#folder").click()
    page.wait_for_function("window.folderOpened===true")
    expect(el("#drawer")).to_be_hidden()
    el("#more").click()
    el("#projectsBtn").click()
    expect(el("#project")).to_have_value("0")
    el("#backTools").click()
    expect(el("#projectsBtn")).to_be_focused()
    el("#projectsBtn").click()
    expect(el("#project")).to_be_focused()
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
    expect(el("#swarmGraph .worker")).to_have_count(1)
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
    first="LIME TASK: UI Editor | Space the toolbar buttons | Editor toolbar | Check narrow widths"
    page.evaluate("reply","Goal is a usable toolbar.\n"+first)
    expect(el("#activity")).to_have_text("UI Editor is ready")
    expect(el("#swarmGraph .worker")).to_have_count(2)
    expect(el("#briefTask")).to_have_text("Space the toolbar buttons")
    expect(el("#beeList select")).to_have_count(2)
    assert page.evaluate("sent.length===1"), "model assignment pause"
    el('select[aria-label="UI Editor model"]').select_option("B")
    el("#pickModels").uncheck()
    el("#resumeSwarm").click()
    expect(el("#activity")).to_have_text("UI Editor is working")
    expect(el(".transfer.active")).to_have_attribute("data-handoff","0-1")
    assert page.evaluate("activeModel==='B'")
    def prompt():
        return page.evaluate("sent.at(-1)")
    assert all(v in prompt() for v in ["Improve the editor buttons.","Goal is a usable toolbar.","Space the toolbar buttons","Editor toolbar","Check narrow widths"])
    def handoff(report,name,model="A"):
        old = page.evaluate("sent.length")
        page.evaluate("reply",report)
        page.wait_for_function("n=>sent.length===n+1",arg=old)
        expect(el("#activity")).to_have_text(name+" is working")
        expect(el(".worker.active")).to_have_count(1)
        assert page.evaluate("activeModel") == model
    handoff("Added a 12px gap. Save has no handler.\nLIME REPORT","Coordinator")
    expect(el(".transfer.active")).to_have_attribute("data-handoff","1-0")
    assert "Save has no handler" in prompt()
    # Older replies should use the same role in the graph, prompts and model selector.
    assert "Core Programmer" not in prompt()
    handoff("LIME TASK: Button Programmer | Wire Save | Toolbar changed, handler missing | Test one save","Core Programmer")
    expect(el(".worker.active")).to_contain_text("Core")
    expect(el('select[aria-label="Core Programmer model"]')).to_have_count(1)
    assert prompt().startswith("Swarm · Core Programmer") and "Wire Save" in prompt()
    expect(el("#swarmGraph .worker")).to_have_count(3)
    handoff("Save works.\nLIME REPORT","Coordinator")
    # The Coordinator can expand beyond the old five-role cap.
    for role in ["Accessibility","Layout","Test Writer","Localization","Docs"]:
        handoff(f"LIME TASK: {role} | Verify {role} | Save works | Record evidence",role)
        handoff(f"Checked {role}.\nLIME REPORT","Coordinator")
    expect(el("#beeCount")).to_have_text("Bees 7–7 of 7")
    expect(el("#beeList select")).to_have_count(8)
    el("#prevBees").click()
    expect(el("#swarmGraph .worker")).to_have_count(7)
    el("#nextBees").click()
    expect(el("#swarmGraph .worker")).to_have_count(2)
    review="LIME REVIEW: Verify the toolbar | Save connected and spaced | All controls work together"
    handoff(review,"Reviewer")
    assert "Save works" in prompt()
    handoff("Save overlaps Cancel at 320px.\nLIME REVISE","Coordinator")
    assert "Save overlaps Cancel" in prompt()
    page.evaluate("reply","LIME TASK: ui editor | Wrap the toolbar | Save overlaps Cancel | Check 320px")
    expect(el("#activity")).to_have_text("Continue with UI Editor?")
    expect(el("#beeCount")).to_have_text("Bees 1–6 of 8")
    el("#resumeSwarm").click()
    expect(el("#activity")).to_have_text("UI Editor is working")
    assert page.evaluate("activeModel==='B'")
    assert all(v in prompt() for v in ["Wrap the toolbar","Added a 12px gap","Check 320px"])
    expect(el("#beeList select")).to_have_count(9)
    expect(el(".transfer.active")).to_have_attribute("data-handoff","0-1")
    handoff("Wrapped buttons and tested at 320px.\nLIME REPORT","Coordinator")
    handoff(review,"Reviewer")
    assert "Wrapped buttons" in prompt()
    handoff("Verified at 320px and 1280px.\nLIME APPROVED","Coordinator")
    assert "final answer" in prompt() and "Verified at 320px" in prompt()
    page.evaluate("reply('Verified changes and reviewed the results.')")
    expect(el("#activity")).to_have_text("Review passed")
    expect(el(".worker.active")).to_have_count(0)
    expect(el("#handoffs li")).to_have_count(22)
    expect(el("#handoffs")).to_contain_text("Wrapped buttons")
    assert page.evaluate("routes.map(r=>r.model).filter(Boolean)") == ["B","B"]
    assert el("#beeList span").evaluate_all("nodes=>new Set(nodes.map(n=>n.style.getPropertyValue('--bee'))).size") == 9
    page.set_viewport_size({"width":600,"height":650})
    expect(el("#hive")).to_have_class("floating")
    draft.click(position={"x":5,"y":5})
    expect(el("#hiveRibbon")).to_be_visible()
    el("#hiveRibbon").click()
    el("#closeHive").click()
    expect(el("#hive")).to_be_hidden()
    page.set_viewport_size({"width":1280,"height":800})
    el("#swarmMenu").click()
    # A different objective starts fresh. Only replies can introduce specialists.
    draft.fill("Build a 3D flight simulator in HTML")
    page.once("dialog", lambda dialog: dialog.accept())
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    expect(el("#swarmGraph .worker")).to_have_count(1)
    expect(el("#beeList select")).to_have_count(1)
    assert "Build a 3D flight simulator in HTML" in prompt()
    assert not any(title in prompt() for title in ["UI Editor","Core Programmer","Flight Physics","WebGL Renderer"])
    handoff("LIME TASK: Flight Physics | Model lift | Browser sim | Level flight is stable","Flight Physics")
    expect(el("#beeList select")).to_have_count(2)
    assert "Build a 3D flight simulator in HTML" in prompt()
    handoff("Flight state exposes altitude in meters.\nLIME REPORT","Coordinator")
    assert "altitude in meters" in prompt() and "Flight Physics" in prompt()
    handoff("LIME TASK: WebGL Renderer | Draw terrain | Use altitude in meters | Horizon tracks roll","WebGL Renderer")
    expect(el("#beeList select")).to_have_count(3)
    assert "Use altitude in meters" in prompt()
    handoff("Terrain follows altitude and roll.\nLIME REPORT","Coordinator")
    handoff("LIME REVIEW: Verify the sim | Flight state drives the view | Test level flight","Reviewer")
    handoff("Level flight verified.\nLIME APPROVED","Coordinator")
    page.evaluate("reply('Flight controls and terrain checked.')")
    expect(el("#activity")).to_have_text("Review passed")
    el("#swarmMode").select_option("plan")
    expect(el("#swarmGraph .worker")).to_have_count(1)
    page.wait_for_timeout(450)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Read-only" in page.evaluate("sent.at(-1)")
    page.evaluate("reply('LIME TASK: UI <script> | Test | Details | Verify')")
    expect(el("#activity")).to_have_text("Swarm ended")
    # A specialist cannot schedule more work. Replaying a brief cannot spin.
    for invalid in ["LIME REPORT","LIME TASK: Other | Do more | Files | Check"]:
        el("#swarmKick").click()
        expect(el("#activity")).to_have_text("Coordinator is working")
        handoff(first,"UI Editor")
        page.evaluate("reply",invalid)
        expect(el("#activity")).to_have_text("Swarm ended")
        expect(el("#swarmGraph .worker")).to_have_count(2)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    handoff(first,"UI Editor")
    handoff("Checked the layout.\nLIME REPORT","Coordinator")
    page.evaluate("reply",first)
    expect(el("#swarmHint")).to_contain_text("Repeated assignment stopped")
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    draft.fill('Private draft')
    page.evaluate("reply('LIME TASK: UI Editor | Task | Context | Verify')")
    expect(el("#activity")).to_have_text("Swarm ended")
    expect(draft).to_have_value("Private draft")
    draft.fill("")
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    page.evaluate("""()=>{
      reply("Planning was interrupted");
      const fake=document.querySelector('[data-chat-group-part="response"]:last-child').cloneNode(true);
      fake.dataset.chatGroupPart='reasoning';
      fake.textContent='LIME TASK: Extra | Task | Context | Verify';
      document.querySelector('section').append(fake);
    }""")
    expect(el("#activity")).to_have_text("Swarm ended")
    expect(el("#swarmGraph .worker")).to_have_count(1)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    el("#cancelSwarm").click()
    expect(el("#activity")).to_have_text("Swarm ended")
    assert page.evaluate("stops===1 && stopBtn.hidden")
    page.evaluate("stops=0")
    page.wait_for_timeout(400)
    el("#swarmKick").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    page.evaluate("document.querySelector('section').dataset.conversationSession='other';reply('LIME TASK: Extra | Task | Context | Verify')")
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
