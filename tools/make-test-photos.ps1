# Velora - tools/make-test-photos.ps1 (5.0 step 4): makes a big set of MADE-UP photos for measuring photo speed.
# Only ever writes under %TEMP% (refuses anything else). Never a real photo, never the protected folder.
#   .\tools\make-test-photos.ps1 [-Count 2000] [-Muses 10] [-Small]   -> %TEMP%\velora-big-gallery
#   (5.0.1: -Muses 54 makes as many people as the owner's real gallery, for Sky; -Small makes small photos, quick to make)
# Then run the dev server with   $env:VELORA_DEV_GALLERY = "$env:TEMP\velora-big-gallery"
param([int]$Count = 2000, [int]$Muses = 10, [switch]$Small, [string]$Out = (Join-Path $env:TEMP 'velora-big-gallery'))
$ErrorActionPreference = 'Stop'
$full = [IO.Path]::GetFullPath($Out)
if (-not $full.StartsWith([IO.Path]::GetFullPath($env:TEMP), [StringComparison]::OrdinalIgnoreCase)) { throw "Refusing: $full is not under %TEMP%" }
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.IO; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Threading.Tasks;
public static class VeloraTestPhotos {
    public static void Make(string root, int count, int museCount, bool small) {
        string[] first = { "Karina", "Winter", "Giselle", "Ningning", "Luna", "Nova", "Iris", "Mira", "Sora", "Contact Sheet" };
        string[] muses = new string[Math.Max(first.Length, museCount)];
        for (int q = 0; q < muses.Length; q++) muses[q] = q < first.Length ? first[q] : "Muse " + (q + 1).ToString("00");
        Color[] cols = { Color.HotPink, Color.MediumPurple, Color.LightSkyBlue, Color.SteelBlue, Color.Coral, Color.Gold, Color.Orchid, Color.Teal, Color.Salmon, Color.SlateBlue };
        foreach (string m in muses) Directory.CreateDirectory(Path.Combine(root, m));
        ImageCodecInfo jpg = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.FormatID == ImageFormat.Jpeg.Guid);
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount - 2) }, i => {
            Random rnd = new Random(1000 + i);
            int m = i % muses.Length; string name = muses[m];
            int kind = rnd.Next(10); // mostly phone-camera sizes, some big, some small
            int w, h;
            if (small) { w = kind < 6 ? 900 : 1200; h = kind < 6 ? 1200 : 900; } else if (kind < 5) { w = 3000; h = 4000; } else if (kind < 8) { w = 4000; h = 3000; } else if (kind < 9) { w = 1200; h = 1600; } else { w = 6000; h = 4000; }
            string file = Path.Combine(root, name, name.ToLower().Replace(' ', '-') + "-" + (i / muses.Length + 1).ToString("0000") + ".jpg");
            if (File.Exists(file)) return;
            using (Bitmap b = new Bitmap(w, h)) {
                using (Graphics g = Graphics.FromImage(b)) {
                    using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(0, 0, w, h), cols[rnd.Next(cols.Length)], cols[rnd.Next(cols.Length)], rnd.Next(360))) g.FillRectangle(br, 0, 0, w, h);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    for (int k = 0; k < 40; k++) using (SolidBrush sb = new SolidBrush(Color.FromArgb(40 + rnd.Next(160), rnd.Next(256), rnd.Next(256), rnd.Next(256)))) { int r = 40 + rnd.Next(w / 4); g.FillEllipse(sb, rnd.Next(w), rnd.Next(h), r, r); }
                    for (int k = 0; k < 400; k++) using (Pen p = new Pen(Color.FromArgb(60, rnd.Next(256), rnd.Next(256), rnd.Next(256)), 1 + rnd.Next(6))) g.DrawLine(p, rnd.Next(w), rnd.Next(h), rnd.Next(w), rnd.Next(h));
                    using (Font font = new Font("Bahnschrift", w / 20)) g.DrawString(name + " " + (i / muses.Length + 1), font, Brushes.White, w / 20, h - h / 8);
                }
                EncoderParameters ep = new EncoderParameters(1); ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
                b.Save(file, jpg, ep);
            }
            File.SetLastWriteTime(file, new DateTime(2019, 1, 1).AddHours(i * 13 + rnd.Next(12)));
        });
    }
}
'@
$t = [Diagnostics.Stopwatch]::StartNew()
[VeloraTestPhotos]::Make($full, $Count, $Muses, [bool]$Small)
$n = (Get-ChildItem $full -Recurse -Filter *.jpg).Count
$mb = [math]::Round(((Get-ChildItem $full -Recurse -Filter *.jpg | Measure-Object Length -Sum).Sum / 1MB), 1)
"Made $n made-up photos ($mb MB) in $full in $([math]::Round($t.Elapsed.TotalSeconds)) s"
