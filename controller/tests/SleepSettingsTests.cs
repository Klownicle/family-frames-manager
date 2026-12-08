using FamilyFrames;
using System.Text.Json;
int count=0;void Check(bool yes,string why){count++;if(!yes)throw new Exception(why);}
Check(JsonSerializer.Deserialize<FrameSettings>("{}",Security.Json)!.SleepWakeMinutes==1,"Legacy defaults use one minute");
foreach(int value in new[]{1,2,5,10,15,30}){(new FrameSettings{SleepWakeMinutes=value}).Validate();Check(true,"Allowed dropdown choice");}
foreach(int value in new[]{-1,0,3,31,int.MaxValue}){try{(new FrameSettings{SleepWakeMinutes=value}).Validate();throw new Exception("Invalid duration accepted");}catch(ApiException e){Check(e.Status==400,"Invalid duration rejected");}}
var frame=new Frame();var request=JsonSerializer.Deserialize<SharedSettingsRequest>("""{"changes":{"sleepWakeMinutes":5},"expected":{"sleepWakeMinutes":1}}""",Security.Json)!;
var result=SharedSettings.Apply(frame,request);Check(result.Frame.Settings.SleepWakeMinutes==5&&result.Accepted.SequenceEqual(new[]{"sleepWakeMinutes"}),"Device duration sync uses typed per-field protocol");
var conflict=SharedSettings.Apply(result.Frame,JsonSerializer.Deserialize<SharedSettingsRequest>("""{"changes":{"sleepWakeMinutes":10},"expected":{"sleepWakeMinutes":1}}""",Security.Json)!);Check(conflict.Frame.Settings.SleepWakeMinutes==5&&conflict.Conflicted.SequenceEqual(new[]{"sleepWakeMinutes"}),"Stale device choice preserves newer manager duration");
Console.WriteLine($"Passed {count} sleep setting validation/default/synchronization assertions.");
