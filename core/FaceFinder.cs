// Velora - FaceFinder.cs (7.5.0, owner): where the faces are in a picture, for Atelier's picture reader. It is Windows' own face
// finder (Windows.Media.FaceAnalysis): part of Windows, it works with no internet, and nothing it sees is kept or written down.
// It only says where a face is, never whose it is. Windows is reached by name while running, so Velora still builds and works on a
// Windows without this part - Atelier then paints the whole picture as one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;

namespace SecureFolder
{
    internal static class FaceFinder
    {
        private const string Media = ", Windows.Media.FaceAnalysis, ContentType=WindowsRuntime";
        private const string Imaging = ", Windows.Graphics.Imaging, ContentType=WindowsRuntime";
        private const string Bridge = ", System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";
        private static readonly object gate = new object();
        private static object detector;

        /// <summary>gray: the picture, one byte a dot (width * height). Rows of x, y, width, height; null when this Windows cannot look.
        /// A large picture is looked at whole and then in four overlapping pieces, so that the small faces of a crowd are seen too.</summary>
        public static List<int[]> Find(byte[] gray, int width, int height)
        {
            if (gray == null || width < 16 || height < 16 || gray.Length != width * height) return null;
            List<int[]> all = Look(gray, width, height);
            if (all == null || Math.Max(width, height) < 1500) return all;
            int w = width * 6 / 10, h = height * 6 / 10;
            byte[] piece = new byte[w * h];
            foreach (int top in new int[] { 0, height - h })
                foreach (int left in new int[] { 0, width - w })
                {
                    for (int y = 0; y < h; y++) Buffer.BlockCopy(gray, (top + y) * width + left, piece, y * w, w);
                    List<int[]> more = Look(piece, w, h);
                    if (more == null) continue;
                    foreach (int[] f in more) { f[0] += left; f[1] += top; if (!Seen(all, f)) all.Add(f); }
                }
            return all;
        }

        private static bool Seen(List<int[]> all, int[] f)
        {
            foreach (int[] a in all)
            {
                double near = 0.6 * Math.Max(a[2], f[2]);
                if (Math.Abs(a[0] + a[2] / 2.0 - f[0] - f[2] / 2.0) < near && Math.Abs(a[1] + a[3] / 2.0 - f[1] - f[3] / 2.0) < near) return true;
            }
            return false;
        }

        private static List<int[]> Look(byte[] gray, int width, int height)
        {
            lock (gate)
            {
                try
                {
                    Type finder = Type.GetType("Windows.Media.FaceAnalysis.FaceDetector" + Media, true);
                    Type face = Type.GetType("Windows.Media.FaceAnalysis.DetectedFace" + Media, true);
                    Type bitmap = Type.GetType("Windows.Graphics.Imaging.SoftwareBitmap" + Imaging, true);
                    Type format = Type.GetType("Windows.Graphics.Imaging.BitmapPixelFormat" + Imaging, true);
                    Type buffers = Type.GetType("System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions" + Bridge, true);
                    if (detector == null) detector = Wait(finder.GetMethod("CreateAsync", Type.EmptyTypes), null);
                    object buffer = buffers.GetMethod("AsBuffer", new Type[] { typeof(byte[]) }).Invoke(null, new object[] { gray });
                    object picture = Named(bitmap, "CreateCopyFromBuffer", 4).Invoke(null, new object[] { buffer, Enum.Parse(format, "Gray8"), width, height });
                    try
                    {
                        List<int[]> found = new List<int[]>();
                        foreach (object one in (IEnumerable)Wait(Named(finder, "DetectFacesAsync", 1), detector, picture))
                        {
                            object box = face.GetProperty("FaceBox").GetValue(one, null);
                            int[] row = new int[4];
                            string[] sides = { "X", "Y", "Width", "Height" };
                            for (int i = 0; i < 4; i++) row[i] = Convert.ToInt32(box.GetType().GetField(sides[i]).GetValue(box));
                            found.Add(row);
                        }
                        return found;
                    }
                    finally { IDisposable d = picture as IDisposable; if (d != null) d.Dispose(); }
                }
                catch (Exception ex) { Diag.Note("FaceFinder", ex); return null; }
            }
        }

        private static MethodInfo Named(Type t, string name, int parameters)
        {
            foreach (MethodInfo m in t.GetMethods()) if (m.Name == name && m.GetParameters().Length == parameters) return m;
            throw new MissingMethodException(t.Name, name);
        }

        /// <summary>Runs one of Windows' "Async" methods and waits for what it gives (15 s at most).</summary>
        private static object Wait(MethodInfo method, object target, params object[] args)
        {
            object running = method.Invoke(target, args);
            Type extensions = Type.GetType("System.WindowsRuntimeSystemExtensions" + Bridge, true);
            foreach (MethodInfo m in extensions.GetMethods())
            {
                ParameterInfo[] p = m.GetParameters();
                if (m.Name != "AsTask" || !m.IsGenericMethod || m.GetGenericArguments().Length != 1 || p.Length != 1 || p[0].ParameterType.Name != "IAsyncOperation`1") continue;
                Task task = (Task)m.MakeGenericMethod(method.ReturnType.GetGenericArguments()[0]).Invoke(null, new object[] { running });
                if (!task.Wait(15000)) throw new TimeoutException("Windows did not answer in time.");
                return task.GetType().GetProperty("Result").GetValue(task, null);
            }
            throw new MissingMethodException("WindowsRuntimeSystemExtensions", "AsTask");
        }
    }
}
