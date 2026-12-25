using System.Text.Json;
using System.Text.Json.Nodes;

namespace FamilyFrames;

public sealed record SharedSettingsRequest(JsonElement Changes, JsonElement Expected);
public sealed record SharedSettingsResult(Frame Frame, string[] Accepted, string[] Conflicted);
public static class SharedSettings
{
    static bool SameType(JsonValueKind a,JsonValueKind b)=>a==b||a is JsonValueKind.True or JsonValueKind.False&&b is JsonValueKind.True or JsonValueKind.False;
    public static SharedSettingsResult Apply(Frame frame, SharedSettingsRequest request)
    {
        if(request.Changes.ValueKind!=JsonValueKind.Object||request.Expected.ValueKind!=JsonValueKind.Object)
            throw new ApiException(400,"Setting changes and expected values must be objects.");
        var current=JsonSerializer.SerializeToNode(frame.Settings,Security.Json)!.AsObject();
        var candidate=(JsonObject)current.DeepClone();var keys=new HashSet<string>();
        foreach(var property in request.Changes.EnumerateObject())
        {
            if(property.Name=="latestAlbum"||!keys.Add(property.Name)||!current.ContainsKey(property.Name)||property.Value.ValueKind==JsonValueKind.Null||!SameType(property.Value.ValueKind,current[property.Name]!.GetValueKind()))
                throw new ApiException(400,"Unknown, duplicate or null setting.");
            candidate[property.Name]=JsonNode.Parse(property.Value.GetRawText());
        }
        var expectedKeys=request.Expected.EnumerateObject().Select(p=>p.Name).ToArray();
        if(expectedKeys.Distinct().Count()!=expectedKeys.Length||!keys.SetEquals(expectedKeys))
            throw new ApiException(400,"Each changed setting needs exactly one expected value.");
        if(request.Expected.EnumerateObject().Any(p=>!SameType(p.Value.ValueKind,current[p.Name]!.GetValueKind())))throw new ApiException(400,"Invalid expected setting type.");
        var validated=candidate.Deserialize<FrameSettings>(Security.Json)!;validated.Validate();
        if(keys.Contains("libraryOverrides"))candidate["libraryOverrides"]=JsonSerializer.SerializeToNode(validated.LibraryOverrides,Security.Json);
        var accepted=new List<string>();var conflicted=new List<string>();bool changed=false;
        foreach(string key in keys)
        {
            var expected=JsonNode.Parse(request.Expected.GetProperty(key).GetRawText());
            if(key=="libraryOverrides")expected=JsonSerializer.SerializeToNode(expected!.Deserialize<Dictionary<string,LibraryPlaybackSettings>>(Security.Json),Security.Json);
            if(JsonNode.DeepEquals(current[key],candidate[key])){accepted.Add(key);continue;}
            if(!JsonNode.DeepEquals(current[key],expected)){conflicted.Add(key);continue;}
            current[key]=candidate[key]?.DeepClone();accepted.Add(key);changed=true;
        }
        var settings=current.Deserialize<FrameSettings>(Security.Json)!;try{settings.Validate();}catch(ApiException){return new(frame,[],keys.ToArray());}
        return new(changed?frame with{Settings=settings,ConfigVersion=frame.ConfigVersion+1}:frame,accepted.ToArray(),conflicted.ToArray());
    }
}
