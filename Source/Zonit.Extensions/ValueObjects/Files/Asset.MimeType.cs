using System.Diagnostics.CodeAnalysis;

namespace Zonit.Extensions;

public readonly partial struct Asset
{
    /// <summary>
    /// Represents a MIME type (e.g., "image/png", "application/pdf").
    /// Nested within Asset - not intended for standalone use.
    /// </summary>
    public readonly struct MimeType : IEquatable<MimeType>, IComparable<MimeType>, IParsable<MimeType>
    {
        /// <summary>
        /// Maximum allowed length for a MIME type string.
        /// </summary>
        public const int MaxLength = 255;

        /// <summary>
        /// Default MIME type for unknown files.
        /// </summary>
        public static readonly MimeType OctetStream = new("application/octet-stream");

        /// <summary>
        /// Empty MIME type instance.
        /// </summary>
        public static readonly MimeType Empty = default;

        #region Common MIME Types

        // Images
        public static readonly MimeType ImagePng = new("image/png");
        public static readonly MimeType ImageJpeg = new("image/jpeg");
        public static readonly MimeType ImageGif = new("image/gif");
        public static readonly MimeType ImageWebp = new("image/webp");
        public static readonly MimeType ImageSvg = new("image/svg+xml");
        public static readonly MimeType ImageBmp = new("image/bmp");
        public static readonly MimeType ImageIco = new("image/x-icon");
        public static readonly MimeType ImageTiff = new("image/tiff");
        public static readonly MimeType ImageHeic = new("image/heic");
        public static readonly MimeType ImageAvif = new("image/avif");

        // Documents
        public static readonly MimeType ApplicationPdf = new("application/pdf");
        public static readonly MimeType ApplicationDoc = new("application/msword");
        public static readonly MimeType ApplicationDocx = new("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        public static readonly MimeType ApplicationXls = new("application/vnd.ms-excel");
        public static readonly MimeType ApplicationXlsx = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        public static readonly MimeType ApplicationPpt = new("application/vnd.ms-powerpoint");
        public static readonly MimeType ApplicationPptx = new("application/vnd.openxmlformats-officedocument.presentationml.presentation");

        // Text
        public static readonly MimeType TextPlain = new("text/plain");
        public static readonly MimeType TextHtml = new("text/html");
        public static readonly MimeType TextCss = new("text/css");
        public static readonly MimeType TextCsv = new("text/csv");
        public static readonly MimeType TextXml = new("text/xml");

        // Application
        public static readonly MimeType ApplicationJson = new("application/json");
        public static readonly MimeType ApplicationXml = new("application/xml");
        public static readonly MimeType ApplicationZip = new("application/zip");
        public static readonly MimeType ApplicationGzip = new("application/gzip");
        public static readonly MimeType ApplicationRar = new("application/vnd.rar");
        public static readonly MimeType Application7z = new("application/x-7z-compressed");

        // Audio
        public static readonly MimeType AudioMpeg = new("audio/mpeg");
        public static readonly MimeType AudioWav = new("audio/wav");
        public static readonly MimeType AudioOgg = new("audio/ogg");
        public static readonly MimeType AudioWebm = new("audio/webm");
        public static readonly MimeType AudioFlac = new("audio/flac");
        public static readonly MimeType AudioMp4 = new("audio/mp4");

        // Video
        public static readonly MimeType VideoMp4 = new("video/mp4");
        public static readonly MimeType VideoWebm = new("video/webm");
        public static readonly MimeType VideoOgg = new("video/ogg");
        public static readonly MimeType VideoMov = new("video/quicktime");
        public static readonly MimeType VideoAvi = new("video/x-msvideo");

        #endregion

        private readonly string? _value;

        /// <summary>
        /// The MIME type value. Never null.
        /// </summary>
        public string Value => _value ?? string.Empty;

        /// <summary>
        /// Indicates whether the MIME type has a meaningful value.
        /// </summary>
        public bool HasValue => !string.IsNullOrWhiteSpace(_value);

        /// <summary>
        /// Gets the primary type (e.g., "image" from "image/png").
        /// </summary>
        public string Type => TypeSpan.ToString();

        /// <summary>
        /// Gets the subtype (e.g., "png" from "image/png").
        /// </summary>
        public string Subtype
        {
            get
            {
                if (!HasValue)
                    return string.Empty;

                var slash = _value!.IndexOf('/');
                if (slash < 0)
                    return string.Empty;

                var subtype = SubtypeSegment(_value, slash);
                var semicolon = subtype.IndexOf(';');
                return (semicolon < 0 ? subtype : subtype[..semicolon]).Trim().ToString();
            }
        }

        // The part before the first '/', without allocating it: what Split('/')[0] returned, and what
        // the Is* checks below compare.
        private ReadOnlySpan<char> TypeSpan
            => HasValue && _value!.IndexOf('/') is var slash and >= 0 ? _value.AsSpan(0, slash) : default;

        /// <summary>The part between the first '/' and the next one (or the end): <c>Split('/')[1]</c>.</summary>
        private static ReadOnlySpan<char> SubtypeSegment(string value, int slash)
        {
            var rest = value.AsSpan(slash + 1);
            var next = rest.IndexOf('/');
            return next < 0 ? rest : rest[..next];
        }

        /// <summary>
        /// The type and subtype without parameters: <c>"text/plain"</c> for <c>"text/plain; charset=utf-8"</c>.
        /// </summary>
        public string Essence
        {
            get
            {
                var value = Value;
                var semicolon = value.IndexOf(';');
                return semicolon < 0 ? value : value[..semicolon].TrimEnd();
            }
        }

        /// <summary>Checks if this is an image MIME type.</summary>
        public bool IsImage => TypeSpan.Equals("image", StringComparison.OrdinalIgnoreCase);

        /// <summary>Checks if this is a video MIME type.</summary>
        public bool IsVideo => TypeSpan.Equals("video", StringComparison.OrdinalIgnoreCase);

        /// <summary>Checks if this is an audio MIME type.</summary>
        public bool IsAudio => TypeSpan.Equals("audio", StringComparison.OrdinalIgnoreCase);

        /// <summary>Checks if this is a text MIME type.</summary>
        public bool IsText => TypeSpan.Equals("text", StringComparison.OrdinalIgnoreCase);

        /// <summary>Checks if this is a document (PDF, DOC, DOCX, etc.).</summary>
        public bool IsDocument => Essence switch
        {
            "application/pdf" => true,
            "application/msword" => true,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => true,
            "application/vnd.ms-excel" => true,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => true,
            "application/vnd.ms-powerpoint" => true,
            "application/vnd.openxmlformats-officedocument.presentationml.presentation" => true,
            _ => false
        };

        /// <summary>Checks if this is an archive (ZIP, RAR, 7z, etc.).</summary>
        public bool IsArchive => Essence switch
        {
            "application/zip" => true,
            "application/x-zip-compressed" => true,
            "application/gzip" => true,
            "application/x-gzip" => true,
            "application/vnd.rar" => true,
            "application/x-rar-compressed" => true,
            "application/x-7z-compressed" => true,
            "application/x-tar" => true,
            _ => false
        };

        /// <summary>
        /// Gets the typical file extension for this MIME type (e.g., ".pdf").
        /// </summary>
        public string Extension => Essence switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/gif" => ".gif",
            "image/webp" => ".webp",
            "image/svg+xml" => ".svg",
            "image/bmp" => ".bmp",
            "image/x-icon" => ".ico",
            "image/tiff" => ".tiff",
            "image/heic" => ".heic",
            "image/avif" => ".avif",
            "application/pdf" => ".pdf",
            "application/msword" => ".doc",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ".docx",
            "application/vnd.ms-excel" => ".xls",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => ".xlsx",
            "application/vnd.ms-powerpoint" => ".ppt",
            "application/vnd.openxmlformats-officedocument.presentationml.presentation" => ".pptx",
            "text/plain" => ".txt",
            "text/html" => ".html",
            "text/css" => ".css",
            "text/csv" => ".csv",
            "application/json" => ".json",
            "application/xml" or "text/xml" => ".xml",
            "application/zip" or "application/x-zip-compressed" => ".zip",
            "application/gzip" or "application/x-gzip" => ".gz",
            "application/vnd.rar" or "application/x-rar-compressed" => ".rar",
            "application/x-7z-compressed" => ".7z",
            "audio/mpeg" => ".mp3",
            "audio/wav" => ".wav",
            "audio/ogg" => ".ogg",
            "audio/flac" => ".flac",
            "audio/mp4" => ".m4a",
            "video/mp4" => ".mp4",
            "video/webm" => ".webm",
            "video/quicktime" => ".mov",
            "video/x-msvideo" => ".avi",
            "application/octet-stream" => ".bin",
            _ => string.Empty
        };

        /// <summary>
        /// Creates a new MIME type with the specified value.
        /// </summary>
        public MimeType(string value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(value));

            _value = Normalize(value, out var error) ?? throw new ArgumentException(error, nameof(value));
        }

        // For a value Normalize has already accepted.
        private MimeType(string normalizedValue, bool _) => _value = normalizedValue;

        /// <summary>
        /// The trimmed, lower-cased MIME type, or <see langword="null"/> with the reason in
        /// <paramref name="error"/>. Shared by the constructor, which throws the reason, and
        /// <see cref="TryCreate"/>, which no longer has to catch it.
        /// </summary>
        private static string? Normalize(string value, out string? error)
        {
            var normalizedValue = value.Trim().ToLowerInvariant();

            if (normalizedValue.Length > MaxLength)
            {
                error = $"MIME type cannot exceed {MaxLength} characters.";
                return null;
            }

            // The value ends up in a Content-Type header: CR/LF or any other control character would
            // split or corrupt it.
            foreach (var c in normalizedValue)
            {
                if (char.IsControl(c))
                {
                    error = "MIME type cannot contain control characters.";
                    return null;
                }
            }

            var slash = normalizedValue.IndexOf('/');
            if (slash < 0)
            {
                error = "MIME type must contain '/' separator (e.g., 'image/png').";
                return null;
            }

            var semicolon = normalizedValue.IndexOf(';');
            var subtype = semicolon < 0
                ? normalizedValue.AsSpan(slash + 1)
                : normalizedValue.AsSpan(slash + 1, Math.Max(0, semicolon - slash - 1));
            if (semicolon >= 0 && semicolon < slash
                || !IsRestrictedName(normalizedValue.AsSpan(0, slash))
                || !IsRestrictedName(subtype.TrimEnd()))
            {
                error = "MIME type must have format 'type/subtype'.";
                return null;
            }

            error = null;
            return normalizedValue;
        }

        /// <summary>
        /// RFC 6838 restricted-name: a letter or digit, then letters, digits and <c>!#$&amp;-^_.+</c>.
        /// </summary>
        private static bool IsRestrictedName(ReadOnlySpan<char> name)
        {
            if (name.Length == 0 || !char.IsAsciiLetterOrDigit(name[0]))
                return false;
            foreach (var c in name)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c is not ('!' or '#' or '$' or '&' or '-' or '^' or '_' or '.' or '+'))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Gets the typical file extension for this MIME type.
        /// </summary>
        /// <remarks>Deprecated: Use <see cref="Extension"/> property instead.</remarks>
        [Obsolete("Use Extension property instead.")]
        public string GetExtension() => Extension;

        /// <summary>
        /// Creates a MimeType from a file extension.
        /// </summary>
        public static MimeType FromExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
                return OctetStream;

            var ext = extension.TrimStart('.').ToLowerInvariant();

            return ext switch
            {
                "jpg" or "jpeg" => ImageJpeg,
                "png" => ImagePng,
                "gif" => ImageGif,
                "webp" => ImageWebp,
                "svg" => ImageSvg,
                "bmp" => ImageBmp,
                "ico" => ImageIco,
                "tiff" or "tif" => ImageTiff,
                "heic" or "heif" => ImageHeic,
                "avif" => ImageAvif,
                "pdf" => ApplicationPdf,
                "doc" => ApplicationDoc,
                "docx" => ApplicationDocx,
                "xls" => ApplicationXls,
                "xlsx" => ApplicationXlsx,
                "ppt" => ApplicationPpt,
                "pptx" => ApplicationPptx,
                "txt" => TextPlain,
                "html" or "htm" => TextHtml,
                "css" => TextCss,
                "csv" => TextCsv,
                "json" => ApplicationJson,
                "xml" => ApplicationXml,
                "zip" => ApplicationZip,
                "gz" or "gzip" => ApplicationGzip,
                "rar" => ApplicationRar,
                "7z" => Application7z,
                "mp3" => AudioMpeg,
                "wav" => AudioWav,
                "ogg" => AudioOgg,
                "flac" => AudioFlac,
                "m4a" => AudioMp4,
                "mp4" => VideoMp4,
                "webm" => VideoWebm,
                "mov" => VideoMov,
                "avi" => VideoAvi,
                _ => OctetStream
            };
        }

        /// <summary>
        /// Creates a MimeType from a file path.
        /// </summary>
        public static MimeType FromPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return OctetStream;

            var extension = Path.GetExtension(path);
            return FromExtension(extension);
        }

        public static implicit operator string(MimeType mimeType) => mimeType.Value;

        public static implicit operator MimeType(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return Empty;

            return TryCreate(value, out var mimeType) ? mimeType : OctetStream;
        }

        public bool Equals(MimeType other) =>
            string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is MimeType other && Equals(other);

        public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

        public static bool operator ==(MimeType left, MimeType right) => left.Equals(right);
        public static bool operator !=(MimeType left, MimeType right) => !left.Equals(right);

        public int CompareTo(MimeType other) =>
            string.Compare(Value, other.Value, StringComparison.OrdinalIgnoreCase);

        public static bool operator <(MimeType left, MimeType right) => left.CompareTo(right) < 0;
        public static bool operator <=(MimeType left, MimeType right) => left.CompareTo(right) <= 0;
        public static bool operator >(MimeType left, MimeType right) => left.CompareTo(right) > 0;
        public static bool operator >=(MimeType left, MimeType right) => left.CompareTo(right) >= 0;

        public override string ToString() => Value;

        public static MimeType Create(string value) => new(value);

        public static bool TryCreate(string? value, out MimeType mimeType)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                mimeType = Empty;
                return false;
            }

            if (Normalize(value, out _) is { } normalized)
            {
                mimeType = new MimeType(normalized, true);
                return true;
            }

            mimeType = Empty;
            return false;
        }

        public static MimeType Parse(string s, IFormatProvider? provider)
        {
            if (TryParse(s, provider, out var result))
                return result;

            throw new FormatException($"Cannot parse '{s}' as MimeType.");
        }

        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out MimeType result)
            => TryCreate(s, out result);
    }
}
