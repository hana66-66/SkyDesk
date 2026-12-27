using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using SkyDesk;

class LedgeTests
{
    static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Edge visibility mismatch");
    }

    static void Main()
    {
        var work = new Rectangle(-200, -100, 300, 210);
        var covers = new List<Rectangle>();
        var lines = new List<Rectangle>();
        Check(Ledges.AddWindow(work, 42, new Rectangle(-100,-80,99,123), true, covers, lines));
        Check(lines.Count == 0);
        Check(Ledges.AddWindow(work, 42, new Rectangle(-300,0,450,92), true, covers, lines));
        Check(lines.Count == 2 && lines[0] == new Rectangle(-200,0,100,1) &&
              lines[1] == new Rectangle(-1,0,101,1));
        Check(!Ledges.AddWindow(work, 42, work, false, covers, lines));
        Check(lines.Count == 2);

        // Compare the segment algorithm with a pixelwise occupancy oracle.
        var rng = new Random(32);
        for (int trial = 0; trial < 200; trial++)
        {
            covers.Clear();
            lines.Clear();
            var expected = new HashSet<Point>();
            var windows = new List<Rectangle>();
            for (int n = 0; n < 30; n++)
            {
                Rectangle box = new Rectangle(rng.Next(-275,120),rng.Next(-200,130),
                                              rng.Next(5,300),rng.Next(6,215));
                bool solid = rng.Next(0,5) > 0;
                if (solid && box.Top >= work.Top + 42 && box.Top < work.Bottom &&
                    box.Width >= 48 && box.Height >= 24)
                {
                    for (int x = Math.Max(work.Left, box.Left); x < Math.Min(work.Right,box.Right); x++)
                    {
                        var p = new Point(x, box.Top);
                        if (!windows.Exists(r => r.Contains(p))) expected.Add(p);
                    }
                }
                windows.Add(box);
                if (!Ledges.AddWindow(work,42,box,solid,covers,lines)) break;
            }
            foreach (Rectangle line in lines)
            {
                Check(line.Height == 1 && line.Width > 0 && work.Contains(line));
                for (int x = line.Left; x < line.Right; x++) Check(expected.Remove(new Point(x,line.Top)));
            }
            Check(expected.Count == 0);
        }
        var timer = Stopwatch.StartNew();
        for (int n = 0; n < 20; n++)
        {
            Rectangle bounds = new Rectangle(0,0,1920,1080);
            Ledges.FullScreen(bounds);
            foreach (Rectangle line in Ledges.Find(bounds,96))
                Check(line.Height == 1 && line.Top >= 96 && bounds.Contains(line));
        }
        timer.Stop();
        Console.WriteLine("200 synthetic scenes and 20 read-only native checks OK. Mean: {0:N2} ms",timer.Elapsed.TotalMilliseconds/20);
    }
}
