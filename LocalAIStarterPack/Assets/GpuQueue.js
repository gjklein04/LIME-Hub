  // Reserve the GPU for the whole Swarm, including the gaps between DSH turns.
  // Direct media work releases it only after VRAM cleanup and model restoration.
  const gpuJobs=[];
  let mediaBusy=false,chatGrace=0,wasGenerating=false;
  const queueView=document.createElement('div');
  queueView.id='gpuJobs';
  queueView.style.cssText='padding:6px 14px;display:flex;align-items:center;gap:10px;flex-wrap:wrap;font-size:12px;background:var(--bg-layer)';
  queueView.hidden=true;
  get('status').after(queueView);
  function gpuOwner(){
    if(mediaBusy) return 'ComfyUI';
    if(enhanceTicket) return 'Enhance';
    if(swarmRunning()) return 'Swarm';
    if(stopButton() || submittingPrompt || cancelling || Date.now()<chatGrace) return 'Chat';
    return '';
  }
  function gpuBusy(){return !!gpuOwner() || !!gpuJobs.length;}
  function paintQueue(){
    const owner=gpuOwner();
    const key=JSON.stringify([owner,gpuJobs.map(j=>j.id)]);
    if(queueView.dataset.key===key) return;
    queueView.dataset.key=key;
    queueView.hidden=!gpuJobs.length && !mediaBusy && !enhanceTicket;
    queueView.replaceChildren(document.createTextNode(owner?'GPU · '+owner:'GPU queue'));
    gpuJobs.forEach((job,i)=>{
      const b=document.createElement('button');
      b.textContent=(i+1)+' · '+job.label+' ×';
      b.title='Cancel queued '+job.label;
      b.style.cssText='background:var(--bg-panel);border:1px solid var(--line);border-radius:7px;color:inherit;padding:4px 9px;cursor:pointer';
      b.onclick=()=>{
        const at=gpuJobs.indexOf(job);
        if(at>=0){gpuJobs.splice(at,1);job.cancel?.();paintQueue();}
      };
      queueView.append(b);
    });
  }
  function pumpGpu(){
    const busy=!!stopButton();
    if(busy) wasGenerating=true;
    else if(wasGenerating){wasGenerating=false;chatGrace=Date.now()+400;}
    if(gpuJobs.length && !gpuOwner() && !document.hidden && host.isConnected){
      const job=gpuJobs.shift();
      if((job.session && job.session!==sessionKey()) || !job.valid()){
        job.cancel?.();notify(job.label+' cancelled because the chat, draft or inputs changed.');
      }else job.start();
    }
    paintQueue();
  }
  function scheduleGpu(label,start,valid=()=>true,cancel){
    if(gpuJobs.length>=12 || (label!=='ComfyUI' && gpuJobs.some(j=>j.label===label))){
      notify(label+' is already queued or the queue is full.');return;
    }
    gpuJobs.push({id:++serial,label,start,valid,cancel,session:sessionKey()});
    pumpGpu();
  }
  function queueWorkflow(request){
    const source=get('files').textContent;
    get('job').textContent='Waiting for the GPU…';
    scheduleGpu('ComfyUI',()=>{
      mediaBusy=true;
      get('job').textContent='Preparing local workflow…';
      bridge.postMessage({type:'lime-activity',busy:false});
      bridge.postMessage(request);
    },()=>request.mode==='t2v' || source===get('files').textContent,()=>get('job').textContent='Cancelled.');
  }
  bridge.addEventListener('message',({data})=>{
    if(data?.type!=='lime-gpu-media') return;
    mediaBusy=!!data.busy;
    if(data.error){
      for(const job of gpuJobs.splice(0)) job.cancel?.();
      notify(data.error+' Waiting jobs cancelled.');
    }
    paintQueue();
  });
  function queueManual(event){
    if(!event.isTrusted || !card()?.contains(event.target)) return;
    if(event.type==='keydown' ? event.key!=='Enter' || event.shiftKey || event.isComposing :
      !event.target.closest?.('button[aria-label="Send message"]')) return;
    if(submitSelectedContext(event)) return;
    const active=swarmRunning() && swarm.phase!=='question';
    if(!active && !mediaBusy && !enhanceTicket && !gpuJobs.length){
      // DSH handles normal submissions, slash commands and Coordinator replies.
      chatGrace=Date.now()+800;
      return;
    }
    if(swarm?.phase==='question') return;
    event.preventDefault();event.stopImmediatePropagation();
    const draft=draftText();
    if(!draft || hasFiles()) return notify('Wait for the GPU before sending attachments.');
    const owner=project();
    if(!active){
      scheduleGpu('Chat',()=>submitChatPrompt(draft),()=>project()===owner && draftText()===draft && !hasFiles());
      return;
    }
    // Leave the composer free for automatic handoffs. Preserve the user's saved
    // draft, and never send the queued message to an interrupted or changed run.
    if(submittingPrompt || swarm.draft || !sessionKey() || gpuJobs.length>=12 || gpuJobs.some(j=>j.label==='Chat'))
      return notify('Wait for the current handoff. Your draft is still in Chat.');
    const run=swarm,session=sessionKey(),input=findComposerInput();
    input.focus();
    if(input instanceof HTMLTextAreaElement) input.select();
    else {
      const range=document.createRange();
      range.selectNodeContents(input);
      const selection=getSelection();
      selection.removeAllRanges();selection.addRange(range);
    }
    submittingPrompt=true;
    try{document.execCommand('delete',false);}finally{submittingPrompt=false;}
    if(draftText()) return notify('Finish Swarm before sending this draft.');
    const empty=()=>session===sessionKey() && project()===owner && !draftText() && !hasFiles();
    const choice=currentSelection();
    scheduleGpu('Chat',()=>{
      if(choice.tools.includes('swarm')){
        if(insert(draft) && draftText()===draft) beginSwarm();
        return;
      }
      submitChatPrompt(draft,{
        context:[choice.tools.includes('comfy')?COMFY_DIRECT_PREFIX:'',selectedKnowledge(choice)].filter(Boolean).join('\n\n'),
        topic:searchTopic(choice,draft),enhance:choice.tools.includes('enhance'),
        guard:()=>choice===currentSelection()
      });
    },()=>empty() && run.completed && choice===currentSelection(),()=>{
      if(empty()) insert(draft);
    });
  }
  window.addEventListener('click',queueManual,true);
  window.addEventListener('keydown',queueManual,true);
  setInterval(pumpGpu,300);
