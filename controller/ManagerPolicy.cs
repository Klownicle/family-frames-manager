namespace FamilyFrames;

public sealed record ManagerPolicy
{
    public int ReleaseRetention { get; init; } = 5;
    public int MaxAlbumAssignments { get; init; } = 200;
    public int MaxPhotoAssignments { get; init; } = 1000;
    public void Validate()
    {
        if(ReleaseRetention is <1 or >100 || MaxAlbumAssignments is <1 or >5000 || MaxPhotoAssignments is <1 or >20000)
            throw new ApiException(400,"Policy ranges:1–100 releases,1–5,000 albums,1–20,000 direct photos.");
    }
    public static Release[] Prune(Database db)
    {
        var retained=db.Releases.OrderByDescending(r=>r.VersionCode).Take(db.Policy.ReleaseRetention).Select(r=>r.Id)
            .Concat(db.Releases.Where(r=>r.Approved).OrderByDescending(r=>r.VersionCode).Take(1).Select(r=>r.Id))
            .Concat(db.Frames.Where(f=>f.ReleaseId is not null).Select(f=>f.ReleaseId!)).ToHashSet();
        var removed=db.Releases.Where(r=>!retained.Contains(r.Id)).ToArray();
        db.Releases.RemoveAll(r=>!retained.Contains(r.Id));return removed;
    }
}

public sealed record DeviceInformation
{
    public string Manufacturer {get;init;}="";
    public string Model {get;init;}="";
    public string Chipset {get;init;}="";
    public string Board {get;init;}="";
    public string AndroidVersion {get;init;}="";
    public string Firmware {get;init;}="";
    public string Architecture {get;init;}="";
    public int ApiLevel {get;init;}
    public int ScreenWidth {get;init;}
    public int ScreenHeight {get;init;}
    public int DensityDpi {get;init;}
    public long MemoryTotalBytes {get;init;}
    public void Validate()
    {
        if(new[]{Manufacturer,Model,Chipset,Board,AndroidVersion,Firmware,Architecture}.Any(s=>s is null||s.Length>200||s.Any(char.IsControl)) ||
           ApiLevel is <1 or >1000 || ScreenWidth is <1 or >16384 || ScreenHeight is <1 or >16384 || DensityDpi is <1 or >3000 || MemoryTotalBytes<0)
            throw new ApiException(400,"Invalid device information.");
    }
}
public sealed record CacheInventory(string CollectionId,string[] PhotoIds)
{
    public void Validate()
    {
        Security.Id(CollectionId);
        if(PhotoIds is null||PhotoIds.Length>1102||PhotoIds.Any(id=>id is null))throw new ApiException(400,"Invalid cache inventory.");
        foreach(string id in PhotoIds)Security.Id(id);
        if(PhotoIds.Distinct().Count()!=PhotoIds.Length)throw new ApiException(400,"Duplicate inventory entries.");
    }
}
