"""Exercise the embedded LIME toolbar with a local DSH DOM fixture and no network."""
from pathlib import Path
import shutil
from playwright.sync_api import sync_playwright, expect

toolbar = Path(__file__).resolve().parents[1] / "LocalAIStarterPack/Assets/ChatTools.js"
fixture = """
<div id="root"><main class="test_centerCol">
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
</section></main></div>
<script>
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
    el("#swarm").click()
    page.wait_for_function("sent.length===1")
    assert "Start LIME Swarm" in page.evaluate("sent[0]")
    page.wait_for_timeout(450)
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
