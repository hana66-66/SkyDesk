using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SkyDesk
{
    // Keeps decoded pixels only. Neither ZIP entries nor directory files remain open.
    internal sealed class FramePack : IDisposable
    {
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly string[] States = {
            "idle","walk","sit","sleep","drag","fall","land","happy","question","eat","gift","salute"
        };
        private const int MB = 1024 * 1024;
        private const int MaxSide = 512, MaxFrames = 1024, MaxBytes = 64 * MB;
        public readonly Dictionary<string, Bitmap[]> Frames = new Dictionary<string, Bitmap[]>(IgnoreCase);
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Fps { get; private set; }
        public int FootY { get; private set; }
        public string Name { get; private set; }
        public bool FacesRight { get; private set; }

        private FramePack(string name) { Name = name; Fps = 10; FacesRight = true; }

        public Bitmap Get(string state, int frame)
        {
            Bitmap[] action;
            if (state == null || !Frames.TryGetValue(state, out action)) action = Frames["idle"];
            else if (IgnoreCase.Equals(state, "salute") || IgnoreCase.Equals(state, "question"))
                return action[Math.Max(0, Math.Min(frame, action.Length - 1))];
            return action[((frame % action.Length) + action.Length) % action.Length];
        }

        public void Dispose()
        {
            foreach (var action in Frames.Values)
                foreach (var image in action)
                    if (image != null) image.Dispose();
            Frames.Clear();
        }

        private sealed class PackError : Exception
        {
            public PackError(string text) : base(text) { }
        }

        private sealed class Source
        {
            public string File, State, Prefix;
            public Func<Stream> Open;
            public Source(string file, string state, string prefix, Func<Stream> open)
            { File = file; State = state; Prefix = prefix; Open = open; }
        }

        private static bool RealPath(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
        }

        public static FramePack Load(string path)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path)) throw new PackError("请选择角色目录或 ZIP 文件。");
                path = Path.GetFullPath(path);
                if (path.StartsWith(@"\\") || !RealPath(path))
                    throw new PackError("请选择本地角色目录或 ZIP 文件。");
                if (!Directory.Exists(path))
                {
                    if (!IgnoreCase.Equals(Path.GetExtension(path), ".zip"))
                        throw new PackError("请选择 ZIP 文件或包含 idle 子目录的文件夹。");
                    using (var fs = File.OpenRead(path)) return LoadZip(fs, Path.GetFileNameWithoutExtension(path));
                }
                if (!Directory.Exists(Path.Combine(path, "idle")))
                {
                    var nested = Directory.EnumerateDirectories(path).Where(p =>
                        RealPath(p) && Directory.Exists(Path.Combine(p, "idle"))).Take(2).ToArray();
                    if (nested.Length != 1) throw new PackError("请选择单个角色的文件夹，其中应包含 idle 子目录。");
                    path = nested[0];
                }
                var sources = new List<Source>();
                string ini = Path.Combine(path, "pack.ini");
                if (File.Exists(ini) && RealPath(ini))
                    sources.Add(new Source("pack.ini", "", "", () => File.OpenRead(ini)));
                foreach (string state in States)
                {
                    var dir = Path.Combine(path, state);
                    if (!Directory.Exists(dir) || !RealPath(dir)) continue;
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        if (!IgnoreCase.Equals(Path.GetExtension(file), ".png") || !RealPath(file)) continue;
                        var local = file;
                        sources.Add(new Source(Path.GetFileName(file), state, "", () => File.OpenRead(local)));
                        if (sources.Count > MaxFrames + 1) throw new PackError("角色包最多支持 1024 帧。");
                    }
                }
                return Decode(sources, new DirectoryInfo(path).Name);
            }
            catch (PackError) { throw; }
            catch (Exception ex) { throw new PackError("无法打开角色包，请检查文件是否存在、可读且未损坏。" + ErrorDetail(ex)); }
        }

        private static string ErrorDetail(Exception ex)
        {
            return ex is UnauthorizedAccessException ? "当前账户没有读取权限。" : "";
        }

        // ZIP entry names are only used for grouping. Never extract to the filesystem.
        public static FramePack LoadZip(Stream stream, string defaultName)
        {
            try
            {
                if (stream == null || !stream.CanSeek || !stream.CanRead || stream.Length > MaxBytes)
                    throw new PackError("请选择可读的 ZIP 文件，大小不超过 64 MB。");
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true))
                {
                    var sources = new List<Source>();
                    if (zip.Entries.Count > 4096) throw new PackError("压缩包内的文件条目过多。");
                    foreach (var e in zip.Entries)
                    {
                        string key = e.FullName.Replace('\\', '/');
                        while (key.StartsWith("./", StringComparison.Ordinal)) key = key.Substring(2);
                        string[] parts = key.Split('/');
                        if (parts.Any(x => x == ".." || x.Contains(":")) || key.StartsWith("/"))
                            throw new PackError("压缩包内含无效路径。");
                        if (parts.Length > 3 || parts[0] == "__MACOSX") continue;
                        string file = parts[parts.Length - 1];
                        var entry = e;
                        if (IgnoreCase.Equals(file, "pack.ini") && parts.Length <= 2)
                            sources.Add(new Source(file, "", parts.Length == 2 ? parts[0] : "", entry.Open));
                        if (parts.Length < 2 || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                        string state = parts[parts.Length - 2];
                        if (States.Contains(state, IgnoreCase))
                            sources.Add(new Source(file, state.ToLowerInvariant(), parts.Length == 3 ? parts[0] : "", entry.Open));
                    }
                    string[] roots = sources.Where(f => f.State == "idle").Select(f => f.Prefix).Distinct(IgnoreCase).ToArray();
                    if (roots.Length > 1) throw new PackError("一个 ZIP 中只能包含一个角色。");
                    string root = roots.FirstOrDefault() ?? "";
                    return Decode(sources.Where(f => IgnoreCase.Equals(f.Prefix, root)).ToList(), defaultName);
                }
            }
            catch (PackError) { throw; }
            catch (Exception) { throw new PackError("无法读取 ZIP，请检查压缩包是否损坏或加密。"); }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int StrCmpLogicalW(string a, string b);

        private static FramePack Decode(List<Source> files, string name)
        {
            if (!files.Any(f => f.State == "idle")) throw new PackError("缺少待机帧，请在 idle 子目录放入透明 PNG 图片。");
            if (files.Count(f => f.State != "") > MaxFrames) throw new PackError("角色包最多支持 1024 帧。");
            if (files.GroupBy(f => f.State + "/" + f.File, IgnoreCase).Any(g => g.Count() > 1))
                throw new PackError("角色包内有重名文件。");
            var pack = new FramePack(name);
            try
            {
                Source config = files.FirstOrDefault(f => f.State == "");
                if (config != null) pack.ReadConfig(ReadLimited(config, 16384));
                if (String.IsNullOrWhiteSpace(pack.Name)) pack.Name = "本地角色";
                if (pack.Name.Length > 48 || pack.Name.Any(Char.IsControl)) throw new PackError("角色名最多 48 个字符，不能含控制字符。");
                long total = 0;
                foreach (var group in files.Where(f => f.State != "").GroupBy(f => f.State))
                {
                    Source[] order = group.ToArray();
                    Array.Sort(order, (a, b) => {
                        int cmp = StrCmpLogicalW(a.File, b.File);
                        return cmp == 0 ? String.CompareOrdinal(a.File, b.File) : cmp;
                    });
                    var frames = new Bitmap[order.Length];
                    pack.Frames.Add(group.Key, frames);
                    for (int i = 0; i < order.Length; i++)
                    {
                        byte[] bytes = ReadLimited(order[i], 2 * MB);
                        total += bytes.Length;
                        if (total > MaxBytes) throw new PackError("角色包内的 PNG 文件总大小不能超过 64 MB。");
                        frames[i] = pack.DecodeFrame(bytes, order[i].File, files.Count - (config == null ? 0 : 1));
                    }
                }
                if (pack.FootY == 0) pack.FootY = pack.Height;
                if (pack.FootY > pack.Height) throw new PackError("footY 不能超过图片高度。");
                return pack;
            }
            catch { pack.Dispose(); throw; }
        }

        private static byte[] ReadLimited(Source file, int limit)
        {
            using (var input = file.Open())
            using (var buf = new MemoryStream())
            {
                byte[] chunk = new byte[8192];
                int count;
                while ((count = input.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (buf.Length + count > limit)
                        throw new PackError(file.State == "" ? "pack.ini 最大 16 KB。" : "单张 PNG 最大 2 MB。");
                    buf.Write(chunk, 0, count);
                }
                return buf.ToArray();
            }
        }

        private void ReadConfig(byte[] bytes)
        {
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { throw new PackError("请使用 UTF-8 编码保存 pack.ini。"); }
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                int split = line.IndexOf('=');
                if (split <= 0) throw new PackError("pack.ini 每行应写成 键=值。");
                string value = line.Substring(split + 1).Trim();
                int n;
                bool b;
                switch (line.Substring(0, split).Trim().ToLowerInvariant())
                {
                    case "name": Name = value; break;
                    case "facesright":
                        if (!Boolean.TryParse(value, out b)) throw new PackError("facesRight 应为 true 或 false。");
                        FacesRight = b; break;
                    case "fps":
                        if (!Int32.TryParse(value, out n) || n < 1 || n > 60) throw new PackError("fps 应为 1 到 60 的整数。");
                        Fps = n; break;
                    case "footy":
                        if (!Int32.TryParse(value, out n) || n < 1) throw new PackError("footY 应为正整数。");
                        FootY = n; break;
                }
            }
        }

        private static int BigEndian32(byte[] data, int pos)
        {
            return data[pos] << 24 | data[pos + 1] << 16 | data[pos + 2] << 8 | data[pos + 3];
        }

        private Bitmap DecodeFrame(byte[] data, string file, int count)
        {
            if (data.Length < 33 || BitConverter.ToUInt64(data, 0) != 0x0a1a0a0d474e5089UL ||
                BigEndian32(data, 8) != 13 || BigEndian32(data, 12) != 0x49484452)
                throw new PackError("不是有效的 PNG 文件：" + file);
            int w = BigEndian32(data, 16), h = BigEndian32(data, 20);
            if (w < 1 || h < 1 || w > MaxSide || h > MaxSide) throw new PackError("每帧尺寸应在 1 到 512 像素之间。");
            if (Width != 0 && (Width != w || Height != h)) throw new PackError("所有动作的画布尺寸须相同，请检查 " + file);
            if ((long)w * h * 4 * count > MaxBytes) throw new PackError("解码后超过 64 MB，请减少帧数或缩小画布。");
            Width = w; Height = h;
            var frame = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            try
            {
                using (var bytes = new MemoryStream(data, false))
                using (var src = Image.FromStream(bytes, false, true))
                using (var g = Graphics.FromImage(frame))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                }
                CheckAlpha(frame, file);
                return frame;
            }
            catch (PackError) { frame.Dispose(); throw; }
            catch (Exception) { frame.Dispose(); throw new PackError("图片损坏或无法解码：" + file); }
        }

        private static void CheckAlpha(Bitmap frame, string file)
        {
            var bits = frame.LockBits(new Rectangle(0, 0, frame.Width, frame.Height), ImageLockMode.ReadOnly, frame.PixelFormat);
            try
            {
                bool transparent = false, visible = false;
                var row = new byte[4 * frame.Width];
                for (int y = 0; y < frame.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, row.Length);
                    for (int x = 3; x < row.Length; x += 4)
                    {
                        if (row[x] == 0) transparent = true;
                        else visible = true;
                        if (transparent && visible) return;
                    }
                }
                throw new PackError((visible ? "图片需要透明背景：" : "图片完全透明：") + file);
            }
            finally { frame.UnlockBits(bits); }
        }
    }
}
