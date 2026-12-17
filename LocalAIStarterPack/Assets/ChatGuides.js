  // Plain Markdown is shared with DSH's bundled skills. Only the fixed,
  // shipped guides can be selected automatically. Never mine conversation logs.
  const guideSource=/* LIME_GUIDES */ {};
  const topics={
    visual:/\b(?:graphic(?:s| design)?|art direction|branding|brand|logo|poster|cover|banner|illustration|typography|palette|visuals?|artwork|brochure|flyer|infographic|composition|graphic designer)\b/gi,
    interface:/\b(?:website|web ?app|web ?page|landing page|frontend|front end|interface|ui|ux|css|html|dashboard|redesign|responsive|accessibility|layout|wireframe|navigation|buttons?|sidebar|portfolio|stylesheet)\b/gi,
    game:/\b(?:games?|gameplay|simulator|simulation|webgl|three\.js|canvas|godot|unity|shaders?|sprites?|lighting|3d|2d|animation|hud|physics|renderer|gamepad)\b/gi,
    engineering:/\b(?:implement|build|code|codebase|fix|debug|bug|crash|refactor|tests?|api|repository|backend|javascript|python|database|performance|programming|compiler|regression)\b/gi,
    research:/\b(?:research|sources?|facts?|verify|compare|comparison|references?|citation|evidence|literature|investigate|study|statistics|analysis|evaluate)\b/gi
  };
  const guides=Object.entries(topics).map(([key,pattern])=>{
    const raw=guideSource[key].replaceAll('\r','').split('\n---\n')[1].trim();
    const [heading,summary,...rest]=raw.split(/\n\n+/);
    return {key,pattern,title:heading.slice(2),summary,details:rest.filter(t=>!t.startsWith('#'))};
  });
  const directions={
    auto:{label:'Follow the project',colors:[],text:''},
    editorial:{label:'Editorial',colors:['#f5efe1','#222820','#ac3927'],text:'Use an editorial composition with a confident serif headline, warm paper tones, dark ink and a single vermilion accent. Balance a large image against a narrow text column.'},
    precision:{label:'Technical',colors:['#101d2b','#e6f0fa','#50d9ce'],text:'Use a precise grid, dark navy surfaces, pale labels, aligned tabular numerals and a restrained teal accent for active state. Make dense data easy to scan.'},
    playful:{label:'Playful',colors:['#f8edbc','#372956','#fb7d59'],text:'Use a playful silhouette, rounded display type and asymmetrical illustration. Anchor warm cream and coral with deep violet text. Keep small labels simple.'}
  };
  function guideSettings(owner=project()){
    return {depth:['off','thorough'].includes(owner.guideDepth)?owner.guideDepth:'auto',
      style:Object.hasOwn(directions,owner.guideStyle)?owner.guideStyle:'auto'};
  }
  function matchesFor(query){
    const text=query.replace(/[_-]/g,' ');
    return guides.map(g=>({g,score:new Set(text.toLowerCase().match(g.pattern)||[]).size}))
      .filter(item=>item.score).sort((a,b)=>b.score-a.score).slice(0,2).map(item=>item.g);
  }
  function guidance(query,settings,stage,manual){
    if(!manual && settings.depth==='off') return '';
    const chosen=manual?[manual]:matchesFor(query);
    if(!chosen.length && settings.depth!=='thorough') return '';
    const visual=chosen.some(g=>['visual','interface','game'].includes(g.key));
    const parts=chosen.map((g,i)=>{
      let text=g.title+'. '+g.summary;
      if(stage==='review' || stage==='audit') text=g.title+'. '+g.details.at(-1);
      else if(stage==='browse') text+='\n\n'+g.details.join('\n\n');
      else if(!i && settings.depth==='thorough') text+=' '+g.details[0];
      return text;
    });
    if(visual && directions[settings.style]?.text) parts.push('Preferred if compatible with the brief. '+directions[settings.style].text);
    if(visual && stage==='plan') parts.push('Include a specific art direction and a way to inspect the result in the relevant briefs.');
    if(settings.depth==='thorough') parts.push('Within the assigned scope, check the weakest assumption and compare the result with every acceptance criterion. Report evidence and limitations.');
    return parts.join(stage==='browse'?'\n\n':' ').slice(0,stage==='browse'?3400:1700);
  }
  function swarmGuidance(run){
    if(!['plan','work','review','audit'].includes(run.step)) return '';
    const job=run.jobs.at(-1);
    const query=[job?.name,job?.task,run.goal].filter(Boolean).join(' ');
    const text=guidance(query,run.guides,run.step);
    return text?' Local reference, subordinate to the user, permissions and your role. '+text+' ':'';
  }

  const library=document.createElement('section');
  library.id='guideLibrary';library.hidden=true;
  library.innerHTML=`<style>
    #guideLibrary label{display:block;margin:14px 0 6px;font-size:12px;font-weight:600}
    #guideLibrary summary{cursor:pointer;font-size:12.5px;margin:11px 0}
    #guideLibrary details{margin:12px 0}
    #guideLibrary .actions-row{gap:8px;margin:10px 0}
    #guideLibrary .guideText{white-space:pre-line;overflow-wrap:anywhere;line-height:1.55;max-height:195px;overflow:auto}
    #guideColors{display:flex;gap:5px;margin:9px 0}
    #guideColors span{border-radius:4px;height:8px;flex:1}
    #guideColors:empty{display:none}
    #guideProject{color:var(--honey);overflow-wrap:anywhere}
    #referenceList .actions-row{justify-content:space-between;overflow-wrap:anywhere}
    #referenceQuery{font:inherit;padding:8px 10px;border:1px solid var(--line);border-radius:8px;background:var(--bg-input);color:var(--fg);width:100%}
    #guideLibrary .guideRow{display:flex;align-items:center;gap:8px;margin:3px 0;padding:0 8px;border-radius:8px}
    #guideLibrary .guideRow:hover{background:var(--bg-hover)}
    #guideLibrary .guideRow:has(:checked){background:var(--bg-active)}
    #guideLibrary .guideRow label{display:flex;align-items:center;gap:10px;flex:1;cursor:pointer;margin:0;padding:10px 0;font-size:13px;font-weight:500}
    #guideLibrary input[type=checkbox]{width:16px;height:16px;accent-color:var(--accent);margin:0;cursor:pointer}
    #guideLibrary .guideRow button{height:26px;padding:0 5px;border:none;background:none;font-size:12px;color:var(--fg-2)}
    #guideLibrary .guideRow button:hover{color:var(--fg);text-decoration:underline}
    #guideLibrary details{border-top:1px solid var(--line);margin:12px 0 0;padding-top:2px}
    #guideLibrary .guideText{padding:0 8px}
    #guideLibrary #guideProject{color:var(--fg-2)}
  </style>
  <p>Checked guides stay on for this chat until you turn them off.</p>
  <div id="guideList"></div>
  <details id="noteMatches"><summary>Project notes &amp; reference files</summary>
    <p>Save up to four .txt or .md files as plain text on this PC. Avoid secrets. Only checked excerpts are attached.</p>
    <input hidden type="file" id="referenceFile" accept=".md,.txt">
    <button id="pickReference">Import reference</button>
    <div id="referenceList"></div><p id="referenceStatus" role="status"></p>
    <input type="search" id="referenceQuery" maxlength="200" placeholder="Search notes and files, or match draft" aria-label="Search notes and reference files">
    <p class="guideText" id="notePreview"></p><div class="guideRow" id="noteRow"><label><input type="checkbox" id="noteCheck">Include these excerpts</label></div></details>
  <details id="guideOptions"><summary>Automatic guides &amp; design style</summary>
  <p id="guideProject"></p>
  <label for="guideDepth">Swarm and Enhance</label>
  <select id="guideDepth"><option value="auto">Auto · Match the task</option><option value="thorough">Thorough · Extra review</option><option value="off">Off · No automatic guides</option></select>
  <p id="guideExplanation"></p>
  <label for="guideStyle">Visual direction</label><select id="guideStyle"></select>
  <div id="guideColors"></div><p id="guideStyleInfo"></p>
  </details>`;
  panel.querySelector('header').after(library);
  get('openLab').parentElement.insertAdjacentHTML('afterend','<div class="actions-row"><button id="openGuides">Knowledge &amp; design</button></div>');
  for(const [key,d] of Object.entries(directions)) get('guideStyle').add(new Option(d.label,key));
  for(const g of guides){
    const row=document.createElement('div');
    row.className='guideRow';
    row.innerHTML=`<label><input type="checkbox" id="guide-${g.key}">${g.title}</label>
      <button aria-expanded="false" aria-controls="preview-${g.key}" aria-label="Preview ${g.title}">Preview</button>`;
    const preview=document.createElement('p');
    preview.id='preview-'+g.key;
    preview.className='guideText';
    preview.hidden=true;
    const button=row.querySelector('button');
    button.onclick=()=>{
      preview.hidden=!preview.hidden;
      button.setAttribute('aria-expanded',String(!preview.hidden));
      button.textContent=preview.hidden?'Preview':'Hide';
    };
    row.querySelector('input').onchange=event=>{
      if(!inGuideChat()) return show('');
      const keys=currentSelection().keys.filter(key=>key!==g.key);
      if(event.target.checked) keys.push(g.key);
      selectContext({keys});
    };
    get('guideList').append(row,preview);
    if(g.key==='research') get('guideList').insertAdjacentHTML('beforeend','<p id="searchStatus" role="status"></p>');
  }
  function inGuideChat(){
    return guideContext?.owner===project() && guideContext.session===sessionKey();
  }
  let guideContext;
  function renderGuide(){
    const settings=guideSettings(),d=directions[settings.style],off=settings.depth==='off';
    get('guideExplanation').textContent=off?'Checked guides still apply to this chat.':
      settings.depth==='thorough'?'Adds deeper guidance, a small phone check for linked HTML and a second Swarm review. Uses more time.':
      'Picks up to two local guides for each task. No extra model download.';
    get('guideColors').replaceChildren(...d.colors.map(color=>{
      const chip=document.createElement('span');chip.style.background=color;chip.title=color;return chip;
    }));
    get('guideStyleInfo').textContent=d.text||'Use existing branding and the style requested in the brief.';
    for(const g of guides) get('preview-'+g.key).textContent=guidance('',settings,'browse',g);
  }
  // Store only references to excerpts. Reopening a chat never searches with
  // a different draft or silently substitutes newly imported text.
  function excerptText(owner,refs){
    return refs.map(({name,line,start})=>{
      const text=name?(owner.references||[]).find(file=>file.name===name)?.text:owner.memory;
      const chunk=text?.split(/\r?\n/)[line]?.slice(start,start+480).trim();
      return chunk && (name?name+' · line '+(line+1)+'\n'+chunk:chunk);
    }).filter(Boolean).join('\n\n');
  }
  function refreshReferences(){
    const owner=project(),files=owner.references||[];
    get('referenceList').replaceChildren(...files.map(file=>{
      const row=document.createElement('div'),remove=document.createElement('button');
      row.className='actions-row';
      remove.textContent='Remove';
      remove.setAttribute('aria-label','Remove '+file.name);
      remove.onclick=()=>{
        if(owner!==project() || !confirm('Remove the stored copy of '+file.name+'? Your original file stays in place.')) return;
        forgetExcerpts(file.name);
        owner.references=files.filter(item=>item!==file);
        persist(true);refreshReferences();
      };
      row.append(document.createTextNode(file.name),remove);
      return row;
    }));
    // Rank short source excerpts by distinct matching words. No full document
    // leaves the library when a message, Enhance or a Swarm starts.
    const words=s=>new Set(s.toLowerCase().match(/[\p{L}\p{N}]{3,}/gu)||[]);
    const query=words(get('referenceQuery').value||guideContext.draft);
    const scored=[];
    for(const source of [{text:owner.memory||''},...files]){
      const lines=source.text.split(/\r?\n/);
      for(let i=0;i<lines.length;i++){
        for(let start=0;start<lines[i].length;start+=480){
          const chunk=lines[i].slice(start,start+480).trim();
          const score=[...words(chunk)].filter(w=>query.has(w) && !/^(?:the|and|this|for|with|make|from|that|you|are|our)$/.test(w)).length;
          if(score) scored.push({score,ref:{name:source.name||null,line:i,start}});
        }
      }
    }
    const choice=currentSelection();
    guideContext.refs=choice.notes?choice.refs:scored.sort((a,b)=>b.score-a.score).slice(0,3).map(x=>x.ref);
    const preview=excerptText(owner,guideContext.refs);
    get('notePreview').textContent=preview||'Type a keyword or open this panel with a draft to find related passages.';
    get('noteRow').hidden=!preview;
  }
  get('referenceQuery').oninput=()=>{
    if(currentSelection().notes) selectContext({refs:[]});
    refreshReferences();
  };
  get('pickReference').onclick=()=>get('referenceFile').click();
  get('referenceFile').onchange=async e=>{
    const file=e.target.files[0],context=guideContext;
    e.target.value='';
    if(!file || !context || !loaded) return;
    const status=get('referenceStatus'),owner=context.owner;
    status.textContent='';
    if(!/\.(md|txt)$/i.test(file.name) || file.size>131072) return status.textContent='Choose a Markdown or text file up to 128 KB.';
    try{
      const text=new TextDecoder('utf-8',{fatal:true}).decode(await file.arrayBuffer());
      if(!text.trim() || text.includes('\0')) throw Error();
      if(context!==guideContext || owner!==project() || context.session!==sessionKey()) return;
      const old=owner.references||[];
      if(old.length>=4) return status.textContent='Remove an existing reference before adding a fifth file.';
      if(old.some(f=>f.name===file.name)) return status.textContent='Remove the saved copy before importing this name again.';
      owner.references=[...old,{name:file.name,text}];
      if(JSON.stringify(book).length>3200000){
        owner.references=old;
        return status.textContent='The library is nearly full. Remove old references or pins first.';
      }
      persist(true);refreshReferences();
    }catch{status.textContent='Could not read that file as UTF-8 text.';}
  };
  function openGuides(){
    const owner=project(),draft=draftText(),settings=guideSettings(owner);
    guideContext={owner,draft,session:sessionKey()};
    get('guideProject').textContent=owner.name+' · Settings for new tasks';
    get('guideDepth').value=settings.depth;
    get('guideStyle').value=settings.style;
    currentSelection();
    bridge.postMessage({type:'lime-search-status'});
    get('guideOptions').open=false;
    for(const button of get('guideList').querySelectorAll('[aria-expanded=true]')) button.click();
    get('noteMatches').open=false;
    get('referenceQuery').value='';
    get('referenceStatus').textContent='';
    refreshReferences();
    renderGuide();show('guides');
    get('guide-'+(matchesFor(draft)[0]||guides[0]).key).focus({preventScroll:true});
  }
  get('openGuides').onclick=openGuides;
  get('guideDepth').onchange=get('guideStyle').onchange=()=>{
    if(!loaded || project()!==guideContext.owner) return show('');
    project().guideDepth=get('guideDepth').value;
    project().guideStyle=get('guideStyle').value;
    persist(true);renderGuide();
  };
  get('noteCheck').onchange=event=>{
    if(!inGuideChat()) return show('');
    selectContext({refs:event.target.checked?guideContext.refs:[]});
  };
