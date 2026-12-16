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
    window.setTimeout(evaluatePointer, 60);
  });
  window.addEventListener('keydown', event => {
    if(event.ctrlKey && !event.altKey && !event.shiftKey && event.code==='KeyK'){
      event.preventDefault();
      event.stopImmediatePropagation();
      if(!event.repeat) bridge.postMessage({type:'lime-quick-commands'});
    }
  },true);
  // Use the native DSH toggle. Pointer movement may dismiss the panel, never open it.
  const CLOSE_GRACE_MS = 2000;
  let closeTimer, observedFrame, frameObserver, lastPointer, dragging = false;
  const getFrame = () => document.querySelector('#root [class$="_frame"]:has(> [class$="_sidebarCol"])')
    || document.querySelector('#root [class$="_frame"]');
  const getSidebarCol = frame => frame?.querySelector(':scope > [class$="_sidebarCol"]');
  const isCollapsed = frame => frame?.hasAttribute('data-sidebar-collapsed');
  const isDrawer = frame => frame?.hasAttribute('data-sidebar-drawer');
  const isFocusMode = () => document.documentElement.hasAttribute('data-lime-focus');
  const findToggleButton = frame => frame?.querySelector('[data-sidebar-toggle]');
  function openNativeSidebar(frame){
    if(!frame || !isCollapsed(frame) || isFocusMode()) return;
    (isDrawer(frame) ? frame.querySelector('[data-sidebar-opener]') : findToggleButton(frame))?.click();
  }
  function stopCountdown(){
    clearTimeout(closeTimer);
    closeTimer = undefined;
  }
  function pointerInside(frame){
    const rect = getSidebarCol(frame)?.getBoundingClientRect();
    return rect && lastPointer && lastPointer.x >= rect.left && lastPointer.x < rect.right &&
      lastPointer.y >= rect.top && lastPointer.y < rect.bottom;
  }
  function evaluatePointer(){
    const frame = observedFrame;
    if(!frame?.isConnected || isCollapsed(frame) || isFocusMode() || dragging || pendingDirectory || pointerInside(frame)){
      stopCountdown();
      return;
    }
    // Keep a single deadline even while the mouse continues moving outside.
    if(closeTimer !== undefined) return;
    closeTimer = setTimeout(()=>{
      closeTimer = undefined;
      if(frame!==observedFrame || !frame.isConnected || isCollapsed(frame) || isFocusMode() ||
          dragging || pendingDirectory || pointerInside(frame)) return;
      const popup = document.querySelector('[role="menu"]:not([hidden]),[role="listbox"]:not([hidden]),[role="dialog"][aria-modal="true"]:not([data-shortcut-modal="sidebar"])');
      if(popup?.getClientRects().length){ evaluatePointer(); return; }
      (findToggleButton(frame) || frame.querySelector('[data-sidebar-mask]'))?.click();
    },CLOSE_GRACE_MS);
  }
  function syncFrameObserver(){
    const frame = getFrame();
    if(!frame || frame===observedFrame) return;
    frameObserver?.disconnect();
    stopCountdown();
    observedFrame = frame;
    let initial = true;
    function sync(){
      if(isCollapsed(frame) || isDrawer(frame)){
        frame.removeAttribute('data-lime-sidebar-peek');
        frame.style.removeProperty('--lime-peek-columns');
      }
      if(initial && !isCollapsed(frame) && !isDrawer(frame) && !isFocusMode()){
        const toggle = findToggleButton(frame);
        if(!toggle) return;
        initial=false;
        toggle.click();
        return;
      }
      initial=false;
      evaluatePointer();
    }
    frameObserver = new MutationObserver(sync);
    frameObserver.observe(frame,{attributes:true,attributeFilter:['data-sidebar-collapsed','data-sidebar-drawer']});
    sync();
    // The plugin may mount the toggle after the shell frame.
    if(initial) setTimeout(()=>{if(frame===observedFrame && initial) sync();},350);
  }
  document.addEventListener('click',e=>{
    const frame = observedFrame;
    if(!frame || !isCollapsed(frame) || isDrawer(frame) || !e.target.closest?.('[data-sidebar-toggle]')) return;
    // Keep the collapsed grid track while the expanded sidebar floats over the chat.
    const columns = frame.style.gridTemplateColumns || getComputedStyle(frame).gridTemplateColumns;
    if(columns && columns!=='none') frame.style.setProperty('--lime-peek-columns',columns);
    frame.setAttribute('data-lime-sidebar-peek','open');
  },true);
  for(const type of ['pointermove','pointerdown','pointerup','pointercancel']){
    document.addEventListener(type,e=>{
      dragging = e.buttons !== 0 && type!=='pointercancel';
      lastPointer = type==='pointercancel' ? null : {x:e.clientX,y:e.clientY};
      evaluatePointer();
    },{capture:true,passive:true});
  }
  function leaveWindow(){
    dragging=false;
    lastPointer=null;
    evaluatePointer();
  }
  window.addEventListener('blur',leaveWindow);
  window.addEventListener('resize',evaluatePointer,{passive:true});
  const bee = `<g stroke="#392b19" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round">
    <path d="M14 13C-1 14 0 1 8 3Q12 4 14 13ZM18 13C33 14 32 1 24 3Q20 4 18 13Z" fill="#e0f4ff"/>
    <path d="M14 26l2 4 2-4M13 8l-3-5m9 5 3-5" fill="none" stroke="#ae7922"/>
    <ellipse cx="16" cy="18" rx="8.5" ry="10" fill="#ffcb45"/>
    <path d="M8 15q8 3 16 0M9 22q7 3 14 0" fill="none" stroke-width="3.4"/>
    <ellipse cx="16" cy="10" rx="6.5" ry="5.5" fill="#392b19"/>
    <path d="M14 9v1m4-1v1" stroke="#fff" stroke-width="1.9"/>
  </g>`;
  const beeIcon = `<svg viewBox="0 0 32 32" aria-hidden="true">${bee}</svg>`;
  const host = document.createElement('div');
  host.style.cssText = 'flex:none;min-width:0;position:relative;z-index:10';
  const root = host.attachShadow({mode:'open'});
  root.innerHTML = `
    <style>
      :host{
        color-scheme:inherit;
        font-family:var(--dsw-font-family,"Segoe UI",system-ui,-apple-system,sans-serif);
        font-size:13px;
        line-height:1.45;
        color:var(--dsw-alias-label-primary,var(--lime-text,#eceef2));
        --bg-base:var(--dsw-alias-bg-base,transparent);
        --bg-panel:var(--lime-surface,#12151a);
        --bg-layer:var(--dsw-alias-bg-layer-2,var(--lime-input,#22252d));
        --bg-subtle:var(--lime-input,#191d24);
        --bg-input:var(--dsw-specific-input-major,var(--dsw-alias-bg-layer-2,var(--lime-input,#22252d)));
        --bg-hover:var(--dsw-alias-interactive-bg-hover,rgba(128,128,128,.14));
        --bg-active:var(--lime-accent-soft,rgba(34,197,94,.16));
        --line:var(--dsw-alias-border-l3,var(--lime-border,rgba(255,255,255,.1)));
        --line-strong:var(--dsw-alias-border-l2,var(--dsw-alias-border-l3,var(--lime-border,rgba(255,255,255,.14))));
        --active-line:var(--dsw-alias-button-ghost-active-border,var(--line-strong));
        --fg:var(--dsw-alias-label-primary,var(--lime-text,#eceef2));
        --fg-2:var(--dsw-alias-label-secondary,var(--lime-text-muted,#9aa3b2));
        --fg-3:var(--dsw-alias-label-tertiary,var(--dsw-alias-label-caption,var(--fg-2)));
        --accent:var(--lime-action,#16803e);
        --accent-hover:var(--lime-action-hover,#116633);
        --accent-fg:var(--lime-action-text,#fff);
        --sel-fill:var(--dsw-alias-appearance-selected-fill,var(--bg-active));
        --sel-line:var(--dsw-alias-appearance-selected-border,var(--accent));
        --r-sm:var(--dsw-radius-sm,6px);
        --r-md:var(--dsw-radius-md,8px);
        --r-lg:14px;
        --shadow:var(--dsw-elevation-panel,0 10px 30px rgba(0,0,0,.32));
        --focus:var(--dsw-focus-ring-color,var(--accent));
      }
      *{box-sizing:border-box}
      [hidden]{display:none!important}
      #status{padding:6px 15px;background:var(--bg-layer);display:flex;justify-content:space-between;align-items:center;color:var(--fg);font-size:12px}
      #dismiss{background:none;color:inherit;border:none;cursor:pointer}
      #projects textarea{width:100%;resize:vertical}
      #projects textarea,#projects .actions-row,#options .actions-row{margin:8px 0}
      #options select{margin-bottom:6px}
      #pins{font-size:13px;padding:6px 0;overflow-wrap:anywhere}
      #pins summary{padding:8px 0;cursor:pointer}
      #pins p{white-space:pre-wrap;max-height:180px;overflow:auto}
      #pins button{margin-right:6px}
      #more{margin-left:auto}
      .row{display:flex;align-items:center;gap:7px;flex-wrap:wrap}
      nav{
        padding:9px 14px 9px max(14px,var(--dsh-frame-leading-clearance,14px));
        background:var(--bg-base);
        border-bottom:.5px solid var(--line);
      }
      :host{container-type:inline-size}
      @container(max-width:682px){
        nav.row{gap:4px;padding-right:6px}
        nav.row button{padding-inline:7px;font-size:12px}
        nav.row button.chev{padding-inline:3px}
        nav.row #session,nav.row #folder{font-size:0;gap:0}
      }
      #more svg,#projectsBtn svg{display:none}
      @container(max-width:545px){
        nav.row #more,nav.row #projectsBtn{font-size:0;gap:0}
        nav.row #more svg,nav.row #projectsBtn svg{display:block}
      }
      nav button{
        height:28px;
        padding:0 9px;
        border:0;
        border-radius:var(--r-md);
        background:var(--bg-subtle);
        color:var(--fg-2);
        font:inherit;
        font-size:13px;
        font-weight:500;
        line-height:20px;
        display:inline-flex;
        align-items:center;
        gap:5px;
        cursor:pointer;
        transition:background-color .14s ease,color .14s ease,box-shadow .14s ease;
      }
      nav button:hover,nav button:focus-visible{
        color:var(--fg);
        background:var(--bg-hover);
        outline:none;
      }
      nav button[aria-expanded=true]{
        color:var(--fg);
        background:var(--bg-active);
        box-shadow:inset 0 0 0 1px var(--active-line);
      }
      nav svg{
        width:15px;
        height:15px;
        flex:none;
        stroke:currentColor;
        fill:none;
        stroke-width:1.6;
        stroke-linecap:round;
        stroke-linejoin:round;
      }
      .split{
        display:inline-flex;
        align-items:center;
        border-radius:var(--r-md);
      }
      .split>button:first-child{
        border-top-right-radius:0;
        border-bottom-right-radius:0;
        padding-right:7px;
      }
      .split>.chev{
        width:22px;
        padding:0;
        justify-content:center;
        border-top-left-radius:0;
        border-bottom-left-radius:0;
      }
      .split:hover>.chev:not([aria-expanded=true]){
        box-shadow:inset 1px 0 0 var(--line);
      }
      .split>.chev svg{width:12px;height:12px;stroke-width:1.8}
      aside{
        position:absolute;
        top:calc(100% + 6px);
        right:10px;
        width:min(392px,calc(100% - 20px));
        max-height:calc(100dvh - 68px);
        overflow:auto;
        border:.5px solid var(--line);
        border-radius:var(--r-lg);
        background:var(--bg-panel);
        backdrop-filter:var(--dsw-menu-backdrop-filter,none);
        padding:14px;
        box-shadow:var(--shadow);
        color:var(--fg);
        scrollbar-width:thin;
        scrollbar-color:var(--dsw-alias-scrollbar-bg-l2,var(--line-strong)) transparent;
      }
      aside::-webkit-scrollbar{width:6px;height:6px}
      aside::-webkit-scrollbar-thumb{background:var(--dsw-alias-scrollbar-bg-l2,var(--line-strong));border-radius:999px}
      aside::-webkit-scrollbar-thumb:hover{background:var(--dsw-alias-scrollbar-hover-l2,var(--fg-3))}
      aside button,aside select,aside textarea{
        font:inherit;
        color:var(--fg);
        border:.5px solid var(--line-strong);
        border-radius:var(--r-md);
        background:var(--bg-layer);
        transition:background-color .14s ease,border-color .14s ease,color .14s ease,box-shadow .14s ease;
      }
      aside button{
        height:30px;
        padding:0 11px;
        font-size:12.5px;
        font-weight:500;
        display:inline-flex;
        align-items:center;
        justify-content:center;
        gap:5px;
        cursor:pointer;
      }
      aside button:hover:not(:disabled){background:var(--bg-hover);border-color:var(--line-strong)}
      aside button:focus-visible,aside select:focus-visible,aside textarea:focus-visible{
        outline:none;
        border-color:var(--focus);
        box-shadow:0 0 0 2px var(--bg-active);
      }
      aside select{
        width:100%;
        height:32px;
        margin-top:4px;
        padding:0 9px;
        background:var(--bg-input);
        cursor:pointer;
      }
      aside select option{background:var(--bg-panel);color:var(--fg)}
      header{display:flex;justify-content:space-between;align-items:center;gap:8px;font-size:14px;font-weight:600;color:var(--fg)}
      header button{
        width:28px;
        height:28px;
        padding:0;
        border:0;
        background:transparent;
        color:var(--fg-2);
        font-size:17px;
        line-height:1;
      }
      header button:hover{background:var(--bg-hover);color:var(--fg)}
      p{margin:8px 0 11px;color:var(--fg-2);font-size:12.5px;line-height:1.45}
      .go{
        background:var(--dsw-alias-button-primary-fill,var(--accent));
        color:var(--accent-fg);
        border-color:transparent;
        font-weight:500;
      }
      .go:hover:not(:disabled),.go:focus-visible{
        background:var(--accent-hover);
        color:var(--accent-fg);
        border-color:transparent;
      }
      :host{--honey:#f9c65b;--cell:#20252c;--hive-line:#39434f;--warm:#352e1d;--pass:#123526}
      :host-context([data-lime-theme="light"]){--honey:#915609;--cell:#f5f7fa;--hive-line:#c9d0d7;--warm:#fff1c9;--pass:#e3f8ea}
      nav #swarm svg{width:19px;height:19px;stroke:none}
      #swarm[aria-expanded=true],#swarmMenu[aria-expanded=true]{background:var(--warm);color:var(--honey);box-shadow:none}
      #hive{
        top:0;right:auto;left:100%;width:var(--hive-width);height:var(--hive-height);
        max-height:none;border:0;border-left:1px solid var(--line);border-radius:0;
        box-shadow:none;padding:0 15px 16px;overscroll-behavior:contain;
      }
      #hive.floating{top:calc(100% + 5px);right:6px;left:auto;height:auto;max-height:calc(100dvh - 84px);
        border:1px solid var(--line-strong);border-radius:15px;box-shadow:var(--shadow);z-index:3}
      #hive header{position:sticky;top:0;z-index:1;background:var(--bg-panel);padding:13px 0 9px;gap:8px}
      #hive header svg{width:25px;height:25px}
      #hive header strong{flex:1;font-size:15px}
      #hive header button{border:0;background:var(--bg-layer);padding:0;width:27px;height:27px}
      #hive #swarmMode{height:33px;margin:0}
      #hive button:disabled{opacity:.48;cursor:default}
      #hive .actions-row{margin-top:11px}
      #hive .actions-row button{flex:1;padding:0 6px;white-space:nowrap;font-size:12px}
      #activity{display:flex;align-items:center;gap:7px;font-weight:600;margin:14px 0 2px;color:var(--fg)}
      #activity:before{content:"";width:7px;height:7px;border-radius:50%;background:var(--fg-3)}
      #activity[data-phase=live]:before{background:var(--honey);box-shadow:0 0 0 4px var(--warm)}
      #activity[data-phase=finished]:before{background:var(--accent)}
      #swarmGraph{margin:7px auto 0;max-width:282px}
      #swarmGraph>svg{display:block;width:100%;height:auto}
      .comb{fill:var(--cell);stroke:var(--hive-line);stroke-width:1.3}
      .worker text{fill:var(--fg-2);font:600 12px "Segoe UI",sans-serif;text-anchor:middle}
      .worker .mini{font-size:10.5px;font-weight:500;fill:var(--fg-3)}
      .worker.waiting use{filter:grayscale(1);opacity:.45}
      .worker.seen .comb{stroke:var(--accent);fill:var(--pass)}
      .worker.seen .mini{fill:var(--lime-link,var(--accent))}
      .worker.active .comb{stroke:var(--honey);stroke-width:2.4;fill:var(--warm)}
      .worker.active text{fill:var(--honey)}
      .worker.active use{transform-box:fill-box;transform-origin:center;animation:drift 1.6s ease-in-out infinite}
      .transfer{fill:none;stroke:var(--hive-line);stroke-width:2;stroke-linecap:round;stroke-linejoin:round}
      .transfer.waiting .link{stroke-dasharray:3 5}
      .transfer.seen{stroke:var(--lime-link,var(--accent))}
      .transfer.active{stroke:var(--honey);stroke-width:2.6}
      .transfer.active .link{stroke-dasharray:6 5;animation:handoff .75s linear infinite}
      @keyframes handoff{to{stroke-dashoffset:-22}}
      @keyframes drift{50%{transform:translateY(-2px) rotate(-6deg)}}
      @media(prefers-reduced-motion:reduce){.worker.active use,.transfer.active .link{animation:none}}
      #transition{display:block;text-align:center;font-size:12px;color:var(--fg-2);margin:6px 0}
      #handoffs{margin:10px 0;border-top:1px solid var(--line);padding-top:10px;color:var(--fg-2);font-size:12px}
      #handoffs summary{cursor:pointer;font-weight:500}
      #handoffs ol{list-style:none;margin:7px 0;padding:0}
      #handoffs li{display:flex;justify-content:space-between;gap:8px;padding:3px 0}
      #handoffs time{font-variant-numeric:tabular-nums;color:var(--fg-3)}
      #swarmHint{margin-top:2px}
      #hive:not(.floating) #minHive{display:none}
      #hiveRibbon{display:flex;align-items:center;gap:10px;background:var(--warm);color:var(--honey);
        border:0;border-bottom:1px solid var(--line);font:inherit;width:100%;padding:7px 14px;cursor:pointer}
      #hiveRibbon svg{width:20px;height:20px}
      #hiveRibbon span{flex:1;text-align:left}
      small{display:block;font-size:11.5px;font-weight:400;color:var(--fg-2)}
      .label{color:var(--fg-3);font-size:11.5px;letter-spacing:.02em;font-weight:500;margin:12px 0 4px}
      .info{border-top:.5px solid var(--line);margin-top:12px;padding-top:10px;overflow-wrap:anywhere}
      #activity,#queue{font-size:12.5px;color:var(--fg-2)}
      #notice{color:var(--accent);font-size:12px;margin-top:8px}
      #copy{width:100%;height:110px;margin-top:6px;padding:8px;background:var(--bg-input);color:var(--fg);resize:vertical}
      #members{display:grid;gap:4px;margin-top:6px;font-size:12px;color:var(--fg-2)}
      #details{margin-top:8px}
      #mediaPrompt{margin:9px 0;width:100%;background:var(--bg-input);color:var(--fg);padding:8px;resize:vertical}
      #source{max-width:100%;max-height:134px;border-radius:var(--r-sm);display:block;margin:7px auto}
      #files,#job{overflow-wrap:anywhere;margin:6px 0;font-size:12px;color:var(--fg-2)}
      #amount{display:flex;align-items:center;gap:6px;font-size:12.5px;color:var(--fg-2);margin:6px 0}
      #strength{vertical-align:middle;accent-color:var(--accent)}
      #recent{display:grid;gap:6px;font-size:12px;color:var(--fg-2)}
      .actions-row{display:flex;align-items:center;gap:6px;flex-wrap:wrap}
      button:disabled{opacity:.5;cursor:wait}
    </style>
    <nav class="row" aria-label="LIME tools">
      <button id="session" title="New session" aria-label="New session in DSH"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.2v9.6M3.2 8h9.6"/></svg>New</button>
      <button id="folder" title="Add project folder" aria-label="Add project folder"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2.2 4.3A1.3 1.3 0 0 1 3.5 3h2.8l1.4 1.5h4.8a1.3 1.3 0 0 1 1.3 1.3v5.9a1.3 1.3 0 0 1-1.3 1.3h-9a1.3 1.3 0 0 1-1.3-1.3z"/></svg>Folder</button>
      <span class="split">
        <button id="swarm" aria-expanded="false" aria-controls="hive" title="Start Swarm and follow the roles">${beeIcon}Swarm</button>
        <button id="swarmMenu" class="chev" aria-expanded="false" aria-label="Swarm pipeline and presets" title="Swarm pipeline &amp; presets"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4.5 6.2L8 9.8l3.5-3.6"/></svg></button>
      </span>
      <span class="split">
        <button id="comfy" title="Send a prompt to choose a ComfyUI workflow together"><svg viewBox="0 0 16 16" aria-hidden="true"><rect x="2" y="2.8" width="12" height="10.4" rx="2.2"/><circle cx="5.7" cy="6.2" r="1.1"/><path d="M2.6 11.7l3.1-3.1 2.2 2.1 2.9-3.5 2.6 3.5"/></svg>ComfyUI</button>
        <button id="comfyMenu" class="chev" aria-expanded="false" aria-label="ComfyUI workflows and queue" title="ComfyUI workflows, queue &amp; editor"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4.5 6.2L8 9.8l3.5-3.6"/></svg></button>
      </span>
      <button id="projectsBtn" title="Projects" aria-label="Projects"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 2h5v5H2zM9 2h5v5H9zM2 9h5v5H2zM9 9h5v5H9z"/></svg>Projects</button>
      <button id="answer" hidden title="Stop generating and ask for a short final answer">Answer now</button>
      <button id="more" aria-label="Chat tools" title="Chat tools · Loop protection, voice, code and conversation actions"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 5h3m3 0h6M2 11h6m3 0h3"/><circle cx="6.5" cy="5" r="1.5"/><circle cx="9.5" cy="11" r="1.5"/></svg>Chat tools</button>
    </nav>
    <div id="status" hidden role="status"><span id="statusText"></span><button id="dismiss" aria-label="Dismiss">×</button></div>
    <button id="hiveRibbon" hidden>${beeIcon}<span></span>View graph ↗</button>
    <aside id="hive" aria-label="Swarm activity" hidden>
      <header>${beeIcon}<strong>Swarm</strong>
        <button id="minHive" aria-label="Minimize Swarm">−</button>
        <button id="closeHive" aria-label="Close Swarm panel" title="Close panel and keep Chat running">×</button>
      </header>
      <select id="swarmMode" aria-label="Swarm mode">
        <option value="full">Full build</option>
        <option value="plan">Plan &amp; review · Read only</option>
        <option value="debug">Debug &amp; fix</option>
      </select>
      <div id="activity" role="status"></div>
      <small id="swarmHint"></small>
      <div id="swarmGraph"></div>
      <span id="transition"></span>
      <div class="actions-row">
        <button id="resumeSwarm" hidden>Resume in draft</button>
        <button id="plan">Add plan to draft</button>
        <button id="swarmKick" class="go">Ask in chat</button>
        <button id="cancelSwarm" hidden>Stop turn</button>
      </div>
      <details id="handoffs" hidden>
        <summary>Handoff history</summary>
        <ol></ol>
      </details>
      <div id="members"></div>
      <button id="details" hidden>Show turn details</button>
      <small>One model, sequential roles. Progress follows the headings in Chat.</small>
    </aside>
    <aside id="drawer" hidden aria-label="Chat tools">
      <header><span id="title"></span><button id="close" aria-label="Close">×</button></header>
      <section id="projects" hidden>
        <div class="label">Local project</div>
        <select id="project" aria-label="Current project"></select>
        <div class="actions-row"><button id="addProject">New project</button><button id="removeProject">Delete</button><button id="projectFolder">Open folder</button></div>
        <select id="projectModel" aria-label="Preferred Strata model"><option value="">Follow running model</option></select>
        <div class="actions-row"><button id="loadProject">Load model</button><button id="projectFiles">Add file paths</button></div>
        <textarea id="instructions" rows="3" maxlength="8000" placeholder="Instructions and preferred tools" aria-label="Project instructions"></textarea>
        <textarea id="memory" rows="3" maxlength="8000" placeholder="Notes, file paths and decisions to remember" aria-label="Project notes"></textarea>
        <p>Notes and file paths stay on this PC until you add context and send. Attach file contents separately.</p>
        <div class="actions-row"><button id="context" class="go">Add context</button><button id="restoreDraft">Restore draft</button></div>
        <div class="label">Pinned chats</div>
        <div class="actions-row"><button id="pin">Pin visible chat</button><button id="export">Export Markdown</button></div>
        <textarea rows="1" id="searchPins" placeholder="Search this project…" aria-label="Search pins"></textarea>
        <div id="pins"></div>
      </section>
      <section id="options" hidden>
        <div class="label">Repeated thinking</div>
        <select id="sensitivity" aria-label="Loop protection">
          <option value="3">Stop after 3 repeats · Recommended</option>
          <option value="4">Stop after 4 repeats</option>
          <option value="0">Off</option>
        </select>
        <select id="retries" aria-label="Direct answer attempts">
          <option value="1">Ask for a direct answer once</option><option value="2">Try up to twice</option><option value="0">Stop only</option>
        </select>
        <p>Checks visible thinking in the active chat. Only retries with Strata and an empty draft. Repeated tool failures stop for review. Strata Loop adapters are separate.</p>
        <div class="label">Conversation</div>
        <div class="actions-row"><button id="editLast">Edit last prompt</button><button id="retryLast">Retry answer</button><button id="branch">Branch</button></div>
        <div class="actions-row"><button id="dictate">Dictate</button><button id="listen">Read answer</button><button id="silence">Stop voice</button></div>
        <div class="label">Code in the last answer</div>
        <select id="snippets" aria-label="Select code block"></select>
        <div class="actions-row"><button id="copyCode">Copy code</button><button id="saveCode">Save code</button></div>
        <div class="label">Privacy</div>
        <label><input type="checkbox" id="drafts"> Keep text drafts on this PC</label>
        <p>Restore drafts in Projects. Attached files are excluded.</p>
      </section>
      <section id="studio">
        <div class="label">Local engine</div>
        <div id="queue" role="status">Checking ComfyUI…</div>
        <div class="label">Create & edit</div>
        <select id="media" aria-label="Media workflow">
          <option value="edit">Edit an image · FLUX Schnell</option>
          <option value="upscale">Resize 2× · Lanczos</option>
          <option value="cutout">Remove solid background · Local PNG</option>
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
        <div class="actions-row"><button class="go" id="run">Run workflow</button>
        <button id="setup">Check & install</button>
        <button id="editor">Full editor ↗</button></div>
        <div id="job" role="status"></div>
        <div class="info">
          <label class="label" for="action" style="display:block;margin-top:0">Ask the ComfyUI bridge</label>
          <select id="action"></select>
          <p id="hint"></p>
          <button id="prepare">Add to chat</button>
        </div>
        <div id="recent" class="info"></div>
      </section>
      <div id="notice" role="status"></div><textarea id="copy" readonly hidden aria-label="Copy instructions"></textarea>
    </aside>`;
  const get = id => root.getElementById(id);
  const panel = get('drawer');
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
  const swarmPresets = {
    full: {
      title: 'Full Build Swarm',
      steps: [
        { role: 'coordinator', isFinal: false, name: 'Coordinator', desc: 'Define scope & acceptance criteria' },
        { role: 'planner', isFinal: false, name: 'Planner', desc: 'Inspect files & map implementation' },
        { role: 'builder', isFinal: false, name: 'Builder', desc: 'Implement changes step by step' },
        { role: 'reviewer', isFinal: false, name: 'Reviewer', desc: 'Audit diffs, risks & verification' },
        { role: 'corrector', isFinal: false, name: 'Corrector', desc: 'Address review findings and recheck changes' },
        { role: 'summary', isFinal: true, name: 'Summary', desc: 'Summarize verified results' }
      ],
      prompt: 'LIME Swarm (Full Build — Local Sequential): Run strictly ONE role at a time in sequence — do NOT launch parallel subagents or concurrent tool calls, because this PC runs a single local GPU model. Follow these exact sections in order, passing concrete findings forward to the next role: 1) ### [Coordinator — Scope] define scope, constraints, and acceptance criteria; 2) ### [Planner] inspect relevant files and write a step-by-step plan; 3) ### [Builder] implement the planned changes cleanly; 4) ### [Reviewer — Risks & Verification] review diffs for bugs, edge cases, regressions, and run verification checks; 5) ### [Corrector] fix any issues Reviewer flagged and re-verify, or report that no correction is needed; 6) ### [Coordinator — Final Summary] summarize results, evidence, and any failures honestly. Task:'
    },
    plan: {
      title: 'Plan & Review (Read-Only)',
      steps: [
        { role: 'coordinator', isFinal: false, name: 'Coordinator', desc: 'Frame goal & constraints (read-only)' },
        { role: 'planner', isFinal: false, name: 'Planner', desc: 'Inspect codebase & propose plan' },
        { role: 'reviewer', isFinal: false, name: 'Reviewer', desc: 'Find risks, gaps & test plan' },
        { role: 'summary', isFinal: true, name: 'Summary', desc: 'Reconcile findings & final plan' }
      ],
      prompt: 'LIME Swarm (Plan & Review — Local Sequential, Read-Only): Run strictly ONE role at a time in sequence — do NOT launch parallel subagents or concurrent tool calls, because this PC runs a single local GPU model. Stay strictly read-only (no file edits or external actions). Follow these exact sections in order, passing concrete findings forward: 1) ### [Coordinator — Scope] define scope, constraints, and review criteria; 2) ### [Planner] inspect the codebase and propose a concrete solution with file references; 3) ### [Reviewer — Risks & Verification] independently challenge the proposal for risks, edge cases, and verification tests; 4) ### [Coordinator — Final Summary] reconcile both passes into an actionable recommendation and report any uncertainties honestly. Task:'
    },
    debug: {
      title: 'Debug & Fix Swarm',
      steps: [
        { role: 'coordinator', isFinal: false, name: 'Coordinator', desc: 'Triage symptom & repro criteria' },
        { role: 'investigator', isFinal: false, name: 'Investigator', desc: 'Isolate root cause with evidence' },
        { role: 'fixer', isFinal: false, name: 'Fixer', desc: 'Apply minimal targeted fix' },
        { role: 'verifier', isFinal: false, name: 'Verifier', desc: 'Re-test & check for regressions' },
        { role: 'summary', isFinal: true, name: 'Summary', desc: 'Confirm fix & summarize outcome' }
      ],
      prompt: 'LIME Swarm (Debug & Fix — Local Sequential): Run strictly ONE role at a time in sequence — do NOT launch parallel subagents or concurrent tool calls, because this PC runs a single local GPU model. Follow these exact sections in order, passing concrete findings forward: 1) ### [Coordinator — Scope] triage the symptom and define reproduction and success criteria; 2) ### [Investigator] inspect code, logs, and behavior to isolate the verified root cause with evidence; 3) ### [Fixer] implement the minimal targeted fix for the confirmed root cause; 4) ### [Verifier] run tests/repro checks to verify the fix and catch regressions; 5) ### [Coordinator — Final Summary] resolve any issues Verifier flagged, confirm final verification evidence, and report any failures honestly. Task:'
    }
  };
  // All labels inserted into SVG come from these static presets. Only the role
  // index is derived from a response. A heading does not guarantee success.
  const ROLE_HEADING_RE = /^\s*(?:#{1,6}\s*)?(?:\*{1,2}\s*)?\[?(Coordinator|Planner|Builder|Reviewer|Corrector|Investigator|Fixer|Verifier|Summary)(?:\s*[—–:\-]\s*([^\]]+))?\]?(?:\s*\*{1,2})?\s*:?\s*$/i;
  function currentSwarmPreset(){
    return swarmPresets[get('swarmMode').value] || swarmPresets.full;
  }
  const hive = get('hive'), ribbon = get('hiveRibbon');
  let hiveOpen=false, hiveTimer, hiveLayout, hiveObserver, lastTurn, mode='', timer;
  let monitoredSession='', history=[], lastGraph='', lastStatus='', baseline=new WeakSet();
  function resetRun(ignoreOld=false){
    history=[];
    monitoredSession=sessionKey();
    lastGraph=lastStatus='';
    baseline=new WeakSet(ignoreOld ? conversation()?.querySelectorAll('[data-chat-flow-kind="assistant-step"]') || [] : []);
  }
  function resizeHive(){
    const center=host.parentElement;
    if(!center) return;
    const width=center.clientWidth;
    const docked=hiveOpen && width>=740;
    const size=Math.min(320,Math.max(268,Math.round(width*.31)),width-12);
    center.style.setProperty('--lime-hive-space',docked ? size+'px' : '0px');
    host.style.setProperty('--hive-width',size+'px');
    host.style.setProperty('--hive-height',center.clientHeight+'px');
    hive.classList.toggle('floating',!docked);
    if(docked && hiveOpen){hive.hidden=false;ribbon.hidden=true;}
  }
  function setHive(open){
    hiveOpen=open;
    clearTimeout(hiveTimer);
    hiveTimer=undefined;
    hiveObserver?.disconnect();
    hiveLayout?.disconnect();
    hive.hidden=!open;
    ribbon.hidden=true;
    get('swarmMenu').setAttribute('aria-expanded',String(open));
    get('swarm').setAttribute('aria-expanded',String(open));
    resizeHive();
    if(!open) return;
    show('');
    hiveLayout=new ResizeObserver(resizeHive);
    hiveLayout.observe(host.parentElement,{box:'border-box'});
    activity();
    // Streamed tokens can arrive faster than a paint. Coalesce updates and
    // leave a quiet conversation idle. The panel is in a separate shadow tree.
    hiveObserver=new MutationObserver(()=>{
      if(hiveTimer!==undefined) return;
      hiveTimer=setTimeout(()=>{hiveTimer=undefined;activity();},180);
    });
    hiveObserver.observe(host.parentElement,{
      childList:true,characterData:true,subtree:true,attributes:true,
      attributeFilter:['data-conversation-session','data-member-status','data-turn-process-tool-calls','hidden','aria-label']
    });
  }
  function minimizeHive(){
    if(!hiveOpen || !hive.classList.contains('floating')) return;
    hive.hidden=true;
    ribbon.hidden=false;
  }
  document.addEventListener('visibilitychange',activity);
  get('minHive').onclick=minimizeHive;
  get('closeHive').onclick=()=>setHive(false);
  ribbon.onclick=()=>setHive(true);
  function scanTranscriptRoles(body){
    const steps=currentSwarmPreset().steps;
    const found=[];
    let user,latest;
    for(const row of body?.querySelectorAll('[data-message-bubble],[data-chat-flow-kind="assistant-step"]') || []){
      if(row.hasAttribute('data-message-bubble')){
        user=row;
        if(/^(Start LIME Swarm|LIME Swarm \()/i.test(row.textContent.trim())) found.length=0;
        continue;
      }
      if(baseline.has(row) || row.dataset.chatGroupPart==='reasoning' || row.closest('[hidden]')) continue;
      for(const el of row.querySelectorAll('h1,h2,h3,h4,h5,h6,p,li')){
        if(el.closest('[data-tool],[data-variant="think"],pre,code,blockquote,[hidden]') ||
           el.matches('li:has(> p),li:has(> h3)') || el.querySelector('code')) continue;
        const text=el.textContent.trim();
        if(text.length>125 || (!el.matches('h1,h2,h3,h4,h5,h6') && !text.startsWith('[') && !text.startsWith('#'))) continue;
        const match=ROLE_HEADING_RE.exec(text);
        if(!match) continue;
        const role=match[1].toLowerCase();
        const final=role==='summary' || (role==='coordinator' && /final|summary|synth/i.test(match[2]||''));
        const index=final ? steps.length-1 : steps.findIndex(s=>s.role===role);
        if(index<0) continue;
        if(index===0 && found.some(e=>e.index===0)) found.length=0;
        if(found.at(-1)?.index!==index) found.push({index,role:steps[index].name,el});
        latest=user;
      }
    }
    return {found,current:latest===user};
  }
  function renderSwarmGraph(steps,live,finished){
    const key=[get('swarmMode').value,live,finished,...history.map(e=>e.index)].join(':');
    if(key===lastGraph) return;
    lastGraph=key;
    const current=history.at(-1)?.index;
    const previous=history.at(-2)?.index;
    const point=i=>[i%2 ? 215 : 71,57+i*60];
    const seen=new Set(history.map(e=>e.index));
    const edges=new Set(steps.slice(1).map((_,i)=>i+'-'+(i+1)));
    const traversed=new Set();
    history.slice(1).forEach((e,i)=>{
      const link=history[i].index+'-'+e.index;
      edges.add(link);
      traversed.add(link);
    });
    let svg='<defs><g id="workerBee">'+bee+'</g></defs>';
    for(const pair of edges){
      const [from,to]=pair.split('-').map(Number);
      const [x,y]=point(from),[u,v]=point(to);
      const active=live && from===previous && to===current;
      const state=active?'active':traversed.has(pair)?'seen':'waiting';
      const dx=u-x,dy=v-y;
      const length=Math.hypot(dx,dy);
      const angle=Math.atan2(dy,dx)*180/Math.PI;
      const tip=length-55;
      // Route skipped roles along the outside lane.
      let shape='<g transform="translate('+x+' '+y+') rotate('+angle+')"><path class="link" d="M55 0H'+tip+'"/><path d="M'+(tip-7)+' -5l7 5-7 5"/></g>';
      if(Math.abs(to-from)>1){
        const rail=x<140?7:279;
        const start=x<140?x-49:x+49;
        const end=u<140?u-50:u+50;
        const dir=u<140?-1:1;
        const mid=(v+y)/2;
        const path=x===u ? 'H'+rail+'V'+v : 'H'+rail+'V'+mid+'H'+(286-rail)+'V'+v;
        shape='<path class="link" d="M'+start+' '+y+path+'H'+end+'"/><path d="M'+(end+dir*6)+' '+(v-4)+'l'+(-dir*6)+' 4 '+(dir*6)+' 4"/>';
      }
      svg+='<g class="transfer '+state+'" data-handoff="'+pair+'">'+shape+'</g>';
    }
    steps.forEach((step,i)=>{
      const [x,y]=point(i);
      const state=live && current===i ? 'active' : seen.has(i)?'seen':'waiting';
      const label=state==='active'?'Working':state==='waiting'?'Waiting':i===current && !finished?'Last seen':i===current?'Reported':'Passed on';
      svg+='<g class="worker '+state+'" data-role="'+step.role+'" transform="translate('+x+' '+y+')">'+
        '<title>'+step.name+' · '+label+'</title>'+
        '<path class="comb" d="M-5 -53Q0 -56 5 -53L44 -31Q49 -28 49 -22V22Q49 28 44 31L5 53Q0 56 -5 53L-44 31Q-49 28 -49 22V-22Q-49 -28 -44 -31Z"/>'+
        '<use href="#workerBee" x="-14" y="-36" width="28" height="28"/>'+
        '<text y="10">'+step.name+'</text><text class="mini" y="25">'+label+'</text></g>';
    });
    get('swarmGraph').innerHTML='<svg viewBox="0 0 286 '+(114+60*(steps.length-1))+'" role="img" aria-label="Sequential Swarm progress">'+svg+'</svg>';
    const list=get('handoffs').querySelector('ol');
    list.replaceChildren();
    for(const [i,entry] of history.entries()){
      const row=document.createElement('li');
      const time=document.createElement('time');
      time.textContent=entry.time || 'Earlier';
      row.append((i ? history[i-1].role+' → ' : '')+entry.role,time);
      list.prepend(row);
    }
    get('handoffs').hidden=!history.length;
    get('transition').textContent=previous===undefined ? '' : steps[previous].name+' → '+steps[current].name;
  }
  function activity(){
    if(!hiveOpen || !host.isConnected || document.hidden) return;
    const body=conversation();
    if(monitoredSession!==sessionKey()) resetRun();
    const {found,current}=scanTranscriptRoles(body);
    const busy=!!stopButton();
    const steps=currentSwarmPreset().steps;
    const now=new Date().toLocaleTimeString([], {hour12:false});
    history=found.map((e,i)=>{
      const saved=history.find(h=>h.el===e.el && h.index===e.index) || (history[i]?.index===e.index ? history[i] : null);
      return {...e,time:saved?.time ?? (busy && current && i===found.length-1 ? now : '')};
    });
    const latest=history.at(-1);
    const live=!!latest && current && busy;
    const finished=!busy && latest?.index===steps.length-1;
    renderSwarmGraph(steps,live,finished);
    lastTurn=Array.from(body?.querySelectorAll('[data-turn-process-subagents]')||[]).at(-1);
    const status=live ? latest.role+' is working' : busy ? 'Waiting for a role update' :
      finished ? 'Summary received' : latest ? 'Last seen · '+latest.role : 'Waiting for a task';
    const hint=live ? steps[latest.index].desc : finished ? 'Review the final response in Chat.' :
      latest && !busy ? 'Turn ended. Review the last step in Chat.' : 'Role headings will light up the graph.';
    const members=Array.from(body?.querySelectorAll('[data-member-status]')||[]).map(el=>
      (el.getAttribute('aria-label')||el.textContent).slice(0,70)+' · '+el.dataset.memberStatus);
    const key=[status,hint,!!lastTurn,lastTurn?.dataset.turnProcessToolCalls,...members].join('|');
    if(key===lastStatus) return;
    lastStatus=key;
    get('activity').textContent=status;
    get('activity').dataset.phase=live?'live':finished?'finished':'idle';
    get('swarmHint').textContent=hint;
    ribbon.querySelector('span').textContent='Swarm · '+status;
    get('cancelSwarm').hidden=get('cancelSwarm').disabled=!busy;
    get('resumeSwarm').hidden=busy || !latest || finished;
    get('plan').hidden=busy || !get('resumeSwarm').hidden;
    get('swarmKick').hidden=busy;
    get('swarmMode').disabled=busy;
    get('details').hidden=!lastTurn;
    if(lastTurn) get('details').textContent='Turn details · '+(lastTurn.dataset.turnProcessToolCalls || '0')+' tool calls';
    get('members').textContent=members.join(' · ');
  }
  get('swarmMode').onchange=()=>{resetRun(true);activity();};
  function update(){
    if (!host.isConnected || document.hidden) return;
    if(mode === 'comfy') bridge.postMessage({type:'lime-comfy-status'});
  }
  function show(next){
    clearInterval(timer);
    mode = next;
    panel.hidden = !next;
    get('notice').textContent = '';
    get('copy').hidden = true;
    get('title').textContent = next === 'swarm' ? 'Swarm instructions' : 'ComfyUI';
    get('projects').hidden = next!=='projects';
    get('options').hidden = next!=='options';
    if(next==='projects'){
      get('title').textContent='Projects';
      bridge.postMessage({type:'lime-project-models'});
    }
    if(next==='options'){get('title').textContent='Chat tools'; renderOptions();}
    if(next) minimizeHive();
    get('studio').hidden = next !== 'comfy';
    get('comfyMenu').setAttribute('aria-expanded', String(next==='comfy'));
    if(next==='comfy'){ update(); timer = setInterval(update,5000); }
  }
  get('swarmMenu').onclick = () => setHive(!hiveOpen || hive.hidden);
  get('comfyMenu').onclick = () => show(mode==='comfy'?'':'comfy');
  get('swarm').oncontextmenu = e => { e.preventDefault(); get('swarmMenu').click(); };
  get('comfy').oncontextmenu = e => { e.preventDefault(); show(mode==='comfy'?'':'comfy'); };
  get('close').onclick = () => show('');
  document.addEventListener('pointerdown', e => {
    if(e.composedPath().includes(host)) return;
    if(mode) show('');
    minimizeHive();
  }, true);
  document.addEventListener('keydown', e => {
    if(e.key!=='Escape') return;
    if(mode) show('');
    else if(hiveOpen && !hive.hidden) setHive(false);
  });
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
    cutout:'For a solid backdrop. Removes connected areas matching the top-left color. Saves a new transparent PNG on this PC without a model.',
    slides:'Select 2–12 images. One frame per second, in the order listed. Other frames fit the first image.',
    i2v:'Animate your source at 512 × 512. Requires Wan 2.1 I2V 14B, VAE, vision and text encoders.',
    t2v:'Generate 832 × 480 video. Requires Wan 2.1 T2V 1.3B, VAE and text encoder.'
  };
  get('media').onchange = () => {
    const m = get('media').value;
    get('explain').textContent = descriptions[m];
    get('inputs').hidden = m === 't2v';
    get('setup').hidden = m==='cutout';
    get('amount').hidden = m !== 'edit';
    get('frames').hidden = !['t2v','i2v'].includes(m);
    get('mediaPrompt').hidden = ['slides','upscale','rotate','mirror','cutout'].includes(m);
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
    if(data?.type==='lime-project-models'){
      modelList=data.models;
      renderModels(); return;
    }
    if(data?.type==='lime-project-files'){
      project().memory = [project().memory,...data.files].filter(Boolean).join('\n').slice(0,8000);
      get('memory').value = project().memory;
      persist(true); return;
    }
    if(data?.type==='lime-library') return restoreLibrary(data);
    if(data?.type==='lime-route'){localRoute=!!data.local;return;}
    if(data?.type==='lime-notice') return notify(data.message);
    if(data?.type==='lime-dictation'){
      notify('');
      if(data.session===sessionKey()) insert(data.text);
      else notify('Chat changed. Dictation discarded.');
      return;
    }
    if(data?.type==='lime-open'){
      if(!findComposerInput() && data.tool==='guided'){
        let ticks = 0;
        const wait = setInterval(()=>{
          if(++ticks>60 || findComposerInput()){
            clearInterval(wait);
            if(!document.hidden && findComposerInput()) startGuided('comfy',COMFY_KICKOFF_PROMPT);
            else show('comfy');
          }
        },100);
        return;
      }
      if(data.tool==='guided') return startGuided('comfy',COMFY_KICKOFF_PROMPT);
      if(data.tool==='projects') return show('projects');
      if(data.tool==='comfy') return show('comfy');
      get('media').value = data.tool;
      get('media').onchange();
      return show('comfy');
    }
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
  function swarmPrompt(){
    const preset=currentSwarmPreset();
    const headings=preset.steps.map(step=>step.isFinal?'[Coordinator — Final Summary]':'['+step.name+']').join(' → ');
    return 'Start LIME Swarm ('+preset.title+'). Ask what I want to do and clarify the goal first. Wait for my reply before using tools or beginning the task. Then work sequentially, one role at a time. Never launch parallel agents. Start each pass with its own Markdown heading in this order: '+headings+'. Pass findings forward. '+(get('swarmMode').value==='plan'?'Remain read only. No edits or external actions.':'Check the work and report any unresolved issues.');
  }
  const COMFY_KICKOFF_PROMPT = 'Start LIME ComfyUI. Ask what I want to create or edit (image, video or 3D), then help me choose a local workflow. Wait for my reply before using tools or running anything.';
  const COMFY_DIRECT_PREFIX = 'LIME ComfyUI Local Studio: Use the local ComfyUI bridge tools (comfyui_text_to_3d, comfyui_generate_3d, comfyui_generate_image, comfyui_run_current, comfyui_list_models, or comfyui_status) for the request below. Do not substitute cloud services. Report the actual result and output paths. Request:';
  function findComposerInput(){
    const scope = host.parentElement?.querySelector('[data-composer-card],[class*="_composerStack"]') || host.parentElement;
    return [...(scope?.querySelectorAll('[contenteditable="true"],textarea') || [])]
      .find(el => el.getClientRects().length && !el.disabled && !el.readOnly) || null;
  }
  function readComposer(input){
    return (input.value ?? input.innerText ?? '').replace(/\u200B/g, '');
  }
  function insert(prefix, { fallbackDrawer = '', deferred = false } = {}){
    const input = findComposerInput();
    if(input){
      const existing = readComposer(input);
      if(existing.includes(prefix)){ show(''); input.focus(); return input; }
      input.focus();
      const textToInsert = existing.trim() ? prefix + ' ' : prefix;
      if(input instanceof HTMLTextAreaElement){
        input.setSelectionRange(0,0);
        document.execCommand('insertText',false,textToInsert);
        if(!readComposer(input).includes(prefix)){
          const setter = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value')?.set;
          setter?.call(input, textToInsert + existing);
          input.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:textToInsert}));
        }
      } else {
        const range = document.createRange();
        range.selectNodeContents(input);
        range.collapse(true);
        const sel = window.getSelection();
        sel.removeAllRanges(); sel.addRange(range);
        // Use the editor's normal input event/undo path, never replace its DOM.
        document.execCommand('insertText',false,textToInsert);
      }
      if(deferred || readComposer(input).includes(prefix)){
        show('');
        input.focus();
        if(input instanceof HTMLTextAreaElement) input.setSelectionRange(input.value.length,input.value.length);
        else window.getSelection()?.collapse(input,input.childNodes.length);
        return input;
      }
    }
    if(fallbackDrawer) show(fallbackDrawer);
    get('notice').textContent = 'Copy these instructions into your chat draft.';
    get('copy').hidden = false;
    get('copy').value = prefix;
    get('copy').select();
    return null;
  }
  let submittingPrompt = false;
  function submitChatPrompt(prefix, { fallbackDrawer = '', guard = null } = {}){
    if(submittingPrompt) return;
    const before = findComposerInput();
    const originalSession = sessionKey();
    const draft = before ? readComposer(before) : '';
    const submittedText = draft.includes(prefix) ? draft.trim() : (prefix + ' ' + draft).trim();
    submittingPrompt = true;
    const input = insert(prefix, { fallbackDrawer, deferred: true });
    if(!input){ submittingPrompt = false; return; }
    // DSH may remount its empty composer and enable Send on a later render.
    const deadline = performance.now() + 1200;
    function sendWhenReady(){
      if((originalSession && sessionKey()!==originalSession) || (guard && !guard())){submittingPrompt=false;return;}
      const editor = findComposerInput();
      const card = editor?.closest('[data-composer-card], [class*="_composerStack"]');
      const send = card?.querySelector('button[aria-label="Send message"]');
      const unchanged = editor && readComposer(editor).trim() === submittedText;
      if(unchanged && send?.getClientRects().length && !send.disabled &&
         send.getAttribute('aria-disabled') !== 'true' && send.getAttribute('aria-busy') !== 'true' &&
         !send.hasAttribute('data-sending') && !send.querySelector('rect')){
        send.click();
      } else if(performance.now() < deadline && (!editor || unchanged || readComposer(editor).trim() === draft.trim())){
        window.setTimeout(sendWhenReady, 60);
        return;
      }
      else if(fallbackDrawer==='swarm' && unchanged){
        notify('Swarm instructions are in your draft. Choose a model or workspace, then send.');
      }
      window.setTimeout(() => { submittingPrompt = false; }, 300);
    }
    window.requestAnimationFrame(sendWhenReady);
  }
  function startGuided(mode, prompt){
    if(submittingPrompt) return;
    const input = findComposerInput();
    const draft = input && readComposer(input).trim();
    if(draft && !draft.startsWith(prompt)){
      if(!window.confirm('Include your current draft in the guided chat prompt? Cancel to keep editing.')) return;
      prompt += ' Here is my draft for context:';
    }
    if(mode==='swarm'){resetRun(true);activity();}
    submitChatPrompt(prompt, { fallbackDrawer: mode });
  }
  get('swarm').onclick = get('swarmKick').onclick = () => {
    setHive(true);
    if(!stopButton() && !submittingPrompt) startGuided('swarm',swarmPrompt());
  };
  get('comfy').onclick = () => startGuided('comfy', COMFY_KICKOFF_PROMPT);
  get('plan').onclick = () => insert(currentSwarmPreset().prompt);
  get('prepare').onclick = () => {
    const [label,tool] = selected();
    insert('Use the local ComfyUI bridge tool '+tool+' for this request ('+label+'). If unavailable, explain what is missing. Do not substitute another workflow or cloud service. Report the actual result and any output paths.'+(get('action').selectedIndex<4?' Details:':''));
  };
  // Resolve only whole commands in the chat editor. Native DSH slash commands,
  // code blocks, IME composition and Shift+Enter remain under DSH control.
  const commands = {swarm:'swarm',comfyui:'comfy'};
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
    const hasTask = text.slice(length).trim().length > 0;
    if(editor instanceof HTMLTextAreaElement){
      editor.setSelectionRange(0,length);
      document.execCommand('delete',false);
      if(editor.value === text){
        const setter = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value')?.set;
        setter?.call(editor,text.slice(length));
        editor.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'deleteContentBackward'}));
      }
      } else {
        const range = document.createRange();
        if(!hasTask){
          range.selectNodeContents(editor);
          const sel = window.getSelection();
          sel.removeAllRanges(); sel.addRange(range);
          document.execCommand('delete',false);
        } else {
          const walker = document.createTreeWalker(editor,NodeFilter.SHOW_TEXT);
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
      }
      window.requestAnimationFrame(() => {
        if(id === 'swarm'){
          resetRun(true);
          setHive(true);
          submitChatPrompt(hasTask ? currentSwarmPreset().prompt : swarmPrompt(), { fallbackDrawer: 'swarm' });
        } else {
          submitChatPrompt(hasTask ? COMFY_DIRECT_PREFIX : COMFY_KICKOFF_PROMPT, { fallbackDrawer: 'comfy' });
        }
      });
  },true);
  const emptyProject = name => ({name, instructions:'', memory:'', pins:[], drafts:[]});
  let book = {projects:[emptyProject('Personal')], current:0, drafts:true, sensitivity:3, retries:1};
  let loaded = false, localRoute = false, pendingSave, announced = false;
  const project = () => book.projects[book.current];
  const conversation = () => findComposerInput()?.closest('[data-conversation-content],[data-conversation-session]') ||
    host.parentElement?.querySelector('[data-conversation-session]');
  const sessionKey = () => conversation()?.dataset.conversationSession || '';
  const card = () => findComposerInput()?.closest('[data-composer-card],[class*="_composerStack"]') ||
    host.parentElement?.querySelector('[data-composer-card],[class*="_composerStack"]');
  const stopButton = () => [...(card()?.querySelectorAll('button') || [])].find(b => b.getClientRects().length &&
    (b.matches('[aria-label="Stop generating"],[aria-label="停止生成"]') || b.querySelector('svg rect[x="3"][width="10"][height="10"]')));
  function notify(text){
    get('statusText').textContent = text;
    get('status').hidden = !text;
  }
  get('dismiss').onclick = () => notify('');
  function persist(now = false){
    if(!loaded) return;
    clearTimeout(pendingSave);
    const send = () => {
      pendingSave = undefined;
      if(JSON.stringify(book).length>3500000) return notify('Library full. Remove pins or old projects to save changes.');
      bridge.postMessage({type:'lime-library-save', library:book});
    };
    if(now) send(); else pendingSave = setTimeout(send,450);
  }
  function restoreLibrary(data){
    const saved = data.library;
    if(saved?.projects?.length && saved.projects[saved.current]?.pins && saved.projects.every(p => Array.isArray(p.drafts))){
      book = saved;
    }
    loaded = true;
    localRoute = !!data.local;
    get('sensitivity').value = String(book.sensitivity);
    get('retries').value = String(book.retries);
    get('drafts').checked = book.drafts;
    renderProject();
  }
  let modelList=[];
  function renderModels(){
    const select = get('projectModel');
    select.replaceChildren(new Option('Follow running model',''),...modelList.map(m=>new Option(m.label,m.id)));
    const id=project().model || '';
    const available=modelList.some(m=>m.id===id);
    if(id && !available) select.add(new Option('Unavailable · '+id,id));
    select.value=id;
    get('loadProject').disabled=!available;
  }
  get('projectModel').onchange=e=>{project().model=e.target.value;persist(true);renderModels();};
  get('loadProject').onclick=()=>bridge.postMessage({type:'lime-project-load',id:project().model});
  get('projectFiles').onclick=()=>bridge.postMessage({type:'lime-project-files'});
  function renderProject(){
    renderModels();
    get('project').replaceChildren(...book.projects.map((p,i) => new Option(p.name,i)));
    get('project').value = String(book.current);
    get('removeProject').disabled = book.projects.length === 1;
    get('instructions').value = project().instructions;
    get('memory').value = project().memory;
    get('searchPins').value = '';
    get('projectsBtn').title = 'Projects · '+project().name;
    renderPins();
  }
  function renderPins(){
    const target = get('pins');
    target.replaceChildren();
    const query = get('searchPins').value.trim().toLowerCase();
    for(const pin of project().pins){
      if(!pin.text.toLowerCase().includes(query)) continue;
      const wrap = document.createElement('details');
      const title = document.createElement('summary');
      title.textContent = pin.title;
      const preview = document.createElement('p');
      preview.textContent = pin.text;
      wrap.append(title,preview);
      for(const [label,action] of [['Branch',()=>branch(pin.text)],['Export',()=>saveText(pin.text)],['Delete',()=>{
        if(!confirm('Delete this local copy?')) return;
        project().pins.splice(project().pins.indexOf(pin),1);
        renderPins(); persist(true);
      }]]){
        const button = document.createElement('button');
        button.textContent = label;
        button.onclick = action;
        wrap.append(button);
      }
      target.append(wrap);
    }
    if(!target.childElementCount) target.textContent = query ? 'No matching pins.' : 'No pinned chats yet.';
  }
  function transcript(){
    const lines = [];
    const nodes = conversation()?.querySelectorAll('[data-message-bubble],[data-chat-flow-kind="assistant-step"]') || [];
    for(const node of nodes){
      const user = node.hasAttribute('data-message-bubble');
      if(!user && node.dataset.chatGroupPart === 'reasoning') continue;
      const copy = node.cloneNode(true);
      copy.querySelectorAll('button,[data-variant="think"],[aria-hidden="true"],[data-tool]').forEach(el=>el.remove());
      copy.querySelectorAll('pre').forEach(el => el.textContent = '\n~~~\n'+el.textContent+'\n~~~\n');
      copy.querySelectorAll('p,li,div,h1,h2,h3,br').forEach(el=>el.append('\n'));
      const text = copy.textContent.trim();
      if(text) lines.push({user,text});
    }
    return lines;
  }
  const markdown = () => transcript().map(m => (m.user?'## You':'## Assistant')+'\n\n'+m.text).join('\n\n');
  function saveText(text,markdown=true){
    if(!text || text.length > 2000000) return notify('Choose content under 2 million characters.');
    bridge.postMessage({type:'lime-export',text,markdown});
  }
  function branch(text){
    if(!text) return notify('Open a chat or a pin first.');
    if(!sessionKey() || stopButton() || readComposer(findComposerInput() || {}).trim())
      return notify('Finish the active turn and clear your draft before branching.');
    const before = sessionKey();
    get('session').click();
    let checks = 0;
    const timer = setInterval(()=>{
      const input = findComposerInput();
      if(sessionKey() !== before && input && !readComposer(input).trim() && !stopButton()){
        clearInterval(timer);
        insert('Previous conversation for reference only.\n'+text.slice(-16000)+'\n\nMy next request: ');
      } else if(++checks >= 35){
        clearInterval(timer);
        notify('Could not open a clean draft. Your source chat is unchanged.');
      }
    },100);
  }
  get('projectsBtn').onclick = () => show(mode==='projects'?'':'projects');
  get('more').onclick = () => show(mode==='options'?'':'options');
  get('projectFolder').onclick = () => get('folder').click();
  get('project').onchange = e => { book.current = Number(e.target.value); renderProject(); persist(true); };
  get('addProject').onclick = () => {
    const name = prompt('Project name')?.trim().slice(0,80);
    if(!name) return;
    book.current = book.projects.push(emptyProject(name))-1;
    renderProject(); persist(true);
  };
  get('removeProject').onclick = () => {
    if(book.projects.length < 2 || !confirm('Delete this project, its drafts and pins? DSH conversations will stay intact.')) return;
    book.projects.splice(book.current,1); book.current=0;
    renderProject(); persist(true);
  };
  for(const id of ['instructions','memory']) get(id).oninput = e => { project()[id]=e.target.value; persist(); };
  get('context').onclick = () => {
    const p = project();
    insert(['Project: '+p.name,p.instructions,p.memory].filter(Boolean).join('\n')+'\n\n');
  };
  get('searchPins').oninput = renderPins;
  get('pin').onclick = () => {
    const text = markdown();
    if(!text || text.length>250000) return notify('Pin a visible conversation of up to 250,000 characters.');
    if(project().pins.some(p=>p.text===text)) return notify('Already pinned.');
    project().pins.unshift({title:(transcript().find(m=>m.user)?.text || 'Conversation').slice(0,75),text});
    renderPins(); persist(true);
  };
  get('export').onclick = () => saveText(markdown());
  get('branch').onclick = () => branch(markdown());
  get('editLast').onclick = () => {
    const prompt = transcript().filter(m=>m.user).at(-1)?.text;
    if(prompt) insert(prompt); else notify('No previous prompt in view.');
  };
  get('retryLast').onclick = () => {
    if(!transcript().some(m=>m.user) || stopButton()) return notify('Open a completed chat first.');
    startGuided('options','Answer my last question again, using the information already available. Do not repeat tools or actions.');
  };
  get('dictate').onclick = () => bridge.postMessage({type:'lime-dictate', session:sessionKey()});
  get('listen').onclick = () => {
    const text = transcript().filter(m=>!m.user).at(-1)?.text;
    if(!text) return notify('No answer in view.');
    const voices = window.speechSynthesis?.getVoices().filter(v=>v.localService);
    if(!voices?.length) return notify('Install a Windows voice to read aloud offline.');
    const speech = new SpeechSynthesisUtterance(text);
    speech.voice = voices.find(v=>v.lang===navigator.language) || voices[0];
    speechSynthesis.cancel(); speechSynthesis.speak(speech);
  };
  get('silence').onclick = () => window.speechSynthesis?.cancel();
  let snippets = [];
  function renderOptions(){
    window.speechSynthesis?.getVoices();
    const answer = [...(conversation()?.querySelectorAll('[data-chat-flow-kind="assistant-step"]:not([data-chat-group-part="reasoning"])')||[])].at(-1);
    snippets = [...(answer?.querySelectorAll('pre')||[])].filter(n=>!n.closest('[data-variant="think"]')).map(n=>(n.querySelector('code') || n).textContent);
    get('snippets').replaceChildren(...snippets.map((s,i)=>new Option((i+1)+' · '+s.slice(0,55),i)));
    if(!snippets.length) get('snippets').add(new Option('No code in view'));
    get('copyCode').disabled = get('saveCode').disabled = !snippets.length;
  }
  get('copyCode').onclick = async () => {
    try { await navigator.clipboard.writeText(snippets[get('snippets').selectedIndex]); notify('Code copied.'); }
    catch { notify('Clipboard unavailable. Use Save code.'); }
  };
  get('saveCode').onclick = () => saveText(snippets[get('snippets').selectedIndex],false);
  get('drafts').onchange = e => {
    book.drafts = e.target.checked;
    if(!book.drafts) book.projects.forEach(p=>p.drafts=[]);
    persist(true);
  };
  document.addEventListener('input',event=>{
    const editor = findComposerInput();
    if(!loaded || !book.drafts || !editor || !(editor === event.target || editor.contains(event.target))) return;
    const id = sessionKey(), text = readComposer(editor);
    if(submittingPrompt) return;
    const p = project();
    p.drafts = p.drafts.filter(d=>d.id!==id);
    if(text.trim()) p.drafts.unshift({id,text:text.slice(0,64000)});
    p.drafts.length = Math.min(p.drafts.length,12);
    persist();
  },true);
  get('restoreDraft').onclick = () => {
    const d = project().drafts.find(x=>x.id===sessionKey()) || project().drafts[0];
    if(!d) return notify('No saved draft in this project.');
    if(d.id===sessionKey() || confirm('Restore the last draft from a different chat in this project?')) insert(d.text);
  };
  window.addEventListener('pagehide',()=>{if(pendingSave) persist(true);});
  // Only inspect the end of rendered reasoning. Never compare repeated answers,
  // code blocks or different turns, and never infer a loop from elapsed time.
  function repeatsThinking(value,count){
    if(count!==3 && count!==4) return false;
    const text = value.slice(-12000).toLowerCase().replace(/[\s\p{P}]+/gu,' ').trim();
    const min = /[\u3400-\u9fff]/.test(text) ? 14 : 32;
    if(text.length < min*count) return false;
    const sample = text.slice(-min);
    for(let j=text.lastIndexOf(sample,text.length-2*min); j>=0; j=text.lastIndexOf(sample,j-1)){
      const period = text.length-min-j;
      if(period>3000 || period*count>text.length+1) break;
      const suffix = ' '+text;
      if(suffix.endsWith(suffix.slice(-period).repeat(count))) return true;
      if(j===0) break;
    }
    return false;
  }
  function toolLoop(rows,n){
    const tools = rows.slice(-n);
    if(tools.length!==n) return false;
    const same = tools.every(t=>t.dataset.tool===tools[0].dataset.tool && t.dataset.state===tools[0].dataset.state);
    if(!same) return false;
    const payload = tools.map(t=>t.textContent.trim().replace(/\s+/g,' '));
    return payload.every(t=>t===payload[0]) && (tools[0].dataset.state==='error' ||
      (payload[0].length>=80 && tools[0].dataset.state==='ok'));
  }
  let lastBusy, heartbeat=0, cancelling=false, generation=0;
  const attempts = new Map();
  for(const id of ['sensitivity','retries']) get(id).onchange = e => {
    book[id]=Number(e.target.value);
    generation++;
    persist(true);
  };
  function manualAction(event){
    if(!event.isTrusted || !card()?.contains(event.target)) return;
    generation++;
    if((event.key==='Enter' && !event.shiftKey) || event.target.closest('button[aria-label="Send message"]')){
      attempts.delete(sessionKey());
      notify('');
    }
  }
  document.addEventListener('keydown',manualAction,true);
  document.addEventListener('click',manualAction,true);
  document.addEventListener('paste',manualAction,true);
  document.addEventListener('drop',manualAction,true);
  function hasFiles(){
    return !!card()?.querySelector('[data-attachment],[class*="_attachment"],[class*="_imageChip"],[class*="_fileChip"],button[aria-label*="Remove attachment" i]') ||
      [...(card()?.querySelectorAll('input[type="file"]')||[])].some(i=>i.files?.length);
  }
  async function interrupt(reason,manual=false,tools=false){
    const stop=stopButton(), id=sessionKey(), token=generation;
    if(!stop || stop.disabled || cancelling || !id) return;
    const lastTurn=[...(conversation()?.querySelectorAll('[data-turn-process-tool-calls]')||[])].at(-1);
    const current=conversation()?.querySelector('[data-variant="think"][data-state="running"]')?.closest('[data-chat-turn]');
    if(current && lastTurn?.closest('[data-chat-turn]')?.dataset.chatTurn===current.dataset.chatTurn && Number(lastTurn?.dataset.turnProcessToolCalls)>0 && !manual) tools=true;
    cancelling=true;
    try{
      const used=attempts.get(id)||0;
      const retry=!tools && (manual || (localRoute && used<Math.min(2,book.retries)));
      const valid=()=>sessionKey()===id && token===generation && (manual || localRoute) && !document.hidden &&
        findComposerInput() && !readComposer(findComposerInput()).trim() && !hasFiles();
      const clean=valid();
      stop.click();
      notify(reason+' · Stopping…');
      for(let i=0;i<50 && stopButton();i++) await new Promise(r=>setTimeout(r,100));
      if(stopButton()) return notify('Still running. Use Stop in Chat.');
      notify(reason+' · Stopped for review.');
      if(!retry || !clean) return;
      await new Promise(r=>setTimeout(r,350));
      if(!valid() || stopButton()) return;
      if(!manual) attempts.set(id,used+1);
      notify(reason+' · Asking for a direct answer'+(manual?'':' ('+(used+1)+'/'+book.retries+')'));
      submitChatPrompt('Please give a short final answer to my previous request now. Use existing results only. Do not repeat reasoning, tools or actions.',{guard:validRoute});
      function validRoute(){return token===generation && sessionKey()===id && !hasFiles() && !document.hidden && (manual || localRoute);}
    } finally { cancelling=false; }
  }
  get('answer').onclick = ()=>interrupt('Answer now',true);
  get('cancelSwarm').onclick = () => stopButton()?.click();
  get('resumeSwarm').onclick = () => {
    if(stopButton()) return notify('Stop or finish the current turn first.');
    activity();
    const role = history.at(-1)?.role;
    if(!role) return notify('No role checkpoint in view.');
    insert('Resume the sequential Swarm at the last visible role ('+role+'). Review what completed and ask before retrying any action. Do not repeat completed work.');
  };
  function watchChat(){
    if(!host.isConnected) return;
    const busy=!!stopButton();
    if(lastBusy!==busy && hiveOpen) activity();
    if(lastBusy!==busy || Date.now()-heartbeat>=3000){
      heartbeat=Date.now(); lastBusy=busy;
      bridge.postMessage({type:'lime-activity',busy});
    }
    get('answer').hidden=!busy;
    if(!loaded || !busy || document.hidden || ![3,4].includes(book.sensitivity) || cancelling || !sessionKey()) return;
    const body=conversation();
    const turn=[...body.querySelectorAll('[data-chat-turn]')].at(-1)?.dataset.chatTurn;
    if(turn===undefined) return;
    const current = node=>node.closest('[data-chat-turn]')?.dataset.chatTurn===turn;
    const tools=[...body.querySelectorAll('[data-tool][data-state]')].filter(current);
    if(toolLoop(tools,book.sensitivity)) return interrupt('Repeated tool activity',false,true);
    const thinking=[...body.querySelectorAll('[data-variant="think"][data-state="running"]')].filter(current).at(-1);
    const text=thinking?.querySelector('[class*="thinkBody"],[data-streaming]')?.textContent;
    if(text && repeatsThinking(text,book.sensitivity)) interrupt('Repeated thinking',false,tools.length>0);
  }
  setInterval(watchChat,850);
  function mount(){
    const center = document.querySelector('#root [class$="_centerCol"]');
    if(center && host.parentElement!==center){
      center.prepend(host);
      if(hiveOpen) setHive(true);
    }
    if(center && !announced){
      announced=true;
      bridge.postMessage({type:'lime-studio-ready'});
    }
    syncFrameObserver();
  }
  function start(){
    document.documentElement.addEventListener('pointerleave',leaveWindow);
    mount();
    const obsTarget = document.body || document.documentElement;
    if(obsTarget){
      new MutationObserver(() => {
        if(!host.isConnected || !observedFrame?.isConnected) mount();
      }).observe(obsTarget,{subtree:true,childList:true});
    }
  }
  if(document.readyState==='loading') document.addEventListener('DOMContentLoaded',start,{once:true});
  else start();
})();
