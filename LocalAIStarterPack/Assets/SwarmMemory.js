  // Persist plain data only. Never replay a pending tool call or trust a prior approval.
  const savedBox=document.createElement('details');
  savedBox.id='savedSwarm';
  savedBox.style.cssText='font-size:12px;margin:10px 0;color:var(--fg-2)';
  savedBox.innerHTML=`<summary style="cursor:pointer">Saved Swarm</summary>
    <p id="savedGoal"></p><div class="actions-row"><button id="continueRun" class="go">Resume</button><button id="forgetRun">Delete save</button></div>
    <p>With Swarm on, send a follow-up to continue unfinished work. The Coordinator checks the workspace first.</p>`;
  get('swarmMode').after(savedBox);
  get('drafts').parentElement.insertAdjacentHTML('afterend','<label style="display:block;margin-top:8px"><input id="saveRuns" type="checkbox" checked> Save Swarm progress on this PC</label>');
  function swarmRunning(){return !!swarm && swarm.phase!=='ended';}
  // A DSH session owns its checkpoint inside one LIME project. Never key by
  // folder name: two chats in the same folder may be unrelated.
  function checkpoints(owner=project()){
    if(!Array.isArray(owner.swarmSaves)) owner.swarmSaves=[];
    if(owner.swarmSave){
      owner.swarmSaves.push(owner.swarmSave);
      delete owner.swarmSave;
    }
    return owner.swarmSaves;
  }
  function currentSave(){
    const id=sessionKey();
    return id && checkpoints().find(s=>s.session===id);
  }
  let viewOwner,viewSession,missingSince;
  function syncSwarmView(){
    const owner=project(),id=sessionKey();
    if(id || owner!==viewOwner) missingSince=0;
    if(!id && viewSession && owner===viewOwner){
      // DSH briefly drops the session attribute when replacing the editor.
      missingSince ||= Date.now();
      if(Date.now()-missingSince<1000) return;
    }
    if(!loaded || !conversation() || (viewOwner===owner && viewSession===id)) return;
    if(swarmRunning() && !swarm.session && id && swarm.owner===owner && swarm.phase==='reply'){
      swarm.session=id;
      saveRun(swarm);
    }
    if(viewOwner && (owner!==viewOwner || viewSession!==id)){
      if(swarmRunning() && (swarm.owner!==owner || swarm.session!==id))
        stopSwarm('Chat changed. Progress saved in the original chat.');
      if(!swarmRunning()){
        swarm=null;
        choices.clear();
        lastGraph=lastChoices='';
        savedBox.open=false;
        priorSwarmMode=null;
        get('swarmMode').value='full';
        get('pickModels').checked=false;
      }
    }
    viewOwner=owner;viewSession=id;
    currentSelection();
    renderSaved();activity();
  }
  // Legacy saves without a DSH id require explicit assignment. Never guess
  // which new conversation should receive another chat's reports.
  const importLegacy=document.createElement('button');
  importLegacy.textContent='Attach earlier Swarm to this chat';
  importLegacy.hidden=true;
  get('project').after(importLegacy);
  importLegacy.onclick=()=>{
    const saved=checkpoints().find(s=>!s.session);
    if(!saved || currentSave() || !sessionKey() || swarmRunning()) return;
    if(!confirm('Attach this earlier save to the open chat? '+clip(saved.goal,160))) return;
    saved.session=sessionKey();persist(true);setHive(true);savedBox.open=true;
  };
  function renderSaved(){
    const saved=currentSave();
    importLegacy.hidden=!!saved || !sessionKey() || swarmRunning() || !checkpoints().some(s=>!s.session);
    savedBox.hidden=swarmRunning() || !saved;
    get('saveRuns').checked=book.saveRuns!==false;
    if(savedBox.hidden) return;
    const count=saved.jobs.length;
    savedBox.querySelector('summary').textContent=(saved.completed?'Last Swarm':'Resume Swarm')+' · '+count+(count===1?' assignment':' assignments');
    get('savedGoal').textContent=clip(saved.goal,180)+' · '+new Date(saved.date).toLocaleString()+(saved.folder?' · '+saved.folder:'');
    get('continueRun').textContent=saved.completed?'View history':'Resume';
  }
  function saveRun(run){
    // A failed route or cancelled send must not persist an unsent update
    // or overwrite the checkpoint it was going to resume.
    if(run.pendingUpdate) return;
    if(!loaded || book.saveRuns===false || !run.owner || !run.goal || !book.projects.includes(run.owner)) return;
    const entry={runId:run.id,date:Date.now(),goal:run.goal,followUp:run.followUp,mode:run.mode,progress:run.progress,folder:run.folder,entry:run.entry,session:run.session,
      step:run.step,phase:run.phase,completed:!!run.completed,choices:[...choices],projectWide:run.projectWide,
      pick:get('pickModels').checked,qa:run.qa,
      pending:run.pending,guides:run.guides,
      jobs:run.jobs.map(({name,task,context,check,report})=>({name,task,context,check,report:clip(report,24000)})),
      log:run.log.map(({name,job,time,model})=>({name,time,model,index:job?run.jobs.indexOf(job):-1}))};
    const old=checkpoints(run.owner);
    run.owner.swarmSaves=[entry,...old.filter(s=>s.runId!==run.id && (!run.session || s.session!==run.session))];
    if(JSON.stringify(book).length>3450000){
      run.owner.swarmSaves=old;
      notify('Swarm save is full. Clear old pins or saved runs. Your earlier save remains.');
      return;
    }
    persist(true);
  }
  get('saveRuns').onchange=e=>{
    if(!e.target.checked && !confirm('Turn off Swarm saves and delete saved progress in all projects?')){
      e.target.checked=true;return;
    }
    book.saveRuns=e.target.checked;
    if(!book.saveRuns) for(const item of book.projects){delete item.swarmSave;delete item.swarmSaves;}
    else if(swarmRunning()) saveRun(swarm);
    renderSaved();persist(true);
  };
  get('forgetRun').onclick=()=>{
    const saved=currentSave();
    if(!saved || !confirm('Delete this chat’s saved Swarm? Files and DSH messages stay intact.')) return;
    project().swarmSaves=checkpoints().filter(s=>s!==saved);
    renderSaved();persist(true);
  };
  get('continueRun').onclick=()=>{
    const saved=currentSave();
    if(!saved || swarmRunning() || (!saved.completed && (gpuBusy() || draftText() || hasFiles())))
      return notify('Wait for the current job and clear your draft before resuming.');
    restoreSwarm(saved);
  };
  function restoreSwarm(saved,{draft='',issue='',choice=null}={}){
    if(swarmRunning() || saved!==currentSave()) return;
    if(!saved.completed && saved.folder && (!linked() || saved.folder!==lab.folder)){
      openLab();return labError(new Error('Relink the original folder before resuming: '+saved.folder));
    }
    const access=dshAccess();
    if(!saved.completed && saved.mode!=='plan' && access.mode==='read')
      return notify('DSH is Read Only. Change access in Chat before resuming edits.');
    const jobs=[],team=[],pending=saved.pending??[];
    if(!Array.isArray(pending) || pending.length>5) return notify('Invalid saved queue.');
    if(!Object.hasOwn(policies,saved.mode) || !Array.isArray(saved.jobs) || !Array.isArray(saved.log) || !Array.isArray(saved.choices)) return notify('Invalid saved Swarm.');
    for(const item of saved.jobs){
      if((item.name!==reviewer && cleanRole(item.name)!==item.name) ||
         ![item.name,item.task,item.context,item.check,item.report].every(v=>typeof v==='string')) return notify('Invalid saved bee.');
      jobs.push({...item,previous:jobs.findLast(job=>job.name===item.name)});
      if(!team.includes(item.name)) team.push(item.name);
    }
    for(const item of pending){
      if(!item || ![item.name,item.task,item.context,item.check].every(v=>typeof v==='string' && v.trim() && v.length<=800) ||
        cleanRole(item.name)!==item.name) return notify('Invalid queued assignment.');
      if(!team.includes(item.name)) team.push(item.name);
    }
    choices.clear();
    for(const [key,value] of saved.choices) if(typeof value==='string' && (team.includes(key)||key===coordinator)) choices.set(key,value);
    const mode=get('swarmMode').value==='plan'?'plan':saved.mode;
    get('swarmMode').value=mode;
    get('pickModels').checked=saved.pick;
    const log=saved.log.map(row=>({...row,job:jobs[row.index]||null}));
    swarm={id:crypto.randomUUID(),owner:project(),mode,
      pendingUpdate:draft||issue,followUp:saved.followUp,choice,initialIssue:issue,
      guides:saved.guides?guideSettings({guideDepth:saved.guides.depth,guideStyle:saved.guides.style}):guideSettings(),
      autoApprove:loaded && access.ready && writable(access) && project().autoApprove!==false,goal:saved.goal,progress:saved.progress,
      session:sessionKey(),draft,team,jobs,pending:[...pending],log,folder:saved.folder,entry:saved.entry,projectWide:saved.projectWide || projectRequest(saved.goal) || projectRequest(draft),page:0,
      policy:policies[mode],qa:saved.qa,step:'recover',phase:saved.completed?'ended':'start',
      completed:saved.completed,message:'Saved history'};
    lastChoices=lastGraph='';
    savedBox.open=false;
    activity();
    if(!saved.completed) dispatchBee(swarm);
  }
  function recoveryPrompt(run){
    const records=run.jobs.map(j=>[j.name,clip(j.task,200),clip(j.check,140),clip(j.report,400)||'Interrupted. Inspect actual files first.']);
    return 'Swarm · Coordinator · Resume. '+run.policy+scope+
      ' Read-only reconciliation. Compare the current project with this saved objective, summary and reports. Never repeat a completed edit. Reuse a specialist by exact name. Summarize remaining work. '+
      (run.pendingUpdate?' The current user message updates this same task. Prioritize it while preserving the saved work and queue. If clarification is essential, ask a question ending in a question mark. ':'')+
      (currentSelection().tools.includes('comfy')?' Delegate requested media work to a specialist using the local ComfyUI bridge. ':'')+
      JSON.stringify({goal:run.goal,latestUpdate:run.followUp,summary:run.progress,folder:run.folder,records:records.slice(-20),team:run.team,checks:run.qa})+
      ' '+formatRules+' Assign just the next missing task with '+taskFormat+
      (needsIntegration(run)?integrationRule:run.pending.length?queueInstructions(run):'. If integrated, end with LIME REVIEW: what to verify | integrated results | acceptance criteria.')+
      ' If blocked, explain and end with LIME BLOCKED.';
  }
