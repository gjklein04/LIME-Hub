// Only the embedded DSH page gets the LIME toolbar. All user-provided strings
// are inserted as text. DSH retains ownership of drafts, sending and approvals.
(() => {
  if (top !== self || !['localhost','127.0.0.1'].includes(location.hostname) || !window.chrome?.webview) return;
  const bridge = window.chrome.webview;
  // DSH's native directory flow accepts a path or null on cancellation.
  let pendingDirectory;
  window.__DSH_DIRECTORY_PICKER__ ??= {
    pick(){
      if(pendingDirectory) return Promise.resolve(null);
      return new Promise(resolve => {
        pendingDirectory = resolve;
        bridge.postMessage({type:'lime-folder'});
      });
    }
  };
  bridge.addEventListener('message', ({data}) => {
    if(data?.type !== 'lime-folder-result' || !pendingDirectory) return;
    const finish = pendingDirectory;
    pendingDirectory = null;
    finish(data.path || null);
    window.setTimeout(() => evaluatePointer(0), 60);
  });
  window.addEventListener('keydown', event => {
    if(event.ctrlKey && !event.altKey && !event.shiftKey && event.code==='KeyK'){
      event.preventDefault();
      event.stopImmediatePropagation();
      if(!event.repeat) bridge.postMessage({type:'lime-quick-commands'});
    }
  },true);
  // Keep DSH in its native small-screen / collapsed sidebar state at all window sizes,
  // and cleanly expand via DSH's own native toggle/opener after a deliberate ~300ms hover dwell.
  const OPEN_DWELL_MS = 300;
  const CLOSE_GRACE_MS = 250;
  const DRAWER_EDGE_PX = 14;
  const DRAWER_OPEN_SETTLE_MS = 350;

  let openTimer = null;
  let closeTimer = null;
  let autoCollapseTimer = null;
  let hoverOpened = false;
  let openedAt = 0;
  let programmaticToggle = false;
  let lastManualToggleAt = 0;
  let suppressHoverUntilLeave = false;
  let autoCollapseAttempts = 0;
  let lastPointer = null;
  let observedFrame = null;
  let frameObserver = null;

  function getFrame(){
    return document.querySelector('#root [class$="_frame"]:has(> [class$="_sidebarCol"])')
      || document.querySelector('#root [class$="_frame"]');
  }
  function getSidebarCol(frame){
    return frame?.querySelector(':scope > [class$="_sidebarCol"]') || null;
  }
  function getLeading(frame){
    return frame?.querySelector(':scope > [data-shell-leading]') || null;
  }
  function isCollapsed(frame){
    return !!frame?.hasAttribute('data-sidebar-collapsed');
  }
  function isDrawer(frame){
    return !!frame?.hasAttribute('data-sidebar-drawer');
  }
  function isClaudePeeking(frame){
    return !!frame?.hasAttribute('data-dsh-claude-sidebar-peek');
  }
  function isFocusMode(){
    return document.documentElement.hasAttribute('data-lime-focus');
  }
  function pointInRect(rect, x, y){
    return !!rect && rect.width > 0 && rect.height > 0 &&
      x >= rect.left && x <= rect.right && y >= rect.top && y <= rect.bottom;
  }
  function hasOpenFloatingOverlay(side){
    const overlays = document.querySelectorAll('[role="menu"],[data-menu-popup],[role="listbox"],[role="dialog"][aria-modal="true"]');
    for(const el of overlays){
      if(el.getAttribute('data-shortcut-modal') === 'sidebar') continue;
      if(side && el === side) continue;
      if(el.closest('[hidden]')) continue;
      if(el.getClientRects().length > 0) return true;
    }
    return false;
  }
  function hasFocusedSidebarInput(side){
    const active = document.activeElement;
    if(!side || !active || !side.contains(active)) return false;
    if(active instanceof HTMLInputElement || active instanceof HTMLTextAreaElement || active instanceof HTMLSelectElement) return true;
    return active instanceof HTMLElement && active.isContentEditable;
  }
  function findToggleButton(frame){
    return frame?.querySelector('[data-sidebar-toggle],[class$="_sidebarCol"] button[class*="_toggle"],[class$="_sidebarCol"] button[aria-label="Open sidebar"],[class$="_sidebarCol"] button[aria-label="Collapse sidebar"]') || null;
  }
  function findOpenerButton(frame){
    return frame?.querySelector('[data-sidebar-opener],[data-shell-leading] button') || null;
  }
  function clearOpenTimer(){
    if(openTimer !== null){ window.clearTimeout(openTimer); openTimer = null; }
  }
  function clearCloseTimer(){
    if(closeTimer !== null){ window.clearTimeout(closeTimer); closeTimer = null; }
  }
  function clearPeekStyle(frame){
    if(!frame) return;
    frame.removeAttribute('data-lime-sidebar-peek');
    frame.style.removeProperty('--lime-peek-columns');
  }
  function isPointerInOpenTrigger(frame, x, y){
    if(isDrawer(frame)){
      const leading = getLeading(frame);
      if(leading && pointInRect(leading.getBoundingClientRect(), x, y)) return true;
      const fr = frame.getBoundingClientRect();
      return fr.width > 0 && fr.height > 0 &&
        x >= fr.left && x <= fr.left + DRAWER_EDGE_PX && y >= fr.top && y <= fr.bottom;
    }
    const side = getSidebarCol(frame);
    return side ? pointInRect(side.getBoundingClientRect(), x, y) : false;
  }
  function isPointerKeepingOpen(frame, x, y){
    const side = getSidebarCol(frame);
    if(side && pointInRect(side.getBoundingClientRect(), x, y)) return true;
    if(isDrawer(frame) && Date.now() - openedAt < DRAWER_OPEN_SETTLE_MS){
      return isPointerInOpenTrigger(frame, x, y);
    }
    return false;
  }
  function clickNative(btn){
    if(!btn) return false;
    programmaticToggle = true;
    try { btn.click(); return true; }
    finally { programmaticToggle = false; }
  }
  function openNativeSidebar(frame){
    if(!frame || !isCollapsed(frame) || isFocusMode() || isClaudePeeking(frame)) return false;
    clearOpenTimer();
    clearCloseTimer();
    if(isDrawer(frame)){
      const opener = findOpenerButton(frame);
      if(!opener) return false;
      hoverOpened = true;
      openedAt = Date.now();
      return clickNative(opener);
    }
    const toggle = findToggleButton(frame);
    if(!toggle) return false;
    const cols = frame.style.getPropertyValue('grid-template-columns');
    if(cols) frame.style.setProperty('--lime-peek-columns', cols);
    frame.setAttribute('data-lime-sidebar-peek', 'open');
    hoverOpened = true;
    openedAt = Date.now();
    return clickNative(toggle);
  }
  function closeNativeSidebar(frame){
    clearOpenTimer();
    clearCloseTimer();
    if(!frame || isCollapsed(frame) || isClaudePeeking(frame)){
      hoverOpened = false;
      clearPeekStyle(frame);
      return;
    }
    const btn = isDrawer(frame)
      ? (findToggleButton(frame) || frame.querySelector('[data-sidebar-mask]'))
      : findToggleButton(frame);
    if(!btn) return;
    hoverOpened = false;
    clickNative(btn);
    window.setTimeout(() => {
      if(isCollapsed(frame)) clearPeekStyle(frame);
    }, 60);
  }
  function ensureCollapsedOnWide(frame){
    if(!frame || isFocusMode()) return;
    if(isCollapsed(frame)){
      autoCollapseAttempts = 0;
      hoverOpened = false;
      clearPeekStyle(frame);
      return;
    }
    if(isDrawer(frame)){
      clearPeekStyle(frame);
      return;
    }
    if(hoverOpened || isClaudePeeking(frame)) return;
    if(Date.now() - lastManualToggleAt < 500) return;
    const side = getSidebarCol(frame);
    if(hasOpenFloatingOverlay(side) || hasFocusedSidebarInput(side)) return;
    if(autoCollapseAttempts >= 3) return;
    const toggle = findToggleButton(frame);
    if(!toggle) return;
    autoCollapseAttempts++;
    clickNative(toggle);
    if(autoCollapseTimer !== null) window.clearTimeout(autoCollapseTimer);
    autoCollapseTimer = window.setTimeout(() => {
      autoCollapseTimer = null;
      ensureCollapsedOnWide(getFrame());
    }, 180);
  }
  function evaluatePointer(buttons){
    const frame = getFrame();
    if(!frame || isFocusMode()){
      clearOpenTimer();
      clearCloseTimer();
      return;
    }
    if(isClaudePeeking(frame)){
      clearOpenTimer();
      clearCloseTimer();
      clearPeekStyle(frame);
      hoverOpened = false;
      return;
    }
    const side = getSidebarCol(frame);
    if(isCollapsed(frame)){
      clearCloseTimer();
      const inTrigger = !!lastPointer && isPointerInOpenTrigger(frame, lastPointer.x, lastPointer.y);
      if(!inTrigger){
        suppressHoverUntilLeave = false;
        clearOpenTimer();
        return;
      }
      if(suppressHoverUntilLeave || buttons !== 0 || hasOpenFloatingOverlay(side)){
        clearOpenTimer();
        return;
      }
      if(openTimer === null){
        openTimer = window.setTimeout(() => {
          openTimer = null;
          const f = getFrame();
          if(!f || !isCollapsed(f) || isFocusMode() || isClaudePeeking(f) || suppressHoverUntilLeave || !lastPointer) return;
          if(!isPointerInOpenTrigger(f, lastPointer.x, lastPointer.y)) return;
          if(hasOpenFloatingOverlay(getSidebarCol(f))) return;
          openNativeSidebar(f);
        }, OPEN_DWELL_MS);
      }
      return;
    }
    clearOpenTimer();
    const keepOpen = buttons !== 0
      || !!pendingDirectory
      || (!!lastPointer && isPointerKeepingOpen(frame, lastPointer.x, lastPointer.y))
      || hasOpenFloatingOverlay(side)
      || hasFocusedSidebarInput(side);
    if(keepOpen){
      clearCloseTimer();
      return;
    }
    if(closeTimer === null){
      closeTimer = window.setTimeout(() => {
        closeTimer = null;
        const f = getFrame();
        if(!f || isCollapsed(f) || isClaudePeeking(f)) return;
        const s = getSidebarCol(f);
        if(!!pendingDirectory
          || (!!lastPointer && isPointerKeepingOpen(f, lastPointer.x, lastPointer.y))
          || hasOpenFloatingOverlay(s)
          || hasFocusedSidebarInput(s)) return;
        closeNativeSidebar(f);
      }, CLOSE_GRACE_MS);
    }
  }
  function syncFrameObserver(){
    const frame = getFrame();
    if(!frame) return;
    if(frame !== observedFrame){
      frameObserver?.disconnect();
      observedFrame = frame;
      autoCollapseAttempts = 0;
      frameObserver = new MutationObserver(() => {
        if(!observedFrame || !observedFrame.isConnected) return;
        if(isCollapsed(observedFrame)){
          clearPeekStyle(observedFrame);
          hoverOpened = false;
          autoCollapseAttempts = 0;
          clearCloseTimer();
          return;
        }
        if(isDrawer(observedFrame)){
          clearPeekStyle(observedFrame);
          return;
        }
        if(isClaudePeeking(observedFrame)){
          clearPeekStyle(observedFrame);
          clearOpenTimer();
          clearCloseTimer();
          hoverOpened = false;
          return;
        }
        ensureCollapsedOnWide(observedFrame);
      });
      frameObserver.observe(frame, {
        attributes: true,
        attributeFilter: ['data-sidebar-collapsed', 'data-sidebar-drawer', 'data-dsh-claude-sidebar-peek']
      });
    }
    ensureCollapsedOnWide(frame);
  }
  document.addEventListener('pointermove', e => {
    lastPointer = { x: e.clientX, y: e.clientY };
    evaluatePointer(e.buttons);
  }, { capture: true, passive: true });
  document.addEventListener('pointerdown', e => {
    clearOpenTimer();
    lastPointer = { x: e.clientX, y: e.clientY };
  }, true);
  document.addEventListener('pointerup', e => {
    lastPointer = { x: e.clientX, y: e.clientY };
    evaluatePointer(e.buttons);
  }, true);
  document.documentElement.addEventListener('pointerleave', () => {
    lastPointer = null;
    suppressHoverUntilLeave = false;
    clearOpenTimer();
    evaluatePointer(0);
  });
  window.addEventListener('blur', () => {
    clearOpenTimer();
  });
  document.addEventListener('focusout', () => {
    window.setTimeout(() => evaluatePointer(0), 60);
  }, true);
  document.addEventListener('click', e => {
    if(programmaticToggle) return;
    const target = e.target instanceof Element ? e.target : null;
    const isToggleControl = !!target?.closest('[data-sidebar-toggle],[data-sidebar-opener],[data-sidebar-mask]');
    if(isToggleControl){
      clearOpenTimer();
      clearCloseTimer();
      lastManualToggleAt = Date.now();
      const frame = getFrame();
      if(frame && !isCollapsed(frame)){
        hoverOpened = false;
        suppressHoverUntilLeave = true;
      } else if(frame && isCollapsed(frame)){
        hoverOpened = true;
        openedAt = Date.now();
        suppressHoverUntilLeave = false;
      }
      return;
    }
    window.setTimeout(() => evaluatePointer(0), 60);
  }, true);
  window.addEventListener('resize', () => {
    window.setTimeout(() => syncFrameObserver(), 80);
  }, { passive: true });
  const host = document.createElement('div');
  host.style.cssText = 'flex:none;min-width:0;position:relative;z-index:10';
  const root = host.attachShadow({mode:'open'});
  root.innerHTML = `
    <style>
      :host{font:13px/1.45 "Segoe UI",sans-serif;color:var(--lime-text,#eee);--line:var(--lime-border,#383839);--green:var(--lime-accent-bright,#4ade80)}
      *{box-sizing:border-box} [hidden]{display:none!important}
      .row{display:flex;align-items:center;gap:7px;flex-wrap:wrap}
      nav{padding:7px 12px 7px max(12px,var(--dsh-frame-leading-clearance,12px));border-bottom:1px solid var(--line)}
      button,select{font:inherit;color:inherit;border:1px solid var(--line);cursor:pointer;background:var(--lime-input,#232427);padding:6px 11px;border-radius:8px}
      button:hover,button:focus-visible,button[aria-expanded=true]{color:var(--green);border-color:var(--green)}
      nav button{background:transparent;font-weight:600;padding:4px 10px}
      svg{vertical-align:middle;stroke:var(--green);fill:none;stroke-width:1.5;margin-right:5px}
      aside{position:absolute;top:100%;right:6px;width:min(390px,calc(100% - 12px));max-height:calc(100dvh - 62px);overflow:auto;border:1px solid var(--line);border-radius:14px;background:var(--lime-surface,#171819);padding:15px;box-shadow:0 12px 35px #0004}
      header{display:flex;justify-content:space-between;align-items:center;font-size:16px;font-weight:600}
      header button{padding:1px 8px}p{margin:8px 0 12px;color:var(--lime-text-muted,#aaa)}
      .go{background:#21c568;color:#061b10;font-weight:650} .go:hover,.go:focus-visible{background:#54e891;color:#061b10}
      .graph{display:grid;grid-template-columns:1fr 1fr;gap:0 10px;text-align:center;padding:8px 0}
      .node{border:1px solid var(--line);border-radius:10px;padding:8px;background:var(--lime-input,#222);font-weight:600}
      .joint{grid-column:span 2;width:54%;justify-self:center}
      .links{grid-column:span 2;height:24px;width:100%;stroke:var(--green);margin:0}
      small{display:block;font-size:11px;font-weight:400;color:var(--lime-text-muted,#999)}
      .label{color:var(--green);font-size:11px;letter-spacing:1px;font-weight:650;text-transform:uppercase;margin:13px 0 5px}
      select{width:100%;margin-top:4px} .info{border-top:1px solid var(--line);margin-top:14px;padding-top:10px;overflow-wrap:anywhere}
      #notice{color:var(--green);font-size:12px;margin-top:8px}
      #copy{width:100%;height:115px;background:var(--lime-input);color:inherit}
      #members{display:grid;gap:4px;margin-top:6px}
      #mediaPrompt{margin:9px 0;width:100%;font:inherit;background:var(--lime-input);color:inherit;border:1px solid var(--line);border-radius:8px;padding:8px;resize:vertical}
      #source{max-width:100%;max-height:134px;border-radius:7px;display:block;margin:7px auto}
      #files,#job{overflow-wrap:anywhere;margin:6px 0}
      #strength{vertical-align:middle;accent-color:var(--green)}
      button:disabled{opacity:.5;cursor:wait}
    </style>
    <nav class="row" aria-label="LIME tools">
      <button id="session" title="New session" aria-label="New session in DSH">＋ New</button>
      <button id="folder" title="Add project folder" aria-label="Add project folder">Folder</button>
      <button id="swarm" aria-expanded="false"><svg width="17" height="17" viewBox="0 0 18 18"><circle cx="9" cy="4" r="2.5"/><circle cx="4" cy="14" r="2.5"/><circle cx="14" cy="14" r="2.5"/><path d="M8 6L5 12M10 6L13 12M6.5 14H11.5"/></svg>Swarm</button>
      <button id="comfy" aria-expanded="false"><svg width="17" height="17" viewBox="0 0 18 18"><rect x="1" y="2" width="16" height="14" rx="3"/><circle cx="6" cy="6.5" r="1.5"/><path d="M2 14l4-4 3 3 4-5 4 5"/></svg>ComfyUI</button>
    </nav>
    <aside hidden aria-label="Chat tools">
      <header><span id="title"></span><button id="close" aria-label="Close">×</button></header>
      <section id="agents">
        <div class="label">Execution plan</div>
        <div class="graph">
          <div class="node joint">Coordinator<small>Current chat model</small></div>
          <svg class="links" viewBox="0 0 300 24" preserveAspectRatio="none"><path d="M150 0V12H73V24 M150 12H227V24"/></svg>
          <div class="node">Planner<small>Propose a solution</small></div>
          <div class="node">Reviewer<small>Find risks and tests</small></div>
          <svg class="links" viewBox="0 0 300 24" preserveAspectRatio="none"><path d="M73 0V12H227V0 M150 12V24"/></svg>
          <div class="node joint">Synthesis<small>Verify and respond</small></div>
        </div>
        <p>Add the plan to your draft, then send it with your task. If DSH cannot delegate, the model is asked to do both passes itself.</p>
        <button class="go" id="plan">Add plan to chat</button>
        <div class="info"><div class="label">DSH activity</div><div id="activity"></div><div id="members"></div>
          <button id="details" hidden>Show turn details</button>
        </div>
      </section>
      <section id="studio">
        <div class="label">Local engine</div>
        <div id="queue" role="status">Checking ComfyUI…</div>
        <div class="label">Create & edit</div>
        <select id="media" aria-label="Media workflow">
          <option value="edit">Edit an image · FLUX Schnell</option>
          <option value="upscale">Resize 2× · Lanczos</option>
          <option value="rotate">Rotate 90° clockwise</option>
          <option value="mirror">Mirror horizontally</option>
          <option value="i2v">Image to video · Wan 2.1</option>
          <option value="t2v">Text to video · Wan 2.1</option>
          <option value="slides">Slideshow · MP4</option>
        </select>
        <p id="explain"></p>
        <div id="inputs">
          <button id="pick">Choose image or previous output…</button>
          <img id="source" alt="Selected source" hidden>
          <small id="files"></small>
        </div>
        <label id="amount">Change strength <input type="range" min="5" max="90" value="35" id="strength"> <output id="pct">35%</output></label>
        <select id="frames" aria-label="Video length" hidden>
          <option value="17">17 frames · ~1 second</option>
          <option value="33" selected>33 frames · ~2 seconds</option>
          <option value="65">65 frames · ~4 seconds</option>
          <option value="81">81 frames · ~5 seconds</option>
        </select>
        <textarea rows="2" id="mediaPrompt" aria-label="Media prompt" maxlength="4000"></textarea>
        <div class="row"><button class="go" id="run">Run workflow</button>
        <button id="setup">Check & install</button>
        <button id="editor">Full editor ↗</button></div>
        <div id="job" role="status"></div>
        <div class="info">
          <label for="action">Ask the ComfyUI bridge</label>
          <select id="action"></select>
          <p id="hint"></p>
          <button id="prepare">Add to chat</button>
        </div>
        <div id="recent" class="info"></div>
      </section>
      <div id="notice" role="status"></div><textarea id="copy" readonly hidden aria-label="Copy instructions"></textarea>
    </aside>`;
  const get = id => root.getElementById(id);
  const panel = root.querySelector('aside');
  function nativeAction(selector){
    show('');
    const frame = getFrame();
    const side = getSidebarCol(frame);
    const live = !isDrawer(frame) || !isCollapsed(frame);
    const action = live ? side?.querySelector(selector) : null;
    if(action){ action.click(); return; }
    openNativeSidebar(frame);
    window.setTimeout(() => {
      const button = getSidebarCol(getFrame())?.querySelector(selector);
      if(button) button.click();
      else { get('notice').textContent='Open the DSH sidebar to use this action.'; panel.hidden=false; }
    },260);
  }
  get('session').onclick = () => nativeAction('button[class*="_newSession"],button[aria-label="New session"]');
  get('folder').onclick = () => nativeAction('button[aria-label="Add workspace"],button[aria-label="添加工作区"],button[aria-keyshortcuts*="O" i]');
  const actions = [
    ['Generate an image','comfyui_generate_image','Describe the image, dimensions, seed and preferred model.'],
    ['Text to 3D','comfyui_text_to_3d','Describe the object, style and intended use.'],
    ['Image to 3D','comfyui_generate_3d','Provide the local input image path and desired detail.'],
    ['Reuse last workflow','comfyui_run_current','Uses the last executed local workflow, including one run by another client. Run your graph in the editor first.'],
    ['List models','comfyui_list_models','List available local models and their uses.'],
    ['Check status','comfyui_status','Check the local engine and available resources.'],
    ['Free ComfyUI VRAM','comfyui_free_vram','Unload ComfyUI models from GPU memory after pending work finishes.']
  ];
  for(const [label,tool] of actions) get('action').add(new Option(label,tool));
  const selected = () => actions[get('action').selectedIndex];
  get('action').onchange = () => { get('hint').textContent = selected()[2]; };
  get('action').onchange();
  let mode = '', timer, lastTurn;
  function activity(){
    const center = host.parentElement;
    if(!center) return;
    lastTurn = [...center.querySelectorAll('[data-turn-process-subagents]')].at(-1);
    const status = lastTurn
      ? 'Latest visible turn · ' + lastTurn.dataset.turnProcessSubagents + ' subagents · ' + (lastTurn.dataset.turnProcessToolCalls || '0') + ' tool calls'
      : 'No turn counters exposed by DSH.';
    get('activity').textContent = status;
    get('details').hidden = !lastTurn;
    get('members').replaceChildren();
    for(const member of document.querySelectorAll('[data-member-status]')){
      if(!member.getClientRects().length) continue;
      const entry = document.createElement('div');
      entry.textContent = (member.getAttribute('aria-label') || member.innerText.split('\n')[0]).slice(0,80) + ' · ' + member.dataset.memberStatus;
      get('members').append(entry);
    }
  }
  function update(){
    if (!host.isConnected || document.hidden) return;
    if(mode === 'swarm') activity();
    if(mode === 'comfy') bridge.postMessage({type:'lime-comfy-status'});
  }
  function show(next){
    clearInterval(timer);
    mode = next;
    panel.hidden = !next;
    get('notice').textContent = '';
    get('copy').hidden = true;
    get('title').textContent = next === 'swarm' ? 'LIME Swarm' : 'ComfyUI';
    get('agents').hidden = next !== 'swarm';
    get('studio').hidden = next !== 'comfy';
    for(const id of ['swarm','comfy']) get(id).setAttribute('aria-expanded', String(next===id));
    if(next){ update(); timer = setInterval(update,next==='swarm'?1500:5000); }
  }
  for(const id of ['swarm','comfy']) get(id).onclick = () => show(mode===id?'':id);
  get('close').onclick = () => show('');
  document.addEventListener('keydown', e => { if(mode && e.key==='Escape') show(''); });
  get('details').onclick = () => {
    show('');
    if(lastTurn?.isConnected){
      if(lastTurn.getAttribute('aria-expanded') === 'false') lastTurn.click();
      lastTurn.scrollIntoView({block:'center'});
    }
  };
  get('editor').onclick = () => bridge.postMessage({type:'lime-comfy-editor'});
  let count = 0;
  const descriptions = {
    edit:'Uses your image as the starting latent. Lower strength keeps it closer to the original. Saves a new copy.',
    upscale:'Double the image size without generating new content.',
    rotate:'Rotate the original pixels and save a new copy.',
    mirror:'Flip the original pixels left to right and save a new copy.',
    slides:'Select 2–12 images. One frame per second, in the order listed. Other frames fit the first image.',
    i2v:'Animate your source at 512 × 512. Requires Wan 2.1 I2V 14B, VAE, vision and text encoders.',
    t2v:'Generate 832 × 480 video. Requires Wan 2.1 T2V 1.3B, VAE and text encoder.'
  };
  get('media').onchange = () => {
    const m = get('media').value;
    get('explain').textContent = descriptions[m];
    get('inputs').hidden = m === 't2v';
    get('amount').hidden = m !== 'edit';
    get('frames').hidden = !['t2v','i2v'].includes(m);
    get('mediaPrompt').hidden = ['slides','upscale','rotate','mirror'].includes(m);
    get('mediaPrompt').placeholder = m==='edit'?'Describe the edited image…':'Describe the scene and motion…';
    get('job').textContent = '';
  };
  get('media').onchange();
  get('strength').oninput = () => get('pct').textContent = get('strength').value+'%';
  get('pick').onclick = () => bridge.postMessage({type:'lime-media-pick'});
  get('setup').onclick = () => bridge.postMessage({type:'lime-media-setup',mode:get('media').value});
  get('run').onclick = () => {
    const mode = get('media').value;
    const prompt = get('mediaPrompt').hidden ? '' : get('mediaPrompt').value.trim();
    if(mode!=='t2v' && (mode==='slides'?count<2:count!==1)){
      get('job').textContent = mode==='slides'?'Select at least two images.':'Select exactly one input image.';return;
    }
    if(!get('mediaPrompt').hidden && !prompt){get('mediaPrompt').focus();return;}
    get('run').disabled = true;
    get('job').textContent = 'Preparing local workflow…';
    bridge.postMessage({type:'lime-media-run',mode,prompt,strength:Number(get('strength').value)/100,frames:Number(get('frames').value)});
  };
  bridge.addEventListener('message', ({data}) => {
    if(data?.type === 'lime-media-files'){
      count = data.files.length;
      get('files').textContent = data.files.join(' · ');
      get('source').hidden = !data.preview;
      if(data.preview) get('source').src = data.preview;
      get('job').textContent = '';
      get('inputs').scrollIntoView({block:'nearest'});
      return;
    }
    if(data?.type === 'lime-media-result'){
      get('run').disabled = false;
      get('job').textContent = data.message;
      return;
    }
    if(data?.type !== 'lime-comfy-queue') return;
    const q = data.report;
    get('queue').textContent = q.online ? 'Online · '+q.running+' running · '+q.waiting+' queued'+(q.jobStatus?' · Last job: '+q.jobStatus:'') : 'Offline · Open editor to start ComfyUI';
    const recent = get('recent');
    recent.replaceChildren();
    recent.hidden = !q.recent?.length;
    if(!recent.hidden){
      recent.append('Recent outputs');
      for(const file of q.recent){
        const usable = q.images?.includes(file);
        const row = document.createElement(usable?'button':'small');
        row.textContent = usable?'Use '+file:file;
        if(usable) row.onclick = () => {
          if(get('media').value==='t2v'){get('media').value='i2v';get('media').onchange();}
          bridge.postMessage({type:'lime-media-recent',name:file});
        };
        recent.append(row);
      }
    }
  });
  function insert(prefix){
    const scope = host.parentElement?.querySelector('[class*="_composerStack"]') || host.parentElement;
    const input = [...(scope?.querySelectorAll('[contenteditable="true"],textarea') || [])]
      .find(el => el.getClientRects().length && !el.disabled && !el.readOnly);
    if(input){
      const read = () => input.value ?? input.innerText;
      if(read().includes(prefix)){ show(''); input.focus(); return; }
      input.focus();
      if(input instanceof HTMLTextAreaElement) input.setSelectionRange(0,0);
      else {
        const range = document.createRange();
        range.selectNodeContents(input);
        range.collapse(true);
        const sel = window.getSelection();
        sel.removeAllRanges(); sel.addRange(range);
      }
      // Use the editor's normal input event/undo path, never replace its DOM.
      document.execCommand('insertText',false,prefix+' ');
      if(read().includes(prefix)){
        show('');
        input.focus();
        if(input instanceof HTMLTextAreaElement) input.setSelectionRange(input.value.length,input.value.length);
        else window.getSelection()?.collapse(input,input.childNodes.length);
        return;
      }
    }
    get('notice').textContent = 'Copy these instructions into your chat draft.';
    get('copy').hidden = false;
    get('copy').value = prefix;
    get('copy').select();
  }
  get('plan').onclick = () => insert('LIME Swarm: For the task below, use two native DSH subagents if available and permitted. Give a read-only Planner the goal and a read-only Reviewer the same goal to independently identify risks and tests. No worker edits, external actions or nested delegation. Collect both results before synthesizing. If delegation is unavailable, label the response single-model and do both passes yourself. Report failures honestly. Only the coordinator may implement changes requested by me. Verify and summarize the outcome. Task:');
  get('prepare').onclick = () => {
    const [label,tool] = selected();
    insert('Use the local ComfyUI bridge tool '+tool+' for this request ('+label+'). If unavailable, explain what is missing. Do not substitute another workflow or cloud service. Report the actual result and any output paths.'+(get('action').selectedIndex<4?' Details:':''));
  };
  // Resolve only whole commands in the chat editor. Native DSH slash commands,
  // code blocks, IME composition and Shift+Enter remain under DSH control.
  const commands = {swarm:'swarm',comfyui:'comfy'};
  for (const [name,id] of Object.entries(commands)) get(id).title = 'Type /'+name+' and press Enter';
  window.addEventListener('keydown', event => {
    if(event.key !== 'Enter' || event.shiftKey || event.ctrlKey || event.altKey ||
        event.metaKey || event.isComposing || event.defaultPrevented || !host.isConnected) return;
    const editor = event.target.closest?.('textarea,[contenteditable="true"]');
    if(!editor || !host.parentElement.contains(editor) || !editor.closest('[class*="_composerStack"],[class*="_composerSeat"]')) return;
    const text = editor.value ?? editor.innerText;
    const match = /^[\u200B\s]*\/(swarm|comfyui)(?:[ \t]+|\s*$)/i.exec(text);
    if(!match) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    const id = commands[match[1].toLowerCase()];
    const trimEndLen = match[0].trimEnd().length;
    const length = trimEndLen + (match[0].length > trimEndLen && /[ \t]/.test(text[trimEndLen] || '') ? 1 : 0);
    if(editor instanceof HTMLTextAreaElement){
      editor.setSelectionRange(0,length);
      document.execCommand('delete',false);
      if(editor.value === text){
        const setter = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value')?.set;
        setter?.call(editor,text.slice(length));
        editor.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'deleteContentBackward'}));
      }
    } else {
      const walker = document.createTreeWalker(editor,NodeFilter.SHOW_TEXT);
      const range = document.createRange();
      let node = walker.nextNode(), remaining = length;
      if(node){
        range.setStart(node,0);
        while(node && remaining > node.length){ remaining -= node.length; node = walker.nextNode(); }
        if(node){
          range.setEnd(node,remaining);
          const sel = window.getSelection();
          sel.removeAllRanges(); sel.addRange(range);
          document.execCommand('delete',false);
        }
      }
    }
    show(id);
    if(id==='swarm' && text.slice(length).trim() && !(editor.value ?? editor.innerText).trimStart().toLowerCase().startsWith('/swarm'))
      get('plan').click();
  },true);
  function mount(){
    const center = document.querySelector('#root [class$="_centerCol"]');
    if(center && host.parentElement!==center) center.prepend(host);
    syncFrameObserver();
  }
  function start(){
    mount();
    new MutationObserver(() => {
      if(!host.isConnected || !observedFrame || !observedFrame.isConnected) mount();
      else if(observedFrame && !isCollapsed(observedFrame) && !hoverOpened && !isDrawer(observedFrame) && !isClaudePeeking(observedFrame))
        ensureCollapsedOnWide(observedFrame);
    }).observe(document.body,{subtree:true,childList:true});
  }
  if(document.readyState==='loading') document.addEventListener('DOMContentLoaded',start,{once:true});
  else start();
})();
