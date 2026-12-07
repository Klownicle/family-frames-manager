using FamilyFrames;
using Microsoft.Extensions.Configuration;

int checks=0;
void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
const string other="00000000-0000-0000-0000-000000000002", album="00000000-0000-0000-0000-000000000101", asset="00000000-0000-0000-0000-000000000201";
string directory=Path.Combine(Path.GetTempPath(),"family-library-test-"+Guid.NewGuid().ToString("N"));
try
{
    var store=new StateStore(directory);
    store.Change(db=>{db.Sources.Add(new Source{Id=other,Name="Second",ApiKey="second-source-api-key"});return true;});
    var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Frame:ImmichApiKey","first-source-api-key"}}).Build();
    using var sources=new SourceLibraries(store,config,false,key=>new FakeLibrary(key));
    var selections=new[]{new LibrarySelection{SourceId=Source.DefaultId,AlbumIds=[album]},new LibrarySelection{SourceId=other,AlbumIds=[album]}};
    var frame=new Frame{Libraries=selections};store.Change(db=>{db.Frames.Add(frame);return true;});
    using(var account=sources.AcquireFrame(frame))
    {
        var photos=await CachePolicy.Select(account.Frame,account.Library,default,account.Source.CollectionId);
        Check(photos.Length==2,"Both libraries contribute");Check(photos.Select(p=>p.Id).Distinct().Count()==2,"Identical upstream asset IDs are isolated");
        foreach(var photo in photos){Check(photo.SourceId is not null&&photo.SourceName is not null,"Source labels retained");var media=await account.Library.Preview(photo.Id,default);Check(System.Text.Encoding.UTF8.GetString(media.Bytes)==(photo.SourceId==other?"second-source-api-key":"first-source-api-key"),"Media uses exactly its own credential");}
        string scope=account.Source.CollectionId;var disabled=frame with{DisabledSourceIds=[other]};
        using(var paused=sources.AcquireFrame(disabled)){var selected=await CachePolicy.Select(paused.Frame,paused.Library,default,paused.Source.CollectionId);Check(selected.Length==1&&selected[0].SourceId==Source.DefaultId,"Disabled library excluded");Check(paused.Source.CollectionId==scope,"Device toggle does not change collection scope");}
        Check(FrameLibraries.Collection(frame with{Libraries=selections.Reverse().ToArray()},store.Snapshot())==scope,"Library reordering keeps scope");
        store.Change(db=>{int i=db.Sources.FindIndex(s=>s.Id==other);db.Sources[i]=db.Sources[i] with{CollectionId=Guid.NewGuid().ToString()};return true;});
        bool rejected=false;try{account.EnsureCurrent();}catch(ApiException e){rejected=e.Status==409;}Check(rejected,"Credential rotation invalidates an in-flight combined lease");
    }
    var legacy=frame with{Libraries=null,AlbumIds=[album]};using(var account=sources.AcquireFrame(legacy)){var photos=await CachePolicy.Select(account.Frame,account.Library,default,account.Source.CollectionId);Check(photos.Single().Id==asset,"Legacy single-library photo IDs retained");}
    Check(FrameLibraries.Signature(selections)==FrameLibraries.Signature(selections.Reverse()),"Assignment signature ignores source order");
    Check(new StateStore(directory).Snapshot().SchemaVersion==3,"Combined state is schema3 and survives restart");
    var db=store.Snapshot();db.Releases.Clear();for(int i=1;i<=8;i++)db.Releases.Add(new(Guid.NewGuid().ToString(),i,"0.1."+i,new string('a',64),100,DateTimeOffset.UtcNow));
    string pinned=db.Releases[0].Id;db.Frames.Add(new Frame{ReleaseId=pinned});var removed=ManagerPolicy.Prune(db);
    Check(db.Releases.Count==6&&db.Releases.Any(r=>r.Id==pinned)&&removed.Length==2,"Retain latest five and assigned older APK");
    string overrideKey="dashboard-default-key-override",overrideScope=Guid.NewGuid().ToString();
    store.Change(state=>{int i=state.Sources.FindIndex(s=>s.Id==Source.DefaultId);state.Sources[i]=state.Sources[i] with{ApiKey=overrideKey,CollectionId=overrideScope};return true;});
    var changedEnvironment=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Frame:ImmichApiKey","different-environment-bootstrap-key"}}).Build();
    using(var restarted=new SourceLibraries(new StateStore(directory),changedEnvironment,false,key=>new FakeLibrary(key)))
    using(var account=restarted.Acquire()){
        Check(account.Source.CollectionId==overrideScope,"A dashboard default-key override keeps its scope across environment changes/restart");
        Check(System.Text.Encoding.UTF8.GetString((await account.Library.Preview(asset,default)).Bytes)==overrideKey,"Default library reads use the saved dashboard replacement");
        Check(!System.Text.Json.JsonSerializer.Serialize(account.Source.Public(true)).Contains(overrideKey),"Replacement key stays out of public source metadata");
    }
    Console.WriteLine($"Passed {checks} combined-library, migration and retention checks.");
}
finally{if(Directory.Exists(directory))Directory.Delete(directory,true);}

sealed class FakeLibrary(string key):IPhotoLibrary
{
    public bool Configured=>true;public string Mode=>"test";
    public Task<Album[]> Albums(CancellationToken ct)=>Task.FromResult<Album[]>([new("00000000-0000-0000-0000-000000000101","Album",1,null)]);
    public Task<Photo[]> AlbumPhotos(string id,CancellationToken ct)=>Task.FromResult<Photo[]>([new("00000000-0000-0000-0000-000000000201","Album",null,null)]);
    public Task<Photo?> Photo(string id,CancellationToken ct,bool fresh=false)=>Task.FromResult<Photo?>(new(id,null,null,null));
    public Task<Media> Preview(string id,CancellationToken ct)=>Task.FromResult(new Media(System.Text.Encoding.UTF8.GetBytes(key),"image/jpeg"));
}
