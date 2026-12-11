import React from 'react';
export const LIBRARY_DEFAULTS={alignment:'default',fit:'default'};
export function LibraryOverrideFields({name,value={},change,disabled}){
 const choices={alignment:[['default','Default'],['top','Top'],['bottom','Bottom']],fit:[['default','Default'],['contain','Fit'],['cover','Fill']]};
 return <div className="library-override-fields">{[['alignment','Image Alignment'],['fit','Photo Fit']].map(([key,label])=><label key={key}>{label}<select aria-label={`${name}: ${label}`} disabled={disabled} value={value[key]??'default'} onChange={e=>change(key,e.target.value)}>{choices[key].map(([id,title])=><option key={id} value={id}>{title}</option>)}</select></label>)}</div>;
}
