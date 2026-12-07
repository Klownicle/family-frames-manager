import React,{useEffect,useRef,useState}from'react';import land from'./worldLand.json';import{mapPoint,mapView,CLOCK_FORMATS}from'./overlaySettings.js';
export function LocationSearch({api,onSelect}){
 const[query,setQuery]=useState(''),[results,setResults]=useState([]),[busy,setBusy]=useState(false),[message,setMessage]=useState('');const generation=useRef(0),abort=useRef(null);
 useEffect(()=>()=>{generation.current++;abort.current?.abort();},[]);
 const edited=value=>{generation.current++;abort.current?.abort();setQuery(value);setResults([]);setMessage('');setBusy(false);};
 const search=async()=>{const term=query.trim();if(term.length<2){setMessage('Enter at least two characters.');return;}abort.current?.abort();const controller=new AbortController();abort.current=controller;const request=++generation.current;setBusy(true);setMessage('');setResults([]);try{const value=await api('/api/admin/locations?query='+encodeURIComponent(term),{signal:controller.signal});if(request!==generation.current)return;setResults(value.results??[]);setMessage(value.results?.length?'Choose a match to fill in its name and coordinates.':'No matches found. Try a nearby town, a postal code, or use the map.');}catch(error){if(request===generation.current&&error.name!=='AbortError')setMessage(error.message);}finally{if(request===generation.current)setBusy(false);}};
 return <div className="location-search"><div className="map-toolbar"><label>Type your location<input value={query} maxLength="100" placeholder="City, town or postal code" onChange={e=>edited(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'){e.preventDefault();search();}}}/></label><button type="button" onClick={search} disabled={busy||query.trim().length<2}>{busy?'Searching…':'Search'}</button></div><p role="status" aria-live="polite">{message}</p>{results.length>0&&<ul className="location-results">{results.map((place,i)=><li key={i}><button type="button" className="secondary" onClick={()=>{onSelect(place);generation.current++;setResults([]);setMessage('Selected '+place.label+'. Save settings to apply.');}}><strong>{place.label}</strong><small>{place.latitude.toFixed(4)}, {place.longitude.toFixed(4)}</small></button></li>)}</ul>}<p className="fine-print">Search sends the entered place to Open-Meteo. Location data: GeoNames · CC BY4.0.</p></div>;
}
const outline=land.map(ring=>ring.map(([lon,lat],i)=>`${i?'L':'M'}${lon+180},${90-lat}`).join(' ')+'Z').join(' ');
export function WorldMap({latitude,longitude,onPin}){
 const[zoom,setZoom]=useState(1),[center,setCenter]=useState({x:180,y:90});const drag=useRef(null);const view=mapView(center,zoom);
 const pin=point=>onPin(point.latitude,point.longitude);
 const changeZoom=factor=>{setZoom(v=>Math.max(1,Math.min(32,v*factor)));setCenter({x:longitude+180,y:90-latitude});};
 return <div className="world-map"><svg viewBox={`${view.x} ${view.y} ${view.width} ${view.height}`} role="application" aria-label="World map: tap to place a weather pin, drag to pan. Arrow keys move the pin; plus and minus zoom." tabIndex="0"
  onPointerDown={e=>{e.currentTarget.setPointerCapture(e.pointerId);drag.current={x:e.clientX,y:e.clientY,center,view,moved:false};}}
  onPointerMove={e=>{const d=drag.current;if(!d)return;const box=e.currentTarget.getBoundingClientRect();if(Math.hypot(e.clientX-d.x,e.clientY-d.y)>6)d.moved=true;if(d.moved){const v=mapView({x:d.center.x-(e.clientX-d.x)/box.width*d.view.width,y:d.center.y-(e.clientY-d.y)/box.height*d.view.height},zoom);setCenter({x:v.x+v.width/2,y:v.y+v.height/2});}}}
  onPointerUp={e=>{const d=drag.current;if(d&&!d.moved)pin(mapPoint(e.clientX,e.clientY,e.currentTarget.getBoundingClientRect(),view));drag.current=null;}}
  onPointerCancel={()=>{drag.current=null;}}
  onKeyDown={e=>{let a=latitude,b=longitude;const step=1/zoom;if(e.key==='ArrowLeft')b-=step;else if(e.key==='ArrowRight')b+=step;else if(e.key==='ArrowUp')a+=step;else if(e.key==='ArrowDown')a-=step;else if(e.key==='+'||e.key==='='){e.preventDefault();changeZoom(2);return;}else if(e.key==='-'){e.preventDefault();changeZoom(.5);return;}else return;e.preventDefault();onPin(Math.max(-90,Math.min(90,a)),Math.max(-180,Math.min(180,b)));}}>
  <rect x="0" y="0" width="360" height="180" fill="#153747"/><path d={outline} fill="#699485"/>
  <g stroke="#7dc5cf" strokeOpacity=".2" strokeWidth={.4/zoom}>{Array.from({length:13},(_,i)=><line key={'x'+i} x1={i*30} x2={i*30} y1="0" y2="180"/>)}{Array.from({length:7},(_,i)=><line key={'y'+i} y1={i*30} y2={i*30} x1="0" x2="360"/>)}</g>
  <g transform={`translate(${longitude+180} ${90-latitude})`} stroke="#ffd28b" strokeWidth={1.3/zoom} fill="none"><circle r={3/zoom}/><path d={`M${-6/zoom},0 H${6/zoom} M0,${-6/zoom} V${6/zoom}`}/></g>
 </svg><div className="map-toolbar"><button type="button" className="secondary" onClick={()=>changeZoom(.5)} disabled={zoom===1}>− Zoom out</button><button type="button" className="secondary" onClick={()=>changeZoom(2)} disabled={zoom===32}>+ Zoom in</button><small>Tap to drop a pin · drag to pan · Made with Natural Earth</small></div></div>;
}
export function GeographicSettings({settings,change,frame,api}){
 const pin=(a,b)=>{change('weatherLatitude',a);change('weatherLongitude',b);change('weatherLocationSet',true);};
 return <div className="settings-section"><div><h3>Geographic</h3><p>Choose a place for this frame’s weather.</p></div><div>
  <LocationSearch api={api} onSelect={place=>{pin(place.latitude,place.longitude);change('weatherLocationName',place.label);}}/>
  <WorldMap latitude={Number(settings.weatherLatitude)} longitude={Number(settings.weatherLongitude)} onPin={pin}/>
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
  {!settings.weatherLocationSet&&<p className="fine-print">Drop a pin or enter coordinates before enabling weather.</p>}
  {frame.heartbeat?.weatherError&&<p className="notice" role="status">{frame.heartbeat.weatherError}</p>}
  <p className="fine-print">Weather defaults to the right. Widgets on the same side stack, with the narrower box on top (shorter first if widths match), and move above the photo caption or playback controls when needed. The saved location name appears in the weather widget. Failed/offline weather hides on the slideshow. Updates about every15 minutes. Your chosen coordinates go to <a href="https://open-meteo.com/" target="_blank" rel="noreferrer">Open-Meteo</a> only when enabled. Weather data: CC BY4.0. The offline map never reads GPS or photo locations.</p>
 </div></div>;
}
export function ClockSettings({settings,change}){return <div className="settings-section"><div><h3>Date & time</h3><p>Show the frame’s current local date and time.</p></div><div className="form-grid">
 <label className="check-label"><input type="checkbox" checked={settings.showClock} onChange={e=>change('showClock',e.target.checked)}/>Show Date & Time on Screen</label>
 <label>On-screen format<select value={settings.clockFormat} onChange={e=>change('clockFormat',e.target.value)}>{CLOCK_FORMATS.map(([key,label])=><option key={key} value={key}>{label}</option>)}</select></label>
 <label>Clock text size<input type="number" min="14" max="48" required value={settings.clockTextSize} onChange={e=>change('clockTextSize',Number(e.target.value))}/></label>
 <label>Clock position<select value={settings.clockPosition} onChange={e=>change('clockPosition',e.target.value)}><option value="left">Left</option><option value="right">Right</option></select></label>
 <p className="fine-print">Uses the frame time zone. The clock defaults to the left. Widgets sharing a side stack and move above captions/controls when they appear. Photo capture-date captions remain separate.</p>
 </div></div>;}
