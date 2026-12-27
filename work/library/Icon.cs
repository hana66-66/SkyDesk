using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Collections.Generic;

class IconSource
{
    static readonly string[] Grid = {
        "....................",
        "....NNNNNNNNNNN.....",
        "...NIIIIIIIIIIIN....",
        "..NMBBBBBBBBBBBIN...",
        "..NMBBBBBBBBBBBIN...",
        "..NMBBBBBYBBBBBIN...",
        "..NMBBBBYYWBBBBIN...",
        "..NMBBBYYYWWBBBIN...",
        "..NMBBYYYYWWWBBIN...",
        "..NMBBBYYYWWBBBIN...",
        "..NMBBBBYYWBBBBIN...",
        "..NMBBBBBYBBBBBIN...",
        "..NMPPPPPPPPPPPIN...",
        "..NPPPPPPPPPPPPPN...",
        "..NNNNNNNNNNNNNNN...",
        "..NWWWWWWWWWRRWWN...",
        "..NYYYYYYYYYRRYYN...",
        "...NNNNNNNNNRRNNN...",
        "............R.......",
        "...................."
    };
    static readonly Dictionary<char, Color> Colors = new Dictionary<char, Color> {
        { 'N', Color.FromArgb(25, 35, 68) }, { 'M', Color.FromArgb(119, 232, 214) },
        { 'I', Color.FromArgb(155, 184, 255) }, { 'P', Color.FromArgb(50, 76, 166) },
        { 'B', Color.FromArgb(76, 107, 219) }, { 'Y', Color.FromArgb(255, 198, 84) },
        { 'W', Color.FromArgb(255, 246, 202) }, { 'R', Color.FromArgb(231, 85, 77) }
    };
    static void Main()
    {
        int[] sizes = { 16,20,24,32,40,48,64,96,128,256 };
        using(var icon = new BinaryWriter(File.Create("Library.ico")))
        {
            icon.Write((short)0);icon.Write((short)1);icon.Write((short)sizes.Length);
            int offset = 6+16*sizes.Length;
            var payloads = new List<byte[]>();
            foreach (int s in sizes)
            {
                using(var img = new Bitmap(s,s,PixelFormat.Format32bppArgb))
                using(var png = new MemoryStream())
                {
                    for(int j=0;j<s;j++)
                        for(int i=0;i<s;i++)
                        {
                            char dot=Grid[(j*20+10)/s][(i*20+10)/s];
                            if(dot!='.')img.SetPixel(i,j,Colors[dot]);
                        }
                    img.Save(png,ImageFormat.Png);
                    byte[] data=png.ToArray();
                    payloads.Add(data);
                    icon.Write((byte)s);icon.Write((byte)s);icon.Write((short)0);
                    icon.Write((short)1);icon.Write((short)32);icon.Write(data.Length);icon.Write(offset);
                    offset+=data.Length;
                }
            }
            foreach(byte[] body in payloads) icon.Write(body);
        }
    }
}
