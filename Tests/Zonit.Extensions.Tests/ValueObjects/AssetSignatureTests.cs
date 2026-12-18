using System.Text;

namespace Zonit.Extensions.Tests.ValueObjects;

public class AssetSignatureTests
{
    private static byte[] Ftyp(string brand)
    {
        var data = new byte[32];
        data[3] = 0x20;
        Encoding.ASCII.GetBytes("ftyp").CopyTo(data, 4);
        Encoding.ASCII.GetBytes(brand).CopyTo(data, 8);
        return data;
    }

    [Theory]
    [InlineData("isom", Asset.SignatureType.Mp4, "video/mp4")]
    [InlineData("mp42", Asset.SignatureType.Mp4, "video/mp4")]
    [InlineData("heic", Asset.SignatureType.Heic, "image/heic")]
    [InlineData("mif1", Asset.SignatureType.Heic, "image/heic")]
    [InlineData("avif", Asset.SignatureType.Avif, "image/avif")]
    [InlineData("M4A ", Asset.SignatureType.M4a, "audio/mp4")]
    [InlineData("qt  ", Asset.SignatureType.Mov, "video/quicktime")]
    public void Iso_bmff_files_are_told_apart_by_their_brand(string brand, Asset.SignatureType signature, string mime)
    {
        var asset = new Asset(Ftyp(brand), "file.bin");

        Assert.Equal(signature, asset.Signature);
        Assert.Equal(mime, asset.MediaType.Value);
    }

    [Fact]
    public void A_declared_heic_is_not_rewritten_to_mp4()
        => Assert.Equal("image/heic", new Asset(Ftyp("heic"), "photo.heic", "image/heic").MediaType.Value);

    [Fact]
    public void Text_starting_with_BM_is_not_a_bitmap()
    {
        var csv = Encoding.ASCII.GetBytes("BMW,Audi,Mercedes\n1,2,3\n4,5,6\n");
        var asset = new Asset(csv, "cars.csv", "text/csv");

        Assert.NotEqual(Asset.SignatureType.Bmp, asset.Signature);
        Assert.Equal("text/csv", asset.MediaType.Value);
    }

    [Fact]
    public void A_real_bitmap_header_is_a_bitmap()
    {
        var bmp = new byte[64];
        bmp[0] = 0x42; bmp[1] = 0x4D;
        bmp[2] = 64;
        bmp[10] = 54;
        bmp[14] = 40; // BITMAPINFOHEADER

        Assert.Equal(Asset.SignatureType.Bmp, new Asset(bmp, "a.bmp").Signature);
    }

    [Fact]
    public void Three_byte_jpeg_marker_is_detected()
        => Assert.Equal(Asset.SignatureType.Jpeg, new Asset([0xFF, 0xD8, 0xFF], "a.jpg").Signature);

    [Fact]
    public void Two_byte_gzip_marker_is_detected()
        => Assert.Equal(Asset.SignatureType.Gzip, new Asset([0x1F, 0x8B], "a.gz").Signature);

    [Theory]
    [InlineData("qt  ", "clip.mov")]
    [InlineData("isom", "clip.mp4")]
    public void Video_preset_accepts_mov_and_mp4_with_signature_check(string brand, string name)
        => Assert.True(new Asset(Ftyp(brand), name).Validate(AssetValidationOptions.Video()).IsValid);

    [Fact]
    public void Video_preset_default_is_the_asset_limit()
        => Assert.Equal(Asset.MaxSize, AssetValidationOptions.Video().MaxSize);
}
