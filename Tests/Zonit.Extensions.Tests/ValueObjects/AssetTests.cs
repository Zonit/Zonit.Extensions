using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class AssetTests
{
    private static readonly byte[] Text = Encoding.UTF8.GetBytes("hello, asset");

    private static string Sha256Of(byte[] data) => Convert.ToBase64String(SHA256.HashData(data));

    /// <summary>A legacy (V1-V3) blob: Int32 header length, JSON header, payload.</summary>
    private static byte[] LegacyBlob(string headerJson, byte[] payload)
    {
        var header = Encoding.UTF8.GetBytes(headerJson);
        var blob = new byte[4 + header.Length + payload.Length];
        BitConverter.GetBytes(header.Length).CopyTo(blob, 0);
        header.CopyTo(blob, 4);
        payload.CopyTo(blob, 4 + header.Length);
        return blob;
    }

    private static string PadHeader(string json, int length)
        => json[..^1] + new string(' ', length - json.Length) + "}";

    // ===== Storage: legacy detection =====

    [Fact]
    public void Legacy_blob_whose_header_length_starts_with_byte_4_is_read_as_legacy()
    {
        var id = Guid.Parse("8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f");
        var header = PadHeader(
            $$"""{"version":3,"id":"{{id}}","originalName":"notes.txt","mimeType":"text/plain","signature":"Unknown","createdAt":"2025-06-01T12:00:00Z","sha256":null,"md5":null}""",
            260);
        var blob = LegacyBlob(header, Text);
        Assert.Equal(4, blob[0]);   // 260 = 0x104: the byte the V4 test looked at first

        var asset = Asset.FromStorageBytes(blob);

        Assert.True(asset.HasValue);
        Assert.Equal(id, asset.Id);
        Assert.Equal("notes.txt", asset.OriginalName.Value);
        Assert.Equal(Text, asset.AsSpan().ToArray());
        // A V3 header without a hash gets one computed instead of a blank Sha256.
        Assert.Equal(Sha256Of(Text), asset.Sha256);
    }

    [Fact]
    public void Legacy_V1_blob_is_read()
    {
        var asset = Asset.FromStorageBytes(LegacyBlob("""{"name":"notes.txt","mimeType":"text/plain"}""", Text));

        Assert.Equal("notes.txt", asset.OriginalName.Value);
        Assert.Equal(Text, asset.AsSpan().ToArray());
        Assert.Equal(Sha256Of(Text), asset.Sha256);
    }

    [Fact]
    public void V4_blob_whose_id_looks_like_a_legacy_header_is_still_read_as_V4()
    {
        // Blob bytes 1-16 are the Id. Make bytes 0-3 read as header length 4, byte 4 '{' and byte 7
        // '}' so the blob passes as a legacy "{  }" header — whose JSON parses but is no asset.
        var idBytes = new byte[16];
        RandomNumberGenerator.Fill(idBytes);
        idBytes[0] = 0; idBytes[1] = 0; idBytes[2] = 0;
        idBytes[3] = (byte)'{';
        idBytes[4] = (byte)' '; idBytes[5] = (byte)' ';
        idBytes[6] = (byte)'}';
        var asset = new Asset(Text, "notes.txt");
        var blob = asset.ToStorageBytes();
        idBytes.CopyTo(blob, 1);

        var back = Asset.FromStorageBytes(blob);

        Assert.Equal(new Guid(idBytes), back.Id);
        Assert.Equal("notes.txt", back.OriginalName.Value);
        Assert.Equal(Text, back.AsSpan().ToArray());
    }

    [Fact]
    public void V4_round_trip_keeps_metadata()
    {
        var asset = new Asset(Text, "notes.txt");

        var back = Asset.FromStorageBytes(asset.ToStorageBytes());

        Assert.Equal(asset, back);
        Assert.Equal(asset.CreatedAt, back.CreatedAt);
        Assert.Equal(asset.Sha256, back.Sha256);
        Assert.Equal("notes.txt", back.OriginalName.Value);
    }

    [Fact]
    public void Storage_readers_enforce_MaxSize()
    {
        var oversized = (int)Asset.MaxSize.Bytes + 1;

        var v4 = new byte[98 + "application/octet-stream".Length + "big.bin".Length + oversized];
        var small = new Asset(Text, "big.bin", Asset.MimeType.OctetStream).ToStorageBytes();
        Array.Copy(small, v4, small.Length - Text.Length);
        Assert.Throws<ArgumentException>(() => Asset.FromStorageBytes(v4));
        v4 = null;

        var legacy = LegacyBlob("""{"name":"big.bin","mimeType":"application/octet-stream"}""", new byte[oversized]);
        Assert.Throws<ArgumentException>(() => Asset.FromStorageBytes(legacy));
    }

    // ===== JSON =====

    [Fact]
    public void Json_round_trip_keeps_id_createdAt_and_hash_under_any_culture()
    {
        var asset = new Asset(Text, "notes.txt");
        var original = CultureInfo.CurrentCulture;

        foreach (var name in new[] { "th-TH", "fa-IR", "ar-SA", "en-US", "pl-PL" })
        {
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);

                var back = JsonSerializer.Deserialize<Asset>(JsonSerializer.Serialize(asset));

                Assert.Equal(asset.Id, back.Id);
                Assert.Equal(asset.CreatedAt, back.CreatedAt);
                Assert.Equal(DateTimeKind.Utc, back.CreatedAt.Kind);
                Assert.Equal(asset.Sha256, back.Sha256);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }
    }

    [Theory]
    [InlineData("2026-03-01T10:00:00Z", "2026-03-01T10:00:00Z")]
    [InlineData("2026-03-01T12:00:00+02:00", "2026-03-01T10:00:00Z")]
    [InlineData("2026-03-01T10:00:00", "2026-03-01T10:00:00Z")]
    public void Json_createdAt_is_normalized_to_utc(string createdAt, string expectedUtc)
    {
        var json = $$"""{"id":"{{Guid.NewGuid()}}","createdAt":"{{createdAt}}","name":"a.txt","data":"{{Convert.ToBase64String(Text)}}"}""";

        var asset = JsonSerializer.Deserialize<Asset>(json);

        var expected = DateTime.Parse(expectedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        Assert.Equal(expected, asset.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, asset.CreatedAt.Kind);
    }

    [Fact]
    public void Json_hashes_are_recomputed_not_taken_from_the_payload()
    {
        var forged = Sha256Of(Encoding.UTF8.GetBytes("someone else's file"));
        var json = $$"""
            {"id":"{{Guid.NewGuid()}}","createdAt":"2026-03-01T10:00:00Z","name":"a.txt",
             "sha256":"{{forged}}","md5":"AAAAAAAAAAAAAAAAAAAAAA==","data":"{{Convert.ToBase64String(Text)}}"}
            """;

        var asset = JsonSerializer.Deserialize<Asset>(json);

        Assert.Equal(Sha256Of(Text), asset.Sha256);
        Assert.True(asset.VerifyHash(Sha256Of(Text)));
        Assert.False(asset.VerifyHash(forged));
    }

    [Theory]
    [InlineData("\"not base64!\"")]
    [InlineData("""{"data":"not base64!"}""")]
    [InlineData("""{"data":"aGVsbG8=","name":"a/b.txt"}""")]
    public void Json_invalid_payload_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Asset>(json));

    // ===== Ownership =====

    [Fact]
    public void Constructor_keeps_the_callers_array_as_documented()
    {
        var buffer = (byte[])Text.Clone();
        var asset = new Asset(buffer, "notes.txt");

        buffer[0] = (byte)'H';

        // Documented contract: the array is kept, not copied — so do not mutate it afterwards.
        Assert.Equal((byte)'H', asset.AsSpan()[0]);
        Assert.Equal(Sha256Of(Text), asset.Sha256);
    }
}
