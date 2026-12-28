using System;
using System.IO;
using System.Text;

namespace Blazium.Games.Tests
{
    // All names and values here are invented.
    internal static class LogTextTests
    {
        private const string Boot =
            "Mono path[0] = 'C:/Homes/ann.lee/Game/Game_Data/Managed'\n" +
            "Mono config path = 'C:/Homes/ann.lee/Game/MonoBleedingEdge/etc'\n" +
            "COMMAND LINE ARGUMENTS:\n  C:\\Homes\\ann.lee\\Game.exe\n  -password\n  opensesame\n" +
            "GfxDevice: creating device client; kGfxThreadingModeClientWorkerJobs\n" +
            "Direct3D:\n    Version:  Direct3D 11.0 [level 11.1]\n    Renderer: Invented Card 5 (ID=0x1f06)\n    Vendor:   Invented\n    VRAM:     8010 MB\n    Driver:   32.0.15.6094\n" +
            "Processor: Invented Chip 9\n" +
            "Vulkan: Selected physical device 0x55d0 [0] : Invented Card 5\n" +
            "Computer name: ANNS-DESK\n" +
            "Device ID: a1b2c3d4e5f60718293a4b5c6d7e8f90\n";
        private const string Mark = BlaziumLogText.GameStart + "\n";
        private const string Game =
            "opened the chest\n" +
            "NullReferenceException: Object reference not set to an instance of an object\n" +
            "  at Door.Open () [0x00012] in <3f2a>:0 \n" +
            "door 3 at (12.5, -3.25, 100.0), code 126, 2026-12-27 03:21:12\n" +
            "Loaded Assets/Maps/Level_03.unity in 0.047 s";
        private const string Later =
            "\nsaved C:\\Homes\\ann.lee\\save.dat for Ann Lee on anns-desk\n" +
            "copied E:\\Users\\ann.lee\\a.dat to /home/annlee/a.dat and /users/ann lee/b.dat\n" +
            "GET https://example.test/v1/me?access_token=opensesame&x=1\n" +
            "Authorization: Bearer opensesame1234\n" +
            "session eyJhbGciOiJub25lIn0.eyJzdWIiOiJhbm4ifQ.opensesame\n" +
            "api_key = 'opensesame', password: open sesame\n" +
            "userId: ann\n" +
            "joined 203.0.113.7, mail ann.lee@example.test, steam 76561190000000001, fe80::1ff:fe23:4567:890a, 0a-1b-2c-3d-4e-5f\n" +
            "device a1b2c3d4e5f60718293a4b5c6d7e8f90 on Invented Card 5\n" +
            "opaque Zq8Xw2Lm5Np7Rt1Vb4Kc9Hd3Gf6Js0Ya end";
        private static readonly string[] Private =
        {
            "ann", "opensesame", "open sesame", "a1b2c3d4e5", "Invented", "203.0.113", "eyJ", "76561190", "fe23", "0a-1b", "Zq8X", "8010",
        };
        private static readonly string path = Path.Combine(Path.GetTempPath(), "blazium-log-" + Guid.NewGuid().ToString("N") + ".log");

        internal static void Run()
        {
            try
            {
                Save(Boot + Mark + Game);
                Program.Check(End(0) == Game, "a short log: only the lines of the game, unchanged");
                Program.Check(End(-1).Length == 0, "nobody knows where the game starts");
                Program.Check(End(Boot.Length + 1).Length == 0 && End(1000000).Length == 0, "the mark is not there");
                Save(Boot + Game);
                Program.Check(End(0).Length == 0, "a log without the mark");

                Save(Boot + Mark + Game + Later);
                string text = End(Boot.Length);
                Safe("a short log", text);
                Program.Check(text.StartsWith(Game, StringComparison.Ordinal) && text.Contains("saved ~\\save.dat for ... on ...") && text.EndsWith("opaque ... end", StringComparison.Ordinal), "the rest stays");

                // The mark lies across two reads, and the game wrote a lot.
                StringBuilder start = new StringBuilder(Boot);
                while (start.Length < BlaziumLogText.Limit - 20)
                {
                    start.Append('x');
                }
                Save(start + Mark + Game);
                Program.Check(End(0) == Game, "a mark across two reads");
                StringBuilder lines = new StringBuilder(Boot + Mark);
                while (lines.Length < BlaziumLogText.Limit * 3)
                {
                    lines.Append("another line\n");
                }
                Save(lines + Game + Later);
                text = End(Boot.Length);
                Safe("a long log", text);
                Program.Check(text.Length > BlaziumLogText.Limit / 2 && text.Length <= BlaziumLogText.Limit && text.StartsWith("another line\n", StringComparison.Ordinal) && text.Contains(Game), "the last lines, from the start of a line");

                text = Clean(Boot + Game);
                Safe("the start block", text);
                Program.Check(text.EndsWith(Game, StringComparison.Ordinal), "the lines of the game stay");
                Program.Check(Clean(new string('x', 5000)).Length <= 2000, "a very long line is cut");

                // Start options, as in the test of Blazium Engine. A name of two letters goes too.
                string[,] options =
                {
                    { "game --password hunter2 --level 3", "game --password ... --level 3" },
                    { "game --token abc -secret def", "game --token ... -secret ..." },
                    { "--api-key 'a b' --auth_token \"c d\"", "--api-key ... --auth_token ..." },
                    { "[\"--token\", \"abc\", \"--fullscreen\"]", "[\"--token\", ..., \"--fullscreen\"]" },
                    { "--token --fullscreen", "--token --fullscreen" },
                    { "--keyboard fr --monkey 2", "--keyboard fr --monkey 2" },
                    { "Unexpected token - password reset failed", "Unexpected token - password reset failed" },
                    { "Al and pal", "... and pal" },
                };
                for (int at = 0; at < options.GetLength(0); at++)
                {
                    text = BlaziumLogText.Clean(options[at, 0], null, "al");
                    Program.Check(text == options[at, 1], "a start option: " + options[at, 0] + " became " + text);
                }

                // A log that the game itself hands over keeps its lines and ordinary words.
                string[,] own =
                {
                    { "Hello marigold, on Mari-Desktop.", "Hello ..., on ...." },
                    { "marigolds grow, Marigold_2 too", "marigolds grow, ..._2 too" },
                    { "/root/Main user://logs/game.log localhost", "/root/Main user://logs/game.log localhost" },
                    { "al sent x to Al, also AL and pal", "... sent x to Al, also AL and pal" },
                    { "open D:\\Profiles\\Mari Gold\\save.dat", "open ~\\save.dat" },
                    { "open d:/profiles/mari gold/save.dat", "open ~/save.dat" },
                    { "{\"p\":\"D:\\\\Profiles\\\\Mari Gold\\\\x\"}", "{\"p\":\"~\\\\x\"}" },
                    { "D:/Profiles/Marigolden/x", "D:/Profiles/Marigolden/x" },
                    { "Mari Gold is here", "... is here" },
                    { "game --password hunter2 --level 3", "game --password ... --level 3" },
                    { "cpu: 9, userId: 5, door 3", "cpu: 9, userId: 5, door 3" },
                };
                for (int at = 0; at < own.GetLength(0); at++)
                {
                    text = BlaziumLogText.CleanNames(own[at, 0], "D:\\Profiles\\Mari Gold", "Marigold", "al", "x", "MARI-DESKTOP", "root", "user", "localhost", null);
                    Program.Check(text == own[at, 1], "a log of the game: " + own[at, 0] + " became " + text);
                }
                Program.Check(BlaziumLogText.CleanNames(null).Length == 0 && BlaziumLogText.CleanNames("no file /root/a", "/root") == "no file /root/a", "a log of the game: nothing, and a home folder below the root");
            }
            finally
            {
                File.Delete(path);
            }
            Program.Check(End(0).Length == 0, "no file");
        }

        private static readonly string[] names = { "ANNS-DESK", "Ann Lee", null, "", "Invented Card 5", "Invented Chip 9" };

        private static string End(long from)
        {
            return BlaziumLogText.End(path, from, "C:\\Homes\\ann.lee", names);
        }

        private static string Clean(string text)
        {
            return BlaziumLogText.Clean(text, "C:\\Homes\\ann.lee", names);
        }

        private static void Save(string text)
        {
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        private static void Safe(string what, string text)
        {
            foreach (string value in Private)
            {
                Program.Check(text.IndexOf(value, StringComparison.OrdinalIgnoreCase) < 0, what + " holds " + value);
            }
        }
    }
}
