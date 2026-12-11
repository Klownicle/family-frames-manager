namespace FamilyFrames;
public sealed record LibraryPlaybackSettings
{
    public string Order {get;init;}="default";
    public string Alignment {get;init;}="default";
    public string Fit {get;init;}="default";
    public void Validate(){if(Order is not("default" or "shuffle" or "chronological")||Alignment is not("default" or "top" or "bottom")||Fit is not("default" or "contain" or "cover"))throw new ApiException(400,"Invalid library slideshow override.");}
}
public static class LibraryPlayback
{
    public static string Order(Frame frame,string? source){return source is not null&&frame.Settings.LibraryOverrides.TryGetValue(source,out var value)&&value.Order!="default"?value.Order:frame.Settings.Order;}
    public static bool HasOrders(Frame frame)=>frame.Settings.LibraryOverrides.Any(p=>FrameLibraries.Contains(frame,p.Key)&&!frame.DisabledSourceIds.Contains(p.Key)&&p.Value.Order!="default"&&p.Value.Order!=frame.Settings.Order);
    public static string Signature(Frame frame)=>string.Join(';',frame.Settings.LibraryOverrides.Where(p=>p.Value.Order!="default").OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+":"+p.Value.Order));
    public static string CursorKey(Frame frame,string collection,string source,DateTimeOffset? instant=null){string order=Order(frame,source);string day=order is "today" or "on-this-day"?OnlinePlayback.DateKey(frame,instant)+"@"+frame.Settings.Timezone:"";string rotation=frame.Settings.AlternateLibraries=="off"?"":LibraryRotation.Describe(frame,instant).Key;return Security.Hash("library-cursor-v1\0"+frame.Id+"\0"+collection+"\0"+frame.CacheSelectionSeed+"\0"+source+"\0"+order+"\0"+day+"\0"+rotation);}
}
