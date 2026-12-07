using FamilyFrames;
using System.Text.Json;
DateTimeOffset now=DateTimeOffset.Parse("2026-12-07T05:00:00Z");
using var remote=new RemoteControl(()=>now);int checks=0;
JsonElement Json(object value)=>JsonSerializer.SerializeToElement(value,Security.Json);
void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
void Reject(Action action,int code){bool rejected=false;try{action();}catch(ApiException e){rejected=e.Status==code;}Check(rejected,"Expected rejection "+code);}
const string frame="00000000-0000-0000-0000-000000000101",other="00000000-0000-0000-0000-000000000102";
string id=Json(remote.Start(frame)).GetProperty("sessionId").GetString()!;
Check(Json(remote.Status(frame)!).GetProperty("status").GetString()=="awaiting-approval","Owner approval is the default");
Reject(()=>remote.Enqueue(frame,new(id,"capture")),409);Reject(()=>remote.Start(frame),409);Reject(()=>remote.Decide(other,new(id,true)),404);
remote.Decide(frame,new(id,true));Check(Json(remote.Status(frame)!).GetProperty("status").GetString()=="active","Only device approval activates session");
Reject(()=>remote.Enqueue(frame,new(id,"shell")),400);Reject(()=>remote.Enqueue(frame,new(id,"tap",Guid.NewGuid().ToString(),.5,.5)),409);
remote.Enqueue(frame,new(id,"capture"));string command=Json(remote.Poll(frame)!).GetProperty("command").GetProperty("id").GetString()!;
Reject(()=>remote.Enqueue(frame,new(id,"capture")),409);
byte[] png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Wl6oL8AAAAASUVORK5CYII=");
Reject(()=>remote.Capture(frame,id,command,new byte[100]),400);remote.Capture(frame,id,command,png);
string screenshot=Json(remote.Status(frame)!).GetProperty("screenshotId").GetString()!;Check(remote.Image(frame,id,screenshot).SequenceEqual(png),"Screenshot stays in its authorized session");
Reject(()=>remote.Image(other,id,screenshot),404);Reject(()=>remote.Enqueue(frame,new(id,"tap",screenshot,double.NaN,.5)),409);Reject(()=>remote.Enqueue(frame,new(id,"tap",screenshot,1.1,.5)),409);
now=now.AddSeconds(21);Reject(()=>remote.Enqueue(frame,new(id,"tap",screenshot,.5,.5)),409);
remote.Enqueue(frame,new(id,"capture"));command=Json(remote.Poll(frame)!).GetProperty("command").GetProperty("id").GetString()!;remote.Capture(frame,id,command,png);screenshot=Json(remote.Status(frame)!).GetProperty("screenshotId").GetString()!;
remote.Enqueue(frame,new(id,"tap",screenshot,.5,.5));command=Json(remote.Poll(frame)!).GetProperty("command").GetProperty("id").GetString()!;remote.Ack(frame,new(id,command,true));Reject(()=>remote.Image(frame,id,screenshot),404);
remote.Stop(frame,id);Check(remote.Status(frame) is null,"Stop removes all session state");
id=Json(remote.Start(frame)).GetProperty("sessionId").GetString()!;remote.Decide(frame,new(id,false));Check(remote.Status(frame) is null,"Decline removes session");
remote.Start(frame);now=now.AddMinutes(4);Check(remote.Status(frame) is null,"Expiry uses server time and purges without a device acknowledgment");
for(int i=0;i<4;i++)remote.Start(Guid.NewGuid().ToString());Reject(()=>remote.Start(frame),429);
Console.WriteLine($"Passed {checks} owner-approval, scope, command, screenshot, stale-tap and expiry checks.");
