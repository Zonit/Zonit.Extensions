using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// Represents a file asset as an immutable value object with embedded metadata.
/// Contains original file data plus metadata (name, type, hash, timestamps) for complete file representation.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Key Features:</strong>
/// <list type="bullet">
///   <item>Unique ID (GUID) - always available for safe storage</item>
///   <item>Original name preserved + unique name for filesystem</item>
///   <item>SHA256 hash for integrity and deduplication (MD5 retained for legacy interop only — see <see cref="Md5"/>)</item>
///   <item>Creation timestamp embedded</item>
///   <item>FileSize VO for easy unit conversion (KB, MB, GB)</item>
///   <item>Implicit conversions from/to Stream, byte[], Base64</item>
///   <item>EF Core compatible (stores as byte[] with header)</item>
/// </list>
/// </para>
/// 
/// <para>
/// <strong>Design:</strong>
/// Asset is a self-contained "capsule" with all metadata. Once created, all validation
/// is complete - no need to recalculate hash, detect MIME type, etc.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Multiple ways to create
/// Asset asset = fileBytes;                              // From byte[]
/// Asset asset = memoryStream;                           // From Stream
/// Asset asset = new Asset(bytes);                       // Auto GUID name
/// Asset asset = new Asset(bytes, "document.pdf");       // With name
/// 
/// // Properties
/// Console.WriteLine(asset.Id);             // "7a3b9c4d-1234-5678-90ab-cdef12345678"
/// Console.WriteLine(asset.OriginalName);   // "document.pdf"
/// Console.WriteLine(asset.UniqueName);     // "7a3b9c4d-1234-5678-90ab-cdef12345678.pdf"
/// Console.WriteLine(asset.Size);           // "1.5 MB" (FileSize VO)
/// Console.WriteLine(asset.Size.Megabytes); // 1.5
/// Console.WriteLine(asset.CreatedAt);      // 2026-01-21 12:34:56
/// 
/// // Implicit conversion to Stream
/// Stream stream = asset;
/// await stream.CopyToAsync(destination);
/// </code>
/// </example>
[TypeConverter(typeof(AssetTypeConverter))]
[JsonConverter(typeof(AssetJsonConverter))]
public readonly partial struct Asset : IEquatable<Asset>
{
    /// <summary>
    /// Maximum file size allowed (100 MB by default).
    /// Use <see cref="AssetValidationOptions"/> for custom limits.
    /// </summary>
    public static readonly FileSize MaxSize = FileSize.HundredMegabytes;

    /// <summary>
    /// Empty asset instance.
    /// </summary>
    public static readonly Asset Empty = default;

    // The payload members are hidden from debugger windows: expanding an Asset would otherwise list up
    // to MaxSize bytes and evaluate Data (a full copy), Base64 and DataUrl (strings 4/3 its size) on
    // every step. Read them explicitly in a watch when you need them.
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly byte[]? _data;
    private readonly string? _sha256;

    // MD5 is computed on first read (Md5, VerifyMd5, ToStorageBytes, JSON), not by the constructors:
    // it is obsolete, and a second full pass over up to MaxSize bytes on every upload paid for a hash
    // most callers never read. A readonly struct cannot cache in itself, so a small box shared by its
    // copies holds the value; the payload behind it never changes.
    private readonly LazyMd5? _md5;

    #region Core Properties

    /// <summary>
    /// Unique identifier for this asset. Always generated, never changes.
    /// Use for safe filesystem storage, database keys, deduplication.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Original file name (or GUID-based if not provided).
    /// </summary>
    public FileName OriginalName { get; }

    /// <summary>
    /// Unique filename: {Id}{Extension}. Safe for filesystem storage.
    /// </summary>
    public string UniqueName => HasValue ? $"{Id}{Extension}" : string.Empty;

    /// <summary>
    /// MIME type detected from binary signature (magic bytes).
    /// This is the true, validated file type. Computed once at creation.
    /// </summary>
    public MimeType MediaType { get; }

    /// <summary>
    /// File signature detected from magic bytes. Computed once at creation.
    /// </summary>
    public SignatureType Signature { get; }

    /// <summary>
    /// File extension with dot (e.g., ".pdf"). Derived from MediaType.
    /// </summary>
    public string Extension => MediaType.Extension;

    /// <summary>
    /// File size as FileSize VO (with KB/MB/GB conversion).
    /// </summary>
    public FileSize Size { get; }

    /// <summary>
    /// UTC timestamp when this asset was created.
    /// </summary>
    public DateTime CreatedAt { get; }

    /// <summary>
    /// SHA256 hash of the file data (Base64 encoded).
    /// Computed once at creation. Use for integrity verification.
    /// </summary>
    /// <remarks>Never null — returns <see cref="string.Empty"/> for <c>default(Asset)</c>.</remarks>
    public string Sha256 => _sha256 ?? string.Empty;

    /// <summary>
    /// MD5 hash of the file data (Base64 encoded). Computed on first read (since 11.0; it used to be
    /// computed by every constructor) and then kept, or read from storage as written.
    /// </summary>
    /// <remarks>
    /// <para><b>Do not use this for integrity or security checks.</b> MD5 is
    /// cryptographically broken (collision attacks are practical since ~2005,
    /// formally deprecated by NIST in 2010, RFC 6151). It is retained only for
    /// interop with legacy ETag / cache systems that hard-require it.</para>
    /// <para>For any new code, use <see cref="Sha256"/>. This property may be
    /// removed in a future major version (audit AUDIT_2026_05 §11.1).</para>
    /// </remarks>
    [Obsolete("MD5 is cryptographically broken. Use Sha256 for integrity / deduplication; keep Md5 only for legacy interop (e.g. S3 ETag).", error: false, DiagnosticId = "ZONIT0001")]
    public string Md5 => _md5?.Value ?? string.Empty;

    /// <summary>
    /// SHA256 hash alias for backward compatibility.
    /// </summary>
    public string Hash => Sha256;

    /// <summary>
    /// Copies the file content into a new byte array. Never null - returns an empty array
    /// for <c>default(Asset)</c>.
    /// </summary>
    /// <remarks>
    /// <para>Asset caches <see cref="Sha256"/>, <see cref="Signature"/> and <see cref="Size"/>
    /// at construction. Handing out the live buffer let a caller mutate the payload behind
    /// those values, so an Asset could report a hash that no longer described its own bytes -
    /// which defeats the one guarantee this type exists to provide. Hence the copy.</para>
    /// <para>The copy allocates <see cref="Size"/> bytes (up to <see cref="MaxSize"/>), so
    /// prefer <see cref="AsSpan"/> / <see cref="AsMemory"/> for reads and <see cref="ToStream"/>
    /// for streaming - all three are allocation-free read-only views over the payload.</para>
    /// </remarks>
    public byte[] ToArray() => _data is { Length: > 0 } ? _data.AsSpan().ToArray() : [];

    /// <summary>
    /// File content as bytes. Never null - returns an empty array for <c>default(Asset)</c>.
    /// </summary>
    /// <remarks>Alias for <see cref="ToArray"/>; see there for why this copies.</remarks>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public byte[] Data => ToArray();

    /// <summary>
    /// Indicates whether this asset has data.
    /// </summary>
    public bool HasValue => _data is { Length: > 0 };

    /// <summary>
    /// Base64 encoded file content. Computed on demand (not stored).
    /// Fast operation, uses a bit of CPU but saves memory.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public string Base64 => _data is { Length: > 0 } ? Convert.ToBase64String(_data) : string.Empty;

    /// <summary>
    /// Data URL with MIME type (data:mime;base64,xxx).
    /// Ready for use in HTML, APIs, etc. Computed on demand (not stored).
    /// </summary>
    /// <remarks>Built in one allocation: the base64 is encoded straight into the result.</remarks>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public string DataUrl
    {
        get
        {
            if (_data is not { Length: > 0 } data)
                return string.Empty;

            const string Scheme = "data:";
            const string Encoding = ";base64,";
            var mediaType = MediaType.Value;
            var base64Length = (int)(((long)data.Length + 2) / 3 * 4);

            return string.Create(Scheme.Length + mediaType.Length + Encoding.Length + base64Length, (data, mediaType), static (span, state) =>
            {
                Scheme.CopyTo(span);
                span = span[Scheme.Length..];
                state.mediaType.CopyTo(span);
                span = span[state.mediaType.Length..];
                Encoding.CopyTo(span);
                Convert.TryToBase64Chars(state.data, span[Encoding.Length..], out _);
            });
        }
    }

    #endregion

    #region File Type Properties

    /// <summary>Checks if this is an image file.</summary>
    public bool IsImage => MediaType.IsImage;

    /// <summary>Checks if this is a video file.</summary>
    public bool IsVideo => MediaType.IsVideo;

    /// <summary>Checks if this is an audio file.</summary>
    public bool IsAudio => MediaType.IsAudio;

    /// <summary>Checks if this is a document (PDF, DOC, etc.).</summary>
    public bool IsDocument => MediaType.IsDocument;

    /// <summary>Checks if this is a text file.</summary>
    public bool IsText => MediaType.IsText;

    /// <summary>Gets the file category based on MIME type.</summary>
    public AssetCategory Category => MediaType.Type switch
    {
        "image" => AssetCategory.Image,
        "video" => AssetCategory.Video,
        "audio" => AssetCategory.Audio,
        "text" => AssetCategory.Text,
        _ when MediaType.IsDocument => AssetCategory.Document,
        _ when MediaType.IsArchive => AssetCategory.Archive,
        _ => AssetCategory.Other
    };

    #endregion

    #region Constructors

    /// <summary>
    /// Creates Asset with just data (auto-generates GUID name).
    /// </summary>
    /// <param name="data">File content bytes. Kept, not copied — see remarks.</param>
    /// <param name="mimeType">MIME type (defaults to application/octet-stream).</param>
    /// <remarks>
    /// <b>Takes ownership of <paramref name="data"/>: the array is kept, not copied.</b> Copying would
    /// double peak memory on every upload of a type that accepts payloads up to <see cref="MaxSize"/>.
    /// Do not modify, reuse or return the array to a pool afterwards — <see cref="Sha256"/>,
    /// <see cref="Size"/> and <see cref="Signature"/> describe the bytes as they were here. Pass
    /// <c>data.ToArray()</c> if you must keep the buffer.
    /// </remarks>
    public Asset(byte[] data, MimeType? mimeType = null)
        : this(data, (string?)null, mimeType, null, null)
    {
    }

    /// <summary>
    /// Creates Asset with data and optional name.
    /// </summary>
    /// <param name="data">File content bytes. Kept, not copied — see remarks.</param>
    /// <param name="name">Original filename (null = GUID generated).</param>
    /// <param name="mimeType">MIME type (auto-detected from name if not provided).</param>
    /// <remarks>
    /// <b>Takes ownership of <paramref name="data"/>: the array is kept, not copied.</b> Copying would
    /// double peak memory on every upload of a type that accepts payloads up to <see cref="MaxSize"/>.
    /// Do not modify, reuse or return the array to a pool afterwards — <see cref="Sha256"/>,
    /// <see cref="Size"/> and <see cref="Signature"/> describe the bytes as they were here. Pass
    /// <c>data.ToArray()</c> if you must keep the buffer.
    /// </remarks>
    public Asset(byte[] data, string? name, MimeType? mimeType = null)
        : this(data, name, mimeType, null, null)
    {
    }

    /// <summary>
    /// Creates Asset with data and FileName.
    /// </summary>
    /// <param name="data">File content bytes. Kept, not copied — see remarks.</param>
    /// <param name="name">Original filename.</param>
    /// <param name="mimeType">MIME type (auto-detected from name if not provided).</param>
    /// <remarks>
    /// <b>Takes ownership of <paramref name="data"/>: the array is kept, not copied.</b> Copying would
    /// double peak memory on every upload of a type that accepts payloads up to <see cref="MaxSize"/>.
    /// Do not modify, reuse or return the array to a pool afterwards — <see cref="Sha256"/>,
    /// <see cref="Size"/> and <see cref="Signature"/> describe the bytes as they were here. Pass
    /// <c>data.ToArray()</c> if you must keep the buffer.
    /// </remarks>
    public Asset(byte[] data, FileName name, MimeType? mimeType = null)
        : this(data, name.HasValue ? name.Value : null, mimeType, null, null)
    {
    }

    /// <summary>
    /// Creates Asset from Base64 string.
    /// </summary>
    /// <param name="base64">Base64 encoded file content.</param>
    /// <param name="name">Original filename (null = GUID generated).</param>
    /// <param name="mimeType">MIME type (auto-detected from name if not provided).</param>
    public Asset(string base64, string? name = null, MimeType? mimeType = null)
        : this(Convert.FromBase64String(base64 ?? throw new ArgumentNullException(nameof(base64))), name, mimeType, null, null)
    {
    }

    /// <summary>
    /// Full internal constructor with all parameters.
    /// All computations (hash, signature, base64) are done here once.
    /// </summary>
    /// <remarks>
    /// <b>Takes ownership of <paramref name="data"/>.</b> The array is stored as-is rather than
    /// cloned, because cloning would double peak memory for every upload on a type that accepts
    /// payloads up to <see cref="MaxSize"/>. Nothing on the public surface can reach the array
    /// again (see <see cref="ToArray"/>), so the value is immutable to everyone except a caller
    /// that deliberately keeps its own reference and mutates it - don't.
    /// </remarks>
    private Asset(byte[] data, string? name, MimeType? mimeType, Guid? id, DateTime? createdAt)
    {
        var size = CheckSize(data);

        _data = data;
        Id = id ?? Guid.NewGuid();
        CreatedAt = createdAt ?? DateTime.UtcNow;
        Size = size;

        // SHA-256 now (it is the identity and integrity hash); MD5 only if someone reads it.
        _sha256 = ComputeSha256(data);
        _md5 = new LazyMd5(data, stored: null);

        // Detect signature from magic bytes (small - enum)
        Signature = DetectSignatureFromData(data);

        // Determine MIME type: signature first, then parameter, then extension, then fallback
        var signatureMime = GetMimeTypeFromSignature(Signature);
        if (signatureMime.HasValue && signatureMime != MimeType.OctetStream)
        {
            MediaType = signatureMime;
        }
        else if (mimeType?.HasValue == true)
        {
            MediaType = mimeType.Value;
        }
        else if (!string.IsNullOrWhiteSpace(name))
        {
            MediaType = MimeType.FromPath(name);
        }
        else
        {
            MediaType = MimeType.OctetStream;
        }

        // Note: Base64 and DataUrl are computed on-demand (properties)
        // to avoid storing duplicate large data in memory

        // Set name (or generate GUID-based) - use MediaType for extension
        if (!string.IsNullOrWhiteSpace(name))
        {
            OriginalName = FileName.TryCreate(name, out var fn) ? fn : GenerateFileName(MediaType);
        }
        else
        {
            OriginalName = GenerateFileName(MediaType);
        }
    }

    /// <summary>
    /// Internal constructor for deserialization of a payload whose metadata is not trusted (JSON
    /// from a client, legacy V1/V2 storage). Keeps <paramref name="id"/> and
    /// <paramref name="createdAt"/>; recomputes the hashes, the signature and the MIME type.
    /// </summary>
    /// <remarks>
    /// The hashes are always computed from <paramref name="data"/>: a hash that arrives with the
    /// payload is a claim, and trusting it let a client pair any bytes with someone else's
    /// <see cref="Sha256"/> — defeating deduplication and <see cref="VerifyHash(string)"/>.
    /// Enforces <see cref="MaxSize"/> like the public constructors. Takes ownership of
    /// <paramref name="data"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The payload exceeds <see cref="MaxSize"/>.</exception>
    // id and createdAt lead so this overload cannot be confused with the private
    // (data, name, mimeType, id?, createdAt?) one that WithName calls.
    internal Asset(
        Guid id,
        DateTime createdAt,
        byte[] data,
        FileName originalName,
        MimeType legacyMimeType)
    {
        Size = CheckSize(data);
        _data = data;
        Id = id;
        OriginalName = originalName;
        CreatedAt = createdAt;

        _sha256 = ComputeSha256(data);
        _md5 = new LazyMd5(data, stored: null);

        // Detect signature (small - enum)
        Signature = DetectSignatureFromData(data);

        // Determine MediaType from signature, fallback to legacy value
        var signatureMime = GetMimeTypeFromSignature(Signature);
        MediaType = signatureMime.HasValue && signatureMime != MimeType.OctetStream
            ? signatureMime
            : legacyMimeType;

        // Note: Base64 and DataUrl are computed on-demand (properties)
    }

    /// <summary>
    /// Internal constructor for full deserialization (with all precomputed values).
    /// Base64 and DataUrl are NOT stored - they are computed on-demand.
    /// </summary>
    /// <remarks>
    /// Only for metadata this library wrote itself (<see cref="ToStorageBytes"/>, legacy V3
    /// storage): the stored hashes are kept so reading a row does not rehash its payload, but a
    /// blank one (a V3 header without a hash) is computed. Enforces <see cref="MaxSize"/> like the
    /// public constructors. Takes ownership of <paramref name="data"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The payload exceeds <see cref="MaxSize"/>.</exception>
    internal Asset(
        byte[] data,
        FileName originalName,
        MimeType mimeType,
        SignatureType signature,
        Guid id,
        DateTime createdAt,
        string sha256,
        string md5)
    {
        Size = CheckSize(data);
        _data = data;
        Id = id;
        OriginalName = originalName;
        MediaType = mimeType;
        Signature = signature;
        CreatedAt = createdAt;
        _sha256 = string.IsNullOrEmpty(sha256) ? ComputeSha256(data) : sha256;
        _md5 = new LazyMd5(data, stored: string.IsNullOrEmpty(md5) ? null : md5);
        // Note: Base64 and DataUrl are computed on-demand (properties)
    }

    /// <summary>The payload's size, or <see cref="ArgumentException"/> past <see cref="MaxSize"/>.</summary>
    private static FileSize CheckSize(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data, nameof(data));

        var size = new FileSize(data.Length);
        if (size > MaxSize)
            throw new ArgumentException($"File size ({size}) exceeds maximum allowed ({MaxSize}).", nameof(data));

        return size;
    }

    private static string ComputeSha256(byte[] data)
        => data.Length > 0 ? Convert.ToBase64String(SHA256.HashData(data)) : string.Empty;

#pragma warning disable CA5351 // MD5 is kept only as the obsolete, non-security Md5 property; Sha256 is the identity hash.
    private static string ComputeMd5(byte[] data)
        => data.Length > 0 ? Convert.ToBase64String(MD5.HashData(data)) : string.Empty;
#pragma warning restore CA5351

    /// <summary>
    /// The MD5 of a payload, computed on first read. Two threads reading at once may both compute it;
    /// they get the same string, so the race is harmless.
    /// </summary>
    private sealed class LazyMd5(byte[] data, string? stored)
    {
        private string? _value = stored;

        public string Value => _value ??= ComputeMd5(data);

        /// <summary>The hash when it was stored or already computed; never computes it.</summary>
        public string? IfComputed => _value;
    }

    /// <summary>
    /// The MD5 if it was stored or already read, else <see langword="null"/>: writers use it so that
    /// serializing an asset never hashes up to 100 MB for an obsolete field.
    /// </summary>
    internal string? Md5IfComputed => _md5?.IfComputed;

    private static FileName GenerateFileName(MimeType mimeType)
    {
        var ext = mimeType.Extension;
        return new FileName($"{Guid.NewGuid():N}{ext}");
    }

    #endregion

    #region Stream Constructors

    /// <summary>
    /// Creates Asset from a Stream.
    /// </summary>
    /// <param name="stream">Stream containing file data.</param>
    /// <param name="name">Original filename (null = GUID generated).</param>
    /// <param name="mimeType">MIME type (auto-detected from name if not provided).</param>
    public Asset(Stream stream, string? name = null, MimeType? mimeType = null)
        : this(ReadStreamToBytes(stream), name, mimeType, null, null)
    {
    }

    /// <summary>
    /// Creates Asset from a MemoryStream.
    /// </summary>
    public Asset(MemoryStream stream, string? name = null, MimeType? mimeType = null)
        : this(MemoryStreamBytes(stream ?? throw new ArgumentNullException(nameof(stream))), name, mimeType, null, null)
    {
    }

    private static byte[] ReadStreamToBytes(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream, nameof(stream));

        if (stream is MemoryStream ms)
            return MemoryStreamBytes(ms);

        // The limit is checked BEFORE the payload is buffered: an upload stream is untrusted, and
        // copying all of it first let one request allocate any amount of memory.
        var limit = MaxSize.Bytes;
        if (stream.CanSeek && stream.Length - stream.Position > limit)
            throw new ArgumentException($"File size ({new FileSize(stream.Length - stream.Position)}) exceeds maximum allowed ({MaxSize}).", nameof(stream));

        using var memoryStream = new MemoryStream();
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (memoryStream.Length + read > limit)
                    throw new ArgumentException($"File size exceeds maximum allowed ({MaxSize}).", nameof(stream));
                memoryStream.Write(buffer, 0, read);
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }

        return memoryStream.ToArray();
    }

    // The whole buffer, as before (a stream written and passed on without rewinding still works),
    // but checked against the limit before it is copied.
    private static byte[] MemoryStreamBytes(MemoryStream stream)
    {
        if (stream.Length > MaxSize.Bytes)
            throw new ArgumentException($"File size ({new FileSize(stream.Length)}) exceeds maximum allowed ({MaxSize}).", nameof(stream));
        return stream.ToArray();
    }

    #endregion

    #region Implicit Conversions FROM

    /// <summary>
    /// Implicit conversion from byte[] to Asset.
    /// </summary>
    /// <remarks>Takes ownership of <paramref name="data"/> like <see cref="Asset(byte[], MimeType?)"/>:
    /// the array is kept, not copied, so do not modify or reuse it afterwards.</remarks>
    public static implicit operator Asset(byte[] data) => new(data);

    /// <summary>
    /// Implicit conversion from Stream to Asset.
    /// </summary>
    public static implicit operator Asset(Stream stream) => new(stream);

    /// <summary>
    /// Implicit conversion from MemoryStream to Asset.
    /// </summary>
    public static implicit operator Asset(MemoryStream stream) => new(stream);

    #endregion

    #region Implicit Conversions TO

    /// <summary>
    /// Implicit conversion to MemoryStream (read-only).
    /// </summary>
    public static implicit operator MemoryStream(Asset asset) => asset.ToStream();

    /// <summary>
    /// Implicit conversion to byte[]. Allocates a copy - see <see cref="ToArray"/>.
    /// </summary>
    public static implicit operator byte[](Asset asset) => asset.ToArray();

    /// <summary>
    /// Implicit conversion to ReadOnlyMemory&lt;byte&gt;. Zero-copy read-only view.
    /// </summary>
    public static implicit operator ReadOnlyMemory<byte>(Asset asset) => asset.AsMemory();

    // Note: implicit conversion to ReadOnlySpan<byte> is not possible (ref struct limitation).
    // Use AsSpan() method instead.

    #endregion

    #region Data Conversion

    /// <summary>
    /// Gets data as Base64 string. Alias for <see cref="Base64"/> property.
    /// </summary>
    [Obsolete("Use Base64 property instead.")]
    public string ToBase64() => Base64;

    /// <summary>
    /// Gets data URL. Alias for <see cref="DataUrl"/> property.
    /// </summary>
    [Obsolete("Use DataUrl property instead.")]
    public string ToDataUrl() => DataUrl;

    /// <summary>
    /// Opens a non-writable, non-resizable MemoryStream over the data.
    /// </summary>
    /// <remarks>
    /// Wraps the payload directly rather than a copy: the stream is created with
    /// <c>writable: false</c>, so it exposes neither <c>Write</c> nor <c>GetBuffer</c> and
    /// cannot be used to reach the underlying array.
    /// </remarks>
    public MemoryStream ToStream() => new(_data ?? [], writable: false);

    /// <summary>
    /// Gets text content (for text files).
    /// </summary>
    /// <param name="encoding">Text encoding (defaults to UTF-8).</param>
    public string ToText(System.Text.Encoding? encoding = null)
    {
        encoding ??= System.Text.Encoding.UTF8;
        return encoding.GetString(AsSpan());
    }

    /// <summary>
    /// Gets data as ReadOnlyMemory (zero-copy, read-only view).
    /// </summary>
    public ReadOnlyMemory<byte> AsMemory() => _data.AsMemory();

    /// <summary>
    /// Gets data as ReadOnlySpan (zero-copy, read-only view).
    /// </summary>
    public ReadOnlySpan<byte> AsSpan() => _data.AsSpan();

    #endregion

    #region Hash & Integrity

    /// <summary>
    /// Verifies the file data against a known SHA256 hash.
    /// </summary>
    public bool VerifyHash(string expectedHash) =>
        string.Equals(Sha256, expectedHash, StringComparison.Ordinal);

    /// <summary>
    /// Verifies the file data against a known MD5 hash.
    /// </summary>
    /// <remarks>
    /// MD5 is cryptographically broken — see <see cref="Md5"/> for the full rationale.
    /// Use <see cref="VerifyHash(string)"/> (SHA256) for any new integrity check.
    /// </remarks>
    [Obsolete("MD5 verification is not a security guarantee. Use VerifyHash (SHA256) instead; keep VerifyMd5 only for legacy interop.", error: false, DiagnosticId = "ZONIT0001")]
    public bool VerifyMd5(string expectedMd5)
    {
#pragma warning disable ZONIT0001 // Reading the obsolete property is intentional here.
        return string.Equals(Md5, expectedMd5, StringComparison.Ordinal);
#pragma warning restore ZONIT0001
    }

    #endregion

    #region Factory Methods

    /// <summary>
    /// Creates Asset from Base64 string.
    /// </summary>
    public static Asset FromBase64(string base64, string? name = null, MimeType? mimeType = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(base64, nameof(base64));
        var data = Convert.FromBase64String(base64);
        return new Asset(data, name, mimeType);
    }

    /// <summary>
    /// Tries to create Asset, returning false if validation fails.
    /// </summary>
    /// <remarks>On success takes ownership of <paramref name="data"/> like
    /// <see cref="Asset(byte[], string?, MimeType?)"/>: the array is kept, not copied.</remarks>
    public static bool TryCreate(byte[]? data, string? name, out Asset result)
    {
        result = Empty;

        if (data is null || data.Length == 0)
            return false;

        var size = new FileSize(data.Length);
        if (size > MaxSize)
            return false;

        try
        {
            result = new Asset(data, name);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Tries to create Asset from stream.
    /// </summary>
    public static bool TryCreate(Stream? stream, string? name, out Asset result)
    {
        result = Empty;

        if (stream is null)
            return false;

        try
        {
            result = new Asset(stream, name);
            return true;
        }
        catch
        {
            return false;
        }
    }

    #endregion

    #region Mutation (creates new instance)

    /// <summary>
    /// Creates a copy with different original name.
    /// </summary>
    /// <remarks>
    /// Passes the existing payload by reference rather than through <see cref="Data"/>: both
    /// Assets are immutable and neither can hand the array out, so sharing it is safe and
    /// avoids duplicating up to <see cref="MaxSize"/> bytes just to rename a file.
    /// </remarks>
    public Asset WithName(FileName newName) => new(_data ?? [], newName.Value, MediaType, Id, CreatedAt);

    /// <inheritdoc cref="WithName(FileName)"/>
    public Asset WithName(string newName) => new(_data ?? [], newName, MediaType, Id, CreatedAt);

    /// <summary>
    /// Creates a copy with different MIME type.
    /// </summary>
    [Obsolete("MediaType is detected from binary signature and should not be changed manually.")]
    public Asset WithMediaType(MimeType newMediaType) => new(_data ?? [], OriginalName.Value, newMediaType, Id, CreatedAt);

    #endregion

    #region Equality

    /// <inheritdoc />
    public bool Equals(Asset other)
    {
        // Fast path: compare IDs first
        if (Id != other.Id) return false;
        if (Size != other.Size) return false;

        // Deep compare only if needed - over the read-only views, so equality never allocates.
        return AsSpan().SequenceEqual(other.AsSpan());
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Asset other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Id.GetHashCode();

    public static bool operator ==(Asset left, Asset right) => left.Equals(right);
    public static bool operator !=(Asset left, Asset right) => !left.Equals(right);

    #endregion

    /// <inheritdoc />
    public override string ToString() =>
        HasValue ? $"{OriginalName.Value} ({MediaType.Value}, {Size})" : "(empty)";
}

/// <summary>
/// Categories of assets based on file type.
/// </summary>
public enum AssetCategory
{
    /// <summary>Unknown or unclassified file type.</summary>
    Other = 0,

    /// <summary>Image files (PNG, JPEG, GIF, etc.).</summary>
    Image,

    /// <summary>Video files (MP4, WebM, etc.).</summary>
    Video,

    /// <summary>Audio files (MP3, WAV, etc.).</summary>
    Audio,

    /// <summary>Document files (PDF, DOC, DOCX, etc.).</summary>
    Document,

    /// <summary>Text files (TXT, HTML, CSS, etc.).</summary>
    Text,

    /// <summary>Archive files (ZIP, RAR, 7z, etc.).</summary>
    Archive
}
