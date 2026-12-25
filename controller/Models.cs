using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FamilyFrames;

public sealed record FrameSettings
{
    public Dictionary<string,LibraryPlaybackSettings> LibraryOverrides {get;init;}=[];
    public const long DefaultCacheBudgetBytes = 512L * 1024 * 1024;
    public const long MinCacheBudgetBytes = 64L * 1024 * 1024;
    public const long MaxCacheBudgetBytes = 16L * 1024 * 1024 * 1024;
    public int IntervalSeconds { get; init; } = 15;
    public int Brightness { get; init; } = 75;
    public int Volume { get; init; } = 30;
    public string SleepStart { get; init; } = "22:00";
    public string SleepEnd { get; init; } = "07:00";
    public int SleepWakeMinutes {get;init;} = 1;
    public bool SimulatedDimmingEnabled {get;init;}
    public int SimulatedDimmingHours {get;init;} = 3;
    public bool DimmingReturnEnabled {get;init;} = true;
    public int DimmingReturnMinutes {get;init;} = 15;
    public string PhotoAlignment {get;init;} = "bottom";
    public string Timezone { get; init; } = "America/New_York";
    public bool ShowDate { get; init; } = true;
    public bool ShowAlbum { get; init; } = true;
    public int MaxCachePhotos { get; init; } = 500;
    public int OnThisDayBufferPhotos {get;init;} = 24;
    public int OnThisDayWeightPercent {get;init;} = 50;
    public long CacheBudgetBytes { get; init; } = DefaultCacheBudgetBytes;
    public string Fit { get; init; } = "cover";
    public string Order { get; init; } = "shuffle";
    public string LatestAlbum { get; init; } = "";
    public string AlternateLibraries { get; init; } = "off";
    public bool ShowWeather { get; init; }
    public bool WeatherLocationSet { get; init; }
    public double WeatherLatitude { get; init; }
    public double WeatherLongitude { get; init; }
    public string WeatherLocationName { get; init; } = "";
    public string WeatherUnits { get; init; } = "fahrenheit";
    public int WeatherTextSize { get; init; } = 22;
    public string WeatherPosition { get; init; } = "right";
    public bool WeatherDetails { get; init; }
    public bool ShowClock { get; init; }
    public string ClockFormat { get; init; } = "full-12";
    public int ClockTextSize { get; init; } = 26;
    public string ClockPosition { get; init; } = "left";

    public void Validate()
    {
        if(LibraryOverrides is null||LibraryOverrides.Count>100)throw new ApiException(400,"Invalid library slideshow overrides.");
        foreach(var pair in LibraryOverrides){Security.Id(pair.Key);if(pair.Value is null)throw new ApiException(400,"Invalid library slideshow override.");pair.Value.Validate();}
        if(SimulatedDimmingHours is <1 or >6||DimmingReturnMinutes is <1 or >60||PhotoAlignment is not("top" or "bottom"))throw new ApiException(400,"Choose 1-6 dimming hours, 1-60 return minutes, and Top or Bottom image alignment.");
        if(SleepWakeMinutes is not(1 or 2 or 5 or 10 or 15 or 30))throw new ApiException(400,"Choose a touch-wake duration of 1, 2, 5, 10, 15 or 30 minutes.");
        if (LatestAlbum is null || LatestAlbum.Length > 73) throw new ApiException(400, "Invalid latest album.");
        if(AlternateLibraries is not("off" or "daily" or "weekly" or "monthly"))throw new ApiException(400,"Choose Off, Daily, Weekly or Monthly for Alternate Libraries.");
        if(ClockPosition is not("left" or "right")||WeatherPosition is not("left" or "right"))throw new ApiException(400,"Choose left or right for the clock and weather positions.");
        if(!double.IsFinite(WeatherLatitude)||!double.IsFinite(WeatherLongitude)||WeatherLatitude is < -90 or >90||WeatherLongitude is < -180 or >180||WeatherUnits is not("fahrenheit" or "celsius")||WeatherTextSize is <14 or >40||ClockTextSize is <14 or >48||ClockFormat is not("full-12" or "full-24" or "compact-12" or "compact-24" or "time-12" or "time-24" or "date")||WeatherLocationName is null||WeatherLocationName.Length>60||WeatherLocationName.Any(char.IsControl))throw new ApiException(400,"Invalid geographic or on-screen clock setting.");
        if(ShowWeather&&!WeatherLocationSet)throw new ApiException(400,"Choose a weather location before showing weather.");
        if (IntervalSeconds is < 5 or > 3600 || Brightness is < 0 or > 100 || Volume is < 0 or > 100 || MaxCachePhotos is < 1 or > 1000 || OnThisDayBufferPhotos is <0 or >100 || OnThisDayWeightPercent is <0 or >100 || CacheBudgetBytes is < MinCacheBudgetBytes or > MaxCacheBudgetBytes)
            throw new ApiException(400, "A frame setting is outside its allowed range.");
        foreach (var time in new[] { SleepStart, SleepEnd })
            if (time is null || !Regex.IsMatch(time, @"^(?:[01]\d|2[0-3]):[0-5]\d$")) throw new ApiException(400, "Sleep times must use HH:mm.");
        if (Fit is not ("contain" or "cover") || Order is not ("shuffle" or "chronological" or "on-this-day" or "today" or "latest")) throw new ApiException(400, "Unknown fit or ordering setting.");
        try { TimeZoneInfo.FindSystemTimeZoneById(Timezone); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { throw new ApiException(400, "Unknown time zone."); }
    }
}

public sealed record Heartbeat
{
    public DimmingTelemetry? Dimming {get;init;}
    public long UptimeSeconds { get; init; }
    public string AppVersion { get; init; } = "unknown";
    public int VersionCode { get; init; }
    public int CachedPhotos { get; init; }
    public DateTimeOffset? LastSyncAt { get; init; }
    public string? CurrentPhotoId { get; init; }
    public bool IsSleeping { get; init; }
    public long FreeBytes { get; init; }
    public long? StorageTotalBytes { get; init; }
    public long? StorageAvailableBytes { get; init; }
    public long? PhotoBytes { get; init; }
    public long? PhotoStagingBytes { get; init; }
    public long? SecondaryCacheBytes { get; init; }
    public int? SecondaryCachePhotos { get; init; }
    public long? SecondaryCacheAvailableBytes { get; init; }
    public string? SecondaryCacheState { get; init; }
    public long? CacheBudgetBytes { get; init; }
    public string? CacheState { get; init; }
    public DeviceInformation? Device { get; init; }
    public CacheInventory? Inventory { get; init; }
    public string? Error { get; init; }
    public string? WeatherError { get; init; }
    public string? PlaybackMode { get; init; }
    public int? PlaybackTotal { get; init; }

    public void Validate()
    {
        Dimming?.Validate();
        if (UptimeSeconds < 0 || VersionCode < 0 || CachedPhotos is < 0 or > 1000 || FreeBytes < 0 || AppVersion is null || AppVersion.Length > 80 || (Error?.Length ?? 0) > 300 || (CurrentPhotoId?.Length ?? 0) > 80)
            throw new ApiException(400, "Invalid heartbeat.");
        if((WeatherError?.Length??0)>300)throw new ApiException(400,"Invalid weather status.");
        if(PlaybackMode is not (null or "online" or "offline") || PlaybackTotal is <0)throw new ApiException(400,"Invalid playback status.");
        Device?.Validate();Inventory?.Validate();
        if(SecondaryCacheBytes is <0||SecondaryCachePhotos is <0||SecondaryCacheAvailableBytes is <0||SecondaryCacheState is not(null or "growing" or "full"))throw new ApiException(400,"Invalid secondary-cache telemetry.");
        // Optional fields preserve compatibility with existing devices. A complete
        // storage sample must describe one volume; never manufacture missing values.
        if (new[] { StorageTotalBytes, StorageAvailableBytes, PhotoBytes, PhotoStagingBytes, CacheBudgetBytes }.Any(value => value is < 0) ||
            CacheBudgetBytes is not null && (CacheBudgetBytes < FrameSettings.MinCacheBudgetBytes || CacheBudgetBytes > FrameSettings.MaxCacheBudgetBytes) ||
            CacheState is not (null or "ready" or "syncing" or "budget-limited" or "storage-limited" or "error" or "unknown"))
            throw new ApiException(400, "Invalid cache telemetry.");
        if (StorageTotalBytes is long total &&
            (StorageAvailableBytes > total || PhotoBytes > total || PhotoStagingBytes > total ||
            StorageAvailableBytes is long available && PhotoBytes is long photos && photos > total - available ||
            SecondaryCacheBytes > total || SecondaryCacheAvailableBytes > total ||
            StorageAvailableBytes is long free && PhotoBytes is long cached && PhotoStagingBytes is long staging && (staging > total - free - cached || (SecondaryCacheBytes??0)>total-free-cached-staging)))
            throw new ApiException(400, "Inconsistent storage telemetry.");
    }
}

public sealed record DimmingTelemetry(string Phase,double Percent,int Brightness,string Status)
{
    public void Validate(){if(Phase is not("off" or "waiting" or "no-schedule" or "dimming" or "override" or "cancelled" or "sleeping")||!double.IsFinite(Percent)||Percent is <0 or >100||Brightness is <0 or >100||Status is null||Status.Length>240||Status.Any(char.IsControl))throw new ApiException(400,"Invalid dimming status.");}
}

public sealed record Frame
{
    public const int MaxAlbumAssignments = 200;
    public const int MaxPhotoAssignments = 1000;
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public string Name { get; init; } = "Frame";
    public string SourceId { get; init; } = Source.DefaultId;
    public LibrarySelection[]? Libraries { get; init; }
    public string[] DisabledSourceIds { get; init; } = [];
    public string TokenHash { get; init; } = "";
    public string[] AlbumIds { get; init; } = [];
    public string[] PhotoIds { get; init; } = [];
    // Private random ranking seed. Empty legacy state uses a stable per-frame fallback.
    public string CacheSelectionSeed { get; init; } = "";
    public string? CacheSkipCollectionId { get; init; }
    public string[] CacheSkippedPhotos { get; init; } = [];
    // Private bounded metadata, not API fields. Missing/null maps are legacy state.
    public Dictionary<string, DateTimeOffset>? AlbumAssignedAt { get; init; }
    public Dictionary<string, DateTimeOffset>? PhotoAssignedAt { get; init; }
    // Device preference, scoped to a source credential generation. Never an Immich mutation.
    public string? HiddenCollectionId { get; init; }
    public Dictionary<string, DateTimeOffset>? HiddenPhotos { get; init; }
    public long HiddenVersion { get; init; }
    public FrameSettings Settings { get; init; } = new();
    public string? ReleaseId { get; init; }
    public bool UpdatePinned {get;init;}
    // Only a deliberate administrator test assignment may bypass catalog approval.
    public string? TestReleaseId { get; init; }
    // Manager-only permission. Existing installations retain the previous shared-only scope.
    public string LatestAccess { get; init; } = "shared";
    public DateTimeOffset? LastSeen { get; init; }
    public Heartbeat? Heartbeat { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public string? EnrollmentHash { get; init; }
    public DateTimeOffset? EnrollmentExpiresAt { get; init; }
    public long ConfigVersion { get; init; } = 1;
    public object Public() => new { Id, Name, SourceId, AlbumIds, PhotoIds, Libraries = FrameLibraries.Selections(this), DisabledSourceIds, Settings, rotation = LibraryRotation.Describe(this), ReleaseId, UpdatePinned, TestReleaseId, LatestAccess, LastSeen, Online = LastSeen > DateTimeOffset.UtcNow.AddSeconds(-90), Heartbeat, CreatedAt };
}
public sealed record Source
{
    public const string DefaultId = "00000000-0000-0000-0000-000000000001";
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public string Name { get; init; } = "Your Immich library";
    // Private persisted state only. Never serialize this record into an API response.
    public string? ApiKey { get; init; }
    public string? DefaultKeyFingerprint { get; init; }
    public string CollectionId { get; init; } = Guid.NewGuid().ToString();
    public long Version { get; init; } = 1;
    public object Public(bool configured) => new { Id, Name, IsDefault = Id == DefaultId, Configured = configured };
}
public sealed record Release(string Id, int VersionCode, string VersionName, string Sha256, long SizeBytes, DateTimeOffset CreatedAt)
{
    public bool Approved {get;init;}
    public DateTimeOffset? ApprovedAt {get;init;}
    public string? SourceRepository {get;init;}
    public string? SourceTag {get;init;}
    public string? SourceUrl {get;init;}
}
public sealed record Database
{
    public int SchemaVersion { get; init; } = 4;
    // Private persisted hash only; never included in administrator/device DTOs.
    public AdministratorCredential? Administrator { get; set; }
    public List<Source> Sources { get; init; } = [];
    public List<Frame> Frames { get; init; } = [];
    public List<Release> Releases { get; init; } = [];
    public ManagerPolicy Policy {get;set;} = new();
    public GitHubReleaseSettings ReleaseSource {get;set;} = new();
}
public sealed record Album(string Id, string Name, int AssetCount, string? ThumbnailAssetId);
public sealed record Photo(string Id, string? AlbumName, DateTimeOffset? TakenAt, string? Description,
    [property: JsonIgnore] DateTimeOffset? AddedAt = null, string? MediaRevision = null,
    [property: JsonIgnore] bool? IsEdited = null, string? SourceId = null, string? SourceName = null, [property: JsonIgnore] string? OriginalId = null,
    [property: JsonIgnore] DateTimeOffset? CaptureInstant = null);
// Anonymous geometry only. No face/person identifiers, names or raw upstream objects.
public sealed record FocusRegion(double Left, double Top, double Right, double Bottom, double ImageAspectRatio);
public sealed record Media(byte[] Bytes, string ContentType);
public sealed record CreateFrame(string Name, string? SourceId = null);
public sealed record CreateSource(string Name, string ApiKey);
public sealed record EnrollRequest(string Code);
public sealed record HiddenRequest(string CollectionId, string PhotoId, bool? Hidden);
public sealed record CacheReplaceRequest(string CollectionId, string PhotoId);
public sealed record PlaybackOrderRequest(string Order);
public sealed record DayBufferRequest(int Photos);
public sealed record DayMixRequest(int WeightPercent);
public sealed record TimezoneRequest(string Timezone);
public sealed record LibraryPreferenceRequest(string SourceId, bool Enabled);
public sealed record AdministratorCredential(string TokenHash, long Generation, DateTimeOffset ChangedAt);
public sealed record ReplaceAdministratorKey(string? CurrentToken, string? NewToken);
public sealed class ApiException(int status, string message) : Exception(message) { public int Status { get; } = status; }

public static class Security
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    public static bool Equal(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    public static string Id(string? id)
    {
        if (!Guid.TryParseExact(id, "D", out var parsed)) throw new ApiException(400, "Invalid identifier.");
        return parsed.ToString();
    }
    public static string Name(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl)) throw new ApiException(400, "Name must contain 1–80 printable characters.");
        return name.Trim();
    }
    public static string[] Ids(JsonElement value, int max, string property)
    {
        if (property is not ("albumIds" or "photoIds")) throw new ArgumentException("Unknown assignment property.", nameof(property));
        if (value.ValueKind != JsonValueKind.Array) throw new ApiException(400, property + " must be an array of identifiers.");
        if (value.GetArrayLength() > max)
        {
            string kind = property == "albumIds" ? "whole albums" : "direct photo choices";
            throw new ApiException(400, $"Select at most {max} {kind} per frame; this request contains {value.GetArrayLength()}.");
        }
        return value.EnumerateArray().Select(x => Id(String(x))).Distinct().ToArray();
    }
    public static string? String(JsonElement value) => value.ValueKind is JsonValueKind.String or JsonValueKind.Null ? value.GetString() : throw new ApiException(400, "Expected a string value.");
}
