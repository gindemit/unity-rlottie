using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LottiePlugin
{
    /// <summary>An image asset declared in a Lottie document.</summary>
    public readonly struct LottieImageReference
    {
        internal LottieImageReference(string id, string directory, string fileName)
        {
            Id = id;
            Directory = directory ?? string.Empty;
            FileName = fileName;
        }

        public string Id { get; }
        public string Directory { get; }
        public string FileName { get; }

        /// <summary>The portable path relative to the animation or the caller's resource directory.</summary>
        public string RelativePath
        {
            get
            {
                string path = Directory.Length == 0 ? FileName : Directory.TrimEnd('/', '\\') + "/" + FileName;
                string[] segments = path.Replace('\\', '/').Split('/');
                var normalized = new StringBuilder(path.Length);
                foreach (string segment in segments)
                {
                    if (segment == ".") continue;
                    if (segment.Length == 0 || segment == ".." || segment.EndsWith(".", StringComparison.Ordinal) ||
                        segment.EndsWith(" ", StringComparison.Ordinal) || HasInvalidPathCharacter(segment))
                        throw new NotSupportedException(
                            Description + " needs a relative path inside the resource directory. Use an explicit image mapping for other locations.");
                    if (normalized.Length != 0) normalized.Append('/');
                    normalized.Append(segment);
                }
                if (normalized.Length == 0 || FileName.StartsWith("/", StringComparison.Ordinal) ||
                    FileName.StartsWith("\\", StringComparison.Ordinal))
                    throw new NotSupportedException(Description + " needs a relative image file name.");
                return normalized.ToString();
            }
        }

        private static bool HasInvalidPathCharacter(string segment)
        {
            foreach (char character in segment)
                if (char.IsControl(character) || character == ':' || character == '<' || character == '>' ||
                    character == '"' || character == '|' || character == '?' || character == '*')
                    return true;
            return false;
        }

        internal string Description => "Lottie image '" + Id + "' (" + Directory + FileName + ")";
    }

    /// <summary>Packages external PNG and JPEG assets into self-contained Lottie JSON.</summary>
    public static class LottieImageAssets
    {
        private static readonly IComparer<(int Start, int End, string Value)> sEditOrder =
            Comparer<(int Start, int End, string Value)>.Create((left, right) => left.Start.CompareTo(right.Start));

        /// <summary>Lists external image references in document order without resolving their paths.</summary>
        public static IReadOnlyList<LottieImageReference> GetExternalImages(string json)
        {
            ImageSlot[] slots = new LottieMarkerSet.ValidatedSource(json).ImageSlots;
            if (slots.Length == 0) return Array.Empty<LottieImageReference>();
            var images = new LottieImageReference[slots.Length];
            for (int i = 0; i < slots.Length; i++) images[i] = slots[i].Image;
            return Array.AsReadOnly(images);
        }

        /// <summary>Resolves each external asset to PNG or JPEG bytes and embeds them in the JSON.</summary>
        public static string Prepare(string json, Func<LottieImageReference, byte[]> resolve)
        {
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            return Prepare(json, new LottieMarkerSet.ValidatedSource(json).ImageSlots, resolve);
        }

        internal static string PrepareLocal(string json, ImageSlot[] slots, string directory)
        {
            if (slots.Length == 0) return json;
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException(slots[0].Image.Description +
                    " needs a resource directory. Load the JSON from a local file, import it with its images, or supply an image resolver.");
            if (IsUrl(directory))
                throw new NotSupportedException("Lottie image URLs require LottieImageDownloads.LoadAsync or a custom image resolver.");
            string root = Path.GetFullPath(directory);
            return Prepare(json, slots, image => ReadLocalImage(root, image));
        }

        internal static bool IsUrl(string path)
        {
            return path != null && (path.IndexOf("://", StringComparison.Ordinal) >= 0 ||
                path.StartsWith("jar:", StringComparison.OrdinalIgnoreCase));
        }

        private static byte[] ReadLocalImage(string root, LottieImageReference image)
        {
            string path = root;
            try
            {
                foreach (string segment in image.RelativePath.Split('/'))
                {
                    path = Path.Combine(path, segment);
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                        throw new NotSupportedException(image.Description + " uses a linked path '" + path +
                            "'. Use an explicit image resolver for linked files or directories.");
                }
                return File.ReadAllBytes(path);
            }
            catch (Exception error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                throw new FileNotFoundException(image.Description + " could not be found at '" + path + "'.", path, error);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new IOException(image.Description + " could not be read at '" + path + "'.", error);
            }
        }

        internal static string Prepare(string json, ImageSlot[] slots, Func<LottieImageReference, byte[]> resolve)
        {
            if (slots.Length == 0) return json;
            var prepared = new StringBuilder(json.Length);
            char[] base64Buffer = null;
            var edits = new (int Start, int End, string Value)[3];
            int position = 0;
            foreach (ImageSlot slot in slots)
            {
                byte[] bytes = resolve(slot.Image);
                string mediaType = GetMediaType(slot.Image, bytes);
                edits[0] = (slot.FileStart, slot.FileEnd, null);
                edits[1] = slot.EmbeddedStart == 0 ? (slot.ObjectEnd, slot.ObjectEnd, ",\"e\":1") :
                    (slot.EmbeddedStart, slot.EmbeddedEnd, "1");
                int count = 2;
                if (slot.DirectoryStart != 0) edits[count++] = (slot.DirectoryStart, slot.DirectoryEnd, "\"\"");
                Array.Sort(edits, 0, count, sEditOrder);
                for (int i = 0; i < count; i++)
                {
                    var edit = edits[i];
                    prepared.Append(json, position, edit.Start - position);
                    if (edit.Start == slot.FileStart)
                        AppendDataUri(prepared, mediaType, bytes, ref base64Buffer);
                    else
                        prepared.Append(edit.Value);
                    position = edit.End;
                }
            }
            prepared.Append(json, position, json.Length - position);
            return prepared.ToString();
        }

        private static void AppendDataUri(StringBuilder output, string mediaType, byte[] bytes, ref char[] buffer)
        {
            output.Append("\"data:").Append(mediaType).Append(";base64,");
            // Full chunks must contain complete triples so only the last chunk adds padding.
            const int chunkBytes = 12 * 1024;
            if (bytes.Length <= chunkBytes)
                output.Append(Convert.ToBase64String(bytes));
            else
            {
                if (buffer == null) buffer = new char[chunkBytes / 3 * 4];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int count = Math.Min(chunkBytes, bytes.Length - offset);
                    int written = Convert.ToBase64CharArray(bytes, offset, count, buffer, 0);
                    output.Append(buffer, 0, written);
                    offset += count;
                }
            }
            output.Append('"');
        }

        private static readonly byte[] sPngHeader =
            { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 };

        internal static string GetMediaType(LottieImageReference image, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                throw new IOException(image.Description + " resolved to no image bytes.");
            if (bytes.Length >= 45 && HasPngHeader(bytes) && HasPngEnd(bytes))
                return "image/png";
            if (bytes.Length >= 4 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255)
                return "image/jpeg";
            throw new NotSupportedException(image.Description + " must contain a supported PNG or JPEG image.");
        }

        private static bool HasPngHeader(byte[] bytes)
        {
            for (int i = 0; i < sPngHeader.Length; i++)
                if (bytes[i] != sPngHeader[i]) return false;
            return true;
        }

        private static bool HasPngEnd(byte[] bytes)
        {
            int end = bytes.Length - 8;
            return bytes[end] == 'I' && bytes[end + 1] == 'E' && bytes[end + 2] == 'N' && bytes[end + 3] == 'D';
        }

        internal readonly struct ImageSlot
        {
            internal readonly LottieImageReference Image;
            internal readonly int FileStart, FileEnd, DirectoryStart, DirectoryEnd, EmbeddedStart, EmbeddedEnd, ObjectEnd;

            internal ImageSlot(LottieImageReference image, int fileStart, int fileEnd,
                int directoryStart, int directoryEnd, int embeddedStart, int embeddedEnd, int objectEnd)
            {
                Image = image;
                FileStart = fileStart;
                FileEnd = fileEnd;
                DirectoryStart = directoryStart;
                DirectoryEnd = directoryEnd;
                EmbeddedStart = embeddedStart;
                EmbeddedEnd = embeddedEnd;
                ObjectEnd = objectEnd;
            }
        }
    }
}
