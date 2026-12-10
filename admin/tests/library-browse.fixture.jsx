import React, { useCallback, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { MultiLibraryAssignments } from '../src/MultiLibraryAssignments.jsx';
import '../src/styles.css';
const one='11111111-1111-1111-1111-111111111111',two='22222222-2222-2222-2222-222222222222';
const album='00000000-0000-0000-0000-000000000101',photo='00000000-0000-0000-0000-000000000201';
const sources=[{id:one,name:'Archive'},{id:two,name:'Scans'}];
const makeFrame=count=>({id:'synthetic',sourceId:one,albumIds:[album],photoIds:[],libraries:sources.slice(0,count).map(source=>({sourceId:source.id,albumIds:source.id===one?[album]:[],photoIds:[],managedUploads:false}))});
const components={Icon:()=>null,Notice:({children})=>children?<p role="status">{children}</p>:null,
  Empty:({title,children})=><div className="empty"><h3>{title}</h3><p>{children}</p></div>,Thumbnail:()=> <span>Sample photo</span>};
function Fixture(){
  const [frame,setFrame]=useState(()=>makeFrame(2)),[saved,setSaved]=useState('');
  const api=useCallback(async(path,options={})=>{
    const url=new URL(path,'https://frame.invalid');
    if(url.pathname==='/api/admin/policy')return {};
    if(url.pathname==='/api/admin/library/albums')return [{id:album,name:'Holiday',assetCount:1}];
    if(url.pathname==='/api/admin/library/photos'||url.pathname==='/api/admin/library/managed')return [{id:photo,description:'Sample memory'}];
    if(url.pathname==='/api/admin/frames/synthetic/libraries'){
      setSaved(JSON.stringify(options.body));return {...makeFrame(options.body.length),libraries:options.body};
    }
    throw Error('Unexpected synthetic request');
  },[]);
  return <main style={{padding:32}}><p>SYNTHETIC TEST DATA — no real photos, credentials or network</p>
    <div className="button-row"><button onClick={()=>{setFrame(makeFrame(1));setSaved('');}}>Use one library</button><button onClick={()=>{setFrame(makeFrame(2));setSaved('');}}>Use two libraries</button></div>
    <output aria-label="Saved libraries">{saved}</output>
    <MultiLibraryAssignments key={frame.libraries.length} frame={frame} sources={sources} api={api} onUpdate={setFrame} components={components}/>
  </main>;
}
createRoot(document.getElementById('root')).render(<Fixture/>);
