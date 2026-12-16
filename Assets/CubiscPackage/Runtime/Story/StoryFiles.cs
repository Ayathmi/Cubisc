using System;
using System.IO;
using System.Text;

namespace Cubisc.Story
{
    /// <summary>Shared local IO primitives for the editor workspace and game saves.</summary>
    public static class StoryFiles
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static string MediaKind(string ext)
        {
            switch (ext)
            {
                case ".png": case ".jpg": case ".jpeg": return "image";
                case ".wav": case ".ogg": case ".mp3": case ".flac": return "audio";
                case ".mp4": case ".webm": case ".mov": return "video";
                default: throw new InvalidDataException("不支持的资产格式 " + ext);
            }
        }

        public static bool MatchesMedia(string ext, byte[] header, int count)
        {
            if (count < 12) return false;
            string ascii = Encoding.ASCII.GetString(header, 0, count);
            switch (ext)
            {
                case ".png":
                    return header[0] == 137 && ascii.Substring(1, 7) == "PNG\r\n\u001a\n";
                case ".jpg": case ".jpeg":
                    return header[0] == 0xff && header[1] == 0xd8 && header[2] == 0xff;
                case ".wav":
                    return (ascii.StartsWith("RIFF", StringComparison.Ordinal) || ascii.StartsWith("RF64", StringComparison.Ordinal)) &&
                           ascii.Substring(8, 4) == "WAVE";
                case ".ogg": return ascii.StartsWith("OggS", StringComparison.Ordinal);
                case ".flac": return ascii.StartsWith("fLaC", StringComparison.Ordinal);
                case ".mp3": return ascii.StartsWith("ID3", StringComparison.Ordinal) ||
                                    (header[0] == 0xff && (header[1] & 0xe0) == 0xe0);
                case ".mp4": case ".mov": return ascii.Substring(4, 4) == "ftyp";
                case ".webm": return header[0] == 26 && header[1] == 69 && header[2] == 223 && header[3] == 163;
                default: return false;
            }
        }

        public static bool ValidSegment(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.EndsWith(".", StringComparison.Ordinal) ||
                name.EndsWith(" ", StringComparison.Ordinal) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return false;
            foreach (char c in name)
                if (c < 32 || "<>:\"/\\|?*".IndexOf(c) >= 0) return false;
            string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (device == "CON" || device == "PRN" || device == "AUX" || device == "NUL" ||
                device == "CONIN$" || device == "CONOUT$") return false;
            if (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) ||
                device.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(device[3].ToString()))
                return false;
            return true;
        }

        // Checking each component also prevents traversing a symlink/junction in an
        // otherwise harmless relative path. Keep '/' as the sole on-disk separator.
        public static string ResolveInside(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(relative) ||
                Path.IsPathRooted(relative) || relative.Contains("\\"))
                throw new InvalidDataException("要求工作区内的相对路径");
            string path = Path.GetFullPath(root);
            RejectLink(path);
            foreach (string part in relative.Split('/'))
            {
                if (!ValidSegment(part)) throw new InvalidDataException("路径中包含无效名称或上级目录");
                path = Path.Combine(path, part);
                RejectLink(path);
            }
            return path;
        }

        static void RejectLink(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("不可通过链接访问其他位置");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }

        public static string ReadUtf8(string path, int maxBytes)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > maxBytes) throw new InvalidDataException("JSON 文件过大");
                using (var reader = new StreamReader(stream, Utf8, false))
                    return reader.ReadToEnd().TrimStart('\uFEFF');
            }
        }

        public static void WriteUtf8(string path, string body, int maxBytes)
        {
            if (Utf8.GetByteCount(body) > maxBytes) throw new InvalidDataException("JSON 文件过大");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backup = path + ".bak";
            RejectLink(path);
            RejectLink(backup);
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, Utf8))
                {
                    writer.Write(body);
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temp, path, backup);
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
