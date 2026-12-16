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
    return !!document.documentElement?.hasAttribute('data-lime-focus');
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
    const cols = frame.style.getPropertyValue('grid-template-columns') || window.getComputedStyle(frame).gridTemplateColumns;
    if(cols && cols !== 'none') frame.style.setProperty('--lime-peek-columns', cols);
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
  function bindDocumentLeave(){
    const el = document.documentElement;
    if(!el || el.__limePointerLeaveBound) return;
    el.__limePointerLeaveBound = true;
    el.addEventListener('pointerleave', () => {
      lastPointer = null;
      suppressHoverUntilLeave = false;
      clearOpenTimer();
      evaluatePointer(0);
    });
  }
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
      .row{display:flex;align-items:center;gap:4px;flex-wrap:wrap}
      nav{
        padding:6px 14px 6px max(14px,var(--dsh-frame-leading-clearance,14px));
        background:var(--bg-base);
        border-bottom:.5px solid var(--line);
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
      .swarm-head{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;margin:12px 0 5px}
      .swarm-head .label{margin:0}
      .badge{
        display:inline-flex;
        align-items:center;
        gap:5px;
        font-size:11px;
        font-weight:500;
        padding:2px 8px;
        border-radius:999px;
        border:.5px solid var(--line-strong);
        background:var(--bg-layer);
        color:var(--fg-2);
        white-space:nowrap;
      }
      .badge::before{
        content:"";
        width:6px;
        height:6px;
        border-radius:999px;
        background:var(--dsw-alias-state-success-primary,var(--accent));
        flex:none;
      }
      .seq-graph{display:flex;flex-direction:column;align-items:stretch;gap:0;padding:5px 0 4px}
      .seq-node{
        border:.5px solid var(--line);
        border-radius:var(--r-md);
        padding:7px 10px;
        background:var(--bg-layer);
        display:flex;
        align-items:center;
        justify-content:space-between;
        gap:8px;
        transition:border-color .16s ease,background-color .16s ease,box-shadow .16s ease;
      }
      .seq-node.is-done{border-color:var(--sel-line);background:var(--sel-fill)}
      .seq-node.is-active{border-color:var(--accent);background:var(--sel-fill);box-shadow:0 0 0 1px var(--accent)}
      .seq-left{display:flex;align-items:center;gap:9px;min-width:0}
      .step-num{
        width:20px;
        height:20px;
        flex:none;
        border-radius:999px;
        border:.5px solid var(--line-strong);
        background:var(--bg-subtle);
        display:grid;
        place-items:center;
        font-size:11px;
        font-weight:600;
        color:var(--fg-2);
      }
      .seq-node.is-done .step-num,.seq-node.is-active .step-num{
        border-color:transparent;
        color:var(--accent-fg);
        background:var(--accent);
      }
      .seq-title{font-size:12.5px;font-weight:500;line-height:1.25;color:var(--fg)}
      .seq-state{font-size:10.5px;font-weight:600;letter-spacing:.03em;text-transform:uppercase;color:var(--fg-3);flex:none}
      .seq-node.is-done .seq-state,.seq-node.is-active .seq-state{color:var(--accent)}
      .seq-arrow{display:flex;justify-content:center;height:15px;align-items:center}
      .seq-arrow svg{width:14px;height:14px;margin:0;stroke:var(--fg-3);fill:none;stroke-width:1.6;stroke-linecap:round;stroke-linejoin:round}
      .seq-arrow.is-done svg{stroke:var(--accent)}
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
        <button id="swarm" title="Send a prompt to plan a Swarm task together"><svg viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="3.2" r="1.7"/><circle cx="8" cy="8" r="1.7"/><circle cx="8" cy="12.8" r="1.7"/><path d="M8 4.9v1.4M8 9.7v1.4"/></svg>Swarm</button>
        <button id="swarmMenu" class="chev" aria-expanded="false" aria-label="Swarm pipeline and presets" title="Swarm pipeline &amp; presets"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4.5 6.2L8 9.8l3.5-3.6"/></svg></button>
      </span>
      <span class="split">
        <button id="comfy" title="Send a prompt to choose a ComfyUI workflow together"><svg viewBox="0 0 16 16" aria-hidden="true"><rect x="2" y="2.8" width="12" height="10.4" rx="2.2"/><circle cx="5.7" cy="6.2" r="1.1"/><path d="M2.6 11.7l3.1-3.1 2.2 2.1 2.9-3.5 2.6 3.5"/></svg>ComfyUI</button>
        <button id="comfyMenu" class="chev" aria-expanded="false" aria-label="ComfyUI workflows and queue" title="ComfyUI workflows, queue &amp; editor"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4.5 6.2L8 9.8l3.5-3.6"/></svg></button>
      </span>
      <button id="projectsBtn">Projects</button>
      <button id="answer" hidden title="Stop generating and ask for a short final answer">Answer now</button>
      <button id="more" title="Loop protection, voice, code and conversation actions">Chat tools</button>
    </nav>
    <div id="status" hidden role="status"><span id="statusText"></span><button id="dismiss" aria-label="Dismiss">×</button></div>
    <aside hidden aria-label="Chat tools">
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
      <section id="agents">
        <div class="swarm-head">
          <div class="label">Swarm mode</div>
          <span class="badge">Sequential · 1 at a time (Local GPU)</span>
        </div>
        <select id="swarmMode" aria-label="Swarm mode">
          <option value="full" selected>Full Build Swarm · Coordinator → Planner → Builder → Reviewer → Coordinator</option>
          <option value="plan">Plan &amp; Review (Read-Only) · Coordinator → Planner → Reviewer → Coordinator</option>
          <option value="debug">Debug &amp; Fix Swarm · Coordinator → Investigator → Fixer → Verifier → Coordinator</option>
        </select>
        <div class="label">Execution pipeline</div>
        <div class="seq-graph" id="swarmGraph" aria-live="polite"></div>
        <p>Runs one role at a time on your local model — Coordinator plans, hands off sequentially to each specialist, then verifies and synthesizes with zero parallel GPU contention.</p>
        <div class="actions-row">
          <button class="go" id="plan">Add plan to chat</button>
          <button id="swarmKick">Ask in chat</button>
        </div>
        <div class="info"><div class="label">Swarm &amp; DSH activity</div><div id="activity"></div><div id="members"></div>
          <div class="actions-row"><button id="resumeSwarm">Resume in draft</button><button id="cancelSwarm">Stop turn</button></div>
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
  const swarmPresets = {
    full: {
      title: 'Full Build Swarm',
      steps: [
        { role: 'coordinator', isFinal: false, name: 'Coordinator', desc: 'Define scope & acceptance criteria' },
        { role: 'planner', isFinal: false, name: 'Planner', desc: 'Inspect files & map implementation' },
        { role: 'builder', isFinal: false, name: 'Builder', desc: 'Implement changes step by step' },
        { role: 'reviewer', isFinal: false, name: 'Reviewer', desc: 'Audit diffs, risks & verification' },
        { role: 'coordinator', isFinal: true, name: 'Coordinator Synthesis', desc: 'Fix flagged issues & summarize' }
      ],
      prompt: 'LIME Swarm (Full Build — Local Sequential): Run strictly ONE role at a time in sequence — do NOT launch parallel subagents or concurrent tool calls, because this PC runs a single local GPU model. Follow these exact sections in order, passing concrete findings forward to the next role: 1) ### [Coordinator — Scope] define scope, constraints, and acceptance criteria; 2) ### [Planner] inspect relevant files and write a step-by-step plan; 3) ### [Builder] implement the planned changes cleanly; 4) ### [Reviewer — Risks & Verification] review diffs for bugs, edge cases, regressions, and run verification checks; 5) ### [Coordinator — Final Summary] fix any issues Reviewer flagged, re-verify, and summarize results, evidence, and any failures honestly. Task:'
    },
    plan: {
      title: 'Plan & Review (Read-Only)',
      steps: [
        { role: 'coordinator', isFinal: false, name: 'Coordinator', desc: 'Frame goal & constraints (read-only)' },
        { role: 'planner', isFinal: false, name: 'Planner', desc: 'Inspect codebase & propose plan' },
        { role: 'reviewer', isFinal: false, name: 'Reviewer', desc: 'Find risks, gaps & test plan' },
        { role: 'coordinator', isFinal: true, name: 'Coordinator Synthesis', desc: 'Reconcile findings & final plan' }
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
        { role: 'coordinator', isFinal: true, name: 'Coordinator Synthesis', desc: 'Confirm fix & summarize outcome' }
      ],
      prompt: 'LIME Swarm (Debug & Fix — Local Sequential): Run strictly ONE role at a time in sequence — do NOT launch parallel subagents or concurrent tool calls, because this PC runs a single local GPU model. Follow these exact sections in order, passing concrete findings forward: 1) ### [Coordinator — Scope] triage the symptom and define reproduction and success criteria; 2) ### [Investigator] inspect code, logs, and behavior to isolate the verified root cause with evidence; 3) ### [Fixer] implement the minimal targeted fix for the confirmed root cause; 4) ### [Verifier] run tests/repro checks to verify the fix and catch regressions; 5) ### [Coordinator — Final Summary] resolve any issues Verifier flagged, confirm final verification evidence, and report any failures honestly. Task:'
    }
  };
  const ROLE_HEADING_RE = /^\s*(?:#{1,6}\s*)?(?:\*{1,2}\s*)?\[(Coordinator|Planner|Builder|Reviewer|Investigator|Fixer|Verifier)(?:\s*[—–:\-]\s*([^\]]+))?\](?:\s*\*{1,2})?\s*:?\s*$/i;
  function currentSwarmPreset(){
    return swarmPresets[get('swarmMode').value] || swarmPresets.full;
  }
  let lastGraphState = '';
  function renderSwarmGraph(activeStepIdx = -1){
    const modeKey = get('swarmMode').value;
    const stateKey = modeKey + ':' + activeStepIdx;
    if(stateKey === lastGraphState) return;
    lastGraphState = stateKey;
    const preset = currentSwarmPreset();
    const graph = get('swarmGraph');
    graph.replaceChildren();
    preset.steps.forEach((step, idx) => {
      const done = activeStepIdx > idx;
      const active = activeStepIdx === idx;
      const node = document.createElement('div');
      node.className = 'seq-node' + (done ? ' is-done' : active ? ' is-active' : '');
      const left = document.createElement('div');
      left.className = 'seq-left';
      const num = document.createElement('span');
      num.className = 'step-num';
      num.textContent = done ? '✓' : String(idx + 1);
      const body = document.createElement('div');
      const title = document.createElement('div');
      title.className = 'seq-title';
      title.textContent = step.name;
      const desc = document.createElement('small');
      desc.textContent = step.desc;
      body.append(title, desc);
      left.append(num, body);
      const state = document.createElement('span');
      state.className = 'seq-state';
      state.textContent = done ? 'Done' : active ? (idx === preset.steps.length - 1 ? 'Final' : 'Active') : '';
      node.append(left, state);
      graph.append(node);
      if(idx < preset.steps.length - 1){
        const arrow = document.createElement('div');
        arrow.className = 'seq-arrow' + (activeStepIdx > idx ? ' is-done' : '');
        arrow.innerHTML = '<svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 1v12M4.5 9.5L8 13.5 11.5 9.5"/></svg>';
        graph.append(arrow);
      }
    });
  }
  function scanTranscriptRoles(center){
    const found = [];
    for(const el of center.querySelectorAll('h1,h2,h3,h4,h5,h6,p,li')){
      if(host.contains(el) || el.closest('[class*="_composerStack"],[class*="_composerSeat"],textarea,[contenteditable="true"]')) continue;
      if(el.matches('li') && el.querySelector(':scope > p,:scope > h1,:scope > h2,:scope > h3,:scope > h4,:scope > h5,:scope > h6')) continue;
      if(!el.getClientRects().length) continue;
      const text = (el.innerText || el.textContent || '').trim();
      if(!text || text.includes('Run strictly ONE role at a time')) continue;
      for(const line of text.split(/\r?\n/)){
        const m = ROLE_HEADING_RE.exec(line);
        if(!m) continue;
        const role = m[1].toLowerCase();
        const detail = (m[2] || '').trim();
        const label = '[' + m[1] + (detail ? ' — ' + detail : '') + ']';
        const prev = found.at(-1);
        if(prev && prev.role === role && prev.detail.toLowerCase() === detail.toLowerCase()) continue;
        found.push({ role, detail, label });
      }
    }
    let startIdx = 0;
    for(let i = found.length - 1; i >= 0; i--){
      if(found[i].role === 'coordinator' && !/final|summary|synth/i.test(found[i].detail)){
        startIdx = i;
        break;
      }
    }
    return found.slice(startIdx);
  }
  get('swarmMode').onchange = () => {
    renderSwarmGraph(-1);
    if(mode === 'swarm') activity();
  };
  renderSwarmGraph(-1);
  let mode = '', timer, lastTurn;
  function activity(){
    const center = host.parentElement;
    if(!center) return;
    const preset = currentSwarmPreset();
    const events = scanTranscriptRoles(center);
    const matched = new Set();
    let activeStepIdx = -1;
    for(const ev of events){
      let idx = -1;
      if(ev.role === 'coordinator'){
        idx = (/final|summary|synth/i.test(ev.detail) || matched.has(0)) ? preset.steps.length - 1 : 0;
      } else {
        idx = preset.steps.findIndex(s => s.role === ev.role);
      }
      if(idx >= 0){
        matched.add(idx);
        if(idx > activeStepIdx) activeStepIdx = idx;
      }
    }
    renderSwarmGraph(activeStepIdx);
    lastTurn = [...center.querySelectorAll('[data-turn-process-subagents]')].at(-1);
    const parts = ['Local Sequential Mode · 1 active role at a time'];
    if(activeStepIdx >= 0){
      const cur = preset.steps[activeStepIdx];
      parts.push((activeStepIdx === preset.steps.length - 1 ? 'Final: ' : 'Active: ') + cur.name + ' (' + (activeStepIdx + 1) + '/' + preset.steps.length + ')');
    } else if(events.length){
      parts.push('Latest role: ' + events.at(-1).label);
    }
    if(lastTurn){
      const calls = lastTurn.dataset.turnProcessToolCalls || '0';
      parts.push('Latest turn: ' + calls + ' tool calls');
    }
    get('activity').textContent = parts.join(' · ');
    get('details').hidden = !lastTurn;
    get('members').replaceChildren();
    events.forEach((ev, idx) => {
      const entry = document.createElement('div');
      entry.textContent = (idx < events.length - 1 ? '✓ ' : '● ') + ev.label;
      get('members').append(entry);
    });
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
    get('projects').hidden = next!=='projects';
    get('options').hidden = next!=='options';
    if(next==='projects'){
      get('title').textContent='Projects';
      bridge.postMessage({type:'lime-project-models'});
    }
    if(next==='options'){get('title').textContent='Chat tools'; renderOptions();}
    get('agents').hidden = next !== 'swarm';
    get('studio').hidden = next !== 'comfy';
    get('swarmMenu').setAttribute('aria-expanded', String(next==='swarm'));
    get('comfyMenu').setAttribute('aria-expanded', String(next==='comfy'));
    if(next){ update(); timer = setInterval(update,next==='swarm'?1500:5000); }
  }
  get('swarmMenu').onclick = () => show(mode==='swarm'?'':'swarm');
  get('comfyMenu').onclick = () => show(mode==='comfy'?'':'comfy');
  get('swarm').oncontextmenu = e => { e.preventDefault(); show(mode==='swarm'?'':'swarm'); };
  get('comfy').oncontextmenu = e => { e.preventDefault(); show(mode==='comfy'?'':'comfy'); };
  get('close').onclick = () => show('');
  document.addEventListener('pointerdown', e => { if(mode && !e.composedPath().includes(host)) show(''); }, true);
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
  const SWARM_KICKOFF_PROMPT = 'Start LIME Swarm. Ask what I want to build, plan or debug and clarify my requirements. Wait for my reply before using tools or making changes. Then work sequentially on this GPU: Coordinator → Planner → Builder → Reviewer → Summary. Never launch parallel agents.';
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
    submitChatPrompt(prompt, { fallbackDrawer: mode });
  }
  get('swarm').onclick = get('swarmKick').onclick = () => startGuided('swarm', SWARM_KICKOFF_PROMPT);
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
          submitChatPrompt(hasTask ? currentSwarmPreset().prompt : SWARM_KICKOFF_PROMPT, { fallbackDrawer: 'swarm' });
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
    get('projectsBtn').title = project().name;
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
    const role = scanTranscriptRoles(host.parentElement).at(-1)?.role;
    if(!role) return notify('No role checkpoint in view.');
    insert('Resume the sequential Swarm at the last visible role ('+role+'). Review what completed and ask before retrying any action. Do not repeat completed work.');
  };
  function watchChat(){
    if(!host.isConnected) return;
    const busy=!!stopButton();
    if(lastBusy!==busy || Date.now()-heartbeat>=3000){
      heartbeat=Date.now(); lastBusy=busy;
      bridge.postMessage({type:'lime-activity',busy});
    }
    get('answer').hidden=!busy;
    get('cancelSwarm').disabled=!busy;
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
    if(center && host.parentElement!==center) center.prepend(host);
    if(center && !announced){
      announced=true;
      bridge.postMessage({type:'lime-studio-ready'});
    }
    syncFrameObserver();
  }
  function start(){
    bindDocumentLeave();
    mount();
    const obsTarget = document.body || document.documentElement;
    if(obsTarget){
      new MutationObserver(() => {
        if(!host.isConnected || !observedFrame || !observedFrame.isConnected) mount();
        else if(observedFrame && !isCollapsed(observedFrame) && !hoverOpened && !isDrawer(observedFrame) && !isClaudePeeking(observedFrame))
          ensureCollapsedOnWide(observedFrame);
      }).observe(obsTarget,{subtree:true,childList:true});
    }
  }
  if(document.readyState==='loading') document.addEventListener('DOMContentLoaded',start,{once:true});
  else start();
})();
