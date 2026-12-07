using FamilyFrames;
using System.Text.Json;
static SharedSettingsRequest Request(string changes,string expected)=>new(JsonSerializer.Deserialize<JsonElement>(changes),JsonSerializer.Deserialize<JsonElement>(expected));
int checks=0;void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
void Reject(string changes,string expected){bool rejected=false;try{SharedSettings.Apply(new Frame(),Request(changes,expected));}catch(Exception e)when(e is ApiException or JsonException){rejected=true;}Check(rejected,"Malformed or forbidden setting rejected");}
var frame=new Frame();var zero=SharedSettings.Apply(frame,Request("{\"brightness\":0}","{\"brightness\":75}"));
Check(zero.Frame.Settings.Brightness==0&&zero.Frame.ConfigVersion==frame.ConfigVersion+1,"Zero brightness persists as a real value");
Check(zero.Accepted.SequenceEqual(new[]{"brightness"})&&zero.Conflicted.Length==0,"Accepted field is acknowledged");
var retry=SharedSettings.Apply(zero.Frame,Request("{\"brightness\":0}","{\"brightness\":75}"));Check(retry.Frame.ConfigVersion==zero.Frame.ConfigVersion&&retry.Accepted.Length==1,"A lost-response retry is idempotent");
var newer=frame with{Settings=frame.Settings with{Brightness=60}};
var conflict=SharedSettings.Apply(newer,Request("{\"brightness\":0,\"volume\":20}","{\"brightness\":75,\"volume\":30}"));
Check(conflict.Frame.Settings.Brightness==60&&conflict.Frame.Settings.Volume==20,"Newer server edit wins only its conflicting field");
Check(conflict.Conflicted.SequenceEqual(new[]{"brightness"})&&conflict.Accepted.SequenceEqual(new[]{"volume"}),"Mixed acknowledgement identifies both outcomes");
Reject("{\"brightness\":-1}","{\"brightness\":75}");Reject("{\"brightness\":101}","{\"brightness\":75}");Reject("{\"brightness\":\"0\"}","{\"brightness\":75}");
Reject("{\"allowUnattendedRemote\":true}","{\"allowUnattendedRemote\":false}");Reject("{\"sourceId\":\"other\"}","{\"sourceId\":\"old\"}");
Reject("{\"brightness\":0}","{}");Reject("{\"brightness\":null}","{\"brightness\":75}");Reject("{\"brightness\":0,\"brightness\":1}","{\"brightness\":75}");
Check(frame.Settings.Brightness==75,"Rejected patches never mutate the original immutable record");
Console.WriteLine($"Passed {checks} shared-setting synchronization, conflict, retry and validation checks.");
