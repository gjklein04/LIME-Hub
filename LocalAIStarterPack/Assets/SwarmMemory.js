  // Persist plain data only. Never replay a pending tool call or trust a prior approval.
  const savedBox=document.createElement('details');
  savedBox.id='savedSwarm';
  savedBox.style.cssText='font-size:12px;margin:10px 0;color:var(--fg-2)';
  savedBox.innerHTML=`<summary style="cursor:pointer">Saved Swarm</summary>
    <p id="savedGoal"></p><div class="actions-row"><button id="continueRun" class="go">Resume</button><button id="forgetRun">Delete save</button></div>
    <p>Local to this project. Resuming asks the Coordinator to verify the workspace first.</p>`;
  get('swarmMode').after(savedBox);
  get('drafts').parentElement.insertAdjacentHTML('afterend','<label style="display:block;margin-top:8px"><input id="saveRuns" type="checkbox" checked> Save Swarm progress on this PC</label>');
  function swarmRunning(){return !!swarm && swarm.phase!=='ended';}
  function renderSaved(){
    const saved=project().swarmSave;
    savedBox.hidden=swarmRunning() || !saved;
    get('saveRuns').checked=book.saveRuns!==false;
    if(savedBox.hidden) return;
    savedBox.querySelector('summary').textContent=(saved.completed?'Last Swarm':'Resume Swarm')+' · '+saved.jobs.length+' assignments';
    get('savedGoal').textContent=clip(saved.goal,180)+' · '+new Date(saved.date).toLocaleString()+(saved.folder?' · '+saved.folder:'');
    get('continueRun').textContent=saved.completed?'View history':'Resume';
  }
  function saveRun(run){
    if(!loaded || book.saveRuns===false || !run.owner || !run.goal || !book.projects.includes(run.owner)) return;
    const entry={date:Date.now(),goal:run.goal,mode:run.mode,progress:run.progress,folder:run.folder,entry:run.entry,session:run.session,
      step:run.step,phase:run.phase,completed:!!run.completed,choices:[...choices],revisions:run.revisions,
      pick:get('pickModels').checked,qa:run.qa,
      jobs:run.jobs.map(({name,task,context,check,report})=>({name,task,context,check,report:clip(report,24000)})),
      log:run.log.map(({name,job,time,model})=>({name,time,model,index:job?run.jobs.indexOf(job):-1}))};
    const old=run.owner.swarmSave;
    run.owner.swarmSave=entry;
    if(JSON.stringify(book).length>3450000){
      run.owner.swarmSave=old;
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
    if(!book.saveRuns) for(const item of book.projects) delete item.swarmSave;
    else if(swarmRunning()) saveRun(swarm);
    renderSaved();persist(true);
  };
  get('forgetRun').onclick=()=>{
    if(!confirm('Delete this project’s saved Swarm? Files and DSH messages stay intact.')) return;
    delete project().swarmSave;
    renderSaved();persist(true);
  };
  get('continueRun').onclick=()=>{
    const saved=project().swarmSave;
    if(!saved || swarmRunning() || (!saved.completed && (gpuBusy() || draftText() || hasFiles())))
      return notify('Wait for the current job and clear your draft before resuming.');
    if(!saved.completed && saved.folder && (!linked() || saved.folder!==lab.folder)){
      openLab();return labError(new Error('Relink the original folder before resuming: '+saved.folder));
    }
    if(!saved.completed && saved.session && saved.session!==sessionKey() &&
        !confirm('Resume in this different DSH conversation? Check that the active workspace is correct. The saved brief and reports will be sent here.')) return;
    const access=dshAccess();
    if(!saved.completed && saved.mode!=='plan' && access.mode==='read')
      return notify('DSH is Read Only. Change access in Chat before resuming edits.');
    const jobs=[],team=[];
    if(!Object.hasOwn(policies,saved.mode) || !Array.isArray(saved.jobs) || !Array.isArray(saved.log)) return notify('Invalid saved Swarm.');
    for(const item of saved.jobs){
      if((item.name!==reviewer && cleanRole(item.name)!==item.name) ||
         ![item.name,item.task,item.context,item.check,item.report].every(v=>typeof v==='string')) return notify('Invalid saved bee.');
      jobs.push({...item,previous:jobs.findLast(job=>job.name===item.name)});
      if(!team.includes(item.name)) team.push(item.name);
    }
    choices.clear();
    for(const [key,value] of saved.choices) if(typeof value==='string' && (team.includes(key)||key===coordinator)) choices.set(key,value);
    get('swarmMode').value=saved.mode;
    get('pickModels').checked=saved.pick;
    const log=saved.log.map(row=>({...row,job:jobs[row.index]||null}));
    swarm={id:crypto.randomUUID(),owner:project(),mode:saved.mode,
      autoApprove:loaded && access.ready && writable(access) && project().autoApprove!==false,goal:saved.goal,progress:saved.progress,
      session:sessionKey(),draft:'',team,jobs,log,folder:saved.folder,entry:saved.entry,revisions:saved.revisions,page:0,
      policy:policies[saved.mode],qa:saved.qa,step:'recover',phase:saved.completed?'ended':'start',
      completed:saved.completed,message:'Saved history'};
    lastChoices=lastGraph='';
    savedBox.open=false;
    activity();
    if(!saved.completed) dispatchBee(swarm);
  };
  function recoveryPrompt(run){
    const records=run.jobs.map(j=>[j.name,clip(j.task,200),clip(j.check,140),clip(j.report,400)||'Interrupted. Inspect actual files first.']);
    return 'Swarm · Coordinator · Resume. '+run.policy+scope+
      ' Read-only reconciliation. Compare the current project with this saved objective, summary and reports. Never repeat a completed edit. Reuse a specialist by exact name. Summarize remaining work. '+
      JSON.stringify({goal:run.goal,summary:run.progress,folder:run.folder,records:records.slice(-20),team:run.team,checks:run.qa})+
      ' '+formatRules+' Assign just the next missing task with '+taskFormat+
      '. If integrated, end with LIME REVIEW: what to verify | integrated results | acceptance criteria. If blocked, explain and end with LIME BLOCKED.';
  }
