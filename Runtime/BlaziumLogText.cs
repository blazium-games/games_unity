using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Blazium.Games
{
    // What a bug report may take from the log of the game.
    // Unity writes folders of the player, the graphics card and more before the first scene, in a form that changes
    // with the version. So a line of our own marks where the game starts, and nothing before it is ever sent.
    // Without that line no log is sent.
    internal static class BlaziumLogText
    {
        internal const string GameStart = "[Blazium] The game starts here. A bug report never sends a line above this one.";
        internal const int Limit = 64 * 1024;
        private const int MaxLine = 2000;

        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // The whole line goes, and the indented lines after it.
        private static readonly Regex Lines = new Regex(
            @"command ?line|metadata set|computer ?(name)?[""']?\s*[:=]|\buser[""']?\s*[:=]|user ?(name|id)[""']?\s*[:=]|(machine|device|login|account|operating ?system) ?id" +
            @"|\bcpu\b.{0,20}[:=]|\bgpu\b.{0,20}[:=]|processor|microcode|adapter|graphics card|driver ?(version|date)|direct3d|^\s*(version|renderer|vendor|vram|driver|physical device)\s*:|physical device", Options);

        // The value of a start option without "=", such as --password abc, also as an item of a printed list. Not the next option.
        private static readonly Regex StartOption =
            new Regex(@"((?:^|[^\w\-])--?(?:[a-z0-9]+[_\-])*(?:password|passwd|passphrase|pwd|secret|token|key|credentials?|cookie|otp)[""']?(?:[ \t]*[=,][ \t]*|[ \t]+))" +
                @"(?:""[^""\r\n]*""|'[^'\r\n]*'|-?[^\s""',\-][^\s""',]*)", Options);

        // They name nobody, and stand in "user://" and "/root/Main".
        private static readonly string[] NoNames = { "root", "user", "localhost" };

        // The first group stays.
        private static readonly Regex[] Values =
        {
            // The options of an address. A name can hold spaces, so up to the end.
            new Regex(@"(\?)[\w.%-]+=[^""\r\n]*", Options),
            StartOption,
            new Regex(@"((?:secret|password|passwd|pwd|passphrase)[""']?\s*[:=]\s*[""']?)[^""'&;\r\n]+", Options),
            new Regex(@"((?:token|key|auth\w*|session(?:_?id)?|ticket|credentials?|cookie|signature|\bsig|nonce)[""']?\s*[:=]\s*[""']?)(?:(?:bearer|basic)\s+)?[^\s""',;&]+", Options),
            new Regex(@"(\b(?:bearer|basic)\s+)[\w\-.~+/=]{8,}", Options),
            new Regex(@"()\beyJ[\w\-.=]+", Options),
            new Regex(@"()[\w.+%-]+@[\w-]+(?:\.[\w-]+)+", Options),
            new Regex(@"([\\/](?:users|home)[\\/]+)[^\\/\r\n:*?""<>|]+", Options),
            // Ids, network addresses, and anything else that is long and has digits like a token.
            new Regex(@"()(?<![0-9a-z])[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}(?![0-9a-z])", Options),
            new Regex(@"()(?<![0-9a-z])[0-9a-f]{16,}(?![0-9a-z])", Options),
            new Regex(@"()(?<![\d.])\d{1,3}(?:\.\d{1,3}){3}(?![\d.])", Options),
            new Regex(@"()(?<![0-9a-z:])(?:(?:[0-9a-f]{1,4}:){5,7}[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:){1,6}(?::[0-9a-f]{1,4}){1,6})(?![0-9a-z:])", Options),
            new Regex(@"()(?<![0-9a-z])(?:[0-9a-f]{2}-){5}[0-9a-f]{2}(?![0-9a-z])", Options),
            new Regex(@"()(?=[a-z+=-]*\d)[0-9a-z+=-]{32,}", Options),
            new Regex(@"()(?=[a-z_+=-]*\d)[\w+=-]{48,}", Options),
        };

        // The last lines after the mark. From is a place before the mark, so a long log is not read as a whole.
        internal static string End(string path, long from, string home, params string[] names)
        {
            if (string.IsNullOrEmpty(path) || from < 0)
            {
                return string.Empty;
            }
            try
            {
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long game = Find(file, from, Encoding.UTF8.GetBytes(GameStart));
                    if (game < 0)
                    {
                        return string.Empty;
                    }
                    long start = Math.Max(game, file.Length - Limit);
                    file.Seek(start, SeekOrigin.Begin);
                    byte[] bytes = new byte[Limit];
                    int count = Fill(file, bytes, 0);
                    // Not from the middle of a line: the first one is the rest of the mark or of another line.
                    int line = Array.IndexOf(bytes, (byte)'\n', 0, count);
                    return line < 0 ? string.Empty : Clean(Encoding.UTF8.GetString(bytes, line + 1, count - line - 1), home, names);
                }
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        internal static string Clean(string text, string home, params string[] names)
        {
            List<Regex> known = new List<Regex>();
            foreach (string name in names)
            {
                if (name != null && name.Trim().Length > 1)
                {
                    known.Add(new Regex("(?<![0-9a-z])" + Regex.Escape(name.Trim()) + "(?![0-9a-z])", Options));
                }
            }
            string slashes = (home ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            Regex folder = slashes.Length > 3 ? new Regex(Regex.Escape(slashes).Replace("/", @"[\\/]"), Options) : null;
            StringBuilder kept = new StringBuilder();
            bool dropped = false;
            foreach (string whole in text.Split('\n'))
            {
                string line = whole.TrimEnd('\r');
                line = line.Length > MaxLine ? line.Substring(0, MaxLine) : line;
                dropped = Lines.IsMatch(line) || (dropped && line.Length > 0 && char.IsWhiteSpace(line[0]));
                if (dropped)
                {
                    continue;
                }
                line = folder != null ? folder.Replace(line, "~") : line;
                foreach (Regex name in known)
                {
                    line = name.Replace(line, "...");
                }
                foreach (Regex value in Values)
                {
                    line = value.Replace(line, "$1...");
                }
                kept.Append(line).Append('\n');
            }
            return kept.ToString().Trim('\n');
        }

        // For a log that the game itself hands over: only the names of the user and the computer, the home folder, and
        // the values of start options. Every line stays, and so do ordinary words.
        internal static string CleanNames(string text)
        {
            string home = Ask(() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return CleanNames(text, home, Ask(() => Environment.MachineName), Ask(() => Environment.UserName), Ask(() => Environment.UserDomainName));
        }

        internal static string CleanNames(string text, string home, params string[] names)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            text = StartOption.Replace(text, "$1...");
            List<string> words = new List<string>(names);
            string slashes = (home ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
            int last = slashes.LastIndexOf('/');
            if (last > 0)
            {
                // Not a folder right below the root, such as "/root". A path in JSON has every backslash twice.
                text = Regex.Replace(text, Regex.Escape(slashes).Replace("/", @"[\\/]+") + @"(?![\p{L}\p{N}])", "~", Options);
                // "Data" is the home folder of a sandboxed game on a Mac.
                if (slashes.Substring(last + 1) != "Data")
                {
                    words.Add(slashes.Substring(last + 1));
                }
            }
            // The longest first, so that "sam-pc" goes before "sam".
            words.Sort((a, b) => (b ?? string.Empty).Length.CompareTo((a ?? string.Empty).Length));
            foreach (string known in words)
            {
                string word = (known ?? string.Empty).Trim();
                if (word.Length > 1 && Array.IndexOf(NoNames, word.ToLowerInvariant()) < 0)
                {
                    // A name of two letters only in the same capitals: it is part of too many texts.
                    text = Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(word) + @"(?![\p{L}\p{N}])", "...", word.Length == 2 ? RegexOptions.CultureInvariant : Options);
                }
            }
            return text;
        }

        // Some platforms refuse to answer.
        private static string Ask(Func<string> question)
        {
            try
            {
                return question();
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        // The place after the first mark, or -1.
        private static long Find(Stream file, long from, byte[] mark)
        {
            if (from > file.Length)
            {
                return -1;
            }
            byte[] bytes = new byte[Limit];
            int kept = 0;
            file.Seek(from, SeekOrigin.Begin);
            while (true)
            {
                int count = Fill(file, bytes, kept);
                for (int at = 0; at + mark.Length <= count; at++)
                {
                    int same = 0;
                    while (same < mark.Length && bytes[at + same] == mark[same])
                    {
                        same++;
                    }
                    if (same == mark.Length)
                    {
                        return file.Position - count + at + mark.Length;
                    }
                }
                if (count < bytes.Length)
                {
                    return -1;
                }
                kept = mark.Length - 1;
                Array.Copy(bytes, count - kept, bytes, 0, kept);
            }
        }

        private static int Fill(Stream file, byte[] bytes, int count)
        {
            int read;
            while (count < bytes.Length && (read = file.Read(bytes, count, bytes.Length - count)) > 0)
            {
                count += read;
            }
            return count;
        }
    }
}
