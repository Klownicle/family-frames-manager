using FamilyFrames;
using Microsoft.Extensions.Configuration;
int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception(why);}
const long GiB=1024L*1024*1024;
var hb=new Heartbeat{StorageTotalBytes=8*GiB,StorageAvailableBytes=2*GiB,PhotoBytes=GiB,PhotoStagingBytes=0,SecondaryCacheBytes=3*GiB,SecondaryCachePhotos=15000,SecondaryCacheAvailableBytes=GiB,SecondaryCacheState="full"};hb.Validate();Check(true,"Large secondary count is separate from primary count");
foreach(var invalid in new[]{hb with{SecondaryCacheBytes=7*GiB},hb with{SecondaryCacheBytes=-1},hb with{SecondaryCachePhotos=-1},hb with{SecondaryCacheAvailableBytes=-1},hb with{SecondaryCacheState="arbitrary"}}){try{invalid.Validate();throw new Exception("Invalid telemetry accepted");}catch(ApiException e){Check(e.Status==400,"Invalid telemetry rejected");}}
new Heartbeat().Validate();Check(true,"Legacy heartbeat remains valid");
var ids=Enumerable.Range(1,48).Select(n=>Guid.Parse(n.ToString("x32")).ToString()).ToArray();Check(OnlinePlayback.SecondaryIds(string.Join(',',ids)).Length==48,"Revalidation allows bounded48-ID batches");
try{OnlinePlayback.SecondaryIds(string.Join(',',ids.Append("00000000-0000-0000-0000-000000000049")));throw new Exception("Oversized batch accepted");}catch(ApiException e){Check(e.Status==400,"Oversized batch rejected");}
string directory=Path.Combine(Path.GetTempPath(),"frame-retention-"+Guid.NewGuid().ToString("N"));
try
{
    var state=new StateStore(directory);
    var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Frame:ImmichApiKey","default-readonly-fixture-key"}}).Build();
    using var sources=new SourceLibraries(state,config,true,_=>new RetentionFixture());
    string other="00000000-0000-0000-0000-000000000002",album="00000000-0000-0000-0000-000000000101",asset="00000000-0000-0000-0000-000000000201";
    state.Change(db=>{db.Sources.Add(new Source{Id=other,Name="Second fixture",ApiKey="second-readonly-fixture-key"});return true;});
    var frame=new Frame{Libraries=[new(){SourceId=Source.DefaultId,AlbumIds=[album]},new(){SourceId=other,AlbumIds=[album]}],DisabledSourceIds=[other],Settings=new(){Order="today"}};
    using var active=sources.AcquireFrame(frame);
    var activePhotos=await CachePolicy.Eligible(active.Frame,active.Library,CancellationToken.None);
    Check(activePhotos.Retainable(active.Frame,active.Source.CollectionId).Length==1,"Normal acquisition still excludes the disabled source before enumeration");
    using var retention=sources.AcquireFrame(frame,includeDisabled:true);
    var all=await CachePolicy.Eligible(retention.Frame,retention.Library,CancellationToken.None);
    var saved=all.Retainable(retention.Frame,retention.Source.CollectionId);
    Check(saved.Length==2&&saved.Any(p=>p.SourceId==other),"Retention acquisition enumerates still-assigned disabled sources");
    Check(saved.Select(p=>p.Id).Distinct().Count()==2,"Colliding upstream asset IDs remain source-scoped in retained metadata");
    Check(all.Playable(retention.Frame,retention.Source.CollectionId,DateTimeOffset.Parse("2026-12-11T17:00:00Z")).Length==0,"Date playback restrictions remain separate from cache retention");
    Check(retention.Source.CollectionId==active.Source.CollectionId,"Retention and active views keep the same frame collection identity");
    try{await active.Library.Preview(FrameLibraries.ScopedId(other,asset),CancellationToken.None);throw new Exception("Disabled media became accessible");}catch(ApiException e){Check(e.Status==404,"Full retention enumeration does not authorize disabled online media");}
    var removed=frame with{Libraries=[new(){SourceId=Source.DefaultId,AlbumIds=[album]},new(){SourceId=other}]};
    using var narrowed=sources.AcquireFrame(removed,includeDisabled:true);
    var remaining=await CachePolicy.Eligible(narrowed.Frame,narrowed.Library,CancellationToken.None);
    Check(remaining.Retainable(narrowed.Frame,narrowed.Source.CollectionId).All(p=>p.SourceId!=other),"Unsharing an inactive library removes its retained photos");
}
finally{if(Directory.Exists(directory))Directory.Delete(directory,true);}
Console.WriteLine($"Passed {count} secondary telemetry/revalidation/disabled-source assertions.");

sealed class RetentionFixture:IPhotoLibrary
{
    public bool Configured=>true;public string Mode=>"host-fixture";
    private static Photo Asset=>new("00000000-0000-0000-0000-000000000201","Fixture album",DateTimeOffset.Parse("2020-01-01T00:00:00Z"),null);
    public Task<Album[]> Albums(CancellationToken ct)=>Task.FromResult(Array.Empty<Album>());
    public Task<Photo[]> AlbumPhotos(string id,CancellationToken ct)=>Task.FromResult(new[]{Asset});
    public Task<Photo?> Photo(string id,CancellationToken ct,bool fresh=false)=>Task.FromResult<Photo?>(id==Asset.Id?Asset:null);
    public Task<Media> Preview(string id,CancellationToken ct)=>throw new InvalidOperationException("Host test must not fetch previews.");
}
