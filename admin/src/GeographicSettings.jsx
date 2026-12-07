import React,{useEffect,useRef,useState}from'react';import{CLOCK_FORMATS}from'./overlaySettings.js';
export function LocationSearch({api,onSelect}){
 const[query,setQuery]=useState(''),[results,setResults]=useState([]),[busy,setBusy]=useState(false),[message,setMessage]=useState('');const generation=useRef(0),abort=useRef(null);
 useEffect(()=>()=>{generation.current++;abort.current?.abort();},[]);
 const edited=value=>{generation.current++;abort.current?.abort();setQuery(value);setResults([]);setMessage('');setBusy(false);};
 const search=async()=>{const term=query.trim();if(term.length<2){setMessage('Enter at least two characters.');return;}abort.current?.abort();const controller=new AbortController();abort.current=controller;const request=++generation.current;setBusy(true);setMessage('');setResults([]);try{const value=await api('/api/admin/locations?query='+encodeURIComponent(term),{signal:controller.signal});if(request!==generation.current)return;setResults(value.results??[]);setMessage(value.results?.length?'Choose a match to fill in its name and coordinates.':'No matches found. Try a nearby town, a postal code, or enter coordinates.');}catch(error){if(request===generation.current&&error.name!=='AbortError')setMessage(error.message);}finally{if(request===generation.current)setBusy(false);}};
 return <div className="location-search"><div className="map-toolbar"><label>Type your location<input value={query} maxLength="100" placeholder="City, town or postal code" onChange={e=>edited(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'){e.preventDefault();search();}}}/></label><button type="button" onClick={search} disabled={busy||query.trim().length<2}>{busy?'Searching…':'Search'}</button></div><p role="status" aria-live="polite">{message}</p>{results.length>0&&<ul className="location-results">{results.map((place,i)=><li key={i}><button type="button" className="secondary" onClick={()=>{onSelect(place);generation.current++;setResults([]);setMessage('Selected '+place.label+'. Save settings to apply.');}}><strong>{place.label}</strong><small>{place.latitude.toFixed(4)}, {place.longitude.toFixed(4)}</small></button></li>)}</ul>}<p className="fine-print">Search sends the entered place to Open-Meteo. Location data: GeoNames · CC BY4.0.</p></div>;
}
export function GeographicSettings({settings,change,frame,api}){
 const pin=(a,b)=>{change('weatherLatitude',a);change('weatherLongitude',b);change('weatherLocationSet',true);};
 return <div className="settings-section"><div><h3>Geographic</h3><p>Choose a place for this frame’s weather.</p></div><div>
  <LocationSearch api={api} onSelect={place=>{pin(place.latitude,place.longitude);change('weatherLocationName',place.label);}}/>
  <div className="form-grid">
   <label>Latitude<input type="number" min="-90" max="90" step="any" required value={settings.weatherLatitude} onChange={e=>pin(Number(e.target.value),settings.weatherLongitude)}/></label>
   <label>Longitude<input type="number" min="-180" max="180" step="any" required value={settings.weatherLongitude} onChange={e=>pin(settings.weatherLatitude,Number(e.target.value))}/></label>
   <label>Location name<input maxLength="60" placeholder="Optional place name" value={settings.weatherLocationName} onChange={e=>change('weatherLocationName',e.target.value)}/></label>
   <label>Temperature units<select value={settings.weatherUnits} onChange={e=>change('weatherUnits',e.target.value)}><option value="fahrenheit">Fahrenheit · °F</option><option value="celsius">Celsius · °C</option></select></label>
   <label>Weather text size<input type="number" min="14" max="40" required value={settings.weatherTextSize} onChange={e=>change('weatherTextSize',Number(e.target.value))}/></label>
   <label>Weather position<select value={settings.weatherPosition} onChange={e=>change('weatherPosition',e.target.value)}><option value="left">Left</option><option value="right">Right</option></select></label>
   <label className="check-label"><input type="checkbox" disabled={!settings.weatherLocationSet} checked={settings.showWeather} onChange={e=>change('showWeather',e.target.checked)}/>Show weather on screen</label>
   <label className="check-label"><input type="checkbox" checked={settings.weatherDetails} onChange={e=>change('weatherDetails',e.target.checked)}/>Show feels like, humidity & wind</label>
  </div>
  {!settings.weatherLocationSet&&<p className="fine-print">Search for a place or enter coordinates before enabling weather.</p>}
  {frame.heartbeat?.weatherError&&<p className="notice" role="status">{frame.heartbeat.weatherError}</p>}
  <p className="fine-print">Weather defaults to the right. Widgets on the same side stack, with the narrower box on top (shorter first if widths match), and move above the photo caption or playback controls when needed. The saved location name appears in the weather widget. Failed/offline weather hides on the slideshow. Updates about every15 minutes. Your chosen coordinates go to <a href="https://open-meteo.com/" target="_blank" rel="noreferrer">Open-Meteo</a> only when enabled. Weather data: CC BY4.0. GPS and photo locations are not read.</p>
 </div></div>;
}
export function ClockSettings({settings,change}){return <div className="settings-section"><div><h3>Date & time</h3><p>Show the frame’s current local date and time.</p></div><div className="form-grid">
 <label className="check-label"><input type="checkbox" checked={settings.showClock} onChange={e=>change('showClock',e.target.checked)}/>Show Date & Time on Screen</label>
 <label>On-screen format<select value={settings.clockFormat} onChange={e=>change('clockFormat',e.target.value)}>{CLOCK_FORMATS.map(([key,label])=><option key={key} value={key}>{label}</option>)}</select></label>
 <label>Clock text size<input type="number" min="14" max="48" required value={settings.clockTextSize} onChange={e=>change('clockTextSize',Number(e.target.value))}/></label>
 <label>Clock position<select value={settings.clockPosition} onChange={e=>change('clockPosition',e.target.value)}><option value="left">Left</option><option value="right">Right</option></select></label>
 <p className="fine-print">Uses the frame time zone. The clock defaults to the left. Widgets sharing a side stack and move above captions/controls when they appear. Photo capture-date captions remain separate.</p>
 </div></div>;}
