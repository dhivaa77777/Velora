// SecureFolder - MuseDoor.Images.cs
// Part of class MuseDoor (split from MuseDoor.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        // ---------------- making a copy (5.0: when and how often a copy is made lives in MuseDoor.CopyLane.cs) ----------------
        /// <summary>6.0 (WP-12): only the part of the photo you are looking at, at full detail (a zoomed-in view). The rectangle is given as
        /// fractions of the upright picture; the file is read only where it is needed. A photo stored sideways is not served this way (null).</summary>
        private static byte[] Region(Photo p, double fx, double fy, double fw, double fh, int px)
        {
            if (p.Rotate > 1) return null;
            using (FileStream fs = new FileStream(p.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                BitmapFrame fr = BitmapFrame.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                int W = fr.PixelWidth, H = fr.PixelHeight;
                if ((long)W * H > 150L * 1000 * 1000) return null;
                int x = (int)Math.Max(0, Math.Min(W - 16, Math.Round(fx * W))), y = (int)Math.Max(0, Math.Min(H - 16, Math.Round(fy * H)));
                int w = (int)Math.Max(16, Math.Min(W - x, Math.Round(fw * W))), h = (int)Math.Max(16, Math.Min(H - y, Math.Round(fh * H)));
                BitmapSource src = new CroppedBitmap(fr, new System.Windows.Int32Rect(x, y, w, h));
                double k = (double)px / Math.Max(w, h);
                if (k < 1) { TransformedBitmap tb = new TransformedBitmap(); tb.BeginInit(); tb.Source = src; tb.Transform = new ScaleTransform(k, k); tb.EndInit(); src = tb; }
                if (src.Format != PixelFormats.Bgr24 && src.Format != PixelFormats.Bgr32) src = new FormatConvertedBitmap(src, PixelFormats.Bgr24, null, 0);
                JpegBitmapEncoder enc = new JpegBitmapEncoder();
                enc.QualityLevel = 92;
                enc.Frames.Add(BitmapFrame.Create(src));
                using (MemoryStream ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
            }
        }

        private static byte[] Shrink(Photo p, int px)
        {
            using (FileStream fs = new FileStream(p.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // decode straight at the small size (fast and light on memory for big JPEGs)
                bool side = p.Rotate >= 5;                       // stored sideways: W/H are the upright size
                int rawW = side ? p.H : p.W, rawH = side ? p.W : p.H;
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.StreamSource = fs;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                // decode at up to twice the size (fast), then one high-quality reduction to the exact size (sharp, no jaggies)
                int pre = px * 2;
                if (Math.Max(rawW, rawH) > pre) { if (rawW >= rawH) bi.DecodePixelWidth = pre; else bi.DecodePixelHeight = pre; }
                bi.EndInit();
                BitmapSource src = bi;
                double k = (double)px / Math.Max(src.PixelWidth, src.PixelHeight);
                if (k < 1)
                {
                    TransformedBitmap tb = new TransformedBitmap();
                    tb.BeginInit(); tb.Source = src; tb.Transform = new ScaleTransform(k, k); tb.EndInit();
                    RenderOptions.SetBitmapScalingMode(tb, BitmapScalingMode.Fant);
                    src = tb;
                }
                if (src.Format != PixelFormats.Bgr24 && src.Format != PixelFormats.Bgr32)
                {
                    // transparent PNG/GIF/WebP areas: put them on black (JPEG has no transparency)
                    FormatConvertedBitmap bgra = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
                    DrawingVisual dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new System.Windows.Rect(0, 0, bgra.PixelWidth, bgra.PixelHeight));
                        dc.DrawImage(bgra, new System.Windows.Rect(0, 0, bgra.PixelWidth, bgra.PixelHeight));
                    }
                    RenderTargetBitmap rt = new RenderTargetBitmap(bgra.PixelWidth, bgra.PixelHeight, 96, 96, PixelFormats.Pbgra32);
                    rt.Render(dv);
                    src = rt;
                }
                // EXIF orientation, so photos stand the right way up
                Transform tr = null;
                switch (p.Rotate)
                {
                    case 2: tr = new ScaleTransform(-1, 1); break;
                    case 3: tr = new RotateTransform(180); break;
                    case 4: tr = new ScaleTransform(1, -1); break;
                    case 5: { TransformGroup g = new TransformGroup(); g.Children.Add(new RotateTransform(90)); g.Children.Add(new ScaleTransform(-1, 1)); tr = g; break; }
                    case 6: tr = new RotateTransform(90); break;
                    case 7: { TransformGroup g = new TransformGroup(); g.Children.Add(new RotateTransform(270)); g.Children.Add(new ScaleTransform(-1, 1)); tr = g; break; }
                    case 8: tr = new RotateTransform(270); break;
                }
                if (tr != null) src = new TransformedBitmap(src, tr);
                JpegBitmapEncoder enc = new JpegBitmapEncoder();
                enc.QualityLevel = px <= SmallPx ? 90 : 95;   // high quality: copies should look like the original
                enc.Frames.Add(BitmapFrame.Create(src));          // a fresh JPEG: no EXIF, no location, no camera data
                using (MemoryStream ms = new MemoryStream())
                {
                    enc.Save(ms);
                    return ms.ToArray();
                }
            }
        }
        // ---------------- small helpers ----------------
        private static string Hex(byte[] b) { return Http.Hex(b); }

        private static string Json(string s) { return Http.Json(s); }
    }
}
