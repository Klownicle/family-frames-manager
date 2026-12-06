import React, { useState } from 'react';
import { StorageSummary } from './StorageSummary.jsx';
import { DEFAULT_CACHE_BUDGET, GIB, parseBudgetGiB, isCacheBudget } from './storage.js';

export function FrameSettings({ frame, api, onUpdate, defaults, Notice }) {
  const initial = { ...defaults, ...frame.settings };
  const [name, setName] = useState(frame.name);
  const [settings, setSettings] = useState(initial);
  const [budgetGiB, setBudgetGiB] = useState(String((isCacheBudget(initial.cacheBudgetBytes) ? initial.cacheBudgetBytes : DEFAULT_CACHE_BUDGET) / GIB));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const change = (key, value) => { setSettings(previous => ({ ...previous, [key]: value })); setSaved(false); };
  async function save(event) {
    event.preventDefault(); setBusy(true); setError('');
    try {
      const cacheBudgetBytes = parseBudgetGiB(budgetGiB);
      if (cacheBudgetBytes == null) throw new Error('Choose a photo cache limit between 0.0625 GiB (64 MiB) and 16 GiB.');
      const result = await api(`/api/admin/frames/${encodeURIComponent(frame.id)}`, { method: 'PATCH', body: { name: name.trim(), settings: { ...settings, cacheBudgetBytes } } });
      onUpdate(result); setSettings(result.settings); setBudgetGiB(String(result.settings.cacheBudgetBytes / GIB)); setSaved(true);
    } catch (cause) { setError(cause.message); }
    finally { setBusy(false); }
  }
  return <form className="panel settings-panel" onSubmit={save}>
    <div className="section-heading"><div><h2>Make it feel just right.</h2><p>Settings are applied when the frame next connects.</p></div><button className="primary" disabled={busy}>{busy ? 'Saving…' : 'Save settings'}</button></div>
    <Notice>{error}</Notice><Notice type="success">{saved ? 'Settings saved for this frame.' : ''}</Notice>
    <div className="settings-section"><div><h3>The everyday details</h3><p>Give the frame a name and set the pace.</p></div><div className="form-grid">
      <label>Frame name<input value={name} maxLength={80} required onChange={event => { setName(event.target.value); setSaved(false); }}/></label>
      <label>Seconds per photo<input type="number" min="5" max="3600" required value={settings.intervalSeconds} onChange={event => change('intervalSeconds', Number(event.target.value))}/></label>
      <label>Photo order<select value={settings.order} onChange={event => change('order', event.target.value)}><option value="shuffle">Shuffle</option><option value="chronological">Chronological</option><option value="on-this-day">Photos On This Day (Any Day Fallback)</option></select></label>
      <label>Photo fit<select value={settings.fit} onChange={event => change('fit', event.target.value)}><option value="contain">Show the whole photo</option><option value="cover">Fill the screen (may crop)</option></select></label>
      <label className="check-label"><input type="checkbox" checked={settings.showDate} onChange={event => change('showDate', event.target.checked)}/>Show photo date</label>
      <label className="check-label"><input type="checkbox" checked={settings.showAlbum} onChange={event => change('showAlbum', event.target.checked)}/>Show album name</label>
    </div></div>
    <div className="settings-section"><div><h3>Comfort & quiet</h3><p>Choose the right brightness and a daily rest.</p></div><div className="form-grid">
      <label>Brightness <span className="range-value">{settings.brightness}%</span><input type="range" min="0" max="100" value={settings.brightness} onChange={event => change('brightness', Number(event.target.value))}/></label>
      <label>Volume <span className="range-value">{settings.volume}%</span><input type="range" min="0" max="100" value={settings.volume} onChange={event => change('volume', Number(event.target.value))}/></label>
      <label>Sleep from<input type="time" required value={settings.sleepStart} onChange={event => change('sleepStart', event.target.value)}/></label>
      <label>Wake at<input type="time" required value={settings.sleepEnd} onChange={event => change('sleepEnd', event.target.value)}/></label>
      <label>Time zone<input value={settings.timezone} required placeholder="America/New_York" onChange={event => change('timezone', event.target.value)}/></label>
      <div className="fine-print field-note">Use a time zone such as America/New_York. Set matching sleep and wake times to keep the slideshow on all day.</div>
    </div></div>
    <div className="settings-section"><div><h3>Ready for offline days</h3><p>Choose how much space this frame can use for its saved photos.</p></div><div className="cache-settings-content">
      <div className="form-grid"><label>Photo cache limit (GiB)<input aria-describedby="cache-budget-help" type="number" min="0.0625" max="16" step="any" required value={budgetGiB} onChange={event => { setBudgetGiB(event.target.value); setSaved(false); }}/></label>
        <label>Maximum cached photos<input type="number" min="1" max="1000" required value={settings.maxCachePhotos} onChange={event => change('maxCachePhotos', Number(event.target.value))}/></label></div>
      <p className="cache-budget-help" id="cache-budget-help">Choose 64 MiB–16 GiB for saved photos and in-progress photo downloads combined; 12 MiB inside that allowance is reserved for safe replacement. Compatible frame software also preserves at least <strong>1 GiB free</strong>, even if your chosen limit is larger than the available space. The photo-count limit stays separate, and the frame may hold fewer photos when either limit is reached.</p>
      <p className="cache-budget-help">Changing this managed limit replaces a local cache-limit choice on the frame at its next sync. The frame’s current limit and last reported storage appear below.</p>
      <StorageSummary frame={frame} budgetBytes={parseBudgetGiB(budgetGiB)}/>
    </div></div>
  </form>;
}
