using FamilyFrames;
int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception(why);}
const long GiB=1024L*1024*1024;
var hb=new Heartbeat{StorageTotalBytes=8*GiB,StorageAvailableBytes=2*GiB,PhotoBytes=GiB,PhotoStagingBytes=0,SecondaryCacheBytes=3*GiB,SecondaryCachePhotos=15000,SecondaryCacheAvailableBytes=GiB,SecondaryCacheState="full"};hb.Validate();Check(true,"Large secondary count is separate from primary count");
foreach(var invalid in new[]{hb with{SecondaryCacheBytes=7*GiB},hb with{SecondaryCacheBytes=-1},hb with{SecondaryCachePhotos=-1},hb with{SecondaryCacheAvailableBytes=-1},hb with{SecondaryCacheState="arbitrary"}}){try{invalid.Validate();throw new Exception("Invalid telemetry accepted");}catch(ApiException e){Check(e.Status==400,"Invalid telemetry rejected");}}
new Heartbeat().Validate();Check(true,"Legacy heartbeat remains valid");
var ids=Enumerable.Range(1,48).Select(n=>Guid.Parse(n.ToString("x32")).ToString()).ToArray();Check(OnlinePlayback.SecondaryIds(string.Join(',',ids)).Length==48,"Revalidation allows bounded48-ID batches");
try{OnlinePlayback.SecondaryIds(string.Join(',',ids.Append("00000000-0000-0000-0000-000000000049")));throw new Exception("Oversized batch accepted");}catch(ApiException e){Check(e.Status==400,"Oversized batch rejected");}
Console.WriteLine($"Passed {count} secondary telemetry/revalidation assertions.");
