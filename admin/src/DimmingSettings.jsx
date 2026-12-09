import React from 'react';
export const DISPLAY_DEFAULTS={simulatedDimmingEnabled:false,simulatedDimmingHours:3,dimmingReturnEnabled:true,dimmingReturnMinutes:15,photoAlignment:'bottom'};
export function DimmingSettings({settings,change,frame}){
 const enabled=settings.simulatedDimmingEnabled,report=frame.heartbeat?.dimming;
 return <div className="settings-section"><div><h3>Simulated light dimming</h3><p>A gradual evening fade before scheduled sleep.</p></div><div className="form-grid">
  <label className="check-label"><input type="checkbox" checked={enabled} onChange={e=>change('simulatedDimmingEnabled',e.target.checked)}/>Simulated light dimming before sleep</label>
  <label>Hours before sleep<select disabled={!enabled} value={settings.simulatedDimmingHours} onChange={e=>change('simulatedDimmingHours',Number(e.target.value))}>{[1,2,3,4,5,6].map(n=><option key={n} value={n}>{n} {n===1?'hour':'hours'}</option>)}</select></label>
  <label className="check-label"><input type="checkbox" disabled={!enabled} checked={settings.dimmingReturnEnabled} onChange={e=>change('dimmingReturnEnabled',e.target.checked)}/>Return to brightness schedule if brightness changed during simulation</label>
  <label>Return after (minutes)<input type="number" min="1" max="60" step="1" required disabled={!enabled||!settings.dimmingReturnEnabled} value={settings.dimmingReturnMinutes} onChange={e=>change('dimmingReturnMinutes',Number(e.target.value))}/></label>
  <p className="fine-print">Off by default. App 0.11.0 or later fades from the pre-simulation brightness toward sleep. Enabling or starting the app mid-window catches up immediately after clock restoration. Manual brightness changes are temporary: hold, then resume the curve, or cancel for this sleep cycle when Return is off. Normal brightness returns for wake. The screen's minimum visible level still applies until backlight sleep begins.</p>
  {enabled&&<div className="field-note" aria-label="Simulation status"><strong>Simulation status</strong><p>{report?.status||'Waiting for this frame to report simulation status.'}</p>{report&&<><progress aria-label="Simulation completed" max="100" value={report.percent}/><p>{Math.round(report.percent)}% complete · requested display brightness {report.brightness}%</p></>}</div>}
 </div></div>;
}
