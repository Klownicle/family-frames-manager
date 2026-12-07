using System.Text.Json;

namespace FamilyFrames;

public sealed record LocationMatch(string Name,string Region,string Country,double Latitude,double Longitude,string Label);
public sealed record LocationMatches(LocationMatch[] Results,string Attribution="Location data: GeoNames via Open-Meteo (CC BY 4.0)");

// Explicit authenticated searches only. No device credentials or GPS data leave the controller.
public sealed class LocationSearchService : IDisposable
{
    readonly HttpClient client;readonly Func<DateTimeOffset> now;readonly bool ownsClient;
    readonly SemaphoreSlim gate=new(1);readonly Dictionary<string,(DateTimeOffset At,LocationMatches Value)> cache=[];
    readonly Queue<DateTimeOffset> requests=[],daily=[];
    public LocationSearchService():this(new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(7)},()=>DateTimeOffset.UtcNow){ownsClient=true;}
    public LocationSearchService(HttpClient client,Func<DateTimeOffset> now){this.client=client;this.now=now;}
    public async Task<LocationMatches> Search(string? query,CancellationToken ct)
    {
        string term=(query??"").Trim();if(term.Length is <2 or >100||term.Any(char.IsControl))throw new ApiException(400,"Enter a place name or postal code (2–100 characters).");
        string key=term.ToUpperInvariant();await gate.WaitAsync(ct);
        try{
            if(cache.TryGetValue(key,out var saved)&&saved.At>now().AddMinutes(-15))return saved.Value;
            while(requests.TryPeek(out var at)&&at<=now().AddMinutes(-1))requests.Dequeue();while(daily.TryPeek(out var at)&&at<=now().AddDays(-1))daily.Dequeue();
            if(requests.Count>=20||daily.Count>=1000)throw new ApiException(429,"Location search is busy. Please try again later.");requests.Enqueue(now());daily.Enqueue(now());
            try{
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(7));var token=deadline.Token;
                using var request=new HttpRequestMessage(HttpMethod.Get,"https://geocoding-api.open-meteo.com/v1/search?name="+Uri.EscapeDataString(term)+"&count=8&language=en&format=json");
                request.Headers.UserAgent.ParseAdd("FamilyFrames/0.5 (+https://github.com/klownicle/family-frames-manager)");
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);response.EnsureSuccessStatusCode();
                using var stream=await response.Content.ReadAsStreamAsync(token);using var bytes=new MemoryStream();byte[] chunk=new byte[4096];int read;
                while((read=await stream.ReadAsync(chunk,token))>0){if(bytes.Length+read>65536)throw new JsonException();bytes.Write(chunk,0,read);}
                using var json=JsonDocument.Parse(bytes.ToArray());var result=Parse(json.RootElement);
                if(cache.Count>=64)cache.Remove(cache.MinBy(p=>p.Value.At).Key);cache[key]=(now(),result);return result;
            }catch(Exception e)when(e is HttpRequestException or JsonException or OperationCanceledException){if(ct.IsCancellationRequested)throw;throw new ApiException(502,"Location search is unavailable. Try again, or use the map or coordinates.");}
        }finally{gate.Release();}
    }
    public static LocationMatches Parse(JsonElement root)
    {
        if(root.ValueKind!=JsonValueKind.Object)throw new JsonException();
        if(!root.TryGetProperty("results",out var results))return new([]);
        if(results.ValueKind!=JsonValueKind.Array)throw new JsonException();var matches=new List<LocationMatch>();
        string Text(JsonElement row,string key,int max=100){string value=row.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()??"":"";value=new string(value.Where(c=>!char.IsControl(c)).ToArray()).Trim();return value.Length>max?value[..max]:value;}
        foreach(var row in results.EnumerateArray().Take(8)){
            if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("latitude",out var a)||!row.TryGetProperty("longitude",out var b)||a.ValueKind!=JsonValueKind.Number||b.ValueKind!=JsonValueKind.Number||!a.TryGetDouble(out double lat)||!b.TryGetDouble(out double lon)||!double.IsFinite(lat)||!double.IsFinite(lon)||lat is < -90 or >90||lon is < -180 or >180)continue;
            string name=Text(row,"name"),region=Text(row,"admin1"),country=Text(row,"country"),county=Text(row,"admin2");if(name.Length==0)continue;
            string postal="";if(row.TryGetProperty("postcodes",out var codes)&&codes.ValueKind==JsonValueKind.Array){var code=codes.EnumerateArray().FirstOrDefault(p=>p.ValueKind==JsonValueKind.String);if(code.ValueKind==JsonValueKind.String){postal=new string((code.GetString()??"").Where(c=>!char.IsControl(c)).Take(20).ToArray()).Trim();}}
            string label=string.Join(", ",new[]{name,county,region,country}.Where(s=>s.Length>0).Distinct(StringComparer.OrdinalIgnoreCase));if(postal.Length>0)label+=" · "+postal;if(label.Length>60)label=label[..59]+"…";
            matches.Add(new(name,region,country,lat,lon,label));
        }
        return new(matches.ToArray());
    }
    public void Dispose(){if(ownsClient)client.Dispose();gate.Dispose();}
}
