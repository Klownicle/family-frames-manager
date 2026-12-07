using System.Buffers.Binary;

namespace FamilyFrames;

public sealed record RemoteDecision(string SessionId,bool Approved);
public sealed record RemoteAction(string SessionId,string Kind,string? ScreenshotId=null,double? X=null,double? Y=null);
public sealed record RemoteAcknowledgment(string SessionId,string CommandId,bool Success);

// No generic shell commands. Images and commands are bounded, ephemeral and session-scoped.
public sealed class RemoteControl : IDisposable
{
    private readonly object gate=new();
    private readonly Dictionary<string,Session> sessions=[];
    private readonly Timer expiry;
    private readonly Func<DateTimeOffset> now;
    private sealed class Session(string frame,DateTimeOffset created)
    {
        public string Frame {get;}=frame;
        public string Id {get;}=Guid.NewGuid().ToString();
        public DateTimeOffset Expires=created.AddMinutes(3);
        public bool Approved;
        public Command? Pending;
        public byte[]? Image;
        public string? ScreenshotId;
        public DateTimeOffset? CapturedAt;
        public int Width,Height;
        public string? LastResult;
        public string? LastCommandId;
    }
    private sealed record Command(string Id,string Kind,double? X=null,double? Y=null,string? ScreenshotId=null);
    public RemoteControl(Func<DateTimeOffset>? clock=null){now=clock??(()=>DateTimeOffset.UtcNow);expiry=new Timer(_=>{lock(gate)Purge();},null,10000,10000);}
    private void Purge(){foreach(var id in sessions.Where(p=>p.Value.Expires<=now()).Select(p=>p.Key).ToArray())sessions.Remove(id);}
    private Session Get(string frame,string? id=null){Purge();if(!sessions.TryGetValue(frame,out var s)||(id is not null&&s.Id!=id))throw new ApiException(404,"Remote session expired or was stopped.");return s;}
    private static object Public(Session s)=>new {sessionId=s.Id,expiresAt=s.Expires,status=s.Approved?"active":"awaiting-approval",screenshotId=s.ScreenshotId,capturedAt=s.CapturedAt,width=s.Width,height=s.Height,pending=s.Pending is not null,lastResult=s.LastResult,lastCommandId=s.LastCommandId};
    public object Start(string frame){lock(gate){Purge();if(sessions.ContainsKey(frame))throw new ApiException(409,"A session already exists for this frame.");if(sessions.Count>=4)throw new ApiException(429,"Four remote sessions are already open.");var s=new Session(frame,now());sessions.Add(frame,s);return Public(s);}}
    public object? Status(string frame){lock(gate){Purge();return sessions.TryGetValue(frame,out var s)?Public(s):null;}}
    public object? Poll(string frame){lock(gate){Purge();return sessions.TryGetValue(frame,out var s)?new {sessionId=s.Id,expiresAt=s.Expires,status=s.Approved?"active":"awaiting-approval",command=s.Approved?s.Pending:null,screenshotId=s.ScreenshotId}:null;}}
    public void Decide(string frame,RemoteDecision decision){lock(gate){var s=Get(frame,Security.Id(decision.SessionId));if(!decision.Approved){sessions.Remove(frame);return;}s.Approved=true;s.Image=null;s.ScreenshotId=null;s.Pending=null;s.LastResult=null;s.Expires=now().AddMinutes(3);}}
    public void Stop(string frame,string id){lock(gate){Purge();if(sessions.TryGetValue(frame,out var s)&&s.Id==Security.Id(id))sessions.Remove(frame);}}
    public void Revoke(string frame){lock(gate)sessions.Remove(frame);}
    public object Enqueue(string frame,RemoteAction action)
    {
        lock(gate)
        {
            var s=Get(frame,Security.Id(action.SessionId));if(!s.Approved)throw new ApiException(409,"Approve the session on the device first.");
            if(s.Pending is not null)throw new ApiException(409,"Wait for the frame to finish the previous action.");
            if(action.Kind is not ("capture" or "tap"))throw new ApiException(400,"Only capture and tap are supported.");
            if(action.Kind=="tap"&&(action.X is not double x||action.Y is not double y||!double.IsFinite(x)||!double.IsFinite(y)||x<0||x>1||y<0||y>1||s.ScreenshotId is null||action.ScreenshotId!=s.ScreenshotId||s.CapturedAt<now().AddSeconds(-20)))throw new ApiException(409,"Refresh the screenshot before tapping.");
            s.Pending=new(Guid.NewGuid().ToString(),action.Kind,action.X,action.Y,action.ScreenshotId);return Public(s);
        }
    }
    public byte[] Image(string frame,string id,string screenshot){lock(gate){var s=Get(frame,Security.Id(id));if(!s.Approved||s.ScreenshotId!=Security.Id(screenshot)||s.Image is null)throw new ApiException(404,"Screenshot is unavailable.");return s.Image;}}
    public void Capture(string frame,string id,string command,byte[] png)
    {
        if(png.Length is <24 or >2097152||!png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||!png.AsSpan(12,4).SequenceEqual("IHDR"u8))throw new ApiException(400,"Invalid PNG screenshot.");
        int width=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16,4)),height=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20,4));
        if(width is <1 or >1600||height is <1 or >1600)throw new ApiException(400,"Screenshot dimensions are outside the supported range.");
        lock(gate){var s=Get(frame,Security.Id(id));if(!s.Approved||s.Pending?.Id!=Security.Id(command)||s.Pending.Kind!="capture")throw new ApiException(409,"Screenshot request is no longer active.");s.Image=png;s.Width=width;s.Height=height;s.ScreenshotId=Guid.NewGuid().ToString();s.CapturedAt=now();s.Pending=null;s.LastCommandId=command;s.LastResult="Screenshot received.";}
    }
    public void Ack(string frame,RemoteAcknowledgment ack){lock(gate){var s=Get(frame,Security.Id(ack.SessionId));if(s.Pending?.Id!=Security.Id(ack.CommandId))return;s.LastResult=ack.Success?"Tap completed. Capture a new screenshot before the next tap.":"The frame could not perform this action. Keep Family Frame visible.";s.Pending=null;s.LastCommandId=ack.CommandId;s.Image=null;s.ScreenshotId=null;}}
    public void Dispose(){expiry.Dispose();lock(gate)sessions.Clear();}
}
