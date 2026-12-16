"""Exercise real preview frames, checkpoints and queues with a simulated local host."""
import shutil
from chat_fixture import fixture, source
from playwright.sync_api import sync_playwright, expect

with sync_playwright() as p:
    browser=p.chromium.launch(executable_path=shutil.which("google-chrome") or shutil.which("chromium"))
    page=browser.new_page()
    errors=[]
    page.on("pageerror",lambda e: errors.append(str(e)))
    page.route("**/*",lambda r:r.fulfill(body=fixture,content_type="text/html"))
    el=page.locator
    def boot():
        page.goto("http://127.0.0.1/")
        page.add_script_tag(content=source)
        page.evaluate("""()=>{
          const old=bridge.postMessage;
          window.broken=true;
          window.answer=text=>{
            const row=document.createElement('div');
            row.dataset.chatFlowKind='assistant-step';row.textContent=text;
            document.querySelector('section').append(row);
            stopBtn.hidden=true;
          };
          sendBtn.addEventListener('click',()=>{
            const u=document.createElement('div');
            u.dataset.messageBubble='';
            u.textContent=sent.at(-1);
            document.querySelector('section').append(u);
            stopBtn.hidden=false;
          });
          bridge.postMessage=m=>{
            old(m);
            let reply;
            if(m.type==='lime-lab'){
              reply={type:'lime-lab-result',host:'test.lime.invalid',ticket:m.ticket,folder:'demo',entries:['index.html'],changes:[]};
              if(m.op==='html')reply.data=broken?'<button>Fly</button><script>console.error("Broken engine")</script>':
                '<button id="test">Go</button><script>const button=document.querySelector("#test");button.onclick=()=>button.textContent="Done";window.limeTest=()=>{button.click();return button.textContent==="Done"}</script>';
              if(m.op==='after')window.edits=[{file:'index.html',kind:'Edited',id:'1',bee:'Pilot'}];
              if(m.op==='approve')window.edits=[];
              reply.changes=window.edits||[];
              if(m.op==='compare')reply.data={before:'old\\nkeep\\na',after:'new\\nkeep\\nb'};
            }
            if(m.type==='lime-swarm-route')reply={...m,type:'lime-swarm-ready',ok:true,models:[],current:'A',original:'A'};
            if(m.type==='lime-enhance')reply={type:'lime-enhanced',ticket:m.ticket,answer:m.ask?'["What controls should the simulator use?"]':'Build a browser simulator with keyboard controls.'};
            if(reply)setTimeout(()=>receive(reply),20);
          };
        }""")
        page.wait_for_timeout(400)
    boot()
    draft=el("textarea").first
    draft.fill("Make a simulator")
    el("#enhance").click()
    el("#interviewStart").click()
    el("#interview textarea").fill("Keyboard")
    el("#composeBrief").click()
    el("#useBrief").click()
    expect(draft).to_have_value("Build a browser simulator with keyboard controls.")
    assert page.evaluate("!sent.length")
    draft.fill("")
    page.evaluate("receive({type:'lime-gpu-media',busy:true})")
    el("#swarm").click()
    expect(el("#gpuJobs")).to_contain_text("Swarm")
    assert page.evaluate("!sent.length")
    el("#gpuJobs button").click()
    draft.fill("Queued message")
    el('[aria-label="Send message"]').click()
    assert page.evaluate("!sent.length")
    page.evaluate("receive({type:'lime-gpu-media',busy:false})")
    page.wait_for_function("sent.length===1")
    page.evaluate("answer('Okay')")
    el("#more").click()
    el("#openLab").click()
    el("#linkProject").click()
    expect(el("#labOutput")).to_contain_text("Broken engine")
    el("#device").select_option("390,844")
    expect(el("#stage iframe")).to_have_attribute("width","390")
    page.evaluate("broken=false;receive({type:'lime-project-changed',host:'test.lime.invalid'})")
    page.frame_locator("#stage iframe").locator("#test").wait_for()
    el("#checksTab").click()
    el("#checkNow").click()
    expect(el("#qaOutput")).to_contain_text("390px · Startup and layout passed · limeTest completed")
    el("#previewTab").click()
    el("#issue").fill("Fix the flight controls")
    el("#issueSwarm").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Fix the flight controls" in page.evaluate("sent.at(-1)")
    def turn(reply,name):
        old=page.evaluate("sent.length")
        page.evaluate("answer",reply)
        page.wait_for_function("n=>sent.length>n",arg=old,timeout=10000)
        expect(el("#activity")).to_have_text(name+" is working")
    turn("LIME TASK: Pilot | Test flight | Browser | Check controls","Pilot")
    turn("Flight working.\nLIME REPORT","Coordinator")
    expect(el("#reviewFiles")).to_contain_text("1")
    page.wait_for_timeout(400)
    draft.fill("Follow up after review")
    draft.press("Enter")
    expect(el("#gpuJobs")).to_contain_text("Chat")
    expect(draft).to_have_value("")
    page.evaluate("broken=true")
    turn("LIME REVIEW: Check flight | Simulator | Test controls","Reviewer")
    assert "Broken engine" in page.evaluate("sent.at(-1)")
    turn("Looks good.\nLIME APPROVED","Coordinator")
    assert "Broken engine" in page.evaluate("sent.at(-1)") and "final answer" not in page.evaluate("sent.at(-1)")
    turn("LIME TASK: Pilot | Repair the engine | Startup error | Check again","Pilot")
    page.evaluate("broken=false")
    turn("Repaired.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Check flight | Simulator | Test controls","Reviewer")
    assert "limeTest completed" in page.evaluate("sent.at(-1)")
    saved=page.evaluate("events.filter(e=>e.type==='lime-library-save').at(-1).library")
    el("#cancelSwarm").click()
    expect(draft).to_have_value("Follow up after review")
    el("#reviewFiles").click()
    el("#fileList button").click()
    expect(el("#beforeFile mark")).to_have_text(["old","a"])
    expect(el("#afterFile mark")).to_have_text(["new","b"])
    el("#keepFile").click()
    expect(el("#fileList button")).to_have_count(0)
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saved)
    el("#more").click()
    el("#openLab").click()
    el("#linkProject").click()
    expect(el("#labBody")).to_be_visible()
    el("#labClose").click()
    el("#swarmMenu").click()
    el("#savedSwarm summary").click()
    el("#continueRun").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Resume" in page.evaluate("sent.at(-1)") and "Repaired" in page.evaluate("sent.at(-1)")
    expect(el("#swarmGraph .worker")).to_have_count(3)
    assert not errors,errors
    browser.close()
    print("Enhance, GPU scheduling, previews, file review, automatic correction and restart passed")
