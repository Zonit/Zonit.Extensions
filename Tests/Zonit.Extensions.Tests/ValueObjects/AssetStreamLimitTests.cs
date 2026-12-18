namespace Zonit.Extensions.Tests.ValueObjects;

public class AssetStreamLimitTests
{
    /// <summary>A non-seekable stream that reports how much was read from it.</summary>
    private sealed class EndlessStream : Stream
    {
        public long Served { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => Served; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { Served += count; return count; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class HugeSeekableStream(long length) : Stream
    {
        public bool WasRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get; set; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { WasRead = true; return 0; }
        public override long Seek(long offset, SeekOrigin origin) => Position = offset;
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void A_seekable_stream_over_the_limit_is_rejected_before_reading()
    {
        var stream = new HugeSeekableStream(Asset.MaxSize.Bytes + 1);

        Assert.Throws<ArgumentException>(() => new Asset(stream, "big.bin"));
        Assert.False(stream.WasRead);
    }

    [Fact]
    public void A_non_seekable_stream_is_read_only_up_to_the_limit()
    {
        var stream = new EndlessStream();

        Assert.Throws<ArgumentException>(() => new Asset(stream, "big.bin"));
        Assert.True(stream.Served <= Asset.MaxSize.Bytes + 81920 * 2);
    }
}
