// 切圖去背核心邏輯，由 slice-sprites.ps1 載入（Add-Type），只依賴 .NET Framework 內建的 System.Drawing。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public class SliceOptions
{
    public int BgSatTol = 30;        // 背景判定：最大與最小通道差 < 此值（灰白色）
    public int BgLumMin = 170;       // 背景判定：亮度 > 此值（白底與淺灰陰影）
    public int HoleLumMin = 235;     // 被角色包住的白色空洞：亮度門檻
    public int HoleSatTol = 18;      // 被角色包住的白色空洞：彩度門檻
    public int HoleMinArea = 400;    // 空洞面積 >= 此值才挖掉（避免挖到眼白、Logo）
    public int FringeLum = 150;      // 邊緣像素亮度 > 此值時做半透明處理（去 JPEG 白邊）
    public bool KeepLargestOnly = true; // 只保留最大的連通塊（去掉文字、Zzz、!! 等）
    public int SoftSatTol = 40;      // 柔性擦除區：彩度 < 此值
    public int SoftLumMin = 70;      // 柔性擦除區：亮度 > 此值的灰色像素才擦（保留黑色輪廓與頭髮）
}

public static class SpriteSlicer
{
    // ---------- 像素存取 ----------
    public static byte[] ReadPixels(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var buf = new byte[data.Stride * data.Height];
        Marshal.Copy(data.Scan0, buf, 0, buf.Length);
        bmp.UnlockBits(data);
        return buf; // BGRA，stride = width*4
    }

    public static Bitmap WritePixels(byte[] buf, int w, int h)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        bmp.UnlockBits(data);
        return bmp;
    }

    static int Lum(byte[] p, int i) { return (p[i + 2] * 299 + p[i + 1] * 587 + p[i] * 114) / 1000; }
    static int Sat(byte[] p, int i)
    {
        int b = p[i], g = p[i + 1], r = p[i + 2];
        return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
    }

    // ---------- 主流程：裁切 + 去背，回傳全解析度去背圖 ----------
    public static Bitmap Cutout(Bitmap src, Rectangle crop, Rectangle[] erase, Rectangle[] soft, SliceOptions o)
    {
        crop.Intersect(new Rectangle(0, 0, src.Width, src.Height));
        Bitmap cropped = src.Clone(crop, PixelFormat.Format32bppArgb);
        int w = cropped.Width, h = cropped.Height;
        byte[] p = ReadPixels(cropped);
        cropped.Dispose();

        bool[] bg = new bool[w * h];

        // 1. 手動擦除區（座標相對於原圖）
        if (erase != null)
        {
            foreach (var e in erase)
            {
                var r = new Rectangle(e.X - crop.X, e.Y - crop.Y, e.Width, e.Height);
                r.Intersect(new Rectangle(0, 0, w, h));
                for (int y = r.Top; y < r.Bottom; y++)
                    for (int x = r.Left; x < r.Right; x++) bg[y * w + x] = true;
            }
        }

        // 1b. 柔性擦除區：只擦灰色像素（例如半透明游標的殘線），保留深色輪廓與有顏色的部分
        if (soft != null)
        {
            foreach (var e in soft)
            {
                var r = new Rectangle(e.X - crop.X, e.Y - crop.Y, e.Width, e.Height);
                r.Intersect(new Rectangle(0, 0, w, h));
                for (int y = r.Top; y < r.Bottom; y++)
                    for (int x = r.Left; x < r.Right; x++)
                    {
                        int k = y * w + x;
                        if (Sat(p, k * 4) < o.SoftSatTol && Lum(p, k * 4) > o.SoftLumMin) bg[k] = true;
                    }
            }
        }

        // 2. 從裁切邊框做 flood fill：灰白色（白底、淺灰陰影）視為背景，黑色輪廓線會擋住
        var q = new Queue<int>();
        Func<int, bool> isBgColor = k => Sat(p, k * 4) < o.BgSatTol && Lum(p, k * 4) > o.BgLumMin;
        for (int x = 0; x < w; x++) { Seed(q, bg, p, x, 0, w, isBgColor); Seed(q, bg, p, x, h - 1, w, isBgColor); }
        for (int y = 0; y < h; y++) { Seed(q, bg, p, 0, y, w, isBgColor); Seed(q, bg, p, w - 1, y, w, isBgColor); }
        // 擦除區的邊緣也當種子，讓 flood fill 能從被擦掉的地方繼續往外吃
        for (int k = 0; k < w * h; k++) if (bg[k]) q.Enqueue(k);
        Flood(q, bg, w, h, isBgColor);

        // 3. 被角色包住、夠大的白色空洞（例如手臂和身體之間）
        Func<int, bool> isHole = k => !bg[k] && Sat(p, k * 4) < o.HoleSatTol && Lum(p, k * 4) > o.HoleLumMin;
        var seen = new bool[w * h];
        for (int k = 0; k < w * h; k++)
        {
            if (seen[k] || !isHole(k)) continue;
            var comp = Component(k, seen, w, h, isHole);
            if (comp.Count >= o.HoleMinArea) foreach (int c in comp) bg[c] = true;
        }

        // 4. 只保留最大連通塊（去掉文字、特效、游標殘渣）
        if (o.KeepLargestOnly)
        {
            var seen2 = new bool[w * h];
            List<int> best = null;
            var all = new List<List<int>>();
            Func<int, bool> isFg = k => !bg[k];
            for (int k = 0; k < w * h; k++)
            {
                if (seen2[k] || bg[k]) continue;
                var comp = Component(k, seen2, w, h, isFg);
                all.Add(comp);
                if (best == null || comp.Count > best.Count) best = comp;
            }
            foreach (var comp in all) if (comp != best) foreach (int c in comp) bg[c] = true;
        }

        // 5. 寫入 alpha；緊鄰背景的亮色邊緣像素改成半透明並壓暗，去掉白邊
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int k = y * w + x, i = k * 4;
                if (bg[k]) { p[i] = p[i + 1] = p[i + 2] = 0; p[i + 3] = 0; continue; }
                bool edge = (x > 0 && bg[k - 1]) || (x < w - 1 && bg[k + 1]) || (y > 0 && bg[k - w]) || (y < h - 1 && bg[k + w]);
                int lum = Lum(p, i);
                if (edge && lum > o.FringeLum)
                {
                    int a = (255 - lum) * 255 / Math.Max(1, 255 - o.FringeLum);
                    p[i + 3] = (byte)Math.Max(0, Math.Min(255, a));
                    p[i] = p[i + 1] = p[i + 2] = 20; // 邊緣顏色統一成輪廓的深色
                }
                else p[i + 3] = 255;
            }
        }
        return WritePixels(p, w, h);
    }

    static void Seed(Queue<int> q, bool[] bg, byte[] p, int x, int y, int w, Func<int, bool> ok)
    {
        int k = y * w + x;
        if (!bg[k] && ok(k)) { bg[k] = true; q.Enqueue(k); }
    }

    static void Flood(Queue<int> q, bool[] bg, int w, int h, Func<int, bool> ok)
    {
        while (q.Count > 0)
        {
            int k = q.Dequeue(), x = k % w, y = k / w;
            if (x > 0) Visit(q, bg, k - 1, ok);
            if (x < w - 1) Visit(q, bg, k + 1, ok);
            if (y > 0) Visit(q, bg, k - w, ok);
            if (y < h - 1) Visit(q, bg, k + w, ok);
        }
    }

    static void Visit(Queue<int> q, bool[] bg, int k, Func<int, bool> ok)
    {
        if (!bg[k] && ok(k)) { bg[k] = true; q.Enqueue(k); }
    }

    // 8 連通
    static List<int> Component(int start, bool[] seen, int w, int h, Func<int, bool> ok)
    {
        var comp = new List<int>();
        var st = new Stack<int>();
        seen[start] = true; st.Push(start);
        while (st.Count > 0)
        {
            int k = st.Pop(); comp.Add(k);
            int x = k % w, y = k / w;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int n = ny * w + nx;
                    if (!seen[n] && ok(n)) { seen[n] = true; st.Push(n); }
                }
        }
        return comp;
    }

    // ---------- 不透明範圍 ----------
    public static Rectangle OpaqueBounds(Bitmap bmp)
    {
        byte[] p = ReadPixels(bmp);
        int w = bmp.Width, h = bmp.Height, minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (p[(y * w + x) * 4 + 3] > 16)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        if (maxX < 0) return Rectangle.Empty;
        return Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    // ---------- 縮放並對齊基準點（腳底中心） ----------
    public static Bitmap Place(Bitmap cut, Rectangle bounds, double scale, int canvas, int anchorX, int anchorY, bool flip)
    {
        var outBmp = new Bitmap(canvas, canvas, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            float dw = (float)(bounds.Width * scale), dh = (float)(bounds.Height * scale);
            float dx = anchorX - dw / 2f, dy = anchorY - dh;
            var dest = flip ? new RectangleF(dx + dw, dy, -dw, dh) : new RectangleF(dx, dy, dw, dh);
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY); // 避免邊緣取樣到外面造成黑線
                var pts = new[] { new PointF(dest.Left, dest.Top), new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom) };
                g.DrawImage(cut, pts, new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height), GraphicsUnit.Pixel, ia);
            }
        }
        var result = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(result)) { g.Clear(Color.Transparent); g.DrawImage(outBmp, 0, 0); }
        outBmp.Dispose();
        return result;
    }

    // ---------- 特效圖：裁到不透明範圍並縮放（不放進 256 畫布） ----------
    public static Bitmap Trim(Bitmap cut, Rectangle bounds, double scale)
    {
        int w = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale));
        int h = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));
        var tmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(tmp))
        using (var ia = new ImageAttributes())
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            ia.SetWrapMode(WrapMode.TileFlipXY);
            var pts = new[] { new PointF(0, 0), new PointF(w, 0), new PointF(0, h) };
            g.DrawImage(cut, pts, new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height), GraphicsUnit.Pixel, ia);
        }
        var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(result)) { g.Clear(Color.Transparent); g.DrawImage(tmp, 0, 0, w, h); }
        tmp.Dispose();
        return result;
    }

    // ---------- 文字特效：用字型畫出文字，裁到不透明範圍後縮到指定高度 ----------
    public static Bitmap TextFx(string text, string fontName, int height, Color color)
    {
        const int big = 240;   // 先畫大張再縮小，邊緣比較平滑
        using (var font = new Font(fontName, big, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var canvas = new Bitmap(big * Math.Max(1, text.Length) + big, big * 2, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(canvas))
            using (var brush = new SolidBrush(color))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(text, font, brush, big / 4f, big / 4f);
            }
            var bounds = OpaqueBounds(canvas);
            return Trim(canvas, bounds, (double)height / bounds.Height);
        }
    }

    // ---------- 預覽圖：棋盤格背景 + 基準點十字 ----------
    public static Bitmap Preview(List<Bitmap> sprites, List<string> names, int anchorX, int anchorY)
    {
        int n = sprites.Count, size = sprites.Count > 0 ? sprites[0].Width : 256, pad = 24;
        var bmp = new Bitmap(n * (size + pad) + pad, size + pad * 2 + 20, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var font = new Font("Microsoft JhengHei", 12))
        {
            g.Clear(Color.White);
            for (int i = 0; i < n; i++)
            {
                int ox = pad + i * (size + pad), oy = pad;
                for (int y = 0; y < size; y += 16)
                    for (int x = 0; x < size; x += 16)
                        g.FillRectangle(((x + y) / 16) % 2 == 0 ? Brushes.LightGray : Brushes.Gainsboro, ox + x, oy + y, 16, 16);
                g.DrawImage(sprites[i], ox, oy, size, size);
                g.DrawLine(Pens.Red, ox + anchorX - 8, oy + anchorY, ox + anchorX + 8, oy + anchorY);
                g.DrawLine(Pens.Red, ox + anchorX, oy + anchorY - 8, ox + anchorX, oy + anchorY + 8);
                g.DrawString(names[i], font, Brushes.Black, ox, oy + size + 2);
            }
        }
        return bmp;
    }

    // ---------- 除錯：在原圖上畫出裁切框與擦除區 ----------
    public static Bitmap DebugCrops(Bitmap src, List<Rectangle> crops, List<string> names, List<Rectangle> erases)
    {
        var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var pen = new Pen(Color.Red, 6))
        using (var epen = new Pen(Color.Blue, 4))
        using (var font = new Font("Arial", 40, FontStyle.Bold))
        {
            g.DrawImage(src, 0, 0, src.Width, src.Height);
            for (int i = 0; i < crops.Count; i++)
            {
                g.DrawRectangle(pen, crops[i]);
                g.DrawString(names[i], font, Brushes.Red, crops[i].X + 8, crops[i].Y + 8);
            }
            foreach (var e in erases) g.DrawRectangle(epen, e);
        }
        return bmp;
    }
}
