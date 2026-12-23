using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotchFlow
{
    /// <summary>
    /// High-speed zero-leak GDI screen capture feeding a reusable WriteableBitmap
    /// for real-time Apple Liquid Glass blur and optical refraction behind the notch.
    /// Relies on WDA_EXCLUDEFROMCAPTURE so the notch itself is invisible to BitBlt.
    /// </summary>
    public class GlassBackdrop : IDisposable
    {
        private IntPtr _screenDc = IntPtr.Zero;
        private IntPtr _memDc = IntPtr.Zero;
        private IntPtr _hBitmap = IntPtr.Zero;
        private IntPtr _oldObj = IntPtr.Zero;
        private IntPtr _bitsPtr = IntPtr.Zero;
        private int _capW;
        private int _capH;
        private WriteableBitmap _bitmap;

        public WriteableBitmap Bitmap { get { return _bitmap; } }
        public double AverageLuminance { get; private set; }

        private void EnsureSurface(int w, int h)
        {
            if (w < 8) w = 8;
            if (h < 8) h = 8;
            if (_bitmap != null && w == _capW && h == _capH) return;

            ReleaseGdi();

            _capW = w;
            _capH = h;
            _screenDc = NativeInterop.GetDC(IntPtr.Zero);
            _memDc = NativeInterop.CreateCompatibleDC(_screenDc);

            NativeInterop.BITMAPINFO bmi = new NativeInterop.BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeInterop.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h; // top-down DIB
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0; // BI_RGB

            _hBitmap = NativeInterop.CreateDIBSection(_memDc, ref bmi, 0, out _bitsPtr, IntPtr.Zero, 0);
            _oldObj = NativeInterop.SelectObject(_memDc, _hBitmap);

            _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
        }

        public bool Capture(int screenX, int screenY, int width, int height)
        {
            try
            {
                EnsureSurface(width, height);
                if (_bitsPtr == IntPtr.Zero || _bitmap == null) return false;

                bool ok = NativeInterop.BitBlt(_memDc, 0, 0, _capW, _capH, _screenDc, screenX, screenY, NativeInterop.SRCCOPY);
                if (!ok) return false;

                int stride = _capW * 4;
                int totalBytes = stride * _capH;

                _bitmap.Lock();
                try
                {
                    // Copy native DIB pixels straight into WPF backbuffer
                    NativeCopyMemory(_bitmap.BackBuffer, _bitsPtr, (uint)totalBytes);
                    _bitmap.AddDirtyRect(new Int32Rect(0, 0, _capW, _capH));
                }
                finally
                {
                    _bitmap.Unlock();
                }

                // Fast luminance sample for adaptive glass readability
                double sum = 0;
                int samples = 0;
                int stepY = Math.Max(4, _capH / 8);
                int stepX = Math.Max(8, _capW / 16);
                for (int y = 0; y < _capH; y += stepY)
                {
                    int row = y * stride;
                    for (int x = 0; x < _capW; x += stepX)
                    {
                        int off = row + x * 4;
                        byte b = Marshal.ReadByte(_bitsPtr, off);
                        byte g = Marshal.ReadByte(_bitsPtr, off + 1);
                        byte r = Marshal.ReadByte(_bitsPtr, off + 2);
                        sum += (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                        samples++;
                    }
                }
                AverageLuminance = samples > 0 ? (sum / samples) : 0.2;
                return true;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void NativeCopyMemory(IntPtr dest, IntPtr src, uint count);

        private void ReleaseGdi()
        {
            if (_memDc != IntPtr.Zero && _oldObj != IntPtr.Zero)
            {
                NativeInterop.SelectObject(_memDc, _oldObj);
                _oldObj = IntPtr.Zero;
            }
            if (_hBitmap != IntPtr.Zero)
            {
                NativeInterop.DeleteObject(_hBitmap);
                _hBitmap = IntPtr.Zero;
            }
            if (_memDc != IntPtr.Zero)
            {
                NativeInterop.DeleteDC(_memDc);
                _memDc = IntPtr.Zero;
            }
            if (_screenDc != IntPtr.Zero)
            {
                NativeInterop.ReleaseDC(IntPtr.Zero, _screenDc);
                _screenDc = IntPtr.Zero;
            }
            _bitsPtr = IntPtr.Zero;
        }

        public void Dispose()
        {
            ReleaseGdi();
            _bitmap = null;
        }
    }
}
