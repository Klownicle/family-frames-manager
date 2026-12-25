namespace FamilyFrames;

public sealed record LibraryRotationState(string Mode,string Key,string? ActiveSourceId,DateTimeOffset? NextChangeAt,string[] EligibleSourceIds);

/// <summary>Calendar-based round robin, shared with the offline device policy. No cache reseeding.</summary>
public static class LibraryRotation
{
    public static bool HasSharing(LibrarySelection selection)=>selection.ManagedUploads||selection.AlbumIds.Length>0||selection.PhotoIds.Length>0;
    public static LibraryRotationState Describe(Frame frame,DateTimeOffset? instant=null)
    {
        string mode=frame.Settings.Order=="latest"?"off":frame.Settings.AlternateLibraries;if(mode=="off")return new(mode,"off",null,null,[]);
        var ids=FrameLibraries.Selections(frame).Where(s=>!frame.DisabledSourceIds.Contains(s.SourceId)&&HasSharing(s)).Select(s=>s.SourceId).Distinct().Order(StringComparer.Ordinal).ToArray();
        var zone=TimeZoneInfo.FindSystemTimeZoneById(frame.Settings.Timezone);var date=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant??DateTimeOffset.UtcNow,zone).DateTime);
        DateOnly start=mode=="weekly"?date.AddDays(-(((int)date.DayOfWeek+6)%7)):mode=="monthly"?new(date.Year,date.Month,1):date;
        int ordinal=mode=="weekly"?(start.DayNumber-new DateOnly(1970,1,5).DayNumber)/7:mode=="monthly"?(start.Year-1970)*12+start.Month-1:start.DayNumber-new DateOnly(1970,1,1).DayNumber;
        string? active=ids.Length==0?"":ids[((ordinal%ids.Length)+ids.Length)%ids.Length];
        var next=(mode=="weekly"?start.AddDays(7):mode=="monthly"?start.AddMonths(1):start.AddDays(1)).ToDateTime(TimeOnly.MinValue);
        while(zone.IsInvalidTime(next))next=next.AddMinutes(1);
        var offset=zone.IsAmbiguousTime(next)?zone.GetAmbiguousTimeOffsets(next).Max():zone.GetUtcOffset(next);
        string key=mode+"|"+frame.Settings.Timezone+"|"+start.ToString("yyyy-MM-dd")+"|"+string.Join(',',ids);
        return new(mode,key,active,new DateTimeOffset(next,offset).ToUniversalTime(),ids);
    }
    public static bool Allows(Photo photo,Frame frame,DateTimeOffset? instant=null)
    {
        return AllowsSelected(photo,frame,Describe(frame,instant));
    }
    public static bool AllowsSelected(Photo photo,Frame frame,LibraryRotationState rotation)=>rotation.ActiveSourceId is null||(photo.SourceId??frame.SourceId)==rotation.ActiveSourceId;
}
