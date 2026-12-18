using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SnapLine.Services
{
    /// <summary>
    /// Empalma verticalmente capturas consecutivas detectando el desplazamiento exacto
    /// mediante una franja ancla de alto contraste (inmune a zonas blancas, cabeceras fijas y pies fijos).
    /// </summary>
    public static class ScrollingStitcher
    {
        public class StitchResult
        {
            public Bitmap CombinedBitmap { get; set; }
            public int AddedPixels { get; set; }
            public bool ReachedEnd { get; set; }
        }

        public static StitchResult StitchVertical(Bitmap accumulated, Bitmap prevFrame, Bitmap currFrame)
        {
            if (accumulated == null || prevFrame == null || currFrame == null)
                throw new ArgumentNullException("accumulated");

            int w = prevFrame.Width;
            int h = prevFrame.Height;

            if (currFrame.Width != w || currFrame.Height != h || h < 40 || w < 20)
            {
                return new StitchResult { CombinedBitmap = accumulated, AddedPixels = 0, ReachedEnd = true };
            }

            byte[] prevBytes = ExtractBgraBytes(prevFrame);
            byte[] currBytes = ExtractBgraBytes(currFrame);
            int stride = w * 4;

            // Ignorar posible borde izquierdo y barra de scroll a la derecha (~26 px)
            int xStart = Math.Min(10, w / 10);
            int xEnd = Math.Max(xStart + 10, w - Math.Min(28, w / 8));
            int xStep = Math.Max(1, (xEnd - xStart) / 150);

            // 1. Si el contenido central no ha cambiado, el usuario no ha hecho scroll (o llego al final)
            double centerDiff = ComputeRegionDiff(prevBytes, currBytes, stride, xStart, xEnd, xStep, h / 5, (h * 4) / 5);
            if (centerDiff < 1.0)
            {
                return new StitchResult { CombinedBitmap = accumulated, AddedPixels = 0, ReachedEnd = true };
            }

            // 2. Elegir la franja ancla con MAYOR detalle/contraste en la mitad inferior de prevFrame
            // (evita elegir margenes blancos/oscuros vacios que darian falsos positivos)
            int stripH = Math.Max(20, Math.Min(56, h / 5));
            int anchorMinY = Math.Max(8, h / 3);
            int anchorMaxY = h - stripH - Math.Min(20, h / 12);
            if (anchorMaxY <= anchorMinY)
            {
                anchorMinY = Math.Max(4, h / 4);
                anchorMaxY = h - stripH - 2;
            }

            int anchorY = FindBestHighContrastBand(prevBytes, stride, xStart, xEnd, xStep, anchorMinY, anchorMaxY, stripH);

            // 3. Buscar esa misma franja ancla mas ARRIBA en currFrame (scroll hacia abajo => candY < anchorY)
            int bestY;
            double bestScore;
            int minScroll = 4;
            int searchMaxY = anchorY - minScroll;

            if (!FindStripMatch(prevBytes, currBytes, stride, h, xStart, xEnd, xStep, anchorY, stripH, 0, searchMaxY, out bestY, out bestScore) ||
                bestScore > 14.0)
            {
                // Si el usuario scrolleo rapidisimo mas alla de la franja elegida, probar una segunda franja mas abajo
                int fallbackAnchorY = h - stripH - 4;
                if (fallbackAnchorY > anchorY + 10 &&
                    FindStripMatch(prevBytes, currBytes, stride, h, xStart, xEnd, xStep, fallbackAnchorY, stripH, 0, fallbackAnchorY - minScroll, out bestY, out bestScore) &&
                    bestScore <= 14.0)
                {
                    anchorY = fallbackAnchorY;
                }
                else
                {
                    return new StitchResult { CombinedBitmap = accumulated, AddedPixels = 0, ReachedEnd = true };
                }
            }

            int scrollDelta = anchorY - bestY;
            if (scrollDelta < minScroll)
            {
                return new StitchResult { CombinedBitmap = accumulated, AddedPixels = 0, ReachedEnd = true };
            }

            // 4. Empalmar exactamente en el borde inferior de la franja ancla (0 px de salto)
            int anchorBottomInPrev = anchorY + stripH;
            int tailBelowAnchor = h - anchorBottomInPrev;
            int anchorBottomInCurr = bestY + stripH;

            int keepAccHeight = Math.Max(1, accumulated.Height - tailBelowAnchor);
            int appendHeight = h - anchorBottomInCurr;

            if (appendHeight <= tailBelowAnchor)
            {
                return new StitchResult { CombinedBitmap = accumulated, AddedPixels = 0, ReachedEnd = true };
            }

            int totalHeight = keepAccHeight + appendHeight;
            Bitmap combined = new Bitmap(w, totalHeight, PixelFormat.Format32bppArgb);
            combined.SetResolution(96f, 96f);

            using (Graphics g = Graphics.FromImage(combined))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.DrawImage(accumulated, new Rectangle(0, 0, w, keepAccHeight), new Rectangle(0, 0, w, keepAccHeight), GraphicsUnit.Pixel);
                g.DrawImage(currFrame, new Rectangle(0, keepAccHeight, w, appendHeight), new Rectangle(0, anchorBottomInCurr, w, appendHeight), GraphicsUnit.Pixel);
            }

            return new StitchResult
            {
                CombinedBitmap = combined,
                AddedPixels = totalHeight - accumulated.Height,
                ReachedEnd = false
            };
        }

        /// <summary>
        /// Encuentra la franja horizontal con mayor riqueza visual (varianza/bordes) para anclar el empalme sin ambiguedad.
        /// </summary>
        private static int FindBestHighContrastBand(
            byte[] bytes,
            int stride,
            int xStart,
            int xEnd,
            int xStep,
            int minY,
            int maxY,
            int stripH)
        {
            int bestY = maxY;
            long bestEnergy = -1;
            int candStep = Math.Max(4, stripH / 4);

            for (int y = maxY; y >= minY; y -= candStep)
            {
                long energy = 0;
                int yStep = Math.Max(2, stripH / 10);

                for (int dy = 0; dy < stripH - yStep; dy += yStep)
                {
                    int rowA = (y + dy) * stride;
                    int rowB = (y + dy + yStep) * stride;

                    for (int x = xStart; x < xEnd - xStep; x += xStep)
                    {
                        int idxA = rowA + (x * 4);
                        int idxRight = rowA + ((x + xStep) * 4);
                        int idxDown = rowB + (x * 4);

                        // Gradiente horizontal + vertical (detecta texto, iconos y lineas)
                        energy += Math.Abs(bytes[idxA] - bytes[idxRight])
                                + Math.Abs(bytes[idxA + 1] - bytes[idxRight + 1])
                                + Math.Abs(bytes[idxA + 2] - bytes[idxRight + 2])
                                + Math.Abs(bytes[idxA] - bytes[idxDown])
                                + Math.Abs(bytes[idxA + 1] - bytes[idxDown + 1])
                                + Math.Abs(bytes[idxA + 2] - bytes[idxDown + 2]);
                    }
                }

                // Preferir ligeramente franjas mas cercanas al borde inferior en caso de empate
                if (energy > bestEnergy)
                {
                    bestEnergy = energy;
                    bestY = y;
                }
            }

            return bestY;
        }

        private static bool FindStripMatch(
            byte[] prevBytes,
            byte[] currBytes,
            int stride,
            int height,
            int xStart,
            int xEnd,
            int xStep,
            int prevStripTop,
            int stripH,
            int searchMinY,
            int searchMaxY,
            out int bestY,
            out double bestScore)
        {
            bestY = -1;
            bestScore = double.MaxValue;

            if (searchMaxY < searchMinY || prevStripTop < 0 || prevStripTop + stripH > height)
                return false;

            int yStep = Math.Max(1, stripH / 14);

            for (int candY = searchMaxY; candY >= searchMinY; candY--)
            {
                long diffSum = 0;
                int samples = 0;

                for (int dy = 0; dy < stripH; dy += yStep)
                {
                    int prevRow = (prevStripTop + dy) * stride;
                    int currRow = (candY + dy) * stride;

                    for (int x = xStart; x < xEnd; x += xStep)
                    {
                        int pIdx = prevRow + (x * 4);
                        int cIdx = currRow + (x * 4);

                        diffSum += Math.Abs(prevBytes[pIdx] - currBytes[cIdx])
                                 + Math.Abs(prevBytes[pIdx + 1] - currBytes[cIdx + 1])
                                 + Math.Abs(prevBytes[pIdx + 2] - currBytes[cIdx + 2]);
                        samples += 3;
                    }

                    if (samples > 0 && ((double)diffSum / samples) > bestScore)
                    {
                        break;
                    }
                }

                if (samples > 0)
                {
                    double score = (double)diffSum / samples;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestY = candY;
                        if (bestScore < 0.6) break;
                    }
                }
            }

            return bestY >= 0;
        }

        private static double ComputeRegionDiff(
            byte[] a,
            byte[] b,
            int stride,
            int xStart,
            int xEnd,
            int xStep,
            int yStart,
            int yEnd)
        {
            long sum = 0;
            int count = 0;
            int yStep = Math.Max(2, (yEnd - yStart) / 30);

            for (int y = yStart; y < yEnd; y += yStep)
            {
                int row = y * stride;
                for (int x = xStart; x < xEnd; x += xStep)
                {
                    int idx = row + (x * 4);
                    sum += Math.Abs(a[idx] - b[idx])
                         + Math.Abs(a[idx + 1] - b[idx + 1])
                         + Math.Abs(a[idx + 2] - b[idx + 2]);
                    count += 3;
                }
            }

            return count > 0 ? ((double)sum / count) : 0.0;
        }

        private static byte[] ExtractBgraBytes(Bitmap bmp)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            byte[] buffer = new byte[w * h * 4];

            BitmapData data = bmp.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                if (data.Stride == w * 4)
                {
                    Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                }
                else
                {
                    for (int y = 0; y < h; y++)
                    {
                        IntPtr src = new IntPtr(data.Scan0.ToInt64() + (y * data.Stride));
                        Marshal.Copy(src, buffer, y * w * 4, w * 4);
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            return buffer;
        }
    }
}
