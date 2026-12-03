(() => {
  const RES = typeof GetParentResourceName === 'function' ? GetParentResourceName() : 'purefx_wardrobe';
  let frame = null, loaded = false, waiting = null;
  const tell = m => frame.contentWindow.postMessage(m, '*');
  const show = on => {
    frame.style.visibility = on ? 'visible' : 'hidden';
    frame.style.pointerEvents = on ? 'auto' : 'none';
  };
  function make() {
    frame = document.createElement('iframe');
    frame.setAttribute('allowtransparency', 'true');
    frame.style.cssText = 'position:fixed;inset:0;width:100%;height:100%;border:0;background:transparent;z-index:80';
    frame.src = 'admin/index.html';
    show(false);
    document.body.appendChild(frame);
  }
  function open(data) {
    if (!frame) make();
    if (!loaded) { waiting = data; return; }
    show(true);
    tell({ pfxAdmin: 'open', data });
    frame.contentWindow.focus();
  }
  function close() {
    waiting = null;
    if (!frame) return;
    if (loaded) tell({ pfxAdmin: 'close' });
    show(false);
  }
  window.addEventListener('message', e => {
    const d = e.data || {};
    if (frame && e.source === frame.contentWindow) {
      if (!d.pfxAdminReady) return;
      loaded = true;
      const data = waiting;
      waiting = null;
      if (data) open(data);
    } else if (e.source !== parent) return;
    else if (d.action === 'admin') open(d);
    else if (d.action === 'adminClose') close();
    else if (d.action === 'adminChanged' && frame && loaded) tell({ pfxAdmin: 'changed', kind: d.kind });
  });
  fetch(`https://${RES}/adminReady`, { method: 'POST', body: '{}' }).catch(() => {});
})();
