using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FamilyFrames;

public sealed record WeatherReading([property:JsonConverter(typeof(WeatherTimestampConverter))] DateTimeOffset FetchedAt,long ObservedAt,double Temperature,double? FeelsLike,int Code,bool IsDay,double? High,double? Low,double? Humidity,double? Wind,string Timezone);
// Android 8.1's Instant parser accepts UTC Z but rejects an otherwise equivalent +00:00 offset.
public sealed class WeatherTimestampConverter : JsonConverter<DateTimeOffset> {
    public override DateTimeOffset Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>reader.TryGetDateTimeOffset(out var value)?value:throw new JsonException();
    public override void Write(Utf8JsonWriter writer,DateTimeOffset value,JsonSerializerOptions options)=>writer.WriteStringValue(value.UtcDateTime);
}
public sealed record WeatherResponse(bool Enabled,string LocationKey,WeatherReading? Reading,bool Stale,string Attribution="Weather data by Open-Meteo (CC BY 4.0)",string? Error=null,int RetryAfterSeconds=0);

/// <summary>Fixed upstream, no frame credentials. Coordinates are the explicitly saved pin.
/// 15-minute shared cache, bounded entries/concurrency and retry budget; no request while disabled.</summary>
public sealed class WeatherService : IDisposable
{
    readonly HttpClient client;readonly Func<DateTimeOffset> now;readonly bool ownsClient;
    readonly object sync=new();readonly Dictionary<string,Entry> cache=[];readonly Queue<DateTimeOffset> requests=[],dayRequests=[];
    readonly SemaphoreSlim capacity=new(3);
    sealed class Entry {public readonly SemaphoreSlim Gate=new(1);public WeatherReading? Reading;public DateTimeOffset Retry,LastAttempt;public bool Failed;public string? Error;}
    public WeatherService():this(new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(10)},()=>DateTimeOffset.UtcNow){ownsClient=true;}
    public WeatherService(HttpClient client,Func<DateTimeOffset> now){this.client=client;this.now=now;}
    public static string Key(FrameSettings s)=>$"{s.WeatherLatitude.ToString("F4",CultureInfo.InvariantCulture)},{s.WeatherLongitude.ToString("F4",CultureInfo.InvariantCulture)}";
    public async Task<WeatherResponse> Get(FrameSettings settings,CancellationToken ct,bool refresh=false)
    {
        if(!settings.ShowWeather||!settings.WeatherLocationSet)return new(false,"",null,false);
        string key=Key(settings);Entry entry;
        lock(sync){if(!cache.TryGetValue(key,out entry!)){if(cache.Count>=128)cache.Remove(cache.MinBy(p=>p.Value.Retry).Key);cache[key]=entry=new();}}
        await entry.Gate.WaitAsync(ct);
        try{
            if(refresh&&entry.LastAttempt<=now().AddSeconds(-10))entry.Retry=now();
            if(entry.Retry<=now()){
                bool permitted;lock(sync){while(requests.TryPeek(out var at)&&at<now().AddMinutes(-1))requests.Dequeue();while(dayRequests.TryPeek(out var day)&&day<now().AddDays(-1))dayRequests.Dequeue();permitted=requests.Count<100&&dayRequests.Count<9000;if(permitted){requests.Enqueue(now());dayRequests.Enqueue(now());}}
                entry.LastAttempt=now();entry.Retry=now().AddMinutes(1);entry.Failed=true;entry.Error=permitted?"The weather provider is temporarily unavailable.":"The weather request budget is temporarily exhausted.";
                if(permitted){await capacity.WaitAsync(ct);try{
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(10));var token=deadline.Token;
                    string url="https://api.open-meteo.com/v1/forecast?latitude="+key.Split(',')[0]+"&longitude="+key.Split(',')[1]+"&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,is_day,wind_speed_10m&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto&timeformat=unixtime&temperature_unit=celsius&wind_speed_unit=kmh";
                    using var request=new HttpRequestMessage(HttpMethod.Get,url);request.Headers.UserAgent.ParseAdd("FamilyFrames/0.3 (+https://github.com/klownicle/family-frames-manager)");
                    using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);response.EnsureSuccessStatusCode();
                    // Bound before parsing even when the upstream omits Content-Length.
                    using var stream=await response.Content.ReadAsStreamAsync(token);using var bytes=new MemoryStream();byte[] chunk=new byte[4096];int read;
                    while((read=await stream.ReadAsync(chunk,token))>0){if(bytes.Length+read>65536)throw new HttpRequestException("Weather response too large.");bytes.Write(chunk,0,read);}
                    using var json=JsonDocument.Parse(bytes.ToArray());entry.Reading=Parse(json.RootElement,now());entry.Retry=now().AddMinutes(15);entry.Failed=false;entry.Error=null;
                }catch(HttpRequestException e){entry.Error=e.StatusCode is not null?$"The weather provider returned HTTP {(int)e.StatusCode}.":"Could not connect to the weather provider.";}
                catch(OperationCanceledException){if(ct.IsCancellationRequested)throw;entry.Error="The weather provider request timed out.";}
                catch(Exception e)when(e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException){entry.Error="The weather provider returned invalid or out-of-date data.";}
                finally{capacity.Release();}}
            }
            var reading=entry.Reading;if(reading?.FetchedAt<now().AddHours(-6)||reading?.FetchedAt>now().AddMinutes(5))reading=null;
            return new(true,key,entry.Failed?null:reading,entry.Failed||reading is not null&&reading.FetchedAt<now().AddMinutes(-30),Error:entry.Failed?entry.Error:null,RetryAfterSeconds:entry.Failed?(int)Math.Max(0,Math.Ceiling((entry.Retry-now()).TotalSeconds)):0);
        }finally{entry.Gate.Release();}
    }
    public static WeatherReading Parse(JsonElement root,DateTimeOffset at)
    {
        var current=root.GetProperty("current");double? Number(JsonElement obj,string name){if(!obj.TryGetProperty(name,out var p)||p.ValueKind!=JsonValueKind.Number||!p.TryGetDouble(out double n)||!double.IsFinite(n))return null;return n;}
        double temperature=Number(current,"temperature_2m")??throw new JsonException();if(temperature is < -100 or >70)throw new JsonException();
        long observed=current.GetProperty("time").GetInt64();if(observed<at.ToUnixTimeSeconds()-21600||observed>at.ToUnixTimeSeconds()+21600)throw new JsonException();
        double? Daily(string name){if(!root.TryGetProperty("daily",out var daily)||!daily.TryGetProperty(name,out var array)||array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()==0)return null;var value=array[0];return value.ValueKind==JsonValueKind.Number&&value.TryGetDouble(out var n)&&double.IsFinite(n)&&n is >= -100 and <=70?n:null;}
        int code=current.GetProperty("weather_code").GetInt32();if(code is <0 or >99)throw new JsonException();
        return new(at,observed,temperature,Number(current,"apparent_temperature"),code,current.GetProperty("is_day").GetInt32()==1,Daily("temperature_2m_max"),Daily("temperature_2m_min"),Number(current,"relative_humidity_2m"),Number(current,"wind_speed_10m"),root.TryGetProperty("timezone",out var zone)?zone.GetString()??"UTC":"UTC");
    }
    public void Dispose(){if(ownsClient)client.Dispose();capacity.Dispose();}
}
