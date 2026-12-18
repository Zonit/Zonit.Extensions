using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

#pragma warning disable ZONIT0001 // The tests read the obsolete Md5 on purpose.

/// <summary>MD5 is computed on first read; every reader must still see the payload's hash.</summary>
public class AssetMd5Tests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("Zażółć gęślą jaźń");

    private static string Expected => Convert.ToBase64String(MD5.HashData(Payload));

    [Fact]
    public void Md5_is_the_hash_of_the_payload()
        => Assert.Equal(Expected, new Asset(Payload, "a.txt").Md5);

    [Fact]
    public void Copies_read_the_same_hash_whichever_reads_first()
    {
        var asset = new Asset(Payload, "a.txt");
        var copy = asset;

        Assert.Equal(Expected, copy.Md5);
        Assert.Equal(Expected, asset.Md5);
        Assert.True(asset.VerifyMd5(Expected));
    }

    [Fact]
    public void Default_and_empty_assets_have_an_empty_hash()
    {
        Assert.Equal(string.Empty, default(Asset).Md5);
        Assert.Equal(string.Empty, Asset.Empty.Md5);
    }

    [Fact]
    public void Storage_round_trip_keeps_the_hash()
    {
        var asset = new Asset(Payload, "a.txt");

        var restored = Asset.FromStorageBytes(asset.ToStorageBytes());

        Assert.Equal(Expected, restored.Md5);
    }

    [Fact]
    public void Json_writes_the_hash_once_it_is_known()
    {
        var asset = new Asset(Payload, "a.txt");
        _ = asset.Md5;

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(asset));
        Assert.Equal(Expected, document.RootElement.GetProperty("md5").GetString());
    }

    [Fact]
    public void Writing_JSON_or_storage_bytes_does_not_compute_the_hash()
    {
        var asset = new Asset(Payload, "a.txt");

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(asset));
        asset.ToStorageBytes();

        Assert.False(document.RootElement.TryGetProperty("md5", out _));
        Assert.Null(asset.Md5IfComputed);
    }

    [Fact]
    public void Concurrent_first_reads_agree()
    {
        var asset = new Asset(Payload, "a.txt");

        var hashes = Enumerable.Range(0, 16).AsParallel().Select(_ => asset.Md5).Distinct().ToArray();

        Assert.Equal([Expected], hashes);
    }
}
