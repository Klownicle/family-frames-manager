using System.Text.RegularExpressions;

namespace FamilyFrames;

public sealed record OnlinePlaybackRequest(string CollectionId,string Scope,string Seed,string? After=null,string Lane="all",string? Previous=null,string? SourceId=null);

/// <summary>Stateless, bounded pages of a deterministic shuffled deck over assigned assets.
/// The device keeps its cursor; offline retention never limits this eligible pool.</summary>
public static class OnlinePlayback
{
    public static string Scope(Frame frame,string collection,DateTimeOffset? instant=null)
    {
        var now=instant??DateTimeOffset.UtcNow;
        string day=frame.Settings.Order=="today"?DateKey(frame,now)+"@"+frame.Settings.Timezone:frame.Settings.Order=="on-this-day"?DateKey(frame,now):"";
        return Security.Hash("online-v1\0"+frame.Id+"\0"+collection+"\0"+frame.CacheSelectionSeed+"\0"+frame.Settings.Order+"\0"+day+"\0"+string.Join(',',frame.DisabledSourceIds.Order(StringComparer.Ordinal))+(frame.Settings.AlternateLibraries=="off"?"":"\0"+LibraryRotation.Describe(frame,now).Key)+(LibraryPlayback.HasOrders(frame)?"\0"+LibraryPlayback.Signature(frame):""));
    }
    public static bool Today(Photo photo,Frame frame,DateTimeOffset? instant=null)
    {
        var today=TimeZoneInfo.ConvertTime(instant??DateTimeOffset.UtcNow,TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone));
        return photo.TakenAt is DateTimeOffset at&&at.Month==today.Month&&at.Day==today.Day;
    }
    public static string DateKey(Frame frame,DateTimeOffset? instant=null)=>TimeZoneInfo.ConvertTime(instant??DateTimeOffset.UtcNow,TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone)).ToString("yyyy-MM-dd");
    public static bool CurrentDay(Photo photo,Frame frame,DateTimeOffset? instant=null)=>photo.TakenAt is DateTimeOffset at&&TimeZoneInfo.ConvertTime(at,TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone)).ToString("yyyy-MM-dd")==DateKey(frame,instant);
    public static string CaptureRank(Photo photo)=>(photo.TakenAt??DateTimeOffset.MinValue).UtcTicks.ToString("D19")+":"+photo.Id;
    public static string SequenceRevision(Photo[] photos)
    {
        using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach(var photo in photos.OrderBy(p=>p.Id,StringComparer.Ordinal))hash.AppendData(System.Text.Encoding.UTF8.GetBytes(photo.Id+"\0"+CaptureRank(photo)+"\0"+photo.MediaRevision+"\n"));
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    public static bool Wrapped(Photo[] eligible,Frame frame,OnlinePlaybackRequest request,Photo? next)=>(request.SourceId is null?frame.Settings.Order:LibraryPlayback.Order(frame,request.SourceId))=="today"&&next is not null&&eligible.FirstOrDefault(p=>p.Id==request.After) is Photo prior&&string.CompareOrdinal(CaptureRank(next),CaptureRank(prior))<=0;
    public static string[] RetainedIds(string? ids)
    {
        if(string.IsNullOrEmpty(ids))return [];
        var values=ids.Split(',');if(values.Length>2)throw new ApiException(400,"At most two online playback files can be retained.");
        return values.Select(Security.Id).Distinct().ToArray();
    }
    public static string[] SecondaryIds(string? ids)
    {
        if(string.IsNullOrEmpty(ids))return [];
        var values=ids.Split(',');if(values.Length>48)throw new ApiException(400,"At most 48 secondary-cache photos can be checked per synchronization.");
        return values.Select(Security.Id).Distinct().ToArray();
    }
    public static Photo? Next(Photo[] eligible,Frame frame,OnlinePlaybackRequest request,DateTimeOffset? now=null)
    {
        Security.Id(request.CollectionId);
        if(request.Scope!=Scope(frame,request.CollectionId,now))throw new ApiException(409,"Playback collection changed; refresh synchronization.");
        if(request.Seed is null||!Regex.IsMatch(request.Seed,"\\A[a-f0-9]{32}\\z")||request.Lane is not("all" or "day" or "other"))throw new ApiException(400,"Invalid playback cursor.");
        if(request.After is not null&&request.After.Length>0)Security.Id(request.After);
        if(request.Previous is not null&&request.Previous.Length>0)Security.Id(request.Previous);
        if(request.SourceId is not null){Security.Id(request.SourceId);if(!FrameLibraries.Contains(frame,request.SourceId))throw new ApiException(400,"Playback library is not attached to this frame.");}
        string order=request.SourceId is null?frame.Settings.Order:LibraryPlayback.Order(frame,request.SourceId);
        if(order!="on-this-day"&&request.Lane!="all")throw new ApiException(400,"This playback order requires the full collection.");
        var rotation=LibraryRotation.Describe(frame,now);var pool=eligible.Where(photo=>(request.SourceId is null||request.SourceId==(photo.SourceId??frame.SourceId))&&LibraryRotation.AllowsSelected(photo,frame,rotation)&&(order!="today"||CurrentDay(photo,frame,now))&&(request.Lane=="all"||Today(photo,frame,now)==(request.Lane=="day")));
        bool chronological=order is "chronological" or "today";
        string HashRank(string id)=>Security.Hash(request.Seed+"\0"+id)+":"+id;
        string? pivot=!chronological&&!string.IsNullOrEmpty(request.Previous)?HashRank(request.Previous):null;
        string RankId(string id)=>pivot is null?HashRank(id):(string.CompareOrdinal(HashRank(id),pivot)>0?"a":"b")+HashRank(id);
        string Rank(Photo p)=>chronological?CaptureRank(p):RankId(p.Id);
        string? after=null;
        if(!string.IsNullOrEmpty(request.After))
        {
            var old=eligible.FirstOrDefault(photo=>photo.Id==request.After);
            if(chronological&&old is null)throw new ApiException(409,"Playback cursor was removed; refresh the sequence.");
            after=chronological?Rank(old!):RankId(request.After);
        }
        var ordered=pool.Select(photo=>(Photo:photo,Rank:Rank(photo))).Where(pair=>after is null||string.CompareOrdinal(pair.Rank,after)>0).OrderBy(pair=>pair.Rank,StringComparer.Ordinal);
        // A fixed cycle-boundary pivot rotates the entire deck, keeping the previous
        // image last without losing any items or changing cursor order halfway through.
        var next=ordered.Select(pair=>pair.Photo).FirstOrDefault();
        return next??(order=="today"?pool.OrderBy(CaptureRank,StringComparer.Ordinal).FirstOrDefault():null);
    }
}
