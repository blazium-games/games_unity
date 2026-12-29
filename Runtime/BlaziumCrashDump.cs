using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Blazium.Games
{
    // Build a fresh AMD64 minidump. Never copy a stream, context, text field or
    // stack buffer from the input. Only recognized module-relative PCs survive.
    internal static class BlaziumCrashDump
    {
        internal const int Limit = 64 * 1024 * 1024;
        private const int ContextSize = 1232;
        private const ulong StackBase = 0x100000;
        // A zero in a return slot terminates an unwind. Indicate a removed nonzero
        // value with one constant outside every image and the replacement stack.
        private const ulong Unmapped = 0x200000;
        private const uint Signature = 0x504d444d;
        private static readonly string[] Known =
        {
            "UnityPlayer.dll", "GameAssembly.dll", "baselib.dll", "mono-2.0-bdwgc.dll"
        };

        private sealed class Image
        {
            internal string Name;
            internal ulong Original, Mapped;
            internal uint Size;
            internal byte[] DebugId;
        }

        private sealed class Reader
        {
            private readonly byte[] data;
            private readonly Dictionary<uint, int> offset = new Dictionary<uint, int>();
            private readonly Dictionary<uint, int> length = new Dictionary<uint, int>();

            internal Reader(byte[] bytes)
            {
                data = bytes;
                if (data.Length > Limit || U32(0) != Signature || (U32(4) & 65535) != 0xa793)
                    throw new InvalidDataException();
                int count = Count(8, 128), table = Range(U32(12), count * 12);
                for (int i = table; i < table + count * 12; i += 12)
                {
                    uint kind = U32(i);
                    if (kind < 3 || kind > 7 || kind == 5) continue;
                    int size = Count(i + 4, Limit);
                    offset.Add(kind, Range(U32(i + 8), size));
                    length.Add(kind, size);
                }
            }

            internal int Stream(uint kind, int bytes)
            {
                int size;
                if (!length.TryGetValue(kind, out size) || size < bytes) throw new InvalidDataException();
                return offset[kind];
            }

            internal int Range(uint pos, int size)
            {
                if (size < 0 || size > data.Length || pos > data.Length - size) throw new InvalidDataException();
                return (int)pos;
            }

            internal uint U32(int pos) { return BitConverter.ToUInt32(data, Range((uint)pos, 4)); }
            internal ulong U64(int pos) { return BitConverter.ToUInt64(data, Range((uint)pos, 8)); }

            internal int Count(int at, int maximum)
            {
                uint n = U32(at);
                if (n > maximum) throw new InvalidDataException();
                return (int)n;
            }

            internal List<Image> Images()
            {
                var images = new List<Image>();
                int n = Count(Stream(4, 4), 2048), start = Stream(4, 4 + n * 108) + 4;
                for (int i = start; i < start + n * 108; i += 108)
                {
                    int p = Range(U32(i + 20), 4);
                    int size = Count(p, 32768);
                    if (size % 2 != 0) throw new InvalidDataException();
                    string source = Encoding.Unicode.GetString(data, Range((uint)p + 4, size), size);
                    string leaf = source.Substring(1 + Math.Max(source.LastIndexOf('/'), source.LastIndexOf('\\')));
                    int slot = Array.FindIndex(Known, k => string.Equals(k, leaf, StringComparison.OrdinalIgnoreCase));
                    if (slot < 0) continue;
                    int cvSize = Count(i + 76, 32768);
                    if (cvSize < 24) continue;
                    int cv = Range(U32(i + 80), cvSize);
                    if (U32(cv) != 0x53445352) continue; // RSDS
                    var image = new Image {
                        Name = Known[slot], Original = U64(i), Mapped = ((ulong)slot + 1) << 32,
                        Size = U32(i + 8), DebugId = new byte[20]
                    };
                    if (image.Size == 0 || image.Size > 1024 * 1024 * 1024 || image.Original == 0 ||
                        image.Original > ulong.MaxValue - image.Size) throw new InvalidDataException();
                    foreach (var prior in images)
                        if (prior.Mapped == image.Mapped || (prior.Original < image.Original + image.Size &&
                            image.Original < prior.Original + prior.Size)) throw new InvalidDataException();
                    // Only the PDB GUID and age. Never the embedded path or PE version strings.
                    Buffer.BlockCopy(data, cv + 4, image.DebugId, 0, 20);
                    images.Add(image);
                }
                images.Sort((a,b) => a.Mapped.CompareTo(b.Mapped));
                return images;
            }
        }

        private static ulong Map(List<Image> images, ulong pointer)
        {
            foreach (var image in images)
                if (pointer >= image.Original && pointer - image.Original < image.Size)
                    return image.Mapped + (pointer - image.Original);
            return 0;
        }

        internal static byte[] Minimize(byte[] input, string user, string machine)
        {
            if (input == null || !BitConverter.IsLittleEndian || string.IsNullOrWhiteSpace(user) ||
                string.IsNullOrWhiteSpace(machine)) return null;
            try
            {
                var src = new Reader(input);
                if ((src.U32(src.Stream(7, 56)) & 65535) != 9) return null;
                int ex = src.Stream(6, 168);
                uint code = src.U32(ex + 8);
                switch (code)
                {
                    case 0x80000003: case 0xc0000005: case 0xc000001d: case 0xc0000094:
                    case 0xc00000fd: case 0xc0000409: case 0xe06d7363: case 0x40000015: break;
                    default: return null;
                }
                if (src.U32(ex + 160) != ContextSize) return null;
                int ctx = src.Range(src.U32(ex + 164), ContextSize);
                if ((src.U32(ctx + 48) & 0xffffff01) != 0x100001) return null;
                var images = src.Images();
                ulong pc = Map(images, src.U64(ctx + 248));
                if (pc == 0) return null;
                ulong sp = src.U64(ctx + 152);
                int count = src.Count(src.Stream(3, 4), 4096);
                int first = src.Stream(3, 4 + count * 48) + 4, thread = -1;
                for (int i = first; i < first + count * 48; i += 48)
                {
                    if (src.U32(i) != src.U32(ex)) continue;
                    if (thread != -1) return null;
                    thread = i;
                }
                if (thread < 0) return null;
                ulong start = src.U64(thread + 24);
                int length = src.Count(thread + 32, Limit);
                int stack = src.Range(src.U32(thread + 36), length);
                if (sp < start || sp - start >= (ulong)length || sp % 8 != 0) return null;
                int skip = (int)(sp - start);
                int window = Math.Min(length - skip, 32768) & ~7;
                var addresses = new List<ulong>();
                for (int j = skip; j <= length - 8 && j - skip < window; j += 8)
                {
                    ulong word = src.U64(stack + j);
                    ulong mapped = Map(images, word);
                    // Preserve frame links only inside the bounded replacement stack.
                    if (word >= sp && word - sp < (ulong)window && word % 8 == 0)
                        mapped = StackBase + (word - sp);
                    addresses.Add(mapped == 0 && word != 0 ? Unmapped : mapped);
                }
                if (addresses.Count == 0) return null;
                ulong rbp = src.U64(ctx + 160);
                ulong frame = rbp >= sp && rbp - sp < (ulong)window && rbp % 8 == 0 ? StackBase + (rbp - sp) : 0;
                byte[] result = Write(code, pc, frame, addresses, images);
                if (ContainsMarker(result, user, machine))
                {
                    Array.Clear(result, 0, result.Length);
                    return null;
                }
                return result;
            }
            catch (InvalidDataException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OverflowException) { return null; }
        }

        // Check both alignments for UTF-16, and UTF-8 for embedded byte sequences.
        private static bool ContainsMarker(byte[] bytes, string user, string machine)
        {
            foreach (string text in new[] { Encoding.UTF8.GetString(bytes), Encoding.Unicode.GetString(bytes),
                Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1) })
            {
                if (text.IndexOf(user, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    text.IndexOf(machine, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                string windows = text.Replace('/', '\\');
                foreach (string marker in new[] { @":\", @"\\", @"\Users\", @"\home\", "--" })
                    if (windows.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static byte[] Write(uint code, ulong pc, ulong frame, List<ulong> addresses, List<Image> images)
        {
            const int sys = 32 + 5 * 12, thread = sys + 56, memory = thread + 52;
            const int exception = memory + 20, modules = exception + 168;
            int context = modules + 4 + 108 * images.Count;
            int stack = context + ContextSize, stackBytes = addresses.Count * 8;
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                stream.SetLength(stack + stackBytes);
                w.Write(Signature); w.Write(0xa793); w.Write(5); w.Write(32);
                stream.Position = 32;
                w.Write(7); w.Write(56); w.Write(sys);
                w.Write(3); w.Write(52); w.Write(thread);
                w.Write(5); w.Write(20); w.Write(memory);
                w.Write(6); w.Write(168); w.Write(exception);
                w.Write(4); w.Write(4 + images.Count * 108); w.Write(modules);
                stream.Position = sys; w.Write(9); // AMD64
                stream.Position = sys + 20; w.Write(2); // Windows NT
                stream.Position = thread; w.Write(1); w.Write(1);
                stream.Position = thread + 28; w.Write(StackBase); w.Write(stackBytes); w.Write(stack);
                w.Write(ContextSize); w.Write(context);
                stream.Position = memory; w.Write(1); w.Write(StackBase); w.Write(stackBytes); w.Write(stack);
                stream.Position = exception; w.Write(1);
                stream.Position = exception + 8; w.Write(code);
                stream.Position = exception + 24; w.Write(pc);
                stream.Position = exception + 160; w.Write(ContextSize); w.Write(context);
                stream.Position = context + 48; w.Write(0x100003);
                stream.Position = context + 152; w.Write(StackBase); w.Write(frame);
                stream.Position = context + 248; w.Write(pc);
                stream.Position = stack;
                foreach (ulong address in addresses) w.Write(address);
                stream.Position = modules; w.Write(images.Count);
                for (int i = 0; i < images.Count; i++)
                {
                    var image = images[i];
                    stream.Position = stream.Length;
                    int name = (int)stream.Position;
                    byte[] label = Encoding.Unicode.GetBytes(image.Name);
                    w.Write(label.Length); w.Write(label); w.Write((ushort)0);
                    int cv = (int)stream.Position;
                    w.Write(0x53445352); w.Write(image.DebugId);
                    w.Write(Encoding.ASCII.GetBytes(Path.ChangeExtension(image.Name, "pdb"))); w.Write((byte)0);
                    int cvSize = (int)stream.Position - cv;
                    int row = modules + 4 + 108 * i;
                    stream.Position = row; w.Write(image.Mapped); w.Write(image.Size);
                    stream.Position = row + 20; w.Write(name);
                    stream.Position = row + 76; w.Write(cvSize); w.Write(cv);
                }
                return stream.ToArray();
            }
        }
    }
}
