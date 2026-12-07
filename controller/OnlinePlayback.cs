using System.Text.RegularExpressions;

namespace FamilyFrames;

public sealed record OnlinePlaybackRequest(string CollectionId,string Scope,string Seed,string? After=null,string Lane="all",string? Previous=null);

/// <summary>Stateless, bounded pages of a deterministic shuffled deck over assigned assets.
/// The device keeps its cursor; offline retention never limits this eligible pool.</summary>
public static class OnlinePlayback
{
    public static string Scope(Frame frame,string collection,DateTimeOffset? instant=null)
    {
        var now=instant??DateTimeOffset.UtcNow;
        string day=frame.Settings.Order=="on-this-day"?TimeZoneInfo.ConvertTime(now,TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone)).ToString("yyyy-MM-dd"):"";
        return Security.Hash("online-v1\0"+frame.Id+"\0"+collection+"\0"+frame.CacheSelectionSeed+"\0"+frame.Settings.Order+"\0"+day+"\0"+string.Join(',',frame.DisabledSourceIds.Order(StringComparer.Ordinal)));
    }
    public static bool Today(Photo photo,Frame frame,DateTimeOffset? instant=null)
    {
        var today=TimeZoneInfo.ConvertTime(instant??DateTimeOffset.UtcNow,TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone));
        return photo.TakenAt is DateTimeOffset at&&at.Month==today.Month&&at.Day==today.Day;
    }
    public static string[] RetainedIds(string? ids)
    {
        if(string.IsNullOrEmpty(ids))return [];
        var values=ids.Split(',');if(values.Length>2)throw new ApiException(400,"At most two online playback files can be retained.");
        return values.Select(Security.Id).Distinct().ToArray();
    }
    public static Photo? Next(Photo[] eligible,Frame frame,OnlinePlaybackRequest request,DateTimeOffset? now=null)
    {
        Security.Id(request.CollectionId);
        if(request.Scope!=Scope(frame,request.CollectionId,now))throw new ApiException(409,"Playback collection changed; refresh synchronization.");
        if(request.Seed is null||!Regex.IsMatch(request.Seed,"\\A[a-f0-9]{32}\\z")||request.Lane is not("all" or "day" or "other"))throw new ApiException(400,"Invalid playback cursor.");
        if(request.After is not null&&request.After.Length>0)Security.Id(request.After);
        if(request.Previous is not null&&request.Previous.Length>0)Security.Id(request.Previous);
        if(frame.Settings.Order!="on-this-day"&&request.Lane!="all")throw new ApiException(400,"This playback order requires the full collection.");
        var pool=eligible.Where(photo=>request.Lane=="all"||Today(photo,frame,now)==(request.Lane=="day"));
        bool chronological=frame.Settings.Order=="chronological";
        string HashRank(string id)=>Security.Hash(request.Seed+"\0"+id)+":"+id;
        string? pivot=!chronological&&!string.IsNullOrEmpty(request.Previous)?HashRank(request.Previous):null;
        string RankId(string id)=>pivot is null?HashRank(id):(string.CompareOrdinal(HashRank(id),pivot)>0?"a":"b")+HashRank(id);
        string Rank(Photo p)=>chronological?((p.TakenAt??DateTimeOffset.MinValue).UtcTicks.ToString("D19")+":"+p.Id):RankId(p.Id);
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
        return ordered.Select(pair=>pair.Photo).FirstOrDefault();
    }
}
