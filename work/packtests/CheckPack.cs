using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;
using SkyDesk;

class CheckPack
{
    static int ok;
    static void Assert(bool test, string title)
    {
        if (!test) throw new Exception("Failed: " + title);
        Console.WriteLine("OK " + title);
        ok++;
    }

    static byte[] Png(int val, int size = 12, bool opaque = false)
    {
        using (var image = new Bitmap(size, size))
        using (var stream = new MemoryStream())
        {
            using (var g = Graphics.FromImage(image))
            {
                if (opaque) g.Clear(Color.Blue);
                if (val >= 0) image.SetPixel(2, 2, Color.FromArgb(255, val, 140, 154));
            }
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }

    static MemoryStream Zip(params object[] pairs)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            for (int i = 0; i < pairs.Length; i += 2)
            {
                string key = (string)pairs[i];
                byte[] data = pairs[i + 1] as byte[] ?? Encoding.UTF8.GetBytes((string)pairs[i + 1]);
                using (var s = zip.CreateEntry(key).Open()) s.Write(data, 0, data.Length);
            }
        }
        ms.Position = 0;
        return ms;
    }

    static void Reject(string message, params object[] pairs)
    {
        using (var zip = Zip(pairs))
        {
            try { using (FramePack.LoadZip(zip, "Trial")) {} }
            catch (Exception e) { Assert(e.Message.Contains(message), e.Message); return; }
            throw new Exception("Did not reject " + message);
        }
    }

    static void Main()
    {
        var dir = Path.Combine("work", "packtests", "synthetic");
        var nested = Path.Combine(dir, "圆点");
        var idle = Path.Combine(nested, "idle");
        Directory.CreateDirectory(idle);
        var a = Png(2); var b = Png(10);
        File.WriteAllBytes(Path.Combine(idle, "frame10.png"), b);
        File.WriteAllBytes(Path.Combine(idle, "frame2.png"), a);
        var config = "[pack]\r\nname=中文名\nfps=12\nfacesRight=false\nfootY=8\n";
        File.WriteAllText(Path.Combine(nested, "pack.ini"), config, Encoding.UTF8);
        using (var pack = FramePack.Load(dir))
        {
            Assert(pack.Width == 12 && pack.Height == 12 && pack.FootY == 8, "nested directory and footY");
            Assert(pack.Fps == 12 && pack.Name == "中文名" && !pack.FacesRight, "INI settings BOM");
            Assert(pack.Get("idle", 0).GetPixel(2, 2).R == 2 && pack.Get("idle", 1).GetPixel(2, 2).R == 10, "natural sort");
            Assert(pack.Get("IDLE", 0).PixelFormat == PixelFormat.Format32bppPArgb, "alpha pixels");
            Assert(pack.Get("", -1) == pack.Get(null, 5), "fallback and loop");
            File.WriteAllBytes(Path.Combine(idle, "frame10.png"), b);
            Assert(pack.Get("idle", 1).GetPixel(2, 2).R == 10, "no locks");
        }
        using (var pack = FramePack.Load(nested)) Assert(pack.Frames["idle"].Length == 2, "direct directory");
        using (var test = Zip("any/IDLE/A.PNG", a, "any/Walk/f.png", b, "any/pack.ini", config))
        {
            using (var pack = FramePack.LoadZip(test, "archive"))
                Assert(pack.Name == "中文名" && pack.Get("walk", 9).GetPixel(2, 2).R == 10, "ZIP subfolder, case independent");
            Assert(test.CanRead, "ZIP stream kept open");
        }
        foreach (string state in new[] { "salute", "question" })
        using (var test = Zip("idle/1.png", a, state+"/1.png", a, state+"/2.png", b))
        using (var pack = FramePack.LoadZip(test, state))
            Assert(pack.Get(state, 0)!=pack.Get(state, 1) && pack.Get(state, 20)==pack.Get(state, 1), state+" holds last frame");
        using (var test = Zip("idle/1.png", a))
        {
            string path = Path.Combine("work", "packtests", "generated.zip");
            File.WriteAllBytes(path, test.ToArray());
            using (var pack = FramePack.Load(path))
                Assert(pack.Name == "generated" && pack.Fps == 10 && pack.FacesRight && pack.FootY == 12, "ZIP root defaults");
        }
        Reject("缺少", "walk/x.png", a);
        Reject("无效路径", "../idle/x.png", a);
        Reject("重名", "idle/a.png", a, "idle/a.PNG", a);
        Reject("一个角色", "A/idle/f.png", a, "B/idle/f.png", b);
        Reject("有效的 PNG", "idle/test.png", "invalid");
        Reject("尺寸须相同", "idle/f.png", a, "walk/f.png", Png(3, 11));
        Reject("512", "idle/f.png", Png(4, 513));
        Reject("完全透明", "idle/f.png", Png(-1));
        Reject("透明背景", "idle/f.png", Png(12,12,true));
        Reject("fps", "idle/a.png", a, "pack.ini", "fps=0");
        Reject("footY", "idle/a.png", a, "pack.ini", "footY=24");
        Reject("facesRight", "idle/a.png", a, "pack.ini", "facesRight=xyz");
        Reject("16 KB", "idle/a.png", a, "pack.ini", new byte[16385]);
        Reject("2 MB", "idle/a.png", new byte[2097153]);
        var files = new object[130];
        var bmp = Png(4, 512);
        for (int i = 0; i < 65; i++) { files[2*i] = "idle/" + i + ".png"; files[2*i+1] = bmp; }
        Reject("64 MB", files);
        Console.WriteLine(ok + " tests passed.");
    }
}
