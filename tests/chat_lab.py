"""Exercise real preview frames, checkpoints and queues with a simulated local host."""
import shutil
from chat_fixture import fixture, source, verified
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
            u.textContent=visible.at(-1);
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
              if(m.op==='html' && window.site)reply.data=window.site;
              if(m.op==='after')window.edits=[{file:'index.html',kind:'Edited',id:'1',bee:'Pilot'}];
              if(m.op==='approve')window.edits=[];
              if(m.op==='approve-reviewed'){
                window.edits=window.edits.map(item=>({...item,approved:true}));
                reply.data=window.edits.length;
              }
              reply.changes=window.edits||[];
              if(m.op==='compare')reply.data={before:'old\\nkeep\\na',after:'new\\nkeep\\nb'};
            }
            if(m.type==='lime-swarm-route')reply={...m,type:'lime-swarm-ready',ok:true,models:[],current:'A',original:'A'};
            if(reply)setTimeout(()=>receive(reply),20);
          };
        }""")
        page.wait_for_timeout(400)
    boot()
    draft=el("textarea").first
    draft.fill("Make a simulator")
    el("#enhance").click()
    page.evaluate("receive({type:'lime-gpu-media',busy:true})")
    expect(el("#drawer")).to_be_hidden()
    draft.press("Enter")
    expect(el("#gpuJobs")).to_contain_text("Chat")
    el("#gpuJobs button").click()
    expect(draft).to_have_value("Make a simulator")
    assert page.evaluate("!sent.length")
    draft.fill("")
    def send_swarm():
        if el("#swarm").get_attribute("aria-pressed")!="true":
            el("#swarm").click()
        if not draft.input_value():
            draft.fill("Check the project")
        draft.press("Enter")
    el("#swarm").click()
    send_swarm()
    expect(el("#gpuJobs")).to_contain_text("Swarm")
    assert page.evaluate("!sent.length")
    el("#gpuJobs button").click()
    el("#remove-swarm").click()
    draft.fill("Queued message")
    el('[aria-label="Send message"]').click()
    assert page.evaluate("!sent.length")
    page.evaluate("receive({type:'lime-gpu-media',busy:false})")
    page.wait_for_function("sent.length===1")
    assert page.evaluate("events.filter(e=>e.type==='lime-context').at(-1).enhance===true")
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
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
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
    el("#swarm").click()
    el("#savedSwarm summary").click()
    el("#continueRun").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Resume" in page.evaluate("sent.at(-1)") and "Repaired" in page.evaluate("sent.at(-1)")
    expect(el("#swarmGraph .worker")).to_have_count(3)
    # A fresh run uses the current selector. No approval before the Reviewer
    # passes, and approval preserves the comparison and undo action.
    page.evaluate("broken=false")
    turn("LIME TASK: Pilot | Polish the flight deck | Layout | Check width","Pilot")
    turn("Adjusted.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Verify | Layout | Width","Reviewer")
    turn(verified("Flight deck fits phone screen", "Controls move on click", "Engine starts without errors", "Width checked at 390px"),"Coordinator")
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    page.evaluate("answer('All checks passed.')")
    expect(el("#activity")).to_have_text("Review passed")
    el("#reviewFiles").click()
    expect(el("#autoApprove")).to_be_checked()
    expect(el("#fileList")).to_contain_text("Auto-approved")
    el("#fileList button").click()
    expect(el("#undoFile")).to_be_visible()
    expect(el("#keepFile")).to_have_text("Dismiss comparison")
    el("#autoApprove").uncheck()
    prefs=page.evaluate("events.filter(e=>e.type==='lime-library-save').at(-1).library")
    assert prefs["projects"][0]["autoApprove"] is False
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",prefs)
    page.evaluate("broken=false")
    el("#more").click()
    el("#openLab").click()
    el("#linkProject").click()
    el("#changesTab").click()
    expect(el("#autoApprove")).not_to_be_checked()
    def access(label):
        page.evaluate("label=>document.querySelector('#access').setAttribute('aria-label',label)",label)
    access("Access mode, current: Full access")
    expect(el("#fileAccess")).to_contain_text("Full access")
    el("#labClose").click()
    el("#swarm").click()
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    expect(el("#swarmAccess")).to_contain_text("Manual file review")
    turn("LIME TASK: Pilot | Check gauges | Cockpit | Dimensions","Pilot")
    turn("Gauges ready.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Gauge layout | Cockpit | Width","Reviewer")
    turn(verified("Cockpit renders on phone", "Gauge labels stay in frame"),"Coordinator")
    page.evaluate("answer('Finished.')")
    expect(el("#activity")).to_have_text("Review passed")
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    access("Access mode, current: Read Only")
    expect(el("#swarmMode")).to_have_value("plan")
    expect(el("#swarmMode")).to_be_disabled()
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Read-only planning" in page.evaluate("sent.at(-1)")
    el("#cancelSwarm").click()
    access("访问模式，当前：完全权限")
    expect(el("#swarmMode")).to_have_value("full")
    expect(el("#swarmAccess")).to_contain_text("Full access")
    access("Access mode, current: Custom")
    expect(el("#swarmAccess")).to_contain_text("Manual review")
    # On a resumed run with eight assignments, Full access skips the
    # checkpoint. A live downgrade must immediately stop the new specialist.
    boot()
    record=saved["projects"][0]["swarmSaves"][0]
    record["jobs"]=(record["jobs"]*8)[:8]
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saved)
    access("Access mode, current: Full access")
    el("#more").click()
    el("#openLab").click()
    el("#linkProject").click()
    expect(el("#labBody")).to_be_visible()
    el("#labClose").click()
    el("#swarm").click()
    el("#savedSwarm summary").click()
    el("#continueRun").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    turn("LIME TASK: Pilot | Assignment nine | Cockpit | Landing lights","Pilot")
    access("Access mode, current: Read Only")
    expect(el("#activity")).to_have_text("Swarm ended")
    expect(el("#swarmHint")).to_contain_text("Read Only")
    assert page.evaluate("stopBtn.hidden && !events.some(e=>e.op==='approve-reviewed')")
    # Two independent conversations share the project. A running browser tool
    # and a remounted editor must not end the current assignment.
    boot()
    page.evaluate("""()=>{
      access.hidden=true;
      document.querySelector('[data-composer-card]').insertAdjacentHTML('beforeend',
        '<button class="dsh-claude-perm-btn"><span class="dsh-claude-perm-label">Accept edits</span></button>');
    }""")
    el("#swarm").click()
    draft.fill("Verify runway")
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    expect(el("#swarmAccess")).to_contain_text("Workspace Write")
    turn("LIME TASK: Pilot | Verify runway | Airfield | Map","Pilot")
    page.evaluate("""()=>{
      const s=document.querySelector('section');
      const u=[...s.querySelectorAll('[data-message-bubble]')].at(-1);
      u.dataset.chatTurn='3';
      const t=document.createElement('div');
      t.id='play';t.dataset.tool='playwright';t.dataset.state='running';t.dataset.chatTurn='3';
      s.append(t);
      answer('Tested runway.\\nLIME REPORT');
      s.lastChild.dataset.chatTurn='3';
    }""")
    expect(el("#swarmHint")).to_contain_text("Playtesting")
    page.wait_for_timeout(1200)
    assert page.evaluate("sent.length===2")
    page.evaluate("""()=>{
      document.querySelectorAll('[data-message-bubble]').forEach(n=>n.remove());
      play.dataset.state='ok';
      document.querySelector('textarea').disabled=true;
    }""")
    expect(el("#activity")).to_have_text("Preparing Coordinator")
    page.evaluate("document.querySelector('textarea').disabled=false")
    expect(el("#activity")).to_have_text("Coordinator is working")
    def switch_chat(session):
        page.evaluate("""id=>{
          document.querySelector('section').dataset.conversationSession=id;
          stopBtn.hidden=true;
        }""",session)
        expect(el("#activity")).to_have_text("Coordinator ready")
    switch_chat("two")
    expect(el("#swarm")).to_have_attribute("aria-pressed","false")
    expect(el("#savedSwarm")).to_be_hidden()
    expect(el("#swarmGraph .worker")).to_have_count(1)
    draft.fill("Paint aircraft")
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    turn("LIME TASK: Artist | Paint aircraft | Plane | Colors","Artist")
    switch_chat("one")
    expect(el("#savedSwarm")).to_be_visible()
    saves=page.evaluate("events.filter(e=>e.type==='lime-library-save').at(-1).library")
    assert {s['session']:s['jobs'][0]['name'] for s in saves['projects'][0]['swarmSaves']}=={'one':'Pilot','two':'Artist'}
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saves)
    el("#swarm").click()
    el("#savedSwarm summary").click()
    expect(el("#savedGoal")).to_contain_text("Verify runway")
    el("#continueRun").click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert page.evaluate("sent.at(-1).includes('Tested runway') && !sent.at(-1).includes('Artist')")
    switch_chat("two")
    el("#savedSwarm summary").click()
    expect(el("#savedGoal")).to_contain_text("Paint aircraft")
    page.once("dialog",lambda d:d.accept())
    el("#forgetRun").click()
    expect(el("#savedSwarm")).to_be_hidden()
    switch_chat("one")
    expect(el("#savedSwarm")).to_be_visible()
    # Switching LIME projects must also isolate the same DSH session.
    el("#more").click()
    el("#projectsBtn").click()
    page.once("dialog",lambda d:d.accept("Separate project"))
    el("#addProject").click()
    expect(el("#project")).to_have_value("1")
    expect(el("#savedSwarm")).to_be_hidden()
    el("#project").select_option("0")
    expect(el("#savedSwarm")).not_to_have_attribute("hidden","")
    # Migrate the previous single-save format without offering it to a new chat.
    old=saves["projects"][0]
    old["swarmSave"]=next(x for x in old.pop("swarmSaves") if x["session"]=="one")
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saves)
    el("#swarm").click()
    expect(el("#savedSwarm")).to_be_visible()
    switch_chat("two")
    expect(el("#savedSwarm")).to_be_hidden()
    # A multi-feature request can have a whole team before the first turn.
    # Only the Coordinator can release queued work after each report.
    boot()
    el("#swarm").click()
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert 'multi-part request' in page.evaluate('sent.at(-1)')
    turn("Map and landing controls.\nLIME TASK: Physics | Compute distance | Flight | Units\n"
         "LIME TASK: Cartographer | Plot runway | Use distance | Test scale\n"
         "LIME TASK: Controls | Add brakes | Keyboard | Stop on runway","Physics")
    expect(el("#swarmGraph .worker")).to_have_count(4)
    expect(el("#swarmGraph .worker.active")).to_have_count(1)
    expect(el("#swarmQueue summary")).to_contain_text("Cartographer · 2 queued")
    turn("Distance is exported in meters. Measurements checked.","Coordinator")
    assert page.evaluate("sent.at(-1).includes('Unverified response') && sent.at(-1).includes('Distance is exported')")
    # Premature review is challenged once without repeating the assignment.
    turn("LIME COVERED: Already done.\nLIME REVIEW: Verify | Flight | Test","Coordinator")
    assert page.evaluate("sent.at(-1).includes('Fix handoff') && sent.at(-1).includes('Plot runway')")
    turn("Confirmed the distance export.\nLIME NEXT","Cartographer")
    expect(el("#swarmQueue summary")).to_contain_text("Controls · 1 queued")
    assert page.evaluate("sent.at(-1).includes('Plot runway') && sent.at(-1).includes('exported in meters')")
    # Real worker output may put a summary on the marker line. It must
    # return to the Coordinator automatically with the remaining queue.
    turn("Build passed.\nLIME REPORT: Cartographer — Runway overlay works. No blockers.","Coordinator")
    assert "Runway overlay works" in page.evaluate("sent.at(-1)")
    snap=page.evaluate("events.filter(e=>e.type==='lime-library-save').at(-1).library")
    assert len(snap['projects'][0]['swarmSaves'][0]['pending'])==1
    turn("LIME NEXT","Controls")
    expect(el("#swarmQueue")).to_be_hidden()
    turn("Brakes work.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Verify aircraft | Flight | All three features","Reviewer")
    turn("The checks passed.\nLIME APPROVED","Reviewer")
    assert "Fix handoff" in page.evaluate('sent.at(-1)')
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    turn(verified("Test flight landed on runway", "Distance decreases in meters", "Runway visible on map", "Brake key stops the aircraft"),"Coordinator")
    page.evaluate("answer('Map and brakes integrated.')")
    expect(el("#activity")).to_have_text("Review passed")
    assert page.evaluate("sent.filter(s=>s.startsWith('Swarm · Physics')).length===1")
    # A follow-up after restart should resume the same checkpoint via Send.
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",snap)
    dialogs=[]
    def dismiss_dialog(dialog):
        dialogs.append(dialog.message)
        dialog.dismiss()
    page.on("dialog",dismiss_dialog)
    expect(el("#swarm")).to_have_attribute("aria-pressed","true")
    draft.fill("run it")
    el('[aria-label="Send message"]').click()
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert not dialogs and page.evaluate("visible.join()==='run it'")
    expect(el("#swarmQueue summary")).to_contain_text("Controls · 1 queued")
    resumed=page.evaluate("sent.at(-1)")
    assert all(part in resumed for part in ["Resume.", "Runway overlay works", "Add brakes", "run it"])
    turn("Reviewed the existing map.\nLIME NEXT","Controls")
    assert "Add brakes" in page.evaluate("sent.at(-1)") and "run it" in page.evaluate("sent.at(-1)")
    turn("LIME REPORT: Controls — brakes work.","Coordinator")
    assert "brakes work" in page.evaluate("sent.at(-1)")
    turn("LIME REVIEW: Verify | Flight | All three features","Reviewer")
    turn(verified("Test flight landed on runway", "Distance decreases in meters", "Runway visible on map", "Brake key stops the aircraft"),"Coordinator")
    page.evaluate("answer('Flight test complete.')")
    expect(el("#activity")).to_have_text("Review passed")
    assert not dialogs
    page.remove_listener("dialog",dismiss_dialog)
    # A half-built website must not pass after a build or an unsupported
    # approval. A missing page is caught without visiting external links.
    boot()
    page.evaluate("""window.site='<a href="pricing.html?trial#offer">Plans</a><a href="https://example.org/help.html">Help</a>'""")
    el("#more").click()
    el("#openLab").click()
    el("#linkProject").click()
    expect(el("#labBody")).to_be_visible()
    el("#labClose").click()
    draft.fill("Build a site with pricing and checkout")
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    single="Single brief. Later tasks handle checkout.\nLIME TASK: Developer | Build site | index.html | Pricing and checkout"
    turn(single,"Coordinator")
    assert "Expand the plan" in page.evaluate("sent.at(-1)")
    # Even a model that insists on one assignment has to hand off again.
    turn(single,"Developer")
    draft.fill("Verify the cart")
    page.evaluate("""()=>{
        answer('');
        document.querySelector('section').lastChild.innerHTML='<pre><code>LIME APPROVED</code></pre>';
    }""")
    expect(el("#activity")).to_have_text("Handoff paused")
    draft.press("Enter")
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert "Only a code block" in page.evaluate("sent.at(-1)")
    el("#gpuJobs button").click()
    expect(draft).to_have_value("Verify the cart")
    draft.fill("")
    turn("LIME REVIEW: Site | Build passed | Test purchases","Coordinator")
    assert "first assignment alone" in page.evaluate("sent.at(-1)")
    turn("LIME TASK: Integrator | Wire pricing | index.html | Open plans","Integrator")
    turn("Plans link added.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Site | Build passed | Test purchases","Reviewer")
    request=page.evaluate("sent.at(-1)")
    assert "Missing linked page: pricing.html" in request and "help.html" not in request
    turn(verified("Website looks complete","All links seem fine"),"Coordinator")
    assert "Missing linked page: pricing.html" in page.evaluate("sent.at(-1)")
    turn("LIME TASK: Developer | Add pricing | Missing page | Check navigation","Developer")
    page.evaluate("""window.site='<a href="#price">Plans</a><div id="price">$5</div>'""")
    turn("Pricing view added.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Website | Pricing added | Try checkout","Reviewer")
    assert "No functional hook" in page.evaluate("sent.at(-1)")
    turn("Good to go.\nLIME APPROVED","Reviewer")
    assert "Fix handoff" in page.evaluate("sent.at(-1)")
    turn("CHECK 0: The price is visible.\nCHECK 2: Clicked the pricing link.\nLIME APPROVED","Coordinator")
    assert "Missing verification for checks 1" in page.evaluate("sent.at(-1)")
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    turn("LIME TASK: Developer | Wire checkout | Missing cart | Complete test order","Developer")
    turn("Added cart.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Website | Check all flows | Order","Reviewer")
    turn("Checkout still fails.\nLIME REVISE","Coordinator")
    # The old two-round cap would stop here. Different defects keep going.
    for attempt in ["Validate cart totals", "Handle rejected order"]:
        assert "Assign the next correction" in page.evaluate("sent.at(-1)")
        turn(f"LIME TASK: Developer | {attempt} | Checkout | Try order","Developer")
        turn("Updated checkout.\nLIME REPORT","Coordinator")
        turn("LIME REVIEW: Retry | Checkout | Order","Reviewer")
        turn("Checkout still fails.\nLIME REVISE","Coordinator")
    assert "Do not claim completion" in page.evaluate("sent.at(-1)")
    page.evaluate("answer('Checkout remains incomplete.')")
    expect(el("#activity")).to_have_text("Swarm incomplete")
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    assert not page.evaluate("events.filter(e=>e.type==='lime-library-save').at(-1).library.projects[0].swarmSaves[0].completed")
    # Built-in references are local. Notes are previewed but never automatically
    # passed to Enhance or Swarm. Direction and depth belong to the project.
    boot()
    draft.fill("Design a responsive flight dashboard UI")
    el("#more").click()
    el("#projectsBtn").click()
    el("#memory").fill("Flight controls use metric units\nPrivate unrelated note")
    el("#backTools").click()
    el("#openGuides").click()
    expect(el("#guideDepth")).to_have_value("auto")
    expect(el("#guide-interface")).to_be_focused()
    expect(el("#notePreview")).to_have_text("Flight controls use metric units")
    el("#noteMatches summary").click()
    el("#referenceFile").set_input_files({"name":"spec.md","mimeType":"text/markdown","buffer":b"Private unrelated information\nFlight navigation uses magnetic headings"})
    expect(el("#notePreview")).to_contain_text("spec.md · line 2")
    expect(el("#notePreview")).not_to_contain_text("Private unrelated")
    el("#referenceQuery").fill("headings")
    expect(el("#notePreview")).to_have_text("spec.md · line 2 Flight navigation uses magnetic headings")
    el("#noteMatches summary").click()
    el("#guideOptions summary").click()
    el("#guideDepth").select_option("thorough")
    el("#guideStyle").select_option("precision")
    expect(el("#preview-interface")).to_contain_text("teal accent")
    saved_guides=page.evaluate("events.filter(e=>e.type==='lime-library-save').at(-1).library")
    el("#guide-interface").check()
    expect(draft).to_have_value("Design a responsive flight dashboard UI")
    assert not page.evaluate("sent.length")
    draft.press("Enter")
    page.wait_for_function("sent.length===1")
    assert page.evaluate("sent[0].includes('Interface design') && !sent[0].includes('metric units') && visible[0]==='Design a responsive flight dashboard UI'")
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saved_guides)
    draft.fill("Design a responsive flight dashboard UI")
    el("#enhance").click()
    expect(el("#drawer")).to_be_hidden()
    draft.press("Enter")
    page.wait_for_function("sent.length===1")
    request=page.evaluate("events.find(e=>e.type==='lime-context')")
    assert request["enhance"] and "Interface design" in request["context"] and "teal accent" in request["context"]
    assert "metric units" not in request["context"] and "headings" not in request["context"]
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saved_guides)
    draft.fill("Design a responsive flight dashboard UI")
    el("#enhance").click()
    page.evaluate("""()=>{
      const post=bridge.postMessage;
      bridge.postMessage=m=>{
        if(m.type==='lime-lab' && m.op==='html')return setTimeout(()=>receive({
          type:'lime-lab-result',host:'test.lime.invalid',ticket:m.ticket,
          data:'<body style="background:white;color:black"><p style="color:#aaa">Low contrast</p>'+
          '<button style="width:30px;white-space:nowrap;overflow:hidden">Long control label</button>'+
          '<p style="background:linear-gradient(red,blue);color:#aaa">Gradient sample</p>'+
          '<p style="color:#111">Fine contrast</p></body>'
        }),10);
        post(m);
      };
    }""")
    el("#more").click()
    el("#openLab").click()
    el("#linkProject").click()
    expect(el("#labBody")).to_be_visible()
    el("#checksTab").click()
    el("#checkNow").click()
    expect(el("#qaOutput")).to_contain_text("320px · Startup and layout passed",timeout=10000)
    findings=el("#qaOutput").inner_text()
    assert "Low contrast” contrast 2.32:1" in findings and "may clip its label" in findings,findings
    assert "Gradient sample" not in findings and "Fine contrast" not in findings
    el("#labClose").click()
    el("#comfy").click()
    el("#swarm").click()
    draft.press("Enter")
    expect(el("#activity")).to_have_text("Coordinator is working")
    assert page.evaluate("sent.at(-1).includes('ComfyUI Local Studio') && events.filter(e=>e.type==='lime-context').at(-1).enhance===true")
    assert page.evaluate("sent.at(-1).includes('Interface design') && !sent.at(-1).includes('metric units')")
    turn("LIME TASK: Layout | Dashboard UI | Header | Check width","Layout")
    assert "teal accent" in page.evaluate("sent.at(-1)")
    assert page.evaluate("sent.at(-1).includes('ComfyUI bridge') && !events.filter(e=>e.type==='lime-context').at(-1).enhance")
    turn("Responsive layout.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Dashboard | Header | Phone width","Reviewer")
    assert "may clip its label" in page.evaluate("sent.at(-1)")
    turn(verified("Header opens the dashboard", "Responsive at desktop width"),"Reviewer")
    assert "Second review" in page.evaluate("sent.at(-1)")
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    turn("Header clips on phone.\nLIME REVISE","Coordinator")
    assert "Header clips" in page.evaluate("sent.at(-1)")
    assert not page.evaluate("events.some(e=>e.op==='approve-reviewed')")
    el("#cancelSwarm").click()
    boot()
    draft.fill("Research sources on energy use")
    el("#more").click()
    el("#openGuides").click()
    expect(el("#guide-research")).to_be_focused()
    el("#guideOptions summary").click()
    el("#guideDepth").select_option("off")
    el("#backTools").click()
    expect(el("#openGuides")).to_be_focused()
    el("#close").click()
    el("#enhance").click()
    draft.press("Enter")
    page.wait_for_function("sent.length===1")
    assert page.evaluate("events.find(e=>e.type==='lime-context').enhance && !events.find(e=>e.type==='lime-context').context")
    boot()
    page.evaluate("library=>receive({type:'lime-library',library,local:true})",saved_guides)
    draft.fill("Check the headings")
    el("#more").click()
    el("#openGuides").click()
    el("#noteMatches summary").click()
    expect(el("#notePreview")).to_contain_text("spec.md · line 2")
    el("#noteCheck").check()
    expect(draft).to_have_value("Check the headings")
    assert not page.evaluate("sent.length")
    el("#close").click()
    el("#more").click()
    el("#openGuides").click()
    el("#noteMatches summary").click()
    page.once("dialog",lambda d:d.accept())
    el("#referenceList button").click()
    expect(el("#referenceList button")).to_have_count(0)
    el("#close").click()
    draft.fill("")
    el("#swarm").click()
    send_swarm()
    expect(el("#activity")).to_have_text("Coordinator is working")
    turn("LIME TASK: Artist | Design a logo | Icon | Small sizes","Artist")
    assert "Graphic design" in page.evaluate("sent.at(-1)")
    turn("Logo complete.\nLIME REPORT","Coordinator")
    turn("LIME REVIEW: Logo | Icon | Legible","Reviewer")
    turn(verified("Logo matches requested design", "Readable at icon size"),"Reviewer")
    turn(verified("Logo remains legible on dark background", "Verified at 24 px."),"Coordinator")
    assert "final answer" in page.evaluate("sent.at(-1)")
    page.evaluate("answer('Logo ready.')")
    expect(el("#activity")).to_have_text("Review passed")
    assert not errors,errors
    browser.close()
    print("Enhance, GPU scheduling, previews, file review, automatic correction, restart and DSH permission checks passed")
