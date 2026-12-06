using System.Text.Json;

namespace FamilyFrames;

public static class FocusPolicy
{
    public static bool ValidRevision(string? revision) => revision is { Length: 64 } && revision.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    // A metadata version, not a hash of preview bytes. Include the database timestamp
    // to detect edit/revert (including same dimensions), replacement and regeneration.
    public static string? MediaRevision(JsonElement asset)
    {
        if (asset.ValueKind != JsonValueKind.Object) return null;
        string? Read(string name) => asset.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        string? checksum = Read("checksum"), updated = Read("updatedAt"), modified = Read("fileModifiedAt"), thumb = Read("thumbhash");
        if (checksum is null || checksum.Length is < 16 or > 128 || updated is null || modified is null ||
            !DateTimeOffset.TryParse(updated, out _) || !DateTimeOffset.TryParse(modified, out _) ||
            (thumb?.Length ?? 0) > 256 || !asset.TryGetProperty("isEdited", out var edited) || edited.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
        int? Dimension(string name) => asset.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number is > 0 and <= 100000 ? number : null;
        return Security.Hash(JsonSerializer.Serialize(new { version = 1, preview = "unedited", checksum, updated, modified, thumb,
            width = Dimension("width"), height = Dimension("height"), isEdited = edited.GetBoolean() }));
    }

    public static void RequireRevision(Photo? photo, string revision)
    {
        if (!ValidRevision(revision) || photo?.MediaRevision != revision)
            throw new ApiException(409, "Photo changed; refresh the manifest.");
    }

    // A partial group is worse than no hint: reject the whole set on malformed or
    // inconsistent boxes. Valid off-image boxes can arise after editing, so intersect.
    public static FocusRegion? Parse(JsonElement faces)
    {
        if (faces.ValueKind != JsonValueKind.Array || faces.GetArrayLength() is < 1 or > 128) return null;
        double left = 1, top = 1, right = 0, bottom = 0;
        int width = 0, height = 0;
        foreach (var face in faces.EnumerateArray())
        {
            if (face.ValueKind != JsonValueKind.Object) return null;
            int Integer(string name) => face.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : int.MinValue;
            int w = Integer("imageWidth"), h = Integer("imageHeight");
            int x1 = Integer("boundingBoxX1"), y1 = Integer("boundingBoxY1"), x2 = Integer("boundingBoxX2"), y2 = Integer("boundingBoxY2");
            if (w is < 1 or > 100000 || h is < 1 or > 100000 || (long)w * h > 100000000 ||
                x1 == int.MinValue || y1 == int.MinValue || x2 == int.MinValue || y2 == int.MinValue || x1 >= x2 || y1 >= y2 ||
                (width != 0 && (width != w || height != h))) return null;
            width = w; height = h;
            double l = Math.Clamp((double)x1 / w, 0, 1), t = Math.Clamp((double)y1 / h, 0, 1);
            double r = Math.Clamp((double)x2 / w, 0, 1), b = Math.Clamp((double)y2 / h, 0, 1);
            if (l >= r || t >= b) continue;
            left = Math.Min(left, l); top = Math.Min(top, t); right = Math.Max(right, r); bottom = Math.Max(bottom, b);
        }
        return left < right && top < bottom ? new(left, top, right, bottom, (double)width / height) : null;
    }
}
