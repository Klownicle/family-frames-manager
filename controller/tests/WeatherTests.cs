using FamilyFrames;using System.Net;using System.Text.Json;
int checks=0;void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
void Reject(FrameSettings settings){try{settings.Validate();throw new Exception("Expected rejection");}catch(ApiException){checks++;}}
var now=DateTimeOffset.Parse("2026-12-07T12:00:00Z");var handler=new FakeWeather(()=>now);using var client=new HttpClient(handler);using var service=new WeatherService(client,()=>now);
var settings=new FrameSettings{WeatherLocationSet=true,WeatherLatitude=0,WeatherLongitude=0};
Check(!(await service.Get(settings,default)).Enabled&&handler.Requests==0,"Disabled weather sends no request");
settings=settings with{ShowWeather=true};var first=await service.Get(settings,default);Check(first.LocationKey=="0.0000,0.0000"&&first.Reading?.Temperature==20&&!first.Stale,"Zero coordinates are valid, data parsed");
using var wire=JsonDocument.Parse(JsonSerializer.Serialize(first,Security.Json));Check(wire.RootElement.GetProperty("reading").GetProperty("fetchedAt").GetString()!.EndsWith('Z'),"Weather timestamps use the UTC Z form required by Android 8.1");
Check(handler.Requests==1&&handler.LastUrl!.Host=="api.open-meteo.com"&&!handler.HadCredentials,"Only fixed weather upstream without credentials");
await Task.WhenAll(Enumerable.Range(0,12).Select(_=>service.Get(settings,default)));Check(handler.Requests==1,"Concurrent refreshes share cache");
now=now.AddMinutes(16);handler.Fail=true;var failed=await service.Get(settings,default);Check(failed.Reading==null&&failed.Stale,"Provider failure hides previously cached data");
await service.Get(settings,default);Check(handler.Requests==2,"Failure retries are bounded");
Check(failed.RetryAfterSeconds<=60&&failed.Error!.Contains("503"),"Provider failure has bounded one-minute retry and useful HTTP status");now=now.AddSeconds(11);handler.Fail=false;var manual=await service.Get(settings,default,true);Check(manual.Reading!=null&&handler.Requests==3,"Explicit Check weather now fetches fresh data after a failure without waiting five minutes");
now=now.AddMinutes(6);handler.Fail=false;var recovered=await service.Get(settings,default);Check(recovered.Reading!=null&&!recovered.Stale&&handler.Requests==3,"Successful manual recovery remains cached");
var other=await service.Get(settings with{WeatherLongitude=1},default);Check(other.LocationKey!="0.0000,0.0000"&&handler.Requests==4,"Locations are isolated");
Reject(new(){WeatherLatitude=91});Reject(new(){WeatherLongitude=-181});Reject(new(){ShowWeather=true});Reject(new(){WeatherUnits="kelvin"});Reject(new(){ClockFormat="arbitrary-format"});Reject(new(){ClockTextSize=49});Reject(new(){WeatherTextSize=13});Reject(new(){WeatherLocationName="bad\nname"});
Reject(new(){ClockPosition="center"});Reject(new(){WeatherPosition="top"});Check(new FrameSettings().ClockPosition=="left"&&new FrameSettings().WeatherPosition=="right","Default sides are clock left, weather right");
var frame=new Frame();SharedSettingsRequest Request(string changes,string expected)=>new(JsonSerializer.Deserialize<JsonElement>(changes),JsonSerializer.Deserialize<JsonElement>(expected));
var on=SharedSettings.Apply(frame,Request("{\"showClock\":true,\"clockTextSize\":34}","{\"showClock\":false,\"clockTextSize\":26}"));Check(on.Frame.Settings.ShowClock&&on.Frame.Settings.ClockTextSize==34,"Boolean false to true accepted with text size");
var off=SharedSettings.Apply(on.Frame,Request("{\"showClock\":false}","{\"showClock\":true}"));Check(!off.Frame.Settings.ShowClock,"Boolean true to false accepted");
var placed=SharedSettings.Apply(frame,Request("{\"clockPosition\":\"right\",\"weatherPosition\":\"left\"}","{\"clockPosition\":\"left\",\"weatherPosition\":\"right\"}"));Check(placed.Frame.Settings.ClockPosition=="right"&&placed.Frame.Settings.WeatherPosition=="left","Both widget sides synchronize independently");
Console.WriteLine($"Passed {checks} weather service, offline hiding, cache, recovery and overlay-setting checks.");
sealed class FakeWeather(Func<DateTimeOffset> now):HttpMessageHandler {
 public int Requests;public bool Fail,HadCredentials;public Uri? LastUrl;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){Requests++;LastUrl=request.RequestUri;HadCredentials|=request.Headers.Authorization!=null||request.Headers.Any(h=>h.Key.StartsWith("x-",StringComparison.OrdinalIgnoreCase));if(Fail)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));string data=JsonSerializer.Serialize(new{current=new{time=now().ToUnixTimeSeconds(),temperature_2m=20,apparent_temperature=19,weather_code=2,is_day=1,relative_humidity_2m=65,wind_speed_10m=12},daily=new{temperature_2m_max=new[]{25},temperature_2m_min=new[]{15}},timezone="UTC"});return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(data)});}
}
