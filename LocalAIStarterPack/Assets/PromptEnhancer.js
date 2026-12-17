  // Embedded prompt editor plug-in. It only edits a draft, never sends a Chat turn.
  const enhancer=document.createElement('section');
  enhancer.id='promptEditor';enhancer.hidden=true;
  enhancer.innerHTML=`<style>
    #promptEditor textarea{width:100%;padding:9px 11px;margin:6px 0 10px;line-height:1.45;font-size:13px;resize:vertical}
    #promptEditor label{display:block;font-size:12.5px;color:var(--fg);margin-top:9px}
    #promptEditor .actions-row{gap:9px;margin-top:9px}
    #interview{border-block:1px solid var(--line);margin-top:8px}
    #enhanceProgress{width:100%;height:5px;margin-top:10px;accent-color:var(--accent)}
    #enhanceStatus{font-size:12px;color:var(--fg-2);margin-top:10px}
  </style><label>What do you want to accomplish?<textarea rows="4" maxlength="8000" id="idea" placeholder="Describe your idea or start with your Chat draft…"></textarea></label>
  <div class="actions-row"><button id="interviewStart" class="go">Ask me questions</button><button id="offlineBrief">Offline template</button></div>
  <div id="interview" hidden></div>
  <div class="actions-row"><button id="composeBrief" hidden class="go">Build detailed prompt</button><button id="cancelEnhance" hidden>Cancel</button></div>
  <progress id="enhanceProgress" hidden aria-label="Prompt enhancement in progress"></progress>
  <div id="enhanceStatus" role="status">Uses your loaded Strata model. No files or chat history are sent.</div>
  <section id="enhanced" hidden><label>Review and edit<textarea id="improved" rows="10"></textarea></label>
  <div class="actions-row"><button class="go" id="useBrief">Use in Chat</button><button id="copyBrief">Copy</button></div></section>`;
  panel.querySelector('header').after(enhancer);
  let editContext,enhanceTicket,offline=false;
  const commonQuestions=['Who will use this and what should they achieve?','Which features and constraints are essential?','What style, examples or technical preferences matter?','What output do you want and how should it be tested?'];
  function openEnhance(){
    if(mode==='enhance') return show('');
    const draft=draftText(),session=sessionKey();
    if(!editContext || editContext.session!==session || editContext.draft!==draft || editContext.owner!==project()){
      editContext={draft,session,owner:project()};
      get('idea').value=draft;
      get('enhanced').hidden=get('interview').hidden=get('composeBrief').hidden=true;
      get('interview').replaceChildren();
      get('enhanceStatus').textContent='Uses local Strata. Uses your brief, answers and matching built-in guides.';
    }
    show('enhance');
    get('idea').focus();
  }
  function presentQuestions(questions,local){
    offline=local;
    get('interview').replaceChildren(...questions.map((q,i)=>{
      const label=document.createElement('label'),answer=document.createElement('textarea');
      label.textContent=(i+1)+'. '+q;
      answer.dataset.question=q;answer.rows=2;answer.maxLength=1800;answer.placeholder='Optional';
      label.append(answer);return label;
    }));
    get('interview').hidden=get('composeBrief').hidden=false;
    get('enhanced').hidden=true;
    get('enhanceStatus').textContent=local?'Offline template · Fill in what matters.':'Skip anything you want the model to leave open.';
  }
  function presentBrief(value){
    get('improved').value=value;
    get('enhanced').hidden=false;
    if(mode==='enhance') get('useBrief').scrollIntoView({block:'nearest'});
    get('enhanceStatus').textContent='Edit the result before using it. Nothing has been sent to Chat.';
  }
  let enhanceStart,enhanceTimer,enhanceStage,enhanceCount;
  function showProgress(){
    const place=gpuJobs.findIndex(j=>j.label==='Enhance');
    const owner=gpuOwner();
    const elapsed=Math.floor((Date.now()-enhanceStart)/1000);
    const active=enhancer.dataset.step==='ask'?'Preparing questions':'Writing your prompt';
    const step=place>=0?'Queued · '+(place+1)+' in line'+(owner?' · '+owner+' active':''):
      enhanceStage==='model'?'Checking the loaded model':enhanceStage==='reading'?'Reading your brief':active;
    get('enhanceStatus').textContent=step+' · '+elapsed+'s'+(enhanceCount?' · '+enhanceCount.toLocaleString()+' characters':'');
  }
  function endProgress(){
    clearInterval(enhanceTimer);
    get('enhanceProgress').hidden=get('cancelEnhance').hidden=true;
    for(const id of ['idea','composeBrief','interviewStart','offlineBrief']) get(id).disabled=false;
    for(const el of get('interview').querySelectorAll('textarea')) el.disabled=false;
  }
  function buildBrief(ask){
    const goal=get('idea').value.trim();
    if(!goal) return get('idea').focus();
    const readAnswers=()=>[...get('interview').querySelectorAll('textarea')].map(el=>[el.dataset.question,el.value.trim()]).filter(a=>a[1]);
    const answers=readAnswers();
    const reference=guidance([goal,...answers.map(a=>a[1])].join(' '),guideSettings(),'enhance');
    if(!ask && offline) return presentBrief(['Objective',goal,'Requirements',...answers.map(([q,a])=>q+' '+a),
      ...(reference?['Relevant guidance',reference]:[]),
      'Approach','State assumptions and clarify any blocking decisions. Outline the steps, deliver the requested result and handle relevant edge cases.',
      'Verification','Check each requirement, show evidence, and explain any remaining limitations.'].join('\n\n'));
    if(enhanceTicket) return;
    const context=editContext;
    if(gpuJobs.some(j=>j.label==='Enhance')) return;
    if(gpuJobs.length>=12) return notify('The GPU queue is full.');
    enhanceStart=Date.now();enhanceStage='model';enhanceCount=0;
    enhancer.dataset.step=ask?'ask':'write';
    enhancer.context=context;
    get('enhanceProgress').hidden=get('cancelEnhance').hidden=false;
    for(const id of ['idea','composeBrief','interviewStart','offlineBrief']) get(id).disabled=true;
    for(const el of get('interview').querySelectorAll('textarea')) el.disabled=true;
    enhanceTimer=setInterval(showProgress,1000);
    scheduleGpu('Enhance',()=>{
      enhanceTicket=++serial;
      showProgress();
      bridge.postMessage({type:'lime-activity',busy:false});
      bridge.postMessage({type:'lime-enhance',ticket:enhanceTicket,ask,input:JSON.stringify({goal,answers:ask?[]:answers,reference})});
    },()=>context===editContext && context.owner===project() && get('idea').value.trim()===goal && (ask || JSON.stringify(readAnswers())===JSON.stringify(answers)),
      ()=>{endProgress();if(editContext===context) get('enhanceStatus').textContent='Cancelled.';});
    if(!get('enhanceProgress').hidden) showProgress();
  }
  bridge.addEventListener('message',({data})=>{
    if(data?.type==='lime-enhance-progress' && enhanceTicket && data.ticket===enhanceTicket){
      enhanceStage=data.stage;enhanceCount=data.count;showProgress();return;
    }
    if(data?.type!=='lime-enhanced' || data.ticket!==enhanceTicket) return;
    enhanceTicket=null;
    endProgress();
    if(editContext!==enhancer.context || editContext.owner!==project() || editContext.session!==sessionKey()) return;
    if(data.error) {get('enhanceStatus').textContent=data.error;return;}
    if(enhancer.dataset.step==='write') return presentBrief(data.answer);
    try{
      const list=JSON.parse(data.answer.slice(data.answer.indexOf('['),data.answer.lastIndexOf(']')+1));
      const valid=list.filter(v=>typeof v==='string' && v.length>4 && v.length<600).slice(0,5);
      if(!valid.length) throw Error();
      presentQuestions(valid,false);
    }catch{presentQuestions(commonQuestions,false);}
  });
  get('enhance').onclick=openEnhance;
  get('interviewStart').onclick=()=>buildBrief(true);
  get('composeBrief').onclick=()=>buildBrief(false);
  get('offlineBrief').onclick=()=>presentQuestions(commonQuestions,true);
  get('cancelEnhance').onclick=()=>{
    const queued=gpuJobs.findIndex(j=>j.label==='Enhance');
    if(queued>=0){gpuJobs.splice(queued,1)[0].cancel();paintQueue();}
    else if(enhanceTicket) bridge.postMessage({type:'lime-enhance-cancel'});
  };
  get('copyBrief').onclick=()=>navigator.clipboard.writeText(get('improved').value).then(()=>get('enhanceStatus').textContent='Copied.').catch(()=>get('improved').select());
  get('useBrief').onclick=()=>{
    const editor=findComposerInput(), text=get('improved').value.trim();
    if(!text || !editor || project()!==editContext.owner || sessionKey()!==editContext.session || draftText()!==editContext.draft || hasFiles() || swarmRunning()){
      get('enhanceStatus').textContent='Chat or draft changed. Copy the result to keep both versions.';return;
    }
    editor.focus();
    if(editor instanceof HTMLTextAreaElement) editor.select();
    else {const range=document.createRange();range.selectNodeContents(editor);const sel=getSelection();sel.removeAllRanges();sel.addRange(range);}
    if(!document.execCommand('insertText',false,text)){
      get('enhanceStatus').textContent='Use Copy to paste into this editor.';return;
    }
    show('');
  };
