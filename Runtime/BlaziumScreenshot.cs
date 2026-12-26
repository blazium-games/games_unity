using System;
using System.IO;

namespace Blazium.Games
{
    internal static class BlaziumScreenshot
    {
        private const int WebLimit = 2 * 1024 * 1024;
        private const int NativeLimit = 32 * 1024 * 1024;

        // Returns what to send: the picture itself for the page, the path for the library.
        // It returns "" and the reason when the picture cannot be sent.
        internal static string Check(string path, bool web, out string missing)
        {
            missing = string.Empty;
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }
            byte[] bytes;
            try
            {
                int limit = web ? WebLimit : NativeLimit;
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long size = file.Length;
                    if (size > limit)
                    {
                        missing = "the file is larger than " + (limit / (1024 * 1024)) + " MiB";
                        return string.Empty;
                    }
                    bytes = new byte[web ? (int)size : (int)Math.Min(12, size)];
                    int at = 0;
                    while (at < bytes.Length)
                    {
                        int read = file.Read(bytes, at, bytes.Length - at);
                        if (read <= 0)
                        {
                            throw new EndOfStreamException();
                        }
                        at += read;
                    }
                }
            }
            catch (Exception)
            {
                missing = "the file could not be read";
                return string.Empty;
            }
            string type = Type(bytes);
            if (type.Length == 0)
            {
                missing = "the file is not a PNG, JPEG or WebP";
                return string.Empty;
            }
            return web ? "data:image/" + type + ";base64," + Convert.ToBase64String(bytes) : path;
        }

        internal static string Note(string reply, string missing)
        {
            if (missing.Length == 0 || string.IsNullOrEmpty(reply) || reply[0] != '{')
            {
                return reply;
            }
            string field = "{\"screenshot_missing\":\"" + missing + "\"";
            return reply == "{}" ? field + "}" : field + "," + reply.Substring(1);
        }

        internal static string Type(byte[] b)
        {
            if (Starts(b, 0, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A))
            {
                return "png";
            }
            if (Starts(b, 0, 0xFF, 0xD8, 0xFF))
            {
                return "jpeg";
            }
            return Starts(b, 0, 0x52, 0x49, 0x46, 0x46) && Starts(b, 8, 0x57, 0x45, 0x42, 0x50) ? "webp" : string.Empty;
        }

        private static bool Starts(byte[] b, int at, params byte[] want)
        {
            if (b.Length < at + want.Length)
            {
                return false;
            }
            for (int i = 0; i < want.Length; i++)
            {
                if (b[at + i] != want[i])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
