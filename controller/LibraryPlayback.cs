using System.Text.Json.Serialization;
namespace FamilyFrames;
public sealed record LibraryPlaybackSettings
{
    public string Alignment {get;init;}="default";
    public string Fit {get;init;}="default";
    // Consume obsolete saved/client fields without applying or publishing them.
    [JsonPropertyName("order"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyOrder {get=>null;init{}}
    public void Validate(){if(Alignment is not("default" or "top" or "bottom")||Fit is not("default" or "contain" or "cover"))throw new ApiException(400,"Invalid library presentation override.");}
}
