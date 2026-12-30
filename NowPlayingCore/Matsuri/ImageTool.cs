using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace NowPlayingCore.Matsuri
{
    public static class ImageTool
    {
        public static string GetFileTypeFromBytes(byte[] image)
        {
            if (image.Take(3).SequenceEqual(new byte[] { 0xFF, 0xD8, 0xFF }))
            {
                return "jpeg";
            }
            if (image.Take(8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            {
                return "png";
            }
            if (image.Take(4).SequenceEqual(new byte[] { 0x47, 0x49, 0x46 }))
            {
                return "gif";
            }
            if (image.Take(2).SequenceEqual(new byte[] { 0x4D, 0x42 }))
            {
                return "bmp";
            }
            if (image.Length >= 12 &&
                image.Take(4).SequenceEqual(new byte[] { 0x52, 0x49, 0x46, 0x46 }) &&
                image.Skip(8).Take(4).SequenceEqual(new byte[] { 0x57, 0x45, 0x42, 0x50 }))
            {
                return "webp";
            }
            return "jpeg";
        }
    }
}
