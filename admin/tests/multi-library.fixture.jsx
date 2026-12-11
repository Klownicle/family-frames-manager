// Actual application and controls, entirely synthetic data and no network access.
const one='11111111-1111-1111-1111-111111111111',two='22222222-2222-2222-2222-222222222222';
const key='synthetic-manager-preview-key';
let policy={releaseRetention:5,maxAlbumAssignments:200,maxPhotoAssignments:1000};
let frame={id:'synthetic-frame',name:'Family pilot',sourceId:one,albumIds:['00000000-0000-0000-0000-000000000101'],photoIds:[],libraries:[{sourceId:one,albumIds:['00000000-0000-0000-0000-000000000101'],photoIds:[],managedUploads:false},{sourceId:two,albumIds:[],photoIds:[],managedUploads:false}],online:true,lastSeen:new Date().toISOString(),settings:{intervalSeconds:15,order:'on-this-day',fit:'cover',showDate:true,showAlbum:true,brightness:75,volume:25,sleepStart:'22:00',sleepEnd:'07:00',timezone:'America/New_York',maxCachePhotos:500,cacheBudgetBytes:536870912,onThisDayBufferPhotos:24,onThisDayWeightPercent:50},heartbeat:{versionCode:24,appVersion:'0.2.1',uptimeSeconds:3600,cachedPhotos:2,freeBytes:2e9,device:{manufacturer:'Synthetic',model:'Test frame',androidVersion:'8.1',apiLevel:27,firmware:'Test',architecture:'arm',screenWidth:1280,screenHeight:800,densityDpi:160,memoryTotalBytes:1e9}}};
const sources=[{id:one,name:'Family archive',configured:true,isDefault:true},{id:two,name:'Scanned memories',configured:true,isDefault:false}];
const json=(value,status=200)=>new Response(JSON.stringify(value),{status,headers:{'Content-Type':'application/json'}});
window.fixture={key,saves:[]};
window.fetch=async(path,options={})=>{
 if(new Headers(options.headers).get('Authorization')!==`Bearer ${key}`)return json({detail:'Sign in with the synthetic key shown above.'},401);
 const u=new URL(path,location.origin),p=u.pathname;
 if(p==='/api/admin/health')return json({mode:'fixtures',immichConfigured:true,immichReachable:true});
 if(p==='/api/admin/frames')return json([frame]);
 if(p==='/api/admin/sources')return json(sources);
 if(p==='/api/admin/policy'){if(options.method==='PUT')policy=JSON.parse(options.body);return json(policy);}
 if(p==='/api/admin/releases')return json([]);
 if(p==='/api/admin/library/albums')return json([{id:'00000000-0000-0000-0000-000000000101',name:'Shared memories',assetCount:1}]);
 if(p==='/api/admin/library/photos'||p==='/api/admin/library/managed')return json([{id:'00000000-0000-0000-0000-000000000201',albumName:'Shared memories',takenAt:'2024-12-07T12:00:00Z'}]);
 if(p==='/api/admin/frames/synthetic-frame/libraries'){
  const change=JSON.parse(options.body);frame={...frame,libraries:Array.isArray(change)?change:change.libraries,settings:{...frame.settings,...(!Array.isArray(change)&&change.libraryOverrides?{libraryOverrides:change.libraryOverrides}:{})}};window.fixture.saves.push(frame.libraries);return json(frame);
 }
 if(p==='/api/admin/frames/synthetic-frame'&&options.method==='PATCH'){const patch=JSON.parse(options.body);frame={...frame,...patch,settings:{...frame.settings,...patch.settings}};return json(frame);}
 if(p==='/api/admin/frames/synthetic-frame/cache')return json({stale:false,reportedAt:new Date().toISOString(),total:2,collectionId:'synthetic-collection',items:[{id:'cached-one',available:false,albumName:'Shared memories',sourceName:'Family archive'},{id:'cached-two',available:false,albumName:'Shared memories',sourceName:'Scanned memories'}]});
 if(p==='/api/admin/frames/synthetic-frame/remote')return json({session:null});
 return json({detail:'Synthetic preview does not provide media or perform remote operations.'},404);
};
void import('../src/main.jsx');
