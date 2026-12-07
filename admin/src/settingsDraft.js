export function mergeSettings(server,local,dirty){
  return {...server,...Object.fromEntries([...dirty].filter(key=>key!=='@name').map(key=>[key,local[key]]))};
}
export function settingsPatch(settings,dirty,budget){
  return Object.fromEntries([...dirty].filter(key=>key!=='@name').map(key=>[key,key==='cacheBudgetBytes'?budget:settings[key]]));
}
