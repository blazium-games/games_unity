using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Blazium.Games.Tests
{
    internal static class CrashReportTests
    {
        private const string Game = "11111111-2222-4333-8444-555555555555";
        private const string Build = "aaaaaaaa-2222-4333-8444-555555555555";
        private const string Yes = "{\"crashes\":true}";
        private const string No = "{\"crashes\":false}";
        private const string Ok = "{\"ok\":true}";
        private const string Prefix = "https://uploader.blazium.online/api/v1/public/crash/";
        private static int count;

        private static void Check(bool good, string label)
        {
            count++;
            Program.Check(good, "Windows crash review / " + label);
        }

        // Synthetic x64 fixture with identifying strings in streams that must be dropped.
        private static byte[] Input()
        {
            var a = new byte[4096];
            using (var m = new MemoryStream(a))
            using (var w = new BinaryWriter(m))
            {
                w.Write(0x504d444d); w.Write(0xa793); w.Write(4); w.Write(32);
                m.Position=32;
                w.Write(7); w.Write(56); w.Write(92);
                w.Write(3); w.Write(52); w.Write(148);
                w.Write(6); w.Write(168); w.Write(200);
                w.Write(4); w.Write(112); w.Write(368);
                m.Position=92; w.Write(9);
                m.Position=148; w.Write(1); w.Write(1234);
                m.Position=176; w.Write(0x40000UL); w.Write(96); w.Write(1712);
                m.Position=200; w.Write(1234);
                m.Position=208; w.Write(0x80000003);
                m.Position=360; w.Write(1232); w.Write(480);
                m.Position=368; w.Write(1); w.Write(0x60000000UL); w.Write(0x20000);
                m.Position=392; w.Write(2000);
                m.Position=448; w.Write(96); w.Write(2200);
                m.Position=528; w.Write(0x100003);
                m.Position=632; w.Write(0x40000UL);
                m.Position=728; w.Write(0x60001400UL);
                m.Position=1712; w.Write(0x60001300UL); w.Write(0x40018UL);
                w.Write(Encoding.ASCII.GetBytes("ExampleUser ExampleDevice --trial1392"));
                m.Position=2000;
                byte[] name = Encoding.Unicode.GetBytes(@"Q:\ExampleUser\UnityPlayer.dll");
                w.Write(name.Length); w.Write(name);
                m.Position=2200;
                w.Write(0x53445352); w.Write(Guid.NewGuid().ToByteArray()); w.Write(1);
                w.Write(Encoding.ASCII.GetBytes(@"Q:\ExampleDevice\original.pdb"));
            }
            return a;
        }

        private sealed class Receiver : IBlaziumSapiTransport
        {
            internal readonly List<BlaziumSapiRequest> Requests = new List<BlaziumSapiRequest>();
            internal string Url = Prefix + new string('a',48);
            internal string Bound = Build, Limit = "67108864";
            internal int Status = 201, CancelAt;
            internal bool Aborted;
            internal Action Cancel;
            internal byte[] Bytes;
            public IEnumerator Send(BlaziumSapiRequest request, BlaziumSapiResult response)
            {
                Requests.Add(request);
                Check(request.NoRedirect, "no redirects");
                if (request.Data != null) Bytes = (byte[])request.Data.Clone();
                request.OnAbortReady(() => Aborted = true);
                if (Requests.Count == CancelAt) Cancel();
                yield return null;
                response.Status=Status;
                response.Body="{\"ok\":true,\"build_id\":\""+Bound+"\",\"uploads\":{\"dump\":{\"kind\":\"dump\","+
                    "\"method\":\"PUT\",\"url\":\""+Url+"\",\"max_bytes\":"+Limit+"}}}";
            }
            public IEnumerator Wait(float seconds) { yield break; }
        }

        private sealed class World : IDisposable
        {
            internal readonly string Folder;
            internal readonly string Root;
            internal Receiver Http = new Receiver();
            internal DateTime Now = DateTime.UtcNow.AddMinutes(-5);
            internal bool Allowed = true;
            internal int Scans;
            internal WindowsCrashReview State;
            internal World()
            {
                Folder = Path.Combine(Path.GetTempPath(), "crash-review-" + Guid.NewGuid().ToString("N"));
                Root = Directory.CreateDirectory(Path.Combine(Folder,"Crashes")).FullName;
                Start();
            }
            internal void Start(string build = Build)
            {
                State = new WindowsCrashReview(Game,build,"1.0.2","6000.7.1f1",Folder,
                    () => { Scans++; return Root; }, () => Allowed, () => Now, Http, false);
                BlaziumCrashes.Use(State);
            }
            internal string Add(string name, byte[] content = null)
            {
                string dir = Directory.CreateDirectory(Path.Combine(Root,name)).FullName;
                if (content!=null) File.WriteAllBytes(Path.Combine(dir,"crash.dmp"),content);
                File.WriteAllText(Path.Combine(dir,"player.log"),"DO_NOT_SEND");
                return dir;
            }
            internal BlaziumCrashQuestion Restart(string answer)
            {
                Now=DateTime.UtcNow.AddMinutes(2);
                Start();
                State.Answer(answer,Ok);
                return State.Review();
            }
            internal BlaziumCrashQuestion Pending(string answer = No, byte[] contents = null)
            {
                State.Answer(answer,Ok);
                Add("first",contents ?? Input());
                return Restart(answer);
            }
            public void Dispose()
            {
                BlaziumCrashes.Disable();
                Directory.Delete(Folder,true);
            }
        }

        private static void Checks()
        {
            Check(BlaziumCrashes.Review()==null,"disabled by default");
            Transitions();
            using (var w=new World())
            {
                w.Add("before");
                Check(w.State.Review()==null && w.Scans==0 && Directory.GetFiles(w.Folder).Length==0,"before first choice");
                w.Now=DateTime.UtcNow.AddMinutes(1);
                w.Start();
                w.State.Answer(Yes,Ok);
                Check(w.Restart(Yes)==null,"pre-consent folder ignored");
            }
            foreach(string bad in new[]{"true","{}", "{\"crashes\":\"true\"}","{\"crashes\":true,\"crashes\":false}","{\"nested\":{\"crashes\":true}}"})
            using(var w=new World())
            {
                w.State.Answer(bad,Ok);
                Check(w.State.Review()==null && w.Scans==0 && Directory.GetFiles(w.Folder).Length==0,"invalid or missing answer");
            }
            using(var w=new World())
            {
                w.State.Answer(Yes,"{\"ok\":false}");
                Check(w.Scans==0 && Directory.GetFiles(w.Folder).Length==0,"rejected consent ignored");
            }
            using(var w=new World())
            {
                w.Allowed=false;
                w.State.Answer(No,Ok);
                Check(w.State.Review()==null && w.Scans==0,"class or child excluded");
            }
            using(var w=new World())
            {
                var q=w.Pending();
                Check(q!=null && q.Reminder && !q.IncludeDump && !q.DoNotAskAgain,"both boxes clear after no");
                Check(w.Scans==1 && w.Http.Requests.Count==0,"no dump access or network before Send");
                Check(w.Restart(No)==null,"marked before display, including interrupted question");
                Program.Run(q.Send());
                Check(w.Http.Requests.Count==0,"old question invalidated by restart");
            }
            using(var w=new World())
            {
                w.State.Answer(No,Ok);
                string old=w.Add("old");
                System.Threading.Thread.Sleep(40);
                string latest=w.Add("latest");
                var q=w.Restart(No);
                Check(q!=null && (q.Folder==latest || Directory.GetCreationTimeUtc(old)==Directory.GetCreationTimeUtc(latest)),"newest only");
                q.Decline();
                Check(w.State.Review()==null && w.Http.Requests.Count==0,"decline sends nothing");
                w.Now=w.Now.AddDays(6);
                w.Start(); w.State.Answer(No,Ok);
                int before=w.Scans;
                Check(w.State.Review()==null && w.Scans==before,"seven day pause");
                w.Now=w.Now.AddDays(2);
                w.Start(); w.State.Answer(No,Ok); w.State.Review();
                Check(w.Scans==before+1,"pause expires");
            }
            using(var w=new World())
            {
                var q=w.Pending();
                q.DoNotAskAgain=true; q.Decline();
                w.Now=w.Now.AddDays(20); w.Start(); w.State.Answer(No,Ok);
                int before=w.Scans;
                Check(w.State.Review()==null && w.Scans==before,"mute persists");
                w.State.Answer(Yes,Ok);
                w.Now=w.Now.AddDays(1); w.Start(); w.State.Answer(Yes,Ok); w.State.Review();
                Check(w.Scans==before+1,"new setting clears mute");
            }
            using(var w=new World())
            {
                var q=w.Pending(Yes);
                Check(!q.Reminder,"normal review after yes");
                w.Allowed=false; Program.Run(q.Send());
                Check(w.Http.Requests.Count==0,"eligibility checked again");
                w.Allowed=true; Program.Run(q.Send());
                Check(w.Http.Requests.Count==0,"failed eligibility consumes question");
            }
            using(var w=new World())
            {
                var q=w.Pending();
                bool answer=false;
                Program.Run(q.Send((ok,dump)=>answer=ok&&!dump));
                Program.Run(q.Send());
                Check(answer && w.Http.Requests.Count==1 && w.Scans==1,"one report without opening dump");
                var req=w.Http.Requests[0];
                Check(req.Headers.Count==3 && req.Headers["X-App-Id"]==Game && req.Headers["X-Build-Id"]==Build &&
                    req.Body.Contains("\"has_dump\":false") && req.Body.Contains("\"has_log\":false") &&
                    !req.Body.Contains("install_id") && !req.Body.Contains("DO_NOT_SEND"),"only chosen metadata");
                Check(File.ReadAllText(Directory.GetFiles(w.Folder)[0]).EndsWith("|0"),"general answer remains no");
            }
            using(var w=new World())
            {
                var q=w.Pending(No,new byte[]{0,1,2}); q.IncludeDump=true;
                Program.Run(q.Send());
                Check(w.Http.Requests.Count==1 && w.Http.Requests[0].Body.Contains("\"has_dump\":false"),"malformed dump omitted");
            }
            using(var w=new World())
            {
                var q=w.Pending(); q.IncludeDump=true;
                bool done=false;
                Program.Run(q.Send((ok,put)=>done=ok&&put));
                Check(done && w.Http.Requests.Count==2 && w.Http.Requests[1].Method=="PUT","separate consent sends minimized bytes");
                Check(w.Http.Requests[1].Headers.Count==1 && w.Http.Bytes.Length<4096,"no account headers, reduced size");
                Check(Array.TrueForAll(w.Http.Requests[1].Data,b=>b==0),"staged attachment cleared");
                Check(File.Exists(Path.Combine(q.Folder,"crash.dmp")),"Unity original remains");
            }
            foreach(var invalid in new[]{"origin","size","build","declined","query"})
            using(var w=new World())
            {
                var q=w.Pending(); q.IncludeDump=true;
                if(invalid=="origin") w.Http.Url="https://example.invalid/";
                if(invalid=="size") w.Http.Limit="1";
                if(invalid=="build") w.Http.Bound=Game;
                if(invalid=="declined") w.Http.Status=403;
                if(invalid=="query") w.Http.Url+="?unexpected";
                Program.Run(q.Send());
                Check(w.Http.Requests.Count==1,"no upload on "+invalid);
            }
            foreach(int phase in new[]{1,2})
            using(var w=new World())
            {
                var q=w.Pending(); q.IncludeDump=true;
                w.Http.CancelAt=phase; w.Http.Cancel=()=>BlaziumCrashes.Consent("false",Ok);
                Program.Run(q.Send());
                Check(w.Http.Aborted && w.Http.Requests.Count==phase,"withdrawal aborts phase "+phase);
                if(phase==2) Check(Array.TrueForAll(w.Http.Requests[1].Data,b=>b==0),"withdrawal clears bytes");
                Check(File.Exists(Path.Combine(q.Folder,"crash.dmp")),"withdrawal preserves Unity file");
            }
            using(var w=new World())
            {
                var q=w.Pending();
                BlaziumCrashes.Disable();
                Program.Run(q.Send());
                Check(w.Http.Requests.Count==0,"shutdown cancels review");
            }
        }

        private static void Transitions()
        {
            const string next = "bbbbbbbb-2222-4333-8444-555555555555";
            foreach (bool signOut in new[] { true, false })
            using (var w = new World())
            {
                w.State.Answer(No, Ok);
                w.Now = w.Now.AddMinutes(1);
                w.Start(next);
                if (signOut) BlaziumCrashes.ChangePlayer();
                else { w.Allowed = false; w.State.Answer(No, Ok); }
                w.Add("intervening-player");
                w.Allowed = true;
                Check(w.Restart(No) == null && w.Scans == 0 && w.Http.Requests.Count == 0,
                    "prior build excluded after pre-answer logout or ineligible session");
            }
            using (var w = new World())
            {
                var q = w.Pending();
                q.DoNotAskAgain = true; q.Decline();
                w.Now = w.Now.AddDays(1);
                w.Start(next); BlaziumCrashes.ChangePlayer();
                w.Now = w.Now.AddDays(8); w.Start(); w.State.Answer(No, Ok);
                w.Now = w.Now.AddDays(1); w.Start(); w.State.Answer(No, Ok);
                Check(w.State.Review() == null && w.Scans == 1, "pre-answer logout preserves reminder silence");
            }
            using (var w = new World())
            {
                w.State.Answer(No, Ok);
                string file = Directory.GetFiles(w.Folder)[0];
                File.WriteAllText(file, "incomplete");
                Check(w.Restart(No) == null && w.Scans == 0 && File.ReadAllText(file) == "incomplete",
                    "damaged local preference cannot re-enable review");
            }
            using (var w = new World())
            {
                var q = w.Pending();
                q.IncludeDump = true;
                Directory.Move(w.Root, w.Root + "-moved");
                Program.Run(q.Send());
                Check(w.Http.Requests.Count == 1 && w.Http.Requests[0].Body.Contains("\"has_dump\":false"),
                    "missing crash file falls back to agreed details");
            }
            using (var w = new World())
            {
                var q = w.Pending();
                q.DoNotAskAgain = true;
                Program.Run(q.Send());
                w.Now = w.Now.AddDays(14);
                w.Start(); w.State.Answer(No, Ok);
                Check(w.State.Review() == null && w.Scans == 1 && w.Http.Requests.Count == 1,
                    "one-time report also respects reminder mute");
            }
            using (var w = new World())
            {
                w.State.Answer(No, Ok);
                w.Now = w.Now.AddMinutes(1);
                w.Start(next);
                w.State.Answer(No, Ok);
                w.Add("from-b");
                Check(w.Restart(No) == null && w.Scans == 0, "A to B to A drops B's crash");
                Check(Directory.GetFiles(w.Folder).Length == 1, "single game record");
            }
            foreach (bool mute in new[] { false, true })
            using (var w = new World())
            {
                var q = w.Pending();
                q.DoNotAskAgain = mute;
                q.Decline();
                int before = w.Scans;
                w.Now = w.Now.AddDays(1);
                w.Start(next); w.State.Answer(No, Ok);
                w.Now = w.Now.AddDays(1);
                w.Start(next); w.State.Answer(No, Ok); w.State.Review();
                Check(w.Scans == before, "new build respects cooldown and mute");
                w.Now = w.Now.AddDays(8);
                w.Start(next); w.State.Answer(No, Ok); w.State.Review();
                Check(w.Scans == before + (mute ? 0 : 1), "mute lasts longer than cooldown across builds");
            }
            using (var w = new World())
            {
                w.State.Answer(Yes, Ok);
                BlaziumCrashes.ChangePlayer();
                w.Add("other-user");
                Check(w.Restart(Yes) == null && w.Scans == 0, "changed player needs a fresh baseline");
            }
            using (var w = new World())
            {
                w.State.Answer(Yes, "{\"ok\":\"true\"}");
                Check(Directory.GetFiles(w.Folder).Length == 0, "string ok cannot record consent");
            }
            foreach (int phase in new[] { 1, 2 })
            using (var w = new World())
            try
            {
                var info = new Dictionary<string,string> { {"os","windows"}, {"arch","x86_64"} };
                BlaziumAnalytics.Use(new BlaziumEventSender(Game, Build, w.Folder, true, false,
                    "https://api.test", new FakeTransport(), info, delegate { }));
                BlaziumAnalytics.SetConsent(true, false, false, false);
                w.Add("first", Input());
                w.Now = DateTime.UtcNow.AddMinutes(2);
                w.Start();
                BlaziumAnalytics.SetConsent(true, false, false, false);
                var q = BlaziumCrashes.Review();
                Check(q != null && !q.Reminder, "SetConsent reaches review");
                q.IncludeDump = true;
                w.Http.CancelAt = phase;
                w.Http.Cancel = () => BlaziumAnalytics.SetConsent(false, false, false, false);
                Program.Run(q.Send());
                Check(w.Http.Aborted && w.Http.Requests.Count == phase, "public withdrawal during phase " + phase);
            }
            finally { BlaziumAnalytics.Use(null); }
        }

        internal static void Run()
        {
            var raw=Input();
            var reduced=BlaziumCrashDump.Minimize(raw,"ExampleUser","ExampleDevice");
            Check(reduced!=null && reduced.Length<raw.Length,"valid minidump");
            string text=Encoding.ASCII.GetString(reduced)+Encoding.Unicode.GetString(reduced);
            Check(!text.Contains("ExampleUser") && !text.Contains("original.pdb") && !text.Contains("ExampleDevice") &&
                !text.Contains("trial1392") && !text.Contains(@"Q:\"),"path, memory and arguments omitted");
            Check(BlaziumCrashDump.Minimize(raw,"unityPLAYER","device")==null,"user marker blocks attachment");
            Check(BlaziumCrashDump.Minimize(raw,"playername","UNITYPLAYER")==null,"machine marker blocks attachment");
            Check(BlaziumCrashDump.Minimize(raw,null,"device")==null,"unavailable marker blocks attachment");
            foreach (var path in new[] { @"\Users\", @"\home\", @"Z:\", @"\\share" })
            foreach (char separator in new[] { '\\', '/' })
            {
                var marked = (byte[])raw.Clone();
                Encoding.ASCII.GetBytes(path.Replace('\\', separator)).CopyTo(marked, 2204);
                Check(BlaziumCrashDump.Minimize(marked, "example", "device") == null, "path marker in debug ID");
            }
            foreach(int n in new[]{0,1,32,456,1700,2050}){
                byte[] truncated=new byte[n]; Array.Copy(raw,truncated,n);
                Check(BlaziumCrashDump.Minimize(truncated,"example","device")==null,"truncated input "+n);
            }
            foreach(int at in new[]{0,8,12,92,148,200,208,360,368,392,452,528,728,2200})
            {
                var bad=(byte[])raw.Clone();
                for(int j=0;j<4;j++) bad[at+j]=255;
                Check(BlaziumCrashDump.Minimize(bad,"example","device")==null,"invalid structure "+at);
            }
            Checks();
            Console.WriteLine("Windows crash checks executed: "+count);
        }
    }
}
