import React, { useEffect, useRef, useState } from 'react';

export function RemoteFrameControl({ frame, api, Notice }) {
  const [session,setSession]=useState(null),[image,setImage]=useState(null),[error,setError]=useState(''),[busy,setBusy]=useState(false);
  const live=useRef(null),auto=useRef(''),mounted=useRef(true),revision=useRef(0);
  const root=`/api/admin/frames/${encodeURIComponent(frame.id)}/remote`;
  const tapReady=!!image&&image.sessionId===session?.sessionId&&image.screenshotId===session?.screenshotId&&Date.now()-Date.parse(session?.capturedAt)<20000;
  useEffect(()=>{mounted.current=true;const abort=new AbortController();let polling=false;
    async function poll(){if(polling)return;polling=true;const expected=revision.current;try{const value=await api(root,{signal:abort.signal});if(!abort.signal.aborted&&expected===revision.current){setSession(value.session);live.current=value.session;}}catch(e){if(!abort.signal.aborted)setError(e.message);}finally{polling=false;}}
    poll();const timer=setInterval(poll,1000);return()=>{mounted.current=false;abort.abort();clearInterval(timer);const active=live.current;if(active)api(`${root}?sessionId=${encodeURIComponent(active.sessionId)}`,{method:'DELETE'}).catch(()=>{});};
  },[api,root]);
  useEffect(()=>{setImage(null);},[root,session?.sessionId]);
  useEffect(()=>{if(!session?.screenshotId)return;const abort=new AbortController();api(`${root}/image?sessionId=${encodeURIComponent(session.sessionId)}&screenshotId=${encodeURIComponent(session.screenshotId)}`,{blob:true,signal:abort.signal}).then(blob=>{if(!abort.signal.aborted)setImage({url:URL.createObjectURL(blob),sessionId:session.sessionId,screenshotId:session.screenshotId});}).catch(e=>{if(!abort.signal.aborted)setError(e.message);});return()=>abort.abort();},[api,root,session?.sessionId,session?.screenshotId]);
  useEffect(()=>()=>{if(image?.url)URL.revokeObjectURL(image.url);},[image?.url]);
  async function action(kind,point={}){
    if(!session||busy)return;revision.current++;setBusy(true);setError('');try{const value=await api(`${root}/action`,{method:'POST',body:{sessionId:session.sessionId,kind,...point}});if(mounted.current){setSession(value);live.current=value;}}catch(e){if(mounted.current)setError(e.message);}finally{revision.current++;if(mounted.current)setBusy(false);}
  }
  useEffect(()=>{if(session?.status!=='active'||session.pending||session.screenshotId||busy)return;const key=`${session.sessionId}:${session.lastCommandId||'start'}`;
    if(auto.current===key||(session.lastResult&&!session.lastResult.startsWith('Tap completed')))return;auto.current=key;action('capture');
  },[session,busy]);
  return <section className="panel"><div className="section-heading"><div><h2>Remote support</h2><p>The frame asks for approval unless its owner enabled unattended support on the physical device. Sessions expire after three minutes.</p></div></div><Notice>{error}</Notice>
    {!session?<button className="primary" disabled={busy||!frame.online} onClick={async()=>{setBusy(true);setError('');try{const value=await api(root,{method:'POST'});if(mounted.current){setSession(value);live.current=value;}else await api(`${root}?sessionId=${encodeURIComponent(value.sessionId)}`,{method:'DELETE'});}catch(e){if(mounted.current)setError(e.message);}finally{if(mounted.current)setBusy(false);}}}>Request remote session</button>:<>
      <p role="status">{session.status==='active'?'Remote support active':'Waiting for approval on the frame'} · expires {new Date(session.expiresAt).toLocaleTimeString()}</p>
      <div className="button-row"><button className="secondary" disabled={busy||session.pending||session.status!=='active'} onClick={()=>action('capture')}>Capture screenshot</button><button className="danger" disabled={busy} onClick={async()=>{setBusy(true);try{await api(`${root}?sessionId=${encodeURIComponent(session.sessionId)}`,{method:'DELETE'});setSession(null);live.current=null;}catch(e){setError(e.message);}finally{setBusy(false);}}}>Stop session</button></div>
      {session.pending&&<p>Waiting for the frame to complete the action...</p>}{session.lastResult&&<p className="fine-print">{session.lastResult}</p>}
      {image?.sessionId===session.sessionId&&<div className="remote-frame-view"><img src={image.url} alt="Latest Family Frame screenshot; click a control when the frame is ready" style={{maxWidth:'100%',cursor:busy||session.pending?'wait':tapReady?'crosshair':'default'}} onClick={event=>{if(busy||session.pending||!tapReady)return;const rect=event.currentTarget.getBoundingClientRect();if(rect.width<=0||rect.height<=0)return;action('tap',{screenshotId:image.screenshotId,x:Math.max(0,Math.min(1,(event.clientX-rect.left)/rect.width)),y:Math.max(0,Math.min(1,(event.clientY-rect.top)/rect.height))});}}/></div>}
      {image&&!busy&&!session.pending&&!tapReady&&<p className="fine-print">Previous screenshot shown. Capture a fresh screenshot to continue tapping.</p>}
      <p className="fine-print">Only the Family Frame app window is captured. Separate Android permission/system windows and some popups are not visible or operable here. Connection setup and remote-support settings are protected. Screenshots remain temporary and are discarded on stop, expiry or controller restart.</p>
    </>}
  </section>;
}
