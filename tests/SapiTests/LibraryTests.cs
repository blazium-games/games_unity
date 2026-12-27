using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    // The library that this package ships, called through the package. It runs in a process of its own, because
    // the library reads the address of the service when it loads. That address is a server in this test.
    internal static class LibraryTests
    {
        private const string Game = "6ba7b810-9dad-11d1-80b4-00c04fd430c8";
        private const string Yes = "{\"usage\":true,\"errors\":true}";

        private static string LibraryFile()
        {
            string name = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "blazium_api64.dll" : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? "libblazium_api.so" : string.Empty;
            if (name.Length == 0 || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                return string.Empty;
            }
            for (DirectoryInfo at = new DirectoryInfo(AppContext.BaseDirectory); at != null; at = at.Parent)
            {
                string file = Path.Combine(at.FullName, "Plugins", "x86_64", name);
                if (File.Exists(file))
                {
                    return file;
                }
            }
            return string.Empty;
        }

        internal static void Run()
        {
            if (LibraryFile().Length == 0)
            {
                Console.WriteLine("library tests skipped: no library for this system");
                return;
            }
            string folder = Path.Combine(Path.GetTempPath(), "blazium-library-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "game.blaze"), "{\"game_uid\":\"" + Game + "\",\"mode\":\"standalone\",\"build_id\":\"build-1\",\"require_consent\":true}");
            List<string> events = new List<string>();
            List<string> bugs = new List<string>();
            HttpListener server = new HttpListener();
            string address = string.Empty;
            for (int port = 39417; address.Length == 0; port++)
            {
                server = new HttpListener();
                server.Prefixes.Add("http://127.0.0.1:" + port + "/");
                try
                {
                    server.Start();
                    address = "http://127.0.0.1:" + port;
                }
                catch (HttpListenerException)
                {
                    if (port > 39450)
                    {
                        throw;
                    }
                }
            }
            Thread thread = new Thread(delegate() { Serve(server, events, bugs); });
            thread.IsBackground = true;
            thread.Start();
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName);
                if (Path.GetFileNameWithoutExtension(info.FileName) == "dotnet")
                {
                    info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
                }
                info.ArgumentList.Add("--library");
                info.WorkingDirectory = folder;
                info.RedirectStandardOutput = true;
                info.Environment["BLAZIUM_API_URL"] = address + "/api/v1";
                info.Environment["BLAZIUM_LOGIN_URL"] = address;
                foreach (string home in new[] { "HOME", "XDG_DATA_HOME", "APPDATA", "LOCALAPPDATA" })
                {
                    info.Environment[home] = folder;
                }
                using (Process child = Process.Start(info))
                {
                    string output = child.StandardOutput.ReadToEnd();
                    child.WaitForExit();
                    Program.Check(child.ExitCode == 0, "library: the calls answer: " + output);
                }
            }
            finally
            {
                server.Stop();
                thread.Join(2000);
                Directory.Delete(folder, true);
            }
            string agreed = events.Find(delegate(string body) { return body.Contains("level_2"); }) ?? string.Empty;
            string plain = events.Find(delegate(string body) { return body.Contains("level_1"); }) ?? string.Empty;
            Program.Check(plain.Length > 0 && !plain.Contains("sessions_agreed"), "library: a plain yes sends no play session: " + plain);
            Program.Check(agreed.Contains("\"sessions_agreed\":true") && !agreed.Contains("level_1"), "library: a yes to the text does, in a request of its own: " + agreed);
            Program.Check(bugs.Count == 2 && bugs[0].Contains("name=\"session_agreed\"\r\n\r\ntrue") && bugs[0].Contains("name=\"session_id\""), "library: a bug report names the play session: " + string.Join("\n", bugs.ToArray()));
            Program.Check(bugs.Count == 2 && !bugs[1].Contains("name=\"session_id\""), "library: not after a no");
        }

        private static void Serve(HttpListener server, List<string> events, List<string> bugs)
        {
            try
            {
                while (true)
                {
                    HttpListenerContext call = server.GetContext();
                    string body = new StreamReader(call.Request.InputStream, Encoding.UTF8).ReadToEnd();
                    bool bug = call.Request.Url.AbsolutePath.EndsWith("/bugs", StringComparison.Ordinal);
                    if (bug)
                    {
                        bugs.Add(body);
                    }
                    else if (call.Request.Url.AbsolutePath.EndsWith("/public/events", StringComparison.Ordinal))
                    {
                        events.Add(body);
                    }
                    byte[] answer = Encoding.UTF8.GetBytes(bug ? "{\"data\":{\"bug_uid\":\"bug-1\"}}" : "{\"ok\":true,\"count\":1,\"rejected\":[]}");
                    call.Response.StatusCode = bug ? 201 : 202;
                    call.Response.ContentType = "application/json";
                    call.Response.OutputStream.Write(answer, 0, answer.Length);
                    call.Response.Close();
                }
            }
            catch (Exception)
            {
                // The test is over.
            }
        }

        private static bool failed;

        private static void Step(string what, bool ok, string answer)
        {
            failed |= !ok;
            Console.WriteLine((ok ? "ok " : "FAIL ") + what + " " + answer);
        }

        // The other process.
        internal static int Child()
        {
            string file = LibraryFile();
            NativeLibrary.SetDllImportResolver(typeof(BlaziumApi).Assembly, delegate(string name, Assembly assembly, DllImportSearchPath? path)
            {
                return name.StartsWith("blazium_api", StringComparison.Ordinal) ? NativeLibrary.Load(file) : IntPtr.Zero;
            });
            string api = Environment.GetEnvironmentVariable("BLAZIUM_API_URL") ?? string.Empty;
            if (!api.StartsWith("http://127.0.0.1:", StringComparison.Ordinal))
            {
                return 2; // never the live service
            }
            string error;
            BlaziumInitResult init = BlaziumApi.Init(out error);
            Step("init", init == BlaziumInitResult.OK, init + " " + error);
            if (init != BlaziumInitResult.OK)
            {
                return 1;
            }
            string answer = BlaziumNative.SetUserDir(Path.GetTempPath());
            Step("folder", BlaziumWebHost.Ok(answer), answer);
            BlaziumAnalytics.SetScene("Harbor");
            BlaziumAnalytics.Tick();
            answer = BlaziumNative.SetScene("Harbor");
            Step("scene", BlaziumWebHost.Ok(answer), answer);
            BlaziumAnalytics.StartSession();
            BlaziumAnalytics.SetConsent(Yes);
            string first = BlaziumAnalytics.AgreedSession;
            Step("session after a plain yes", first.Length == 32, first);
            BlaziumAnalytics.TrackEvent("level_1");
            answer = BlaziumAnalytics.SetConsentForText(Yes, BlaziumAnalytics.PlaySessionText);
            Step("consent for the text", BlaziumWebHost.Ok(answer), answer);
            string second = BlaziumAnalytics.AgreedSession;
            Step("a new session", second.Length == 32 && second != first, second);
            answer = BlaziumAnalytics.TrackEvent("level_2");
            Step("the package knows the session of the library", answer.Contains(second), answer);
            BlaziumAnalytics.FlushEvents();
            answer = BlaziumUser.ReportBug("first", "1.0", "windows", "x86_64", "", "build-1");
            Step("bug report", BlaziumWebHost.Ok(answer), answer);
            Thread.Sleep(2000);
            BlaziumAnalytics.FlushEvents();
            Thread.Sleep(1000);
            BlaziumAnalytics.SetConsent("false");
            Step("no session after a no", BlaziumAnalytics.AgreedSession.Length == 0, BlaziumAnalytics.AgreedSession);
            answer = BlaziumUser.ReportBug("second", "1.0", "windows", "x86_64", "", "build-1");
            Step("bug report after a no", BlaziumWebHost.Ok(answer), answer);
            BlaziumApi.Shutdown();
            return failed ? 1 : 0;
        }
    }
}
