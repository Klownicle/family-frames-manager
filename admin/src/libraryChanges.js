import {selectionsFor} from './librarySelections.js';

export function libraryChanges(frame, selected, overrides) {
  const attached=selectionsFor(frame);
  return {
    libraries:selected.map(sourceId=>attached.find(s=>s.sourceId===sourceId)||{sourceId,albumIds:[],photoIds:[],managedUploads:false}),
    libraryOverrides:Object.fromEntries(Object.entries(overrides).filter(([source])=>selected.includes(source)).map(([source,value])=>[source,{alignment:value.alignment??'default',fit:value.fit??'default'}]))
  };
}
