import { DimmingSettings, DISPLAY_DEFAULTS } from './DimmingSettings.jsx';
import React, { useState, useRef, useEffect } from 'react';
import { mergeSettings, settingsPatch } from './settingsDraft.js';
import { OVERLAY_DEFAULTS } from './overlaySettings.js';
import { GeographicSettings, ClockSettings } from './GeographicSettings.jsx';
import { LatestAlbum } from './LatestAlbum.jsx';
import { StorageSummary } from './StorageSummary.jsx';
import { DEFAULT_CACHE_BUDGET, GIB, parseBudgetGiB, isCacheBudget } from './storage.js';

export function FrameSettings({ frame, api, onUpdate, defaults, Notice, sources = [] }) {
  const initial = { alternateLibraries: 'off',...DISPLAY_DEFAULTS,...OVERLAY_DEFAULTS,...defaults, ...frame.settings };
  const [name, setName] = useState(frame.name);
  const [settings, setSettings] = useState(initial);
  const [budgetGiB, setBudgetGiB] = useState(String((isCacheBudget(initial.cacheBudgetBytes) ? initial.cacheBudgetBytes : DEFAULT_CACHE_BUDGET) / GIB));
  const [latestScope, setLatestScope] = useState(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const dirty=useRef(new Map()),revision=useRef(0);
  const mark=key=>{dirty.current.set(key,++revision.current);setSaved(false);};
  const change = (key, value) => { mark(key);setSettings(previous => ({ ...previous, [key]: value })); };
  const serverSignature=JSON.stringify(frame.settings);
  useEffect(()=>{
    setSettings(previous=>mergeSettings({alternateLibraries:'off',sleepWakeMinutes:1,...DISPLAY_DEFAULTS,...OVERLAY_DEFAULTS,...defaults,...frame.settings},previous,dirty.current.keys()));
    if(!dirty.current.has('@name'))setName(frame.name);
    if(!dirty.current.has('cacheBudgetBytes'))setBudgetGiB(String((frame.settings.cacheBudgetBytes??DEFAULT_CACHE_BUDGET)/GIB));
  },[serverSignature,frame.name]);
  async function save(event) {
    event.preventDefault();if(!dirty.current.size)return;const submitted=new Map(dirty.current);setBusy(true); setError('');
    try {
      const cacheBudgetBytes = parseBudgetGiB(budgetGiB);
      if (cacheBudgetBytes == null) throw new Error('Choose a photo cache limit between 0.0625 GiB (64 MiB) and 16 GiB.');
      const body={settings:settingsPatch(settings,submitted.keys(),cacheBudgetBytes)};if(submitted.has('@name'))body.name=name.trim();
      if (submitted.has('latestAlbum') && settings.latestAlbum) {
        if (latestScope?.value !== settings.latestAlbum) throw new Error('Wait for the album access check or choose another album.');
        body.expectedLatestAccess = latestScope.scope;
      }
      const result = await api(`/api/admin/frames/${encodeURIComponent(frame.id)}`, { method: 'PATCH', body });
      for(const [key,version]of submitted)if(dirty.current.get(key)===version)dirty.current.delete(key);
      onUpdate(result);setSettings(previous=>mergeSettings(result.settings,previous,dirty.current.keys()));if(!dirty.current.has('@name'))setName(result.name);if(!dirty.current.has('cacheBudgetBytes'))setBudgetGiB(String(result.settings.cacheBudgetBytes/GIB));setSaved(!dirty.current.size);
    } catch (cause) { setError(cause.message); }
    finally { setBusy(false); }
  }
  return <form className="panel settings-panel" onSubmit={save}>
    <div className="section-heading"><div><h2>Make it feel just right.</h2><p>Shared settings sync with the frame when connected. Your unsaved edits stay in this form.</p></div><button className="primary" disabled={busy||!dirty.current.size}>{busy ? 'Saving…' : 'Save settings'}</button></div>
    <Notice>{error}</Notice><Notice type="success">{saved ? 'Settings saved for this frame.' : ''}</Notice>
    <div className="settings-section"><div><h3>Slideshow configuration</h3><p>Give the frame a name and set the pace.</p></div><div className="form-grid">
      <label>Frame name<input value={name} maxLength={80} required onChange={event => { mark('@name');setName(event.target.value); }}/></label>
      {settings.order !== 'latest' && <label>Seconds per photo<input type="number" min="5" max="3600" required value={settings.intervalSeconds} onChange={event => change('intervalSeconds', Number(event.target.value))}/></label>}
      <label>Photo order
        <select value={settings.order} onChange={event => change('order', event.target.value)}>
          <option value="shuffle">Shuffle</option>
          <option value="chronological">Chronological</option>
          <option value="on-this-day">Photos On This Day (Mixed)</option>
          <option value="today" disabled={frame.heartbeat?.versionCode > 0 && frame.heartbeat.versionCode < 36}>Today</option>
          <option value="latest" disabled={frame.heartbeat?.versionCode > 0 && frame.heartbeat.versionCode < 47}>Latest Only (Static)</option>
        </select>
        {settings.order === 'today' && <small>Today loops through photos captured today, earliest first, in the frame’s time zone.</small>}
        {frame.heartbeat?.versionCode > 0 && frame.heartbeat.versionCode < 47 && <small>Latest Only requires Family Frame 0.15.0 or later.</small>}
      </label>
      {settings.order === 'latest' ?
        <LatestAlbum frame={frame} api={api} sources={sources} value={settings.latestAlbum ?? ''}
          onScope={setLatestScope} edited={dirty.current.has('latestAlbum')}
          onChange={value => change('latestAlbum', value)} /> : <>
      <label>Alternate Libraries<select value={settings.alternateLibraries??'off'} onChange={event=>change('alternateLibraries',event.target.value)}><option value="off">Off - mix libraries</option>{[['daily','Daily'],['weekly','Weekly'],['monthly','Monthly']].map(([value,label])=><option key={value} value={value} disabled={frame.heartbeat?.versionCode > 0 && frame.heartbeat.versionCode < 37}>{label}</option>)}</select><small>Play one enabled library per calendar period in the frame's time zone. Daily changes at midnight, Weekly on Monday, Monthly on the first. Requires app 0.9.0 or later.</small>{settings.alternateLibraries!=='off' && settings.alternateLibraries===frame.settings.alternateLibraries && frame.rotation && <small>Active library: {sources.find(source=>source.id===frame.rotation.activeSourceId)?.name || 'No enabled library with shared photos'}{frame.rotation.nextChangeAt ? ` - next change ${new Date(frame.rotation.nextChangeAt).toLocaleString(undefined,{timeZone:settings.timezone})}` : ''}</small>}</label>
      <label>On This Day target share (%)<input type="number" min="0" max="100" required value={settings.onThisDayWeightPercent??50} onChange={event=>change('onThisDayWeightPercent',Number(event.target.value))}/><small>Small matching sets are reduced to10% per available matching photo, up to this target. Other cached photos provide variety.</small></label>
      <label>On This Day online prefetch<input type="number" min="0" max="100" required value={settings.onThisDayBufferPhotos??24} onChange={event=>change('onThisDayBufferPhotos',Number(event.target.value))}/><small>Extra downloaded photos at once;0 uses cached matches only. Shares the byte budget and preserves the main random cache.</small></label>
      </>}
      <label>Image alignment<select value={settings.photoAlignment} onChange={event=>change('photoAlignment',event.target.value)}><option value="bottom">Bottom</option><option value="top">Top</option></select><small>Default Fill alignment; face protection may shift the crop. Vertical drags temporarily inspect the rest of the image.</small></label>
      <label>Photo fit<select value={settings.fit} onChange={event => change('fit', event.target.value)}><option value="contain">Show the whole photo</option><option value="cover">Fill the screen (may crop)</option></select></label>
      <label className="check-label"><input type="checkbox" checked={settings.showDate} onChange={event => change('showDate', event.target.checked)}/>Show photo date</label>
      <label className="check-label"><input type="checkbox" checked={settings.showAlbum} onChange={event => change('showAlbum', event.target.checked)}/>Show album name</label>
    </div></div>
    <div className="settings-section"><div><h3>Comfort & quiet</h3><p>Choose the right brightness and a daily rest.</p></div><div className="form-grid">
      <label>Brightness <span className="range-value">{settings.brightness}%</span><input type="range" min="0" max="100" value={settings.brightness} onChange={event => change('brightness', Number(event.target.value))}/></label>
      <label>Volume <span className="range-value">{settings.volume}%</span><input type="range" min="0" max="100" value={settings.volume} onChange={event => change('volume', Number(event.target.value))}/></label>
      <label>Touch-wake duration<select value={settings.sleepWakeMinutes??1} onChange={event=>change('sleepWakeMinutes',Number(event.target.value))}>{[1,2,5,10,15,30].map(minutes=><option key={minutes} value={minutes}>{minutes} {minutes===1?'minute':'minutes'}</option>)}</select><small>App 0.10.0 or later: tap during scheduled backlight sleep to wake temporarily, then return to sleep. Default: 1 minute.</small></label>
      <label>Sleep from<input type="time" required value={settings.sleepStart} onChange={event => change('sleepStart', event.target.value)}/></label>
      <label>Wake at<input type="time" required value={settings.sleepEnd} onChange={event => change('sleepEnd', event.target.value)}/></label>
      <label>Time zone<input value={settings.timezone} required placeholder="America/New_York" onChange={event => change('timezone', event.target.value)}/></label>
      <div className="fine-print field-note">Use a time zone such as America/New_York. Set matching sleep and wake times to keep the slideshow on all day.</div>
    </div></div>
    <DimmingSettings settings={settings} change={change} frame={frame}/>
    <GeographicSettings settings={settings} change={change} frame={frame} api={api}/>
    <ClockSettings settings={settings} change={change}/>
    <div className="settings-section"><div><h3>Ready for offline days</h3><p>Choose how much space this frame can use for its saved photos.</p></div><div className="cache-settings-content">
      <div className="form-grid"><label>Photo cache limit (GiB)<input aria-describedby="cache-budget-help" type="number" min="0.0625" max="16" step="any" required value={budgetGiB} onChange={event => { mark('cacheBudgetBytes');setBudgetGiB(event.target.value); }}/></label>
        <label>Maximum cached photos<input type="number" min="1" max="1000" required value={settings.maxCachePhotos} onChange={event => change('maxCachePhotos', Number(event.target.value))}/></label></div>
      <p className="cache-budget-help" id="cache-budget-help">Choose 64 MiB–16 GiB for saved photos and in-progress photo downloads combined; 12 MiB inside that allowance is reserved for safe replacement. Compatible frame software also preserves at least <strong>1 GiB free</strong>, even if your chosen limit is larger than the available space. The photo-count limit stays separate, and the frame may hold fewer photos when either limit is reached.</p>
      <p className="cache-budget-help">Changing this managed limit replaces a local cache-limit choice on the frame at its next sync. The frame’s current limit and last reported storage appear below.</p>
      <StorageSummary frame={frame} budgetBytes={parseBudgetGiB(budgetGiB)}/>
    </div></div>
  </form>;
}
